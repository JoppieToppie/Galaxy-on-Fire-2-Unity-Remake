// FlightModel.cs
// Clean re-implementation of the Galaxy on Fire 2 (Android 2.0.16) player flight behaviour,
// written from notes on the decompiled PlayerEgo / Ship / TargetFollowCamera code.
// Pure C# (only uses UnityEngine math types), so it can be unit-tested outside a scene.
//
// Units: the original works in milliseconds and "GoF units". This class keeps those units
// internally so every constant matches the original; the MonoBehaviour converts to Unity.
//
// Remake: a second flight style, free flight (Settings.FlightStyle, StepFree), after EVERSPACE 2: its numbers measured from
// recordings of the game and read from its asset values, its velocity step rebuilt from the game's decompiled
// UShipMovementComponent::ApplyControlInputToVelocity and BP_Ship_Player's tick (Reference/research/
// es2_flight_measurements.md, "The decompiled movement"). Thrust, strafe and up / down held instead of a throttle, the
// turn rates ramped toward the stick or the mouse's virtual joystick, a manual roll and no auto-level, a held boost on an
// energy pool, and inertial dampeners (on: the velocity is pulled toward the thrust's direction, eased out as it nears
// the top speed that way, and braked down to the speed asked for; off: the ship keeps its momentum and the thrust only
// adds to it up to the top speed, steering it beyond). The top speed is the original's 2 units/ms (100 m/s, also
// EVERSPACE 2's); the turn rate scales with the ship's handling, the boost recharge is its booster's.

using System;
using UnityEngine;

namespace GoF2Remake.Flight
{
    /// <summary>Per-ship inputs to the flight model. Values map 1:1 to data/ships.json + items.json.</summary>
    [Serializable]
    public class FlightStats
    {
        [Tooltip("ships.json 'handling' (e.g. Betty = 120). The game divides it by 100.")]
        public float handling = 120f;

        [Tooltip("Number of installed handling upgrades (bar-agent mods). Legacy adds base handling; classified ships scale configured flight rates.")]
        public int handlingUpgrades = 0;

        [Tooltip("Agility bonus from an installed Steering Nozzle (items.json stats.agility, attribute 28). 0 = none.")]
        public float agility = 0f;

        [Tooltip("Booster items.json stats.boostSpeed (attribute 25). 0 = no booster.")]
        public int boostSpeed = 0;

        [Tooltip("Booster items.json stats.boostDurationMs (attribute 27).")]
        public int boostDurationMs = 0;

        [Tooltip("Booster items.json stats.boostRechargeMs (attribute 26). Booster is usable only if > 0.")]
        public int boostRechargeMs = 0;

        [Header("Hardcore mode: cargo weight reduces handling")]
        public bool cargoAffectsHandling = false;
        public float cargoLoad = 0f;
        public float cargoCapacity = 1f;

        /// <summary>Remake, for mods (Modding.ModFlight): what counts in each flight style, the booster and the Steering
        /// Nozzle (an item's flightScope can keep them to one style) and the items' and the ship's per-style bonuses. Null =
        /// the fields above for both styles, no bonuses (Database.BuildFlightStats always fills both).</summary>
        public FlightTuning original, free;

        /// <summary>Remake, for mods: the numbers the ship flies by (a mod's flight.json and the ship's "flight" "rules";
        /// Database.BuildFlightStats). Null = FlightRules.Default.</summary>
        [NonSerialized] public FlightRules rules;

        public FlightTuning ForStyle(bool freeFlight) => (freeFlight ? free : original) ?? new FlightTuning
        {
            agility = agility, boostSpeed = boostSpeed, boostDurationMs = boostDurationMs, boostRechargeMs = boostRechargeMs,
        };
    }

    /// <summary>One flight style's share of the equipment (FlightStats.original / free).</summary>
    [Serializable]
    public class FlightTuning
    {
        public float agility;
        public int boostSpeed, boostDurationMs, boostRechargeMs;
        public FlightBonus bonus = new FlightBonus();
    }

