// FlightModelChorus.cs
// FlightModel: the remake's Chorus flight and the EVERSPACE 2 passives (part of the partial FlightModel; its fields are in FlightModel.cs).

using System;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public partial class FlightModel
    {
        /// <summary>Chorus flight: drifting now (the drift key held: no thrust, the velocity keeps its direction).</summary>
        public bool Drifting => ChorusFlight && chorusDrift == 1;
        /// <summary>Chorus flight: the recovery after a drift (the forward speed pulled back up, the slide fading).</summary>
        public bool DriftRecovering => ChorusFlight && chorusDrift == 2;
        /// <summary>Chorus flight: the travel boost runs (x5.5, ToggleTravelBoost).</summary>
        public bool TravelBoosting => ChorusFlight && chorusTravel;
        /// <summary>Chorus flight: a dash runs (ChorusDash).</summary>
        public bool Dashing => ChorusFlight && chorusDashMs >= 0f;
        /// <summary>The dash's way: -1 left, +1 right (while Dashing).</summary>
        public int DashDirection => chorusDashDir;
        static float ChorusCurve(float[] keys, float x)
        {
            if (x <= keys[0]) return keys[1];
            for (int i = 2; i < keys.Length; i += 2)
                if (x <= keys[i]) return Mathf.Lerp(keys[i - 1], keys[i + 1], (x - keys[i - 2]) / Mathf.Max(1e-9f, keys[i] - keys[i - 2]));
            return keys[keys.Length - 1];
        }
        /// <summary>Chorus flight: the boost's top speed, of the forward one: the travel boost's x5.5, else a mod's (ModFlight
        /// boostFactor) or Chorus's x2.</summary>
        float ChorusBoostTop => chorusTravel ? ChorusTravelFactor : OverheatedBoost(Style.boostFactor > 0 ? Style.boostFactor / 100f : ChorusBoostFactor);
        /// <summary>Chorus flight: the travel boost key (TravelBoostConfig: Mode AfterBurner, no ChargeDuration, bHoldButton
        /// false, so a press switches it on or off at once). Only while TravelBoostAllowed, and not while drifting.</summary>
        public void ToggleTravelBoost()
        {
            if (!ChorusFlight) return;
            if (chorusTravel) { EndTravelBoost(); return; }
            if (!TravelBoostAllowed || chorusDrift == 1) return;
            chorusTravel = true;
            chorusTravelReached = false;
        }
        void EndTravelBoost()
        {
            if (chorusTravel) IsBoosting = false;
            chorusTravel = false;
            chorusTravelReached = false;
        }
        /// <summary>Chorus flight's dash (UDashComponent, the dodge keys): -1 left, +1 right. A press while one runs is kept
        /// for its end when it comes within the last BufferTimeWindow; true = started or buffered.</summary>
        public bool ChorusDash(int dir)
        {
            if (!ChorusFlight || dir == 0) return false;
            dir = dir < 0 ? -1 : 1;
            if (chorusDashMs < 0f) { chorusDashMs = 0f; chorusDashDir = dir; return true; }
            if (ChorusDashHoldMs + ChorusDashDecelMs - chorusDashMs <= ChorusDashBufferMs) { chorusDashBufferMs = 0f; chorusDashBufferDir = dir; return true; }
            return false;
        }
        /// <summary>The dash's sideways speed now, in shares of the top speed (0 without one).</summary>
        static float ChorusDashShare(float ms) =>
            ms < 0f ? 0f
            : ms < ChorusDashAccelMs ? ChorusDashSpeed * ms / ChorusDashAccelMs
            : ms < ChorusDashHoldMs ? ChorusDashSpeed
            : ms < ChorusDashHoldMs + ChorusDashDecelMs ? ChorusDashSpeed * (1f - (ms - ChorusDashHoldMs) / ChorusDashDecelMs)
            : 0f;
        /// <summary>Chorus flight's buttons and boost, each frame (UpdateBoost): ASpacePlayerController's OnDriftPressed (the
        /// boost stops, the drift starts), OnDriftReleased / OnBoostPressed (the drift goes into its recovery), and
        /// UBoostComponent's tick (held, at least MinBoostDuration, no energy, never while drifting). A ship needs a booster
        /// to boost, as in the rest of the game.</summary>
        void UpdateChorusBoost(float dtMs)
        {
            BoostRanDry = false;
            bool boostPress = BoostHeld && !chorusBoostWas, driftPress = DriftHeld && !chorusDriftWas;
            chorusBoostWas = BoostHeld;
            chorusDriftWas = DriftHeld;
            if (driftPress && chorusDrift != 1) { chorusDrift = 1; IsBoosting = false; EndTravelBoost(); }
            else if (chorusDrift == 1 && (!DriftHeld || boostPress)) StopChorusDrift();
            // The travel boost ends where it isn't allowed (hostiles), for the regular boost's key (inferred: Chorus's
            // boost component runs one boost at a time), and when it has slowed below x4.4 after reaching x5.
            if (chorusTravel && (!TravelBoostAllowed || boostPress)) EndTravelBoost();
            bool boost = chorusTravel || (hasBooster && chorusDrift != 1 && (BoostHeld || (IsBoosting && chorusBoostMs < ChorusMinBoostMs)));
            if (boost && !IsBoosting) chorusBoostMs = 0f;
            IsBoosting = boost;
            if (boost) chorusBoostMs += dtMs;
            CurrentSpeed = IsBoosting ? TopSpeed * ChorusBoostTop : TopSpeed;
            freeBoostVisual = Mathf.MoveTowards(freeBoostVisual, IsBoosting ? 1f : 0f, dtMs / 200f);
        }
        /// <summary>USteeringComponent::StopDrift: into the recovery, toward the speed it had (at most the top speed).</summary>
        void StopChorusDrift()
        {
            chorusRecovery = Mathf.Min(FreeVelocity.magnitude, TopSpeed);
            chorusDrift = 2;
        }
        /// <summary>Chorus flight: one frame (StepFree's contract). input.thrust: forward asks for the top speed, back brakes;
        /// strafe and up / down aren't read (Chorus's player ship has no strafe: its sideways moves are the dodge).</summary>
        FrameResult StepChorus(FreeInput input, float dtMs, Quaternion rotation, Vector3 shipUp, Vector3 shipRight)
        {
            float he = EffectiveHandling;
            UpdateBoost(dtMs);
            float top = Mathf.Max(1e-6f, TopSpeed);
            float perMs = top / 1000f;   // one share of the top speed per second, in units / ms per ms
            var v = Quaternion.Inverse(rotation) * FreeVelocity;   // ship frame: x right, y up, z forward
            float speedShare = v.magnitude / top;

            // ---- turning (UpdateAngularVelocity): the top rate by the forward speed (the drift's by the whole speed), reached
            // at the angular acceleration (the top rate in 0.2 s, x0.66 boosting); bHasAngularDeceleration is false, so a
            // released or reversed input stops the rate at once (a smaller one too: no deceleration to ease it down).
            float baseRate = FreeTopTurnRate(he) * ChorusTurnShare;
            float factor = chorusDrift == 1 ? ChorusCurve(ChorusDriftTurn, speedShare) : ChorusCurve(ChorusTurnBySpeed, Mathf.Max(0f, v.z) / top);
            float maxRate = baseRate * factor;
            float step = baseRate / (ChorusTurnRampMs / Mathf.Max(0.05f, Inertia))
                         * (chorusTravel ? ChorusTravelTurnAccel : IsBoosting ? ChorusBoostTurnAccel : 1f) * HandlingResponseUpgradeScale * dtMs;
            freeYaw = ChorusRate(freeYaw, Mathf.Clamp(input.aim.x, -1f, 1f) * maxRate, step);
            YawInput = Mathf.Clamp(input.aim.x, -1f, 1f);
            freePitch = ChorusRate(freePitch, Mathf.Clamp(input.aim.y, -1f, 1f) * maxRate, step);
            float roll = Mathf.Clamp(input.roll, -1f, 1f);
            if (Mathf.Abs(roll) > 0.01f) StopLeveling();
            UpdateLevelRequest(input.aim, dtMs);
            SteeringEndsLevelOut(input.aim, dtMs);
            if (Mathf.Abs(roll) <= 0.01f && !IsLeveling) roll = AutoRollInput(dtMs, rotation * Vector3.forward, shipUp, shipRight, input.aim.y);
            else autoRolling = false;
            freeRoll = roll * baseRate * RollScale;   // the roll isn't accelerated: AngularVelocity.Z = input x max
            float rollRad = -freeRoll * dtMs;
            rollLevelled = false;
            float pitchRad = freePitch * dtMs;
            if (IsLeveling)
            {
                rollRad += AutoLevelRoll(dtMs, shipUp, shipRight) * RollScale;
                pitchRad += LevelNose(dtMs, shipUp, shipRight, Mathf.Abs(input.aim.y) > 1e-4f);
            }
            YawRate = freeYaw / RateToRadiansPerMs;
            PitchRate = freePitch / RateToRadiansPerMs;

            // ---- moving (UpdateLinearVelocity)
            float thrust = Mathf.Clamp(input.thrust, -1f, 1f);
            if (chorusTravel && thrust < ChorusBrakeAxis) EndTravelBoost();   // the brake ends it
            if (chorusTravel) thrust = 1f;   // ApplyThrustInput: the throttle is held full while it runs
            ThrustInput = new Vector3(0f, 0f, thrust);
            float accelScale = Style.accelScale * FreeEaseFwdMs / (FreeEaseFwdMs + AccelMs) * HandlingAccelerationUpgradeScale;   // a mod's bonus, a heavy hull
            if (chorusDrift == 1)
            {
                // Drifting: no thrust and no lateral damping; the world-space velocity keeps its direction while the nose turns
                // (Chorus counter-rotates its ship-frame velocity). Above the top speed it bleeds off (DriftDecelerationCurve).
                float s = FreeVelocity.magnitude;
                if (s > top)
                {
                    float drop = ChorusCurve(ChorusDriftDecelCurve, s / top) * perMs * dtMs;
                    FreeVelocity *= Mathf.Max(0f, s - drop) / s;
                }
            }
            else
            {
                float max = IsBoosting ? top * ChorusBoostTop : top;
                float fwd = v.z;
                if (chorusDrift == 2 && thrust < 0f) chorusDrift = 0;   // reverse input ends the recovery
                float target;
                if (chorusDrift == 2)
                {
                    // The recovery speed: raised to the boost's top while boosting, never above the top speed otherwise.
                    chorusRecovery = IsBoosting ? Mathf.Max(chorusRecovery, max) : Mathf.Min(chorusRecovery, max);
                    target = chorusRecovery;
                }
                else if (thrust > 0f) target = max;                     // JetModeLinearSpeedModifier.Upper (1)
                else if (thrust < 0f) target = 0f;                      // .Lower (0): no reverse flight
                else target = fwd > max ? max : 0f;                     // no input: back to the top speed, then on to rest
                float[] curve = null;
                float rate;
                if (target < fwd) curve = thrust < ChorusBrakeAxis ? ChorusBrakeCurve : ChorusDecelCurve;   // BRAKING / DECELERATING
                else if (IsBoosting) curve = ChorusBoostCurve;                                                 // BOOSTING
                else if (chorusDrift != 2) curve = ChorusAccelCurve;                                           // ACCELERATING
                rate = curve != null ? ChorusCurve(curve, fwd / top) : ChorusRecoveryAccel;                    // DRIFT RECOVERING
                // The input's size scales the rate, not the target (1 with no input); LinearAccelX on every state.
                rate *= perMs * accelScale * (thrust == 0f ? 1f : Mathf.Abs(thrust));
                fwd = LimitForwardAcceleration(fwd, Mathf.MoveTowards(fwd, target, rate * dtMs), ForwardThrustFraction);
                // Sideways and up / down (a drift's slide, a hit) fade together, by the whole speed's curve.
                var side = new Vector2(v.x, v.y);
                float sm = side.magnitude;
                if (sm > 0f)
                {
                    float drop = ChorusCurve(ChorusLateralCurve, v.magnitude / top) * perMs * dtMs;
                    side *= Mathf.Max(0f, sm - drop) / sm;
                }
                v = new Vector3(side.x, side.y, fwd);
                if (chorusDrift == 2 && fwd >= chorusRecovery) chorusDrift = 0;
                if (chorusTravel)
                {
                    if (fwd >= ChorusTravelReached * top) chorusTravelReached = true;
                    else if (chorusTravelReached && fwd < ChorusTravelCancel * top) EndTravelBoost();
                }
                FreeVelocity = rotation * v;
            }

            // The dash: a sideways move of its own on top of the velocity (it leaves the ship's momentum as it was).
            var dashMove = Vector3.zero;
            if (chorusDashMs >= 0f)
            {
                dashMove = rotation * Vector3.right * (chorusDashDir * ChorusDashShare(chorusDashMs) * top * dtMs);
                chorusDashMs += dtMs;
                if (chorusDashBufferMs >= 0f) chorusDashBufferMs += dtMs;
                if (chorusDashMs >= ChorusDashHoldMs + ChorusDashDecelMs)
                {
                    chorusDashMs = chorusDashBufferMs >= 0f ? 0f : -1f;   // a buffered press starts the next at once
                    chorusDashDir = chorusDashBufferDir;
                    chorusDashBufferMs = -1f;
                }
            }

            var fwdDir = rotation * Vector3.forward;
            float forwardSpeed = Vector3.Dot(FreeVelocity, fwdDir);
            MoveSpeed = Mathf.Max(0f, forwardSpeed);
            UpdateSpeedBonuses(dtMs, FreeVelocity.magnitude);
            Throttle = IsBoosting ? 1f : Mathf.Clamp01(thrust);
            EnginesOff = chorusDrift == 1 || (thrust <= 0f && !IsBoosting && chorusDrift != 2);
            Braking = false;

            // Cosmetic: the model banks into turns and with the sideways speed (Chorus's RollByLinearLateralSpeed: 45 deg at
            // twice the top speed sideways), tilts with the nose.
            float lateral = Vector3.Dot(FreeVelocity, rotation * Vector3.right) / top;
            VisualYawBank = Mathf.Clamp(input.aim.x * 0.8f - lateral * 0.5f, -1f, 1f) * he;
            VisualPitchBank = Mathf.Clamp(input.aim.y * 0.8f, -1f, 1f) * he;

            float pushUnits = CollisionDisplacement(dtMs);

            return new FrameResult
            {
                pitchDeg = pitchRad * Mathf.Rad2Deg,
                yawDeg = freeYaw * dtMs * Mathf.Rad2Deg,
                rollDeg = rollRad * Mathf.Rad2Deg,
                move = FreeVelocity * dtMs + dashMove,
                forwardUnits = forwardSpeed * dtMs,
                sidePushUnits = pushUnits,
            };
        }
        /// <summary>One turn axis in Chorus flight: toward the target at 'step', but straight to 0 (or to a smaller target) when
        /// the input is let go, eased off or reversed (bHasAngularDeceleration false).</summary>
        static float ChorusRate(float rate, float target, float step)
        {
            if (rate != 0f && (target == 0f || Mathf.Sign(target) != Mathf.Sign(rate))) rate = 0f;
            else if (Mathf.Abs(target) < Mathf.Abs(rate)) return target;
            return Mathf.MoveTowards(rate, target, step);
        }
        bool lowSpeedNow;

        public void Configure(FlightStats s)
        {
            lowSpeedNow = false;
            lowSpeedMs = 0f;
            stats = s;
            R = s.rules ?? FlightRules.Default;
            strafeRamp = R.strafeRampStart;
            FillStyle(styleOriginal, s, s.ForStyle(false));
            FillStyle(styleFree, s, s.ForStyle(true));
            CurrentSpeed = TopSpeed;
            MoveSpeed = TopSpeed;
            Throttle = 1f;
            EnginesOff = false;
            boostTimerMs = 0;
            IsBoosting = false;
            boostEnergy = 1f;
            boostSpent = false;
        }
        void FillStyle(StyleState st, FlightStats s, FlightTuning t)
        {
            // Ship::getHandling() = handling/100 + 0.2 per handling upgrade
            float baseH = s.handling / 100f + (R.percentageHandlingUpgrades ? 0f : R.handlingPerUpgrade * s.handlingUpgrades);
            // PlayerEgo ctor: H = (h + h*agility/100) * 20
            st.handling = (baseH + baseH * (t.agility / 100f)) * 20f;

            // PlayerEgo ctor: boost speed = int(2*boostSpeed/100) + 2. The original stores this as an int,
            // so e.g. Linear Boost (60) gives 3.0 (1.5x) although the shop UI implies 1.6x, and
            // Cyclotron (80) ends up equal to Linear. Set TruncateBoostSpeed = false for the "intended" values.
            float boost = R.boostSpeedScale * t.boostSpeed / 100f;
            st.boostSpeedValue = (TruncateBoostSpeed && R.truncateBoostSpeed ? (int)boost : boost) + R.baseSpeed;
            st.boostDurationMs = t.boostDurationMs;
            st.boostRechargeMs = t.boostRechargeMs;
            st.hasBooster = t.boostRechargeMs > 0;

            // Remake, for mods (ModFlight): the style's bonuses.
            var b = t.bonus ?? new FlightBonus();
            st.speedScale = FlightBonus.Scale(b.topSpeed);
            st.turnScale = FlightBonus.Scale(b.turnRate) * HandlingTurnUpgradeScale;
            st.strafeScale = FlightBonus.Scale(b.strafeSpeed);
            st.accelScale = FlightBonus.Scale(b.acceleration);
            st.pitchTurnScale = FlightBonus.Scale(b.pitchTurnRate); st.yawTurnScale = FlightBonus.Scale(b.yawTurnRate); st.rollTurnScale = FlightBonus.Scale(b.rollTurnRate);
            st.pitchAccelScale = FlightBonus.Scale(b.pitchTurnAcceleration); st.yawAccelScale = FlightBonus.Scale(b.yawTurnAcceleration); st.rollAccelScale = FlightBonus.Scale(b.rollTurnAcceleration);
            st.strafeAccelScale = FlightBonus.Scale(b.strafeAcceleration); st.hoverScale = FlightBonus.Scale(b.hoverSpeed); st.hoverAccelScale = FlightBonus.Scale(b.hoverAcceleration);
            st.reverseScale = FlightBonus.Scale(b.reverseSpeed); st.reverseAccelScale = FlightBonus.Scale(b.reverseAcceleration); st.forwardAccelScale = FlightBonus.Scale(b.forwardAcceleration);
            st.boostFactor = Mathf.Max(0, b.boostFactor);
            st.fullStopDamage = b.fullStopDamage;
            st.lowSpeedResistance = b.lowSpeedResistance;
        }
        /// <summary>The primary guns' damage x this: 1 + fullStopDamage % while the ship stands still, else 1.</summary>
        public float WeaponDamageFactor => AtFullStop ? Mathf.Max(0.1f, 1f + Style.fullStopDamage / 100f) : 1f;
        /// <summary>The damage the ship takes x this: 1 - lowSpeedResistance % once it has flown below 30 m/s for a second
        /// (Target.damageFactor on the player's ship), else 1.</summary>
        public float DamageTakenFactor => lowSpeedNow && lowSpeedMs >= R.lowSpeedDelayMs ? Mathf.Clamp(1f - Style.lowSpeedResistance / 100f, 0f, 1f) : 1f;
        /// <summary>Each frame's speed (units / ms, the velocity's magnitude) for the passives above.</summary>
        void UpdateSpeedBonuses(float dtMs, float speed)
        {
            AtFullStop = speed < R.fullStopSpeed;
            lowSpeedNow = speed <= R.lowSpeedSpeed;
            lowSpeedMs = lowSpeedNow ? lowSpeedMs + Mathf.Max(0f, dtMs) : 0f;
        }
        /// <summary>Handling after the hardcore-mode cargo penalty: H*(0.6 + 0.4*(1 - load/max)).</summary>
        public float EffectiveHandling
        {
            get
            {
                if (stats == null || !stats.cargoAffectsHandling || stats.cargoCapacity <= 0f) return Handling;
                float free = 1f - Mathf.Clamp01(stats.cargoLoad / stats.cargoCapacity);
                return Handling * (1f - R.cargoHandlingLoss) + Handling * free * R.cargoHandlingLoss;
            }
        }
        /// <summary>Maximum turn rate in degrees per second, handy for tuning/UI.</summary>
        public float MaxTurnRateDegPerSec =>
            (int)((int)(R.turnRateScale * EffectiveHandling) / R.turnRateDivisor) * RateToRadiansPerMs * 1000f * Mathf.Rad2Deg;
        public void ChangeThrottle(float delta) => Throttle = Mathf.Clamp01(Throttle + delta);
    }
}
