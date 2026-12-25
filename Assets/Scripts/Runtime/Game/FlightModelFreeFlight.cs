// FlightModelFreeFlight.cs
// FlightModel: the remake's free flight (Settings.FlightStyle) (part of the partial FlightModel; its fields are in FlightModel.cs).

using System;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public partial class FlightModel
    {
        /// <summary>Free flight's own turn input for a world-space mouse aim. The rates and ramps include the active
        /// flight rules and free-flight modifiers, so mouse aim does not borrow original-flight handling.</summary>
        public Vector2 AimInputForDirection(Quaternion rotation, Vector3 aimWorld)
        {
            Vector2 offset = ViewAim.Offset(rotation, aimWorld);
            float he = EffectiveHandling;
            return new Vector2(ViewAim.Axis(offset.x, FreeTopYawRate(he) * Mathf.Rad2Deg,
                                             1f / Mathf.Max(1e-6f, FreeYawRamp) * FreeTopYawRate(he) * Mathf.Rad2Deg),
                               ViewAim.Axis(offset.y, FreeTopPitchRate(he) * Mathf.Rad2Deg,
                                             1f / Mathf.Max(1e-6f, FreePitchRamp) * FreeTopPitchRate(he) * Mathf.Rad2Deg));
        }
        /// <summary>Free flight: a fresh boost press would start one now (the pool at BoostRestartEnergy or more and not spent;
        /// EVERSPACE 2's StartBoosting returns silently on an empty pool).</summary>
        public bool CanStartBoost => hasBooster && !IsBoosting && boostEnergy >= R.boostRestartEnergy && !boostSpent;
        /// <summary>The auto-roll's roll input this frame (-1..1, at most AutoRollMaxInput), 0 when it rests: the ship's bank
        /// from its up and right vectors, the nose's pitch from its forward.</summary>
        float AutoRollInput(float dtMs, Vector3 forward, Vector3 up, Vector3 right, float pitchInput)
        {
            if (!AutoRoll) { autoRolling = false; autoRollPauseMs = 0f; return 0f; }
            float pitchDeg = Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (Mathf.Abs(pitchDeg) > R.autoRollPitchAngleDeg || Mathf.Abs(pitchInput) > R.autoRollPitchInput) autoRollPauseMs = R.autoRollEaseInMs;
            else autoRollPauseMs = Mathf.Max(0f, autoRollPauseMs - dtMs);
            // the bank: how far the right wing points down against the horizon (AutoLevelRoll's lean), signed, 0 level
            float lean = -right.y;
            float bankDeg = Mathf.Atan2(lean, up.y) * Mathf.Rad2Deg;
            float bank = Mathf.Abs(bankDeg);
            if (bank > R.autoRollAngleDeg) autoRolling = true;
            else if (bank <= R.autoRollToleranceDeg) autoRolling = false;
            if (!autoRolling) return 0f;
            float share = 1f - autoRollPauseMs / R.autoRollEaseInMs;
            float amount = R.autoRollMaxInput * Mathf.Min(1f, bank / R.autoRollAngleDeg) * share;
            // a positive roll input rolls right (rollRad = -freeRoll x dt), so the lean's sign is rolled against
            return -Mathf.Sign(lean) * amount;
        }
        /// <summary>Free flight: the boost's top speed, of the forward one, by the booster: its original boost speed
        /// (PlayerEgo's int(2 b / 100) + 2 u/ms, over the base 2) x 3.2 / 3, so the Me'al boosts like EVERSPACE 2's
        /// measured x3.2: Linear / Cyclotron x1.6, Synchrotron x2.67, Polytron x4.27.</summary>
        float FreeBoostFactor => OverheatedBoost(Style.boostFactor > 0 ? Style.boostFactor / 100f   // a mod's (ModFlight)
            : boostSpeedValue > R.baseSpeed ? Mathf.Max(1f, boostSpeedValue / R.baseSpeed * R.freeBoostScale) : R.freeBoostFallback);
        /// <summary>Remake (2026-11-04): an overheated booster (Flight.Overheat, a rift's Overheated Systems) boosts at
        /// DamagedFactor of its speed, never below the unboosted top speed.</summary>
        static float OverheatedBoost(float factor) =>
            GoF2Remake.Flight.Overheat.Hot(GoF2Remake.Flight.Overheat.Slot.Booster) ? Mathf.Max(1f, factor * GoF2Remake.Flight.Overheat.DamagedFactor) : factor;
        /// <summary>Free flight: the top turn rate (rad / ms) for this ship: EVERSPACE 2's 125 deg/s at handling 100,
        /// scaled by (H / 20)^0.75, softly capped there (a tenth of what lies above, FreeTurnAboveShare), then the
        /// steering sensitivity option x0.6..1.6 (1 at its default). The option itself, not Sensitivity: that one is the
        /// original's ramp setting, a fixed 2.7 under mouse steering.</summary>
        float FreeTopTurnRate(float he, float rateDeg)
        {
            float f = Mathf.Pow(Mathf.Max(1f, he) / 20f, R.freeTurnExponent);
            if (f > 1f) f = 1f + (f - 1f) * R.freeTurnAboveShare;
            return (rateDeg * Mathf.Deg2Rad / 1000f) * f * Style.turnScale * TurnScale * Mathf.Clamp(0.5f + 0.5f * Data.Settings.Sensitivity, 0.6f, 1.6f);
        }
        // Zero per-axis rates/ramp times preserve the shared settings for existing mods.
        float FreeTopTurnRate(float he) => FreeTopTurnRate(he, R.freeTurnRateDeg);
        float FreeTopPitchRate(float he) => FreeTopTurnRate(he, R.freePitchRateDeg > 0f ? R.freePitchRateDeg : R.freeTurnRateDeg) * Style.pitchTurnScale;
        float FreeTopYawRate(float he) => FreeTopTurnRate(he, R.freeYawRateDeg > 0f ? R.freeYawRateDeg : R.freeTurnRateDeg) * Style.yawTurnScale;
        float FreeTopRollRate(float he) => FreeTopTurnRate(he, R.freeRollRateDeg > 0f ? R.freeRollRateDeg : R.freeTurnRateDeg * R.freeRollShare) * Style.rollTurnScale;
        float FreePitchRamp => (R.freePitchRampMs > 0f ? R.freePitchRampMs : R.freeTurnRampMs) / (Mathf.Max(0.05f, Inertia) * Style.pitchAccelScale * HandlingResponseUpgradeScale);
        float FreeYawRamp => (R.freeYawRampMs > 0f ? R.freeYawRampMs : R.freeTurnRampMs) / (Mathf.Max(0.05f, Inertia) * Style.yawAccelScale * HandlingResponseUpgradeScale);
        float FreeRollRamp => (R.freeRollRampMs > 0f ? R.freeRollRampMs : R.freeTurnRampMs) / (Mathf.Max(0.05f, Inertia) * Style.rollAccelScale * HandlingResponseUpgradeScale);
        /// <summary>Free flight: how many times faster than the original this ship turns at full input (its top turn rate over
        /// the original's full-stick 750 H / 63 units); 1 in the original flight. The chase camera follows that much faster
        /// (ChaseCamera): tuned for the original's rates it fell behind and the ship swung out of the picture.</summary>
        public float FreeTurnSpeedup
        {
            get
            {
                if (!FreeFlight) return 1f;
                float he = EffectiveHandling, original = R.turnRateScale * Mathf.Max(1f, he) / R.turnRateDivisor * RateToRadiansPerMs;
                float fastest = Mathf.Max(FreeTopRollRate(he), Mathf.Max(FreeTopPitchRate(he), FreeTopYawRate(he)));
                return Mathf.Max(1f, fastest / original);
            }
        }
        /// <summary>Free flight: one frame. The rotation to apply (degrees, local, as Step), the world move in units
        /// (FrameResult.move) and the collision push.</summary>
        public FrameResult StepFree(FreeInput input, float dtMs, Quaternion rotation, Vector3 shipUp, Vector3 shipRight)
        {
            if (ChorusFlight) return StepChorus(input, dtMs, rotation, shipUp, shipRight);
            float he = EffectiveHandling;
            UpdateBoost(dtMs);

            // ---- turning: the rates ramp toward the aim (the stick's or the virtual joystick's deflection x the top rate)
            float boostTurn = IsBoosting ? R.freeBoostTurnShare : 1f;
            float maxYawRate = FreeTopYawRate(he) * boostTurn;
            float maxPitchRate = FreeTopPitchRate(he) * boostTurn;
            freeYaw = Mathf.MoveTowards(freeYaw, Mathf.Clamp(input.aim.x, -1f, 1f) * maxYawRate, maxYawRate / FreeYawRamp * dtMs);
            YawInput = Mathf.Clamp(input.aim.x, -1f, 1f);
            freePitch = Mathf.MoveTowards(freePitch, Mathf.Clamp(input.aim.y, -1f, 1f) * maxPitchRate, maxPitchRate / FreePitchRamp * dtMs);
            float roll = Mathf.Clamp(input.roll, -1f, 1f);
            if (Mathf.Abs(roll) > 0.01f) StopLeveling();
            UpdateLevelRequest(input.aim, dtMs);
            SteeringEndsLevelOut(input.aim, dtMs);
            // EVERSPACE 2's auto-roll (AutoRollInput): only with no roll held and no level-out running
            if (Mathf.Abs(roll) <= 0.01f && !IsLeveling) roll = AutoRollInput(dtMs, rotation * Vector3.forward, shipUp, shipRight, input.aim.y);
            else autoRolling = false;
            float rollTop = FreeTopRollRate(he) * RollScale;   // independently tunable; zero rate falls back to turn rate x roll share
            freeRoll = Mathf.MoveTowards(freeRoll, roll * rollTop, rollTop / FreeRollRamp * dtMs);
            float rollRad = -freeRoll * dtMs;
            rollLevelled = false;
            float pitchRad = freePitch * dtMs;
            if (IsLeveling)
            {
                rollRad += AutoLevelRoll(dtMs, shipUp, shipRight) * RollScale;
                pitchRad += LevelNose(dtMs, shipUp, shipRight, Mathf.Abs(input.aim.y) > 1e-4f);
            }
            // The original's rate units for whatever reads them (a full-stick rate = 750 H / 63).
            YawRate = freeYaw / RateToRadiansPerMs;
            PitchRate = freePitch / RateToRadiansPerMs;

            // ---- moving: UShipMovementComponent::ApplyControlInputToVelocity (decompiled), in the ship's frame (x strafe,
            // y up / down, z thrust; units / ms)
            float top = TopSpeed;
            float fwdTop = IsBoosting ? top * FreeBoostFactor : top;   // the boost's speed modifier on MaxSpeedForward
            float strafeTop = fwdTop * Style.strafeScale;
            float hoverTop = fwdTop * Style.strafeScale * Style.hoverScale;
            float reverseTop = fwdTop * R.freeReverseShare * Style.reverseScale;
            float handlingScale = Mathf.Pow(20f / Mathf.Max(5f, he), R.freeAccelHandlingExponent) / Style.accelScale;   // a mod's acceleration bonus
            float fwdShare = FreeEaseFwdMs / (FreeEaseFwdMs * handlingScale + AccelMs);     // a heavy hull accelerates slower
            float sideShare = FreeEaseSideMs / (FreeEaseSideMs * handlingScale + AccelMs) * HandlingAccelerationUpgradeScale;
            float accelFwd = (R.freeAccelForward / 1000f) * top * fwdShare * Style.forwardAccelScale * HandlingAccelerationUpgradeScale;   // unboosted: the braking and turning boost derive from it
            float thrust = Mathf.Clamp(input.thrust, -1f, 1f), strafe = Mathf.Clamp(input.strafe, -1f, 1f), hover = Mathf.Clamp(input.hover, -1f, 1f);
            ThrustInput = new Vector3(strafe, hover, thrust);
            // Boost amplifies the requested translation; it never supplies its own forward input.
            var fwd = rotation * Vector3.forward;
            var v = Quaternion.Inverse(rotation) * FreeVelocity;
            float initialForward = v.z;
            var inp = new Vector3(strafe, hover, thrust);
            if (inp.sqrMagnitude > 1f) inp.Normalize();   // the input vector is clamped to length 1
            float inpMag = inp.magnitude;
            var tops = R.equalDirectionalTopSpeed ? Vector3.one * fwdTop : new Vector3(strafeTop * R.freeStrafeShare, hoverTop * R.freeHoverShare, thrust < 0f ? reverseTop : fwdTop);
            var target = Vector3.Scale(inp, tops);   // GetTargetVelocityFromInput
            float targetSpeed = target.magnitude;
            var targetDir = targetSpeed > 1e-9f ? target / targetSpeed : Vector3.zero;
            var inpDir = inpMag > 1e-6f ? inp / inpMag : Vector3.zero;
            bool damp = input.dampeners;
            // Turning boost (dampeners on; TurningBoost = DefaultTurningBoost, else 0): the velocity is turned toward the
            // thrust's direction at its own speed, by ((1 + cos) / 2)^TurningBoostExp (1) x dt x TurningBoost x |input|.
            float speed = v.magnitude;
            if (damp && inpMag > 0f && speed > 0f && targetSpeed > 1e-4f * top)
            {
                float turningBoost = accelFwd * UnitsToCm * 1e6f / FreeTurningBoostCm / 1000f * R.freeTurningBoost;   // per ms
                float pull = Mathf.Clamp01((Vector3.Dot(v / speed, targetDir) + 1f) * 0.5f * dtMs * turningBoost * inpMag);
                v += (targetDir * speed - v) * pull;
            }
            // Braking (Deceleration: 0 with the dampeners off): while faster than asked, the speed drops linearly (faster above
            // the top speed) but not below what is asked; thrusting the way the ship moves brakes less (InputInheritInertia).
            bool exceeding = v.sqrMagnitude > targetSpeed * targetSpeed * 1.01f;   // UMovementComponent::IsExceedingMaxSpeed
            if (damp && exceeding)
            {
                speed = v.magnitude;
                float decel = accelFwd * R.freeBrakeShare;
                if (inpMag > 0f) { float c = Mathf.Clamp01(Vector3.Dot(inpDir, v / speed)); decel *= 1f - R.freeInheritInertia * c * c; }
                if (speed > fwdTop) decel *= Mathf.Pow(speed / fwdTop, R.freeBrakeAboveTopExponent);
                v *= Mathf.Max(targetSpeed, speed - decel * dtMs) / speed;
                exceeding = v.sqrMagnitude > targetSpeed * targetSpeed * 1.01f;
            }
            // Thrust: along the asked direction, each axis's acceleration weighted by it; with the dampeners on eased out by
            // 1 - p^3 as the speed that way nears the top speed that way. The speed then stays within what is asked, or
            // within what it was when already faster (the thrust only steers it there).
            if (inpMag > 0f && targetSpeed > 0f)
            {
                // Each translation axis has its own acceleration. Boost amplifies whichever axes are requested,
                // rather than injecting forward thrust. Zero preserves the legacy shared side acceleration.
                float sideTop = R.equalDirectionalTopSpeed ? top : top * Style.strafeScale * R.freeStrafeShare;
                float hoverTopAccel = R.equalDirectionalTopSpeed ? top : top * Style.strafeScale * Style.hoverScale * R.freeHoverShare;
                float reverseTopAccel = R.equalDirectionalTopSpeed ? top : top * R.freeReverseShare * Style.reverseScale;
                float reverseAccel = (R.freeAccelReverse > 0f ? R.freeAccelReverse : R.freeAccelSide) * Style.reverseAccelScale;
                float strafeAccel = (R.freeAccelStrafe > 0f ? R.freeAccelStrafe : R.freeAccelSide) * Style.strafeAccelScale;
                float hoverAccel = (R.freeAccelHover > 0f ? R.freeAccelHover : R.freeAccelSide) * Style.hoverAccelScale;
                float boostAccel = IsBoosting ? R.freeBoostAccel : 1f;
                var accels = new Vector3((strafeAccel / 1000f) * sideTop * sideShare * boostAccel,
                                         (hoverAccel / 1000f) * hoverTopAccel * sideShare * boostAccel,
                                         (thrust < 0f ? (reverseAccel / 1000f) * reverseTopAccel * sideShare : accelFwd) * boostAccel);
                float accel = inpMag * Vector3.Scale(accels, targetDir).magnitude;
                float ease = 1f;
                if (damp)
                {
                    float topThatWay = Vector3.Scale(inpDir, tops).magnitude;
                    float p = Mathf.Clamp01(Vector3.Dot(v, targetDir) / Mathf.Max(1e-6f, topThatWay));
                    ease = 1f - Mathf.Pow(p, R.freeEaseExponent);
                }
                float cap = exceeding ? v.magnitude : targetSpeed;
                v += targetDir * (accel * ease * dtMs);
                if (v.sqrMagnitude > cap * cap) v = v.normalized * cap;
            }
            v.z = LimitForwardAcceleration(initialForward, v.z, ForwardThrustFraction);
            FreeVelocity = rotation * v;

            // What the rest of the game reads: the forward thrust held as the throttle (the gauge, the engine effects; 0 with
            // no key held, whatever the ship's momentum), the forward speed as MoveSpeed.
            float forwardSpeed = Vector3.Dot(FreeVelocity, fwd);
            MoveSpeed = Mathf.Max(0f, forwardSpeed);
            UpdateSpeedBonuses(dtMs, v.magnitude);
            Throttle = Mathf.Clamp01(thrust);
            EnginesOff = thrust <= 0f && !IsBoosting;
            Braking = false;

            // Cosmetic: the model banks into turns and strafes, tilts with the nose and up / down.
            VisualYawBank = Mathf.Clamp(input.aim.x * 0.8f - strafe * 0.6f, -1f, 1f) * he;
            VisualPitchBank = Mathf.Clamp(input.aim.y * 0.8f - hover * 0.4f, -1f, 1f) * he;

            float pushUnits = CollisionDisplacement(dtMs);

            return new FrameResult
            {
                pitchDeg = pitchRad * Mathf.Rad2Deg,
                yawDeg = freeYaw * dtMs * Mathf.Rad2Deg,
                rollDeg = rollRad * Mathf.Rad2Deg,
                move = FreeVelocity * dtMs,
                forwardUnits = forwardSpeed * dtMs,
                sidePushUnits = pushUnits,
            };
        }
        /// <summary>Free flight: another mode moved the ship this frame (forward at 'unitsPerMs'): the free state follows, so
        /// free flight picks up from there.</summary>
        public void SyncFree(Vector3 forward, float unitsPerMs)
        {
            EnginesOff = false;   // another mode flies the ship: its engines run
            FreeVelocity = forward * unitsPerMs;
            freeYaw = freePitch = freeRoll = 0f;
            chorusDrift = 0;      // Chorus flight: a drift ends where another mode takes over, the travel boost and a dash too
            chorusTravel = false;
            chorusDashMs = chorusDashBufferMs = -1f;
        }
        /// <summary>The held boost on its energy pool: drains in the booster's duration (FreeBoostDurationMs without one),
        /// refills in its recharge time; an emptied pool boosts again from BoostRestartEnergy on a fresh press.</summary>
        void UpdateFreeBoost(float dtMs)
        {
            BoostRanDry = false;
            if (!hasBooster) { IsBoosting = false; CurrentSpeed = TopSpeed; return; }
            if (Data.Cheats.NoEquipmentCooldown) boostEnergy = 1f;
            // An emptied pool doesn't restart while the key is still held (EVERSPACE 2's StartBoosting returns silently on
            // an empty pool; the boost that ran dry played its depleted sound): release and press again.
            if (!BoostHeld) boostSpent = false;
            bool can = IsBoosting ? boostEnergy > 0f : boostEnergy >= R.boostRestartEnergy && !boostSpent;
            if (BoostHeld && can)
            {
                IsBoosting = true;
                boostEnergy = Mathf.Max(0f, boostEnergy - dtMs / (boostDurationMs > 0 ? boostDurationMs : R.freeBoostDurationMs));
                if (boostEnergy <= 0f) { IsBoosting = false; boostSpent = true; BoostRanDry = true; }
            }
            else
            {
                IsBoosting = false;
                boostEnergy = Mathf.Min(1f, boostEnergy + (boostRechargeMs > 0 ? dtMs * GoF2Remake.Flight.Overheat.Factor(GoF2Remake.Flight.Overheat.Slot.Booster) / boostRechargeMs : 1f));
            }
            CurrentSpeed = IsBoosting ? TopSpeed * FreeBoostFactor : TopSpeed;
            freeBoostVisual = Mathf.MoveTowards(freeBoostVisual, IsBoosting ? 1f : 0f, dtMs / 200f);
        }
    }
}