    /// <summary>Remake, for mods: per-style flight bonuses (Modding.ModFlight: items' stats 111-121 and 170-181, ships.json "flight").
    /// Percentages add up (20 = +20 %, -10 = 10 % less; the total never below -90 %); boostFactor is free flight's boost top
    /// speed in hundredths of the top speed (350 = x3.5), 0 = the booster's own.</summary>
    [Serializable]
    public class FlightBonus
    {
        public float topSpeed, turnRate, strafeSpeed, acceleration;
        public float pitchTurnRate, yawTurnRate, rollTurnRate, pitchTurnAcceleration, yawTurnAcceleration, rollTurnAcceleration;
        public float strafeAcceleration, hoverSpeed, hoverAcceleration, reverseSpeed, reverseAcceleration, forwardAcceleration;
        public int boostFactor;
        /// <summary>Remake, after EVERSPACE 2's ship passives (BP_Ship_Player's TickItemEffects): fullStopDamage = the primary
        /// guns' damage in % more while the ship stands still (FullStopWeaponDamageIncrease: its WeaponBoost condition while
        /// the velocity is nearly zero); lowSpeedResistance = damage taken in % less once the ship has flown slower than 30 m/s
        /// (3000 cm/s) for a second (LowSpeedDamageResistanceIncrease: the Gunship's DamageReduction condition, added by a
        /// 1 s timer). Both add up like the other bonuses; FlightModel.WeaponDamageFactor / DamageTakenFactor.</summary>
        public float fullStopDamage, lowSpeedResistance;

        public FlightBonus Add(FlightBonus o)
        {
            if (o == null) return this;
            topSpeed += o.topSpeed; turnRate += o.turnRate; strafeSpeed += o.strafeSpeed; acceleration += o.acceleration;
            pitchTurnRate += o.pitchTurnRate; yawTurnRate += o.yawTurnRate; rollTurnRate += o.rollTurnRate;
            pitchTurnAcceleration += o.pitchTurnAcceleration; yawTurnAcceleration += o.yawTurnAcceleration; rollTurnAcceleration += o.rollTurnAcceleration;
            strafeAcceleration += o.strafeAcceleration; hoverSpeed += o.hoverSpeed; hoverAcceleration += o.hoverAcceleration; reverseSpeed += o.reverseSpeed; reverseAcceleration += o.reverseAcceleration; forwardAcceleration += o.forwardAcceleration;
            fullStopDamage += o.fullStopDamage; lowSpeedResistance += o.lowSpeedResistance;
            if (o.boostFactor > 0) boostFactor = o.boostFactor;
            return this;
        }

        public bool IsEmpty => topSpeed == 0f && turnRate == 0f && strafeSpeed == 0f && acceleration == 0f && boostFactor == 0
                               && pitchTurnRate == 0f && yawTurnRate == 0f && rollTurnRate == 0f && pitchTurnAcceleration == 0f && yawTurnAcceleration == 0f && rollTurnAcceleration == 0f
                               && strafeAcceleration == 0f && hoverSpeed == 0f && hoverAcceleration == 0f && reverseSpeed == 0f && reverseAcceleration == 0f && forwardAcceleration == 0f
                               && fullStopDamage == 0f && lowSpeedResistance == 0f;

        public static float Scale(float percent) => Mathf.Max(0.1f, 1f + percent / 100f);
    }

    public partial class FlightModel
    {
        // ---- constants recovered from the binary -------------------------------------------
        public const float BaseSpeed = 2.0f;                  // units per ms, identical for every ship
        const float RateToRadiansPerMs = 2f * Mathf.PI / 65536f * 0.033f; // turn-rate units -> rad/ms
        internal const float TargetRateScale = 750f;                   // target rate = trunc(input*750*H)/63
        internal const int TargetRateDivisor = 63;
        internal const float RampBase = 3.3f;                          // ramp step = dt*H / ((3.3 - sens)*20)
        internal const float PitchUpSensitivityScale = 1.25f;
        internal const float PitchDownSensitivityScale = 1.45f;
        internal const float DecayDivisor = 126f;                      // no input: rate -> 0 by dt*H/126
        internal const float CollisionPushDecay = 0.7f;                // per frame
        const float CollisionPushCutoff = 0.01f;

