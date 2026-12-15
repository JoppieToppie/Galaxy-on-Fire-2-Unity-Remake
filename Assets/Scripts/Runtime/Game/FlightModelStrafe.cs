// FlightModelStrafe.cs
// FlightModel: strafe (PlayerEgo::strafe) and what follows it (part of the partial FlightModel; its fields are in FlightModel.cs).

using System;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public partial class FlightModel
    {
        /// <summary>Held strafe key, every frame: v = ramp * dir * min(H' * 30 * 0.002, 2) (H' = the cargo-reduced handling
        /// on Extreme), the ramp from 0.1 x1.5 an original frame up to 1: full sideways speed after ~6 frames.</summary>
        public void Strafe(int dir, float dtMs)
        {
            StrafeVelocity = strafeRamp * dir * Mathf.Min(EffectiveHandling * R.strafeHandlingFactor, R.strafeMaxSpeed) * SideScale * Style.strafeScale;
            strafeRamp = Mathf.Min(strafeRamp * Mathf.Pow(R.strafeRampGrowth, dtMs / StrafeFrameMs * Inertia * HandlingAccelerationUpgradeScale), 1f);
        }
        /// <summary>handleShip: while |v| &gt; 0.01 the ship moves v * dt sideways and v drops x0.7 an original frame;
        /// below it the ramp resets to 0.1. Returns this frame's sideways move in units.</summary>
        public float StepStrafe(float dtMs)
        {
            if (Mathf.Abs(StrafeVelocity) <= 0.01f) { StrafeVelocity = 0f; strafeRamp = R.strafeRampStart; return 0f; }
            float d = StrafeVelocity * dtMs;
            StrafeVelocity *= Mathf.Pow(R.strafeDecay, dtMs / StrafeFrameMs);
            return d;
        }
        public void SetThrottle(float value) => Throttle = Mathf.Clamp01(value);
        public bool HasBooster => hasBooster;
        public bool BoostReady => FreeFlight ? (ChorusFlight ? !IsBoosting && hasBooster : CanStartBoost)
                                             : !IsBoosting && hasBooster && boostTimerMs >= 0;
        /// <summary>0 at recharge start, 1 when ready (free flight: the energy pool).</summary>
        public float BoostRechargePercent => FreeFlight ? boostEnergy :
            boostTimerMs >= 0 || boostRechargeMs <= 0 ? 1f : 1f + (float)boostTimerMs / boostRechargeMs;
        /// <summary>What is left of a running boost, 1 at its start, 0 when it ends (or none runs).</summary>
        public float BoostLeftPercent => !IsBoosting ? 0f : FreeFlight ? (ChorusFlight ? 1f : boostEnergy) :
            boostDurationMs > 0 ? Mathf.Clamp01(1f - (float)boostTimerMs / boostDurationMs) : 0f;
        public void Boost()
        {
            if (FreeFlight || !BoostReady) return;   // free flight: the boost is held (BoostHeld)
            Throttle = 1f;   // MGame::OnTouchEnd HUD element 2: full throttle first, then the boost
            boostTimerMs = 0;
            CurrentSpeed = boostSpeedValue * Style.speedScale;
            if (GoF2Remake.Flight.Overheat.Hot(GoF2Remake.Flight.Overheat.Slot.Booster))   // remake: overheated (Overheat)
                CurrentSpeed = Mathf.Max(TopSpeed, CurrentSpeed * GoF2Remake.Flight.Overheat.DamagedFactor);
            IsBoosting = true;
        }
        /// <summary>Remake (the seamless planet jump: Navigation settles the ship first): a running boost winds down now through
        /// its own closing sixth, the look easing out from what it shows, then the speed back and the recharge as when it runs
        /// out (UpdateBoost); Chorus flight's travel boost ends. Free flight's held boost ends with its key (the caller holds
        /// the input).</summary>
        public void WindDownBoost()
        {
            EndTravelBoost();
            if (FreeFlight || !IsBoosting || boostDurationMs <= 0) return;
            boostTimerMs = Mathf.Max(boostTimerMs, (6f - OwnBoostVisual) * (boostDurationMs / 6f));
        }
        /// <summary>
        /// Boost strength for visuals (engine flame, FOV, camera): ramps 0->1 over the first sixth of the
        /// boost, holds at 1, ramps back to 0 over the last sixth. Original flame scale = 1 + 0.5*this.
        /// </summary>
        public float BoostVisualPercent => Mathf.Max(CruiseVisual, OwnBoostVisual);
        float OwnBoostVisual
        {
            get
            {
                if (FreeFlight) return freeBoostVisual;
                if (!IsBoosting || boostDurationMs <= 0) return 0f;
                float p = boostTimerMs / (boostDurationMs / 6f);
                if (p < 1f) return p;
                if (p > 5f) return Mathf.Max(0f, 6f - p);
                return 1f;
            }
        }
        /// <summary>Boosting or cruising: the boost's look and sound (camera rumble, the boost sound's start and stop).</summary>
        public bool LooksBoosting => IsBoosting || CruiseVisual > 0f;
        public void UpdateCruise(bool cruising, float dtMs)
        {
            CruiseVisual = Mathf.MoveTowards(CruiseVisual, cruising ? 1f : 0f, Mathf.Max(0f, dtMs) / (cruising || cruiseCarryMs <= 0f ? CruiseEaseMs : cruiseCarryMs));
            if (cruising || CruiseVisual <= 0f) cruiseCarryMs = 0f;
        }
        /// <summary>Remake: the ship comes out of a load at speed (SpaceLevel): the look starts full and eases out over 'ms'.</summary>
        public void CarryCruiseLook(float ms)
        {
            CruiseVisual = 1f;
            cruiseCarryMs = ms;
        }
        /// <summary>The level-out request (PlayerEgo::alignToHorizon: the stick's double tap, the Level out binding). Remake:
        /// it levels LevelRequestDelayMs later unless the player steers meanwhile (UpdateLevelRequest).</summary>
        public void AlignToHorizon()
        {
            IsLeveling = false;
            levelRequested = true;
            levelRequestMs = 0f;
        }
        /// <summary>Starts levelling at once, without the request's delay (tests, scripts).</summary>
        public void LevelOutNow()
        {
            levelRequested = false;
            IsLeveling = true; levelSide = 0; levelFine = false; rollLevelled = false; levelSteerArmed = false; levelNeutralMs = 0f; levelMs = 0f;
        }
        /// <summary>A manual roll (remake) cancels the auto-level, and a request waiting for its delay.</summary>
        public void StopLeveling() { IsLeveling = false; levelRequested = false; }
        /// <summary>Remake: a waiting level-out request; steering drops it (not in the tap's first LevelRequestTapMs), else it
        /// starts the level-out once LevelRequestDelayMs have passed.</summary>
        void UpdateLevelRequest(Vector2 steer, float dtMs)
        {
            if (!levelRequested) return;
            levelRequestMs += dtMs;
            if (levelRequestMs > LevelRequestTapMs && Mathf.Max(Mathf.Abs(steer.x), Mathf.Abs(steer.y)) >= LevelRequestInput)
            {
                levelRequested = false;
                return;
            }
            if (levelRequestMs >= R.levelRequestDelayMs) LevelOutNow();
        }
        /// <summary>Remake: steering ends a level-out once it is armed (a neutral stick after the press) or has run past the
        /// grace time; both styles (free flight's aim never ended it).</summary>
        void SteeringEndsLevelOut(Vector2 steer, float dtMs)
        {
            if (!IsLeveling) return;
            levelMs += dtMs;
            float push = Mathf.Max(Mathf.Abs(steer.x), Mathf.Abs(steer.y));
            if (push <= 1e-4f) { if ((levelNeutralMs += dtMs) >= R.levelArmMs) levelSteerArmed = true; return; }
            levelNeutralMs = 0f;
            if ((levelSteerArmed || levelMs >= R.levelGraceMs) && push >= R.levelCancelInput) IsLeveling = false;
        }
        public void AddCollisionPush(float amount) => collisionPush += amount;

        float CollisionDisplacement(float dtMs)
        {
            if (Mathf.Abs(collisionPush) <= CollisionPushCutoff) { collisionPush = 0f; return 0f; }
            if (dtMs <= 0f) return 0f;
            float decay = Mathf.Clamp01(R.collisionPushDecay);
            float factor = Mathf.Pow(decay, dtMs / StrafeFrameMs);
            float distance = collisionPush * (decay >= 0.99999f ? dtMs : StrafeFrameMs * (1f - factor) / (1f - decay));
            collisionPush *= factor;
            return distance;
        }

        float LevelNose(float dtMs, Vector3 shipUp, Vector3 shipRight, bool pitchInput)
        {
            float pitchRad = 0f;
            bool pitchLevelled = true;
            if (LevelPitch && !pitchInput)
            {
                // The nose's angle above the horizon; a positive local-X turn lowers the nose.
                var fwd = Vector3.Cross(shipRight, shipUp).normalized;
                float above = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f));
                if (Mathf.Abs(above) > LevelPitchDone)
                {
                    pitchLevelled = false;
                    float rate = R.levelPitchRate * Mathf.Clamp01(Mathf.Abs(above) / 0.17f + 0.25f) * RollScale;
                    // Upside down (the roll not done yet) the ship's own pitch axis turns the other way.
                    float sign = shipUp.y >= 0f ? 1f : -1f;
                    pitchRad += sign * Mathf.Sign(above) * Mathf.Min(Mathf.Abs(above), rate * Mathf.Min(dtMs, LevelMaxDtMs));
                }
            }
            if (rollLevelled && pitchLevelled) { IsLeveling = false; rollLevelled = false; }
            return pitchRad;
        }
        /// <summary>
        /// Advances one frame.
        /// </summary>
        /// <param name="steer">x = yaw (-1 right .. +1 left, as in the original), y = pitch (+1 down .. -1 up).
        /// Use the controller's invert options to change feel.</param>
        /// <param name="dtMs">Frame time in milliseconds.</param>
        /// <param name="shipUp">Ship's current up vector expressed in world space (for auto-level).</param>
        /// <param name="shipRight">Ship's current right vector in world space (for auto-level).</param>
        /// <returns>Rotation to apply this frame in local space (pitch around X, yaw around Y, roll around Z),
        /// in degrees, plus forward distance in GoF units and sideways collision push.</returns>
        public FrameResult Step(Vector2 steer, float dtMs, Vector3 shipUp, Vector3 shipRight)
        {
            EnginesOff = false;
            float he = EffectiveHandling;

            // ---- steering input: ramp turn rates toward the stick target ----------------------
            bool yawInput = Mathf.Abs(steer.x) > 1e-4f;
            bool pitchInput = Mathf.Abs(steer.y) > 1e-4f;
            // Cosmetic model tilt. The original uses the input's sign (digital keys); for analog input scale it
            // with the deflection, or a slight push past the centre flips the model to the full tilt.
            VisualYawBank = !yawInput ? 0f : (TrackAnalogInput ? Mathf.Clamp(steer.x, -1f, 1f) : Mathf.Sign(steer.x)) * he;
            VisualPitchBank = !pitchInput ? 0f : (TrackAnalogInput ? Mathf.Clamp(steer.y, -1f, 1f) : Mathf.Sign(steer.y)) * he;

            if (yawInput) YawRate = RampToward(YawRate, steer.x, he, dtMs, 1f, Style.yawTurnScale, Style.yawAccelScale);
            if (pitchInput)
                PitchRate = RampToward(PitchRate, steer.y, he, dtMs,
                    !TiltMode ? 1f : steer.y > 0 ? R.tiltPitchDownScale : R.tiltPitchUpScale, Style.pitchTurnScale, Style.pitchAccelScale);

            // The original (PlayerEgo::roll, from PlayerEgo::update while +0x2f4 is set) keeps rolling under the stick until
            // level; only alignToHorizon (the stick's double tap) starts it. Remake: steering ends it, as it fought the
            // player's flying (mid-fight it kept rolling the ship; with the nose levelled too, LevelPitch, it pulled the nose
            // back whenever pitch was let go). Only steering that starts after the stick was neutral counts at first: the
            // touch double tap's second tap lands on the stick, and keys may still be held. Armed by a neutral stick held
            // LevelArmMs, ended by a push of at least LevelCancelInput (Discord report, 2026-10-18: level out didn't work by
            // the touch double tap and ended early on a controller), or by such a push past LevelGraceMs.
            UpdateLevelRequest(steer, dtMs);
            SteeringEndsLevelOut(steer, dtMs);

            // ---- rotation for this frame --------------------------------------------------------
            float pitchRad = dtMs * PitchRate * RateToRadiansPerMs;
            float yawRad = dtMs * YawRate * RateToRadiansPerMs;
            // The roll is checked every frame until the whole level-out is done (pitching the nose moves the lean); with
            // LevelPitch a steep nose (more than ~45 deg) comes down first, where the lean means little.
            float noseUp = Mathf.Abs(Vector3.Cross(shipRight, shipUp).normalized.y);
            bool steep = LevelPitch && noseUp > 0.7f;
            // Remake: with the nose near vertical (roll only) a roll about it can't make the ship upright, so the original's
            // check (lean below 0.015 and up.y > 0) never passed and it rolled on as long as the nose stayed there (climbs,
            // dives and loops in a fight): the level-out ends instead.
            if (IsLeveling && !LevelPitch && noseUp > R.levelSteepNose) IsLeveling = false;
            rollLevelled = false;
            float rollRad = IsLeveling && !steep ? AutoLevelRoll(dtMs, shipUp, shipRight) * RollScale : 0f;
            if (IsLeveling)
            {
                pitchRad += LevelNose(dtMs, shipUp, shipRight, pitchInput);
            }

            // ---- no input: rates drain linearly back to zero (uses base H, not the cargo-reduced one)
            if (!yawInput) YawRate = Mathf.MoveTowards(YawRate, 0f, dtMs * Handling / R.turnDecayDivisor * Inertia * Style.turnScale * Style.yawAccelScale * HandlingResponseUpgradeScale);
            if (!pitchInput) PitchRate = Mathf.MoveTowards(PitchRate, 0f, dtMs * Handling / R.turnDecayDivisor * Inertia * Style.turnScale * Style.pitchAccelScale * HandlingResponseUpgradeScale);

            // ---- movement -------------------------------------------------------------------------
            float forward = dtMs * StepMoveSpeed(dtMs);
            UpdateSpeedBonuses(dtMs, MoveSpeed);   // the full-stop / low-speed passives count in the original flight too

            float push = CollisionDisplacement(dtMs);

            UpdateBoost(dtMs);

            return new FrameResult
            {
                pitchDeg = pitchRad * Mathf.Rad2Deg,
                yawDeg = yawRad * Mathf.Rad2Deg,
                rollDeg = rollRad * Mathf.Rad2Deg,
                forwardUnits = forward,
                sidePushUnits = push
            };
        }
        /// <summary>The autopilot's model bank (PlayerEgo::moveToPosition / update): 'turnLeft' = this frame's turn in radians,
        /// positive to the left; 'frameMs' = the frame's real length (unscaled); after Step, which left the bank at 0.</summary>
        public void AutopilotBank(float turnLeft, float dtMs, float frameMs)
        {
            float he = EffectiveHandling;
            // The original's samples are per frame (OriginalFrame.Ms): taken per that of real time here, so the bank doesn't
            // depend on the frame rate. Fast-forward runs the original's whole update with dt x 5 (autopilot_travel.md 4), so
            // each sample carries five times the turn and the ship banks hard into the turn (to the limit): per real time, not
            // per game time, keeps that (a player's report with the original's video; it was divided away).
            // A sample is the turn over 33.3 ms of real time (not one rendered frame scaled up): at 261 fps the five samples
            // spanned 19 ms instead of the original's 167, and the frame-time noise reached the yaw rate and the bank, so
            // the ship wobbled on the autopilot (Discord report, 2026-10-18).
            autopilotSampleTurn += turnLeft;
            autopilotSampleMs += Mathf.Max(0f, frameMs);
            if (autopilotSampleMs >= OriginalFrame.Ms)
            {
                autopilotTurns[autopilotTurnIndex] = autopilotSampleTurn * OriginalFrame.Ms / autopilotSampleMs;
                autopilotTurnIndex = (autopilotTurnIndex + 1) % autopilotTurns.Length;
                autopilotTurnCount = Mathf.Min(autopilotTurnCount + 1, autopilotTurns.Length);
                autopilotSampleTurn = autopilotSampleMs = 0f;
            }
            float sum = 0f;
            for (int i = 0; i < autopilotTurnCount; i++) sum += autopilotTurns[i];
            float limit = R.turnRateScale * he / R.turnRateDivisor * 1.2f;
            float target = autopilotTurnCount > 0 ? Mathf.Clamp(sum / autopilotTurnCount * limit * AutopilotBankGain, -limit, limit) : 0f;
            autopilotRate = Mathf.MoveTowards(autopilotRate, target, dtMs * he / 81f);
            VisualYawBank = autopilotRate / (R.turnRateScale / R.turnRateDivisor);
            // PlayerEgo::update: +0x280 becomes the yaw rate +0x27c, which banks the model (ShipController.UpdateVisualBank
            // reads the yaw rate; since it banks from the rates, the autopilot flew its turns flat again). The autopilot's
            // own turn doesn't rotate by it; handed back, the ship eases out of the turn as it decays (handleShip).
            YawRate = autopilotRate;
        }
        /// <summary>The autopilot let go (PlayerEgo::update: +0x2a4 / +0x2a8 cleared).</summary>
        public void ResetAutopilotBank() { autopilotTurnCount = 0; autopilotTurnIndex = 0; autopilotRate = 0f; autopilotSampleTurn = autopilotSampleMs = 0f; }
        /// <summary>PlayerEgo::updateManeuver: handleShip is skipped (no steering ramp, no turn from the rates); the yaw rate
        /// is the maneuver's (it banks the model and decays normally afterwards); the ship flies on at its speed.</summary>
        public FrameResult StepManeuver(float dtMs, float yawRate)
        {
            YawRate = yawRate;
            // The bank follows the rate: a full-stick rate (750 H / 63) banks like a full stick.
            VisualYawBank = yawRate / (R.turnRateScale / R.turnRateDivisor);
            VisualPitchBank = 0f;
            float forward = dtMs * StepMoveSpeed(dtMs);
            UpdateBoost(dtMs);
            return new FrameResult { forwardUnits = forward };
        }
        float RampToward(float rate, float input, float he, float dtMs, float sensitivityScale, float axisRateScale = 1f, float axisAccelScale = 1f)
        {
            // target = trunc(input * 750 * H) / 63 (integer division, like the original)
            int raw = (int)(input * R.turnRateScale * he);
            float target = (int)(raw / R.turnRateDivisor) * TurnScale * Style.turnScale * axisRateScale;   // remake debug: a heavy hull's lower top rate (Mass); a mod's turn bonus
            float denom = (R.turnRampBase - Sensitivity * sensitivityScale) * R.turnRampScale;
            if (denom < 1f) denom = 1f; // guard against extreme sensitivity values
            float step = dtMs * he / denom * Inertia * Style.turnScale * axisAccelScale * HandlingResponseUpgradeScale;   // the same time to the (scaled) top rate

            // The original only accelerates toward the target in the input's direction and never slows an
            // over-target rate while the direction is held. That was fine for its digital input (the target is
            // always full deflection), but with an analog stick the rates stay saturated while the thumb moves
            // around, so steering snaps between 4 directions. Analog: track the target both ways at the same ramp.
            if (!TrackAnalogInput)
            {
                if (target > 0f && rate < target) return Mathf.Min(rate + step, target);
                if (target < 0f && rate > target) return Mathf.Max(rate - step, target);
                return rate;
            }
            return Mathf.MoveTowards(rate, target, step);
        }
        /// <summary>View aim (FlightStyles.ViewAim): the top turn rate at full stick, in degrees per ms (RampToward's target at
        /// input 1, through RateToRadiansPerMs).</summary>
        public float TopTurnDegPerMs(bool pitch)
        {
            int raw = (int)(R.turnRateScale * EffectiveHandling);
            float target = (int)(raw / R.turnRateDivisor) * TurnScale * Style.turnScale * (pitch ? Style.pitchTurnScale : Style.yawTurnScale);
            return target * RateToRadiansPerMs * Mathf.Rad2Deg;
        }

        /// <summary>View aim: how fast the turn rate ramps (RampToward's step), in degrees per ms per ms.</summary>
        public float TurnRampDegPerMs2(bool pitch)
        {
            float denom = (R.turnRampBase - Sensitivity) * R.turnRampScale;
            if (denom < 1f) denom = 1f;
            float step = EffectiveHandling / denom * Inertia * Style.turnScale * (pitch ? Style.pitchAccelScale : Style.yawAccelScale);
            return step * RateToRadiansPerMs * Mathf.Rad2Deg;
        }

        /// <summary>A turn rate (YawRate / PitchRate units) in degrees per ms.</summary>
        public static float RateDegPerMs(float rate) => rate * RateToRadiansPerMs * Mathf.Rad2Deg;

        float AutoLevelRoll(float dtMs, Vector3 up, Vector3 right)
        {
            // "up.x" in the original = how much the ship's up vector leans sideways relative to the horizon; here: how far
            // the right wing points down (-right.y; for a small lean the same as up along the horizontal right). #57: it was
            // up along the horizontal part of 'right', which is nothing on a knife edge (the right wing straight up or down):
            // a ship on its side or upside down counted as level and stayed so.
            float lean = -right.y;
            float upY = up.y;

            if (Mathf.Abs(lean) <= Mathf.Max(1e-4f, R.levelDoneLean) && upY > 0f)
            {
                rollLevelled = true;
                levelSide = 0;
                levelFine = false;
                return 0f;
            }

            // PlayerEgo::roll 0xa7c04: once the lean crosses zero (an overshoot) one step of 0.00035, then 0.0002 rad/ms until
            // level; before that 0.00075 upside down, else 0.00035 beyond 0.3, 0.00025 closer.
            int side = lean < 0f ? 1 : lean > 0f ? 2 : levelSide;
            // Remake: upside down the lean's sign is kept from the first frame (with the nose levelled at the same time,
            // LevelPitch, the ship could settle exactly inverted, where the lean flips sign every frame and the roll with it).
            if (upY < 0f && levelSide != 0) { side = levelSide; lean = side == 2 ? Mathf.Max(lean, 1e-4f) : Mathf.Min(lean, -1e-4f); }
            float rate;
            if (levelFine) rate = R.levelRateFine;
            else if ((side == 2 && levelSide == 1) || (side == 1 && levelSide == 2)) { rate = R.levelRateOvershoot; levelFine = true; }
            else if (upY < 0f) rate = R.levelRateUpsideDown;
            else rate = Mathf.Abs(lean) > R.levelFarLean ? R.levelRateFar : R.levelRateNear;
            levelSide = side;

            float dir = lean > 0f ? 1f : -1f; // roll so that the lean shrinks
            return dir * rate * Style.rollTurnScale * HandlingTurnUpgradeScale * Mathf.Min(dtMs, LevelMaxDtMs);
        }
        /// <summary>The boost timer alone, for frames another component moves the ship (ShipController.externalControl).</summary>
        public void TickBoost(float dtMs) => UpdateBoost(dtMs);
        void UpdateBoost(float dtMs)
        {
            if (FreeFlight) { if (ChorusFlight) UpdateChorusBoost(dtMs); else UpdateFreeBoost(dtMs); return; }
            if (!IsBoosting) CurrentSpeed = TopSpeed;   // the style's (a mod's top speed bonus; switched in flight)
            // Timer counts up every frame; negative values mean "recharging" (PlayerEgo::update).
            // Remake: the frame's own dt, unrounded. The original's dt is a whole ms for both the timer and the move
            // (handleShip), so they agree; rounding only the timer here while Step moved by the float dt made the boost's
            // length depend on the frame rate (400 fps: 2.5 -> 2 ms, the boost ran 25 % long; 600 fps: 1.67 -> 2, 17 %
            // short; 120 / 240 Hz +4 %, under fast-forward -1 %: a player's report that a fast-forwarded Polytron boost
            // went less far).
            float dt = Mathf.Max(0f, dtMs);
            if (boostTimerMs < 0f && boostTimerMs + dt * 3f > 0f) boostTimerMs = 0f;
            if (boostTimerMs < 0f && GoF2Remake.Flight.Overheat.Hot(GoF2Remake.Flight.Overheat.Slot.Booster))   // remake: overheated, recharging slower
                dt *= GoF2Remake.Flight.Overheat.DamagedFactor;
            boostTimerMs += dt;

            if (IsBoosting && boostTimerMs > boostDurationMs)
            {
                IsBoosting = false;
                CurrentSpeed = TopSpeed;
                boostTimerMs = Data.Cheats.NoEquipmentCooldown ? 0 : -boostRechargeMs;   // remake debug: no recharge
            }
        }
    }
}