        // Auto-level ("align to horizon", triggered by a double tap in the original HUD)
        internal const float LevelDoneThreshold = 0.015f;              // |up.x| below this and up.y > 0 -> done
        internal const float LevelRateUpsideDown = 0.00075f;           // rad per ms
        internal const float LevelRateFar = 0.00035f;                  // |up.x| > 0.3
        internal const float LevelRateNear = 0.00025f;
        const int LevelMaxDtMs = 60;
        internal const float LevelRateOvershoot = 0.00035f, LevelRateFine = 0.0002f;   // PlayerEgo::roll's fine phase (+0x324)
        int levelSide;        // PlayerEgo+0x2a9: the sign of up.x last frame (1 negative, 2 positive, 0 none)
        bool levelFine;       // PlayerEgo+0x324: the lean changed sides once, the last part goes slow
        bool rollLevelled;    // the roll part of a level-out is done
        bool levelSteerArmed; // the stick was neutral since the level-out began: steering now ends it (remake)
        float levelNeutralMs; // how long the stick has been neutral during a level-out (arms it after LevelArmMs)
        float levelMs;        // how long the level-out has run (past LevelGraceMs steering ends it, armed or not)
        /// <summary>Remake: a level-out is armed by a neutral stick held this long (one stale neutral frame between a touch
        /// double tap's taps armed it, and the second tap on the stick cancelled it at once), and only a real push
        /// (LevelCancelInput of a full stick) ends it (a thumb resting past the dead zone did). Past LevelGraceMs a push
        /// ends it without the neutral stick: steered without letting go, it kept rolling and pulling the nose against the
        /// player (a re-grab of the touch stick within 0.5 s is a double tap too).</summary>
        internal const float LevelArmMs = 150f, LevelCancelInput = 0.3f, LevelGraceMs = 300f;
        /// <summary>Remake: the nose's world-up share past which a roll-only level-out ends (sin 65 deg).</summary>
        internal const float LevelSteepNose = 0.906f;
        /// <summary>Remake (the user's request, 2026-10-27): a level-out request (AlignToHorizon) waits this long before the
        /// ship levels, and steering meanwhile drops it until the next request: on the touch stick quick inputs in a fight
        /// made double taps, and the ship began to roll under the player's thumb. Steering = a push of LevelRequestInput
        /// (the touch stick's value is squared: about a fifth of its travel); a thumb resting on the stick (no dead zone)
        /// isn't, nor is the double tap's second tap in its first LevelRequestTapMs (it lands off the centre). Counting any
        /// value above zero, a thumb left on the stick after the double tap dropped every request.</summary>
        public const float LevelRequestDelayMs = 1000f;
        const float LevelRequestTapMs = 300f, LevelRequestInput = 0.05f;
        bool levelRequested;      // a level-out request waiting for its delay
        float levelRequestMs;     // how long it has waited
        /// <summary>A level-out request is waiting for its delay (LevelRequestDelayMs).</summary>
        public bool LevelRequested => levelRequested;
        /// <summary>Remake (#37, Settings.LevelPitch): a level-out also brings the nose to the horizon (world up, the
        /// orbit's and the station's up, like the autopilot's moveToPosition), not only the roll (the original).</summary>
        public bool LevelPitch;
        internal const float LevelPitchRate = 0.0006f;       // rad per ms (~34 deg/s), slower over the last 10 deg
        const float LevelPitchDone = 0.01f;         // rad

        // ---- configuration ------------------------------------------------------------------
        /// <summary>Options-menu steering sensitivity. Must stay well below 3.3/1.45 (~2.27). 1.0 is the original's fresh-install
        /// value (the iOS build's Globals::init sets both sliders to 1.0 after the ctor's 0.5).</summary>
        public float Sensitivity = 1.0f;
        /// <summary>Tilt steering (options[0x11] = 0): PlayerEgo::down / up ramp the pitch with 1.45 / 1.25 x the tilt
        /// sensitivity; the touch stick, keys and pads use the sensitivity as it is.</summary>
        public bool TiltMode;

        /// <summary>
        /// True: turn rates and the cosmetic model tilt follow partial stick input (needed for analog sticks and
        /// touch). False: the original's rules (rates only grow toward the target while a direction is held; the tilt
        /// uses the input's sign). Identical for full-deflection (keyboard) input.
        /// </summary>
        public bool TrackAnalogInput = true;

        /// <summary>Reproduce the original's integer truncation of boost speed (see Configure).</summary>
        public bool TruncateBoostSpeed = true;

        // ---- remake debug: the weight of the hulls the player can't normally fly (PlayerHull.MassOf) ----------------------
        /// <summary>0 = an ordinary ship, flown exactly like the original; up to 1 = the largest hulls (the carrier, the Vossk
        /// battleship, the battlestation, the Void ship), set from the hull's size. It lowers the top turn rate, makes the
        /// turn rates slow to build up and to die away, eases the speed toward the throttle instead of jumping to it, and
        /// slows the level-out and the strafe: a capital ship that answers like one.</summary>
        public float Mass;
        /// <summary>The top turn rate's share.</summary>
        public float TurnScale => Mathf.Lerp(1f, 0.15f, Mass);

        // Apply upgrades after the hull's handling curve and class-specific tuning, without changing mass or speed.
        float HandlingUpgradeFactor(float percent) => R.percentageHandlingUpgrades
            ? 1f + Mathf.Max(0, stats?.handlingUpgrades ?? 0) * percent / 100f : 1f;

        public float HandlingTurnUpgradeScale => HandlingUpgradeFactor(R.handlingUpgradeTurnPercent);

        public float HandlingResponseUpgradeScale => HandlingUpgradeFactor(R.handlingUpgradeResponsePercent);

        public float HandlingAccelerationUpgradeScale => HandlingUpgradeFactor(R.handlingUpgradeAccelerationPercent);
        /// <summary>The turn rates' ramp and decay share (their inertia): below TurnScale, so a heavy hull also takes longer to
        /// reach its (lower) top rate and to stop turning (~2 s at the carrier's 0.91, against 0.55 s for any ordinary ship).</summary>
        public float Inertia => TurnScale * Mathf.Lerp(1f, 0.18f, Mass);
        /// <summary>The auto-level's and the manual roll's share.</summary>
        public float RollScale => Mathf.Lerp(1f, 0.25f, Mass);
        /// <summary>The strafe's and the dodge's share.</summary>
        public float SideScale => Mathf.Lerp(1f, 0.2f, Mass);
        /// <summary>The time the engines take between a standstill and the base speed (ms); 0 = at once (the original). A boost
        /// surges 2.5x as fast (it would take far longer than the boost lasts otherwise).</summary>
        public float AccelMs => Mass * 7000f;
        /// <summary>The speed the ship actually flies at (units/ms): Throttle x CurrentSpeed at once for an ordinary ship,
        /// eased toward it for a heavy one (AccelMs).</summary>
        public float MoveSpeed { get; private set; } = BaseSpeed;

        public float ForwardThrustFraction { get; set; } = 1f;

        // Braking against reverse motion retains full authority. Only acceleration beyond zero uses the engines.
        public static float LimitForwardAcceleration(float before, float after, float available)
        {
            float baseline = Mathf.Max(0f, before);
            return after > baseline ? Mathf.Lerp(baseline, after, available) : after;
        }

        float StepMoveSpeed(float dtMs)
        {
            float target = Braking ? 0f : Throttle * CurrentSpeed;
            if (AccelMs <= 1f) return MoveSpeed = LimitForwardAcceleration(MoveSpeed, target, ForwardThrustFraction);
            float rate = TopSpeed / AccelMs * HandlingAccelerationUpgradeScale;   // units/ms per ms
            if (target > TopSpeed || MoveSpeed > TopSpeed) rate *= 2.5f;   // the boost's surge and its run-down
            return MoveSpeed = LimitForwardAcceleration(MoveSpeed, Mathf.MoveTowards(MoveSpeed, target, rate * dtMs), ForwardThrustFraction);
        }

        /// <summary>What one flight style flies with (Configure fills both; FreeFlight picks): the handling with the
        /// agility counting in it, the booster, and the mods' bonuses as factors (FlightBonus).</summary>
        sealed class StyleState
        {
            public float handling, boostSpeedValue = 5f;
            public int boostDurationMs = 5000, boostRechargeMs = 20000;
            public bool hasBooster;
            public float speedScale = 1f, turnScale = 1f, strafeScale = 1f, accelScale = 1f;
            public float pitchTurnScale = 1f, yawTurnScale = 1f, rollTurnScale = 1f, pitchAccelScale = 1f, yawAccelScale = 1f, rollAccelScale = 1f;
            public float strafeAccelScale = 1f, hoverScale = 1f, hoverAccelScale = 1f, reverseScale = 1f, reverseAccelScale = 1f, forwardAccelScale = 1f;
            public int boostFactor;   // free flight's boost x100 (0 = the booster's)
            public float fullStopDamage, lowSpeedResistance;   // % (FlightBonus)
        }
        readonly StyleState styleOriginal = new StyleState(), styleFree = new StyleState();
        StyleState Style => FreeFlight ? styleFree : styleOriginal;

        public float Handling => Style.handling;               // "H" in the notes (0x154)
        float boostSpeedValue => Style.boostSpeedValue;
        int boostDurationMs => Style.boostDurationMs;
        int boostRechargeMs => Style.boostRechargeMs;
        bool hasBooster => Style.hasBooster;
        /// <summary>The top speed (units/ms): the base 2 for every ship, x a mod's top speed bonus for this style.</summary>
        public float TopSpeed => R.baseSpeed * Style.speedScale;
        FlightStats stats;
        /// <summary>The numbers this ship flies by (FlightStats.rules: a mod's, Modding.ModFlight; else the defaults).</summary>
        public FlightRules Rules => R;
        FlightRules R = FlightRules.Default;

        // ---- state ----------------------------------------------------------------------------
        public float Throttle { get; private set; } = 1f;      // 0xbc, 0..1
        public float CurrentSpeed { get; private set; } = BaseSpeed; // 0xb8, units per ms
        public float YawRate { get; private set; }             // 0x27c
        /// <summary>Remake: the stick's turn this frame, -1 (full left) .. 1 (full right), in free and Chorus flight (a mod
        /// ship's steering pose, ModShipAnimator).</summary>
        public float YawInput { get; private set; }
        public float PitchRate { get; private set; }           // 0x278
        public bool IsBoosting { get; private set; }
        public bool IsLeveling { get; private set; }
        float boostTimerMs;                                     // 0x138: counts up; negative while recharging (remake: float, UpdateBoost)
        float collisionPush;                                    // 0x37c

        /// <summary>Visual banking amount: +/-H while steering, 0 otherwise (0x25c / 0x258).</summary>
        public float VisualYawBank { get; private set; }
        public float VisualPitchBank { get; private set; }

        // ---- remake: free flight (Settings.FlightStyle; see the header) ----------------------------------------------
        /// <summary>The player's free-flight input for one frame (ShipController).</summary>
        public struct FreeInput
        {
            /// <summary>-1 back .. 1 forward; -1 left .. 1 right; -1 down .. 1 up; -1 roll left .. 1 roll right.</summary>
            public float thrust, strafe, hover, roll;
            /// <summary>Pitch / yaw in Step's convention: x = yaw (-1 right .. +1 left), y = pitch (+1 down .. -1 up).</summary>
            public Vector2 aim;
            public bool dampeners;
        }

        /// <summary>Free flight is the style in use (ShipController, every frame): the boost runs on its energy pool.</summary>
        public bool FreeFlight;
        /// <summary>Free flight: the boost key is held (ShipController).</summary>
        public bool BoostHeld;
        /// <summary>Free flight: the ship's velocity, world space, units per ms. Kept in step with the original's forward
        /// flight while another mode moves the ship (the autopilot, the launch camera), so switching is seamless.</summary>
        public Vector3 FreeVelocity;
        /// <summary>Free flight: what this frame's keys ask for in ship space (x strafe, y up / down, z thrust; -1..1), for
        /// the effects that show it (Modding.LateralThrusters). Set by StepFree.</summary>
        public Vector3 ThrustInput;
        /// <summary>Free flight: no forward thrust held and no boost, so the main engines are off (EVERSPACE 2: a ship at rest or
        /// coasting burns nothing; strafing and reversing fire only its manoeuvring jets). The engine effects read it
        /// (EngineDrive.Off: flames, nozzle glow, throttle glow; ShipExhaust). Always false in the original flight.</summary>
        public bool EnginesOff { get; private set; }

        // EVERSPACE 2's player ship (es2_flight_measurements.md): top speed 100 m/s forward (the cockpit gauge read 343 km/h =
        // 95.3), backward, strafe and up / down half of it (172 km/h; the game sets them from the forward one,
        // SetStrafeHoverBackwardFromForwardSpeed, so they grow with it while boosting); its velocity step is
        // UShipMovementComponent::ApplyControlInputToVelocity (decompiled, see StepFree): an acceleration along the thrust's
        // direction of A (1 - p^3) (p the share of the top speed reached that way, EaseAccelerationExponent 3), forward
        // A = 132 m/s^2 (fitted to the gauge and the distance readout, rms 1 m/s), the others 90 m/s^2 over their half top
        // speed; braking at a quarter of the forward acceleration (BP_Ship_Player's DefaultDeceleration = AccelerationForward
        // x 0.25: the measured 33 m/s^2); a boost to x3.2 the top speed (the gauge: 1110 km/h) at x1.63 the acceleration
        // (fitted: 215 m/s^2), lasting as long as the equipment allows (measured: 4.5 s held; the blueprint's 3.5 s is
        // overridden); every axis turns at ~125 deg/s, reached in ~0.4 s (the cockpit view), at any speed; ~0.85 of it
        // boosting (measured).
        internal const float FreeReverseShare = 0.5f;     // backward top speed, of the forward one (measured)
        internal const float FreeStrafeShare = 0.5f;      // sideways (measured)
        internal const float FreeHoverShare = 0.5f;       // up / down (measured)
        internal const float FreeAccelFwd = 132f / 95.3f / 1000f;   // forward acceleration, per ms x the forward top speed (handling 100,
                                                           // sqrt-scaled by the handling; 132 m/s^2 for 95.3 m/s)
        internal const float FreeAccelSide = 90f / 47.65f / 1000f;  // backward, strafe, up / down: the same over their own top speed
        const float FreeEaseFwdMs = 1750f;       // the cubic ease the acceleration was measured as (the gauge's fit): a heavy
        const float FreeEaseSideMs = 1270f;      // hull's AccelMs lengthens it, so the acceleration shrinks by their ratio
        internal const float FreeEaseExponent = 3f;       // BP_Ship_Player's EaseAccelerationExponent
        internal const float FreeBrakeShare = 0.25f;      // DefaultDeceleration = AccelerationForward x 0.25 (BP_Ship_Player's tick)
        internal const float FreeBrakeAboveTopExp = 1.67f;   // DecelerationMaxSpeedExponent: above the top speed the braking grows
                                                    // with (speed / top)^1.67 (a boost's speed runs down fast)
        internal const float FreeInheritInertia = 0.9f;   // InputInheritInertia: thrusting the way the ship moves brakes up to 90 %
                                                 // less (x 1 - 0.9 cos^2, the thrust's direction against the velocity's)
        const float FreeTurningBoostCm = 6000f;  // DefaultTurningBoost = AccelerationForward (cm/s^2) / 6000, per second
        internal const float FreeBoostAccel = 1.63f;      // the boost's forward acceleration (BoostFactorAccelerationForward, fitted)
        const float UnitsToCm = 5f;              // 0.05 m per game unit
        internal const float FreeTurnRate = 125f * Mathf.Deg2Rad / 1000f;   // rad per ms at full input, handling 20 (H of handling 100)
        internal const float FreeTurnRampMs = 400f;       // standstill to the top turn rate (and back), linear (measured in the cockpit
                                                 // view, which follows the ship rigidly: 10-85 % in 0.31 s)
        internal const float FreeBoostScale = 3.2f / 3f;  // EVERSPACE 2's boost (the gauge: 1110 of 343 km/h, x3.2) given to the Me'al,
                                                 // whose original boost is x3; every booster keeps its original ratio to it
        internal const float FreeBoostFallback = 3.2f;    // a booster without a boost speed (a mod's)
        internal const float FreeTurnExponent = 0.75f;    // the turn rate grows with H^0.75: between EVERSPACE 2's single ship and the
                                                 // original's linear spread (Rhino 51, handling 100 125 deg/s)
        internal const float FreeTurnAboveShare = 0.1f;   // past EVERSPACE 2's 125 deg/s only a tenth of the rest counts (an Inflict 127
                                                 // instead of 148, a tuned Dace 146 instead of 335: players' feedback, the
                                                 // nimble ships whipped round too sharply)
        internal const float FreeBoostDurationMs = 3500f; // a full energy pool without a booster duration (the blueprint's value); with
                                                 // one, the booster's duration (attribute 27), refilled in its recharge time
        internal const float FreeBoostTurnShare = 0.85f;  // boosting turns slower (measured 0.82-0.9: the boost's wider view makes it read low)
        internal const float BoostRestartEnergy = 0.2f;   // an emptied pool boosts again from a fifth full
        float boostEnergy = 1f, freeBoostVisual, freeYaw, freePitch, freeRoll;   // the free rates in rad/ms
        bool boostSpent;   // the pool ran empty while the key was held
        /// <summary>Free flight: this frame the boost died of an empty pool (EVERSPACE 2's UShipMovementComponent::TickComponent:
        /// the energy at 0 while boosting stops the boost and plays TryToBoostWithEnergyDepletedSound; a mod ship's
        /// "boostDepleted" sound, PlayerEngine).</summary>
        public bool BoostRanDry { get; private set; }

        // EVERSPACE 2's auto-roll (UShipMovementComponent::GenerateAutoRollInput, run from TickComponent while AutoRoll is set;
        // the component's constructor gives the numbers, named by the SDK's field layout): the ship rolls itself level with
        // the horizon (AutoRollHorizonUp) with a roll input of at most MaxAutoRollInput, once it leans past RollAngleThreshold
        // and until it is within RollAngleTolerance; after the nose passes PitchAngleThreshold or a pitch input beyond
        // PitchInputThreshold the auto-roll is held back and eases in again over EaseInTime (the decompiled tail: the timer
        // reset to EaseInTime on either, counting down otherwise). ES2 turns it on per input device (a controller yes, keyboard
        // and mouse no); the remake's Options > Controls toggle (Settings.AutoRoll, ShipController) is off by default.
        internal const float AutoRollMaxInput = 0.15f;          // MaxAutoRollInput
        internal const float AutoRollAngleDeg = 15f;            // RollAngleThreshold
        internal const float AutoRollToleranceDeg = 3f;         // RollAngleTolerance
        internal const float AutoRollPitchAngleDeg = 81f;       // PitchAngleThreshold
        internal const float AutoRollPitchInput = 0.9f;         // PitchInputThreshold
        internal const float AutoRollEaseInMs = 2000f;          // EaseInTime
        /// <summary>Free flight: EVERSPACE 2's auto-roll toward the horizon (Settings.AutoRoll).</summary>
        public bool AutoRoll;
        float autoRollPauseMs;
        bool autoRolling;

        // ---- remake: Chorus flight (FlightStyles.Chorus, 2026-11-11) ------------------------------------------------
        // After Chorus (Deep Silver FISHLABS, 2021), decompiled from the player's own installation: USteeringComponent's
        // UpdateLinearVelocity / UpdateAngularVelocity / ApplyAngularRotation / TickComponent, its constructor's defaults, the
        // player ship blueprints' curves (BP_Player_Ship_Base / _Phoenix) and UBoostComponent's tick
        // (Reference/research/chorus_flight.md). An arcade model: forward-only thrust along speed-dependent acceleration
        // curves, the turn rate set by the speed and stopping dead on release, a held boost (x2, no energy), a held drift (no
        // thrust, the velocity keeps its world direction while the nose turns) with a recovery after it. Chorus's speeds are
        // kept as shares of its top speed (140 m/s), so here they scale with the ship's own top speed and every timing stays
        // Chorus's: standstill to top speed in 1.0 s, a coast to rest in 2.0 s, the brake in 1.0 s, a boost to x2 in 0.5 s.

        /// <summary>Chorus flight is the style in use (ShipController, with FreeFlight): StepFree runs StepChorus.</summary>
        public bool ChorusFlight;
        /// <summary>Chorus flight: the drift key is held (ShipController).</summary>
        public bool DriftHeld;

        /// <summary>Chorus flight: the travel boost may run now (ShipController: no hostiles, not jumping or in interstellar
        /// space, as the remake's fast-forward); while false it ends and doesn't start.</summary>
        public bool TravelBoostAllowed;

        int chorusDrift;          // EDriftState: 0 inactive, 1 drifting, 2 recovery (USteeringComponent+0xB38)
        float chorusDashMs = -1f; // the dash's time, -1 = none
        int chorusDashDir;        // -1 left, +1 right
        float chorusDashBufferMs = -1f;   // a press buffered for the end of the running dash (BufferTimeWindow)
        int chorusDashBufferDir;
        bool chorusTravel;        // UBoostComponent's travel boost (+0x2AD)
        bool chorusTravelReached; // it has reached TravelBoostBreakSpeedMultiplierThreshold
        float chorusRecovery;     // DriftRecoverySpeed (+0xB3C), units / ms
        float chorusBoostMs;      // how long the boost has run (MinBoostDuration)
        bool chorusBoostWas, chorusDriftWas;

        // The curves, keyed by a speed in shares of the top speed (Chorus's 14000 cm/s), giving shares of the top speed per
        // second (an acceleration) or a factor: (key, value) pairs, linear between, clamped outside (FRichCurve::Eval).
        static readonly float[] ChorusAccelCurve = { 0f, 0.5f, 0.5f, 1.25f, 1f, 1.25f };          // AccelerationCurve: 0 -> 7000, 7000 -> 17500 cm/s^2
        static readonly float[] ChorusBoostCurve = { 0f, 24000f / 14000f, 180000f / 14000f, 77000f / 14000f };   // BoostAccelerationCurve
        static readonly float[] ChorusDecelCurve = { 0f, 0.5f, 1.5f, 0.5f, 5.5f, 1.5f };          // DecelerationCurve: 7000 to 21000 cm/s, 21000 at 77000
        static readonly float[] ChorusBrakeCurve = { 0f, 0.9375f, 0.5f, 0.9375f, 2f, 1.5f };      // BrakingCurve: 13125 to 7000 cm/s, 21000 at 28000
        const float ChorusRecoveryAccel = 22000f / 14000f;                                         // DriftRecoveryAccelerationCurve, flat
        static readonly float[] ChorusLateralCurve = { 0f, 0.75f, 1f, 0.75f, 2f, 1.25f };         // LateralVerticalDecelerationCurve, by |V|
        static readonly float[] ChorusDriftDecelCurve = { 0f, 0.2f, 2f, 0.2f, 3f, 1.5f };         // DriftDecelerationCurve, by |V|, above the top speed
        static readonly float[] ChorusTurnBySpeed = { 0.01f / 14000f, 0.5f, 0.5f, 1f, 1f, 1f, 1.5f, 0.7f, 2f, 0.35f, 8f, 0.3f };   // MaxAngularFromLinearSpeedCurve
        static readonly float[] ChorusDriftTurn = { 0f, 0.5f, 0.5f, 1.2f };                       // DriftMaxAngularSpeedFromLinearSpeedCurve, by |V|
        const float ChorusTurnShare = 108f / 125f;   // MaxAngularVelocity 108 deg/s against free flight's 125 (the handling scales both)
        const float ChorusTurnRampMs = 200f;         // AngularAcceleration = MaxAngularVelocity / SteerAccelerationTime (the setting's 0.2 s)
        const float ChorusBoostTurnAccel = 0.66f;    // RegularBoostConfig.AngularAccelModifier
        const float ChorusBoostFactor = 2f;          // RegularBoostConfig.SpeedMultiplier
        const float ChorusMinBoostMs = 600f;         // RegularBoostConfig.MinBoostDuration
        const float ChorusBrakeAxis = -0.05f;        // a thrust axis below this holds the brake (the over-speed latch's test)
        // UDashComponent's DashNormalConfig (BP_Player_Ship_Base) with FDashCfg's constructor speed (7000 cm/s): sideways at
        // half the top speed, reached in AccelerationDuration, held until MinimumDuration, eased out over DecelerationDuration.
        const float ChorusDashSpeed = 7000f / 14000f;
        const float ChorusDashAccelMs = 150f, ChorusDashHoldMs = 250f, ChorusDashDecelMs = 750f;
        const float ChorusDashBufferMs = 200f;       // RetriggerCondition BufferTriggerWhenIdle, BufferTimeWindow 0.2 s
        const float ChorusTravelFactor = 5.5f;       // TravelBoostConfig.SpeedMultiplier
        const float ChorusTravelTurnAccel = 0.5f;    // TravelBoostConfig.AngularAccelModifier
        const float ChorusTravelReached = 5f;        // TravelBoostBreakSpeedMultiplierThreshold
        const float ChorusTravelCancel = 4.4f;       // TravelBoostCancelSpeedMultiplier: slowed below it once reached, it ends

        // ---- remake, after EVERSPACE 2: the full-stop and low-speed passives (FlightBonus.fullStopDamage / lowSpeedResistance)
        internal const float FullStopUnits = 1e-4f;     // units / ms: Vector_IsNearlyZero on the velocity (BP_Ship_Player's TickItemEffects)
        internal const float LowSpeedUnits = 0.6f;      // 30 m/s: VSize(PawnLinearVelocity) <= 3000 cm/s
        internal const float LowSpeedDelayMs = 1000f;   // the 1 s timer that adds the Gunship's low-speed damage reduction
        float lowSpeedMs;

        /// <summary>The ship stands still (its velocity nearly zero): the full-stop weapon bonus applies.</summary>
        public bool AtFullStop { get; private set; }

        /// <summary>The PC version's "Brake" (binding 3361, apart from "Throttle down" 3360): the engines stop while it is
        /// held; the throttle is kept, so releasing it flies on at once. The phone original has no brake.</summary>
        public bool Braking;

        // ---- strafe (PlayerEgo::strafe 0xad838, the PC port's handler: no caller in the phone build; handleShip moves
        // the ship by it, PlayerEgo+0x37c / +0x380) -------------------------------------------------------------------
        const float StrafeFrameMs = OriginalFrame.Ms;
        float strafeRamp = 0.1f;
        /// <summary>Sideways speed in units/ms, + = right.</summary>
        public float StrafeVelocity { get; private set; }

        /// <summary>Remake, multiplayer: the cruise mode (Navigation.Cruise) looks and sounds like a boost, 0..1, eased in
        /// and out over CruiseEaseMs. Only the look: the boost's own rules (missiles, recharge, volatile goods) read IsBoosting.</summary>
        public float CruiseVisual { get; private set; }
        public const float CruiseEaseMs = 400f;

        float cruiseCarryMs;

        // PlayerEgo::moveToPosition 0xa8720 (the autopilot) returns a bank value: the signed turn of each frame (+0x290, five
        // samples, +0x2a4 / +0x2a8), x the limit +0x284 = H * 750 / 63 * 1.2 x +0x288 = 15.14, clamped to the limit;
        // PlayerEgo::update then moves +0x280 toward it by dt * H / 81 and makes it the yaw rate +0x27c, which banks the model.
        const float AutopilotBankGain = 15.139845f;   // 0x41723ace
        readonly float[] autopilotTurns = new float[5];
        int autopilotTurnCount, autopilotTurnIndex;
        float autopilotRate;
        float autopilotSampleTurn, autopilotSampleMs;   // the turn summed over the 33.3 ms sample being gathered

        public struct FrameResult
        {
            public float pitchDeg, yawDeg, rollDeg;
            public float forwardUnits;
            public float sidePushUnits;
            /// <summary>Free flight: this frame's move, world space, units.</summary>
            public Vector3 move;
        }
    }
}
