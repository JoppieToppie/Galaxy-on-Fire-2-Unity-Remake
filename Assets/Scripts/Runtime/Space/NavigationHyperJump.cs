// NavigationHyperJump.cs
// Remake, experimental (the user's request, 2026-12-12; Options > Cosmetics "Seamless planet travel", Settings.SeamlessPlanetJump):
// the planet jump as one seamless flight into the next orbit (World.HyperJump flies it, Data.HyperJumpTimeline is its clock).
// Navigation's side: when it takes the original's jump's place, the hold while the ship leaves (Jumping: the HUD's cinematic
// look, no guns, invulnerable, no collisions, as in the original's jump) and while it arrives (HyperArriving: the same hold, but
// the HUD and the radar back), the hand-over to the next orbit.

using GoF2Remake.Data;
using GoF2Remake.Visuals;
using GoF2Remake.World;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public partial class Navigation
    {
        /// <summary>The seamless planet jump's end: the ship slows into the orbit, nobody's to fly it yet (World.HyperJump).</summary>
        public bool HyperArriving { get; private set; }
        /// <summary>World.HyperJump moves the ship in this jump, not UpdateJump.</summary>
        bool hyperDriven;

        /// <summary>The seamless jump takes the original's place: the option on, not in an arena, a plain orbit to a plain orbit
        /// (no story level, mission or event orbit: their openings are written for the original's arrival), not in VR (a warp
        /// over the whole view), and its warp can be drawn here.</summary>
        bool HyperJumpPossible(Target planet) =>
            Settings.SeamlessPlanetJump && planet != null && planet.station >= 0 && !World.SpaceHooks.InArena && !Interstellar
            && layout != null && !layout.alienOrbit && !ScriptedArrival(planet.station) && !VrFlags.Enabled
            && !(TravelBusy != null && TravelBusy()) && Application.CanStreamedLevelBeLoaded(spaceScene) && HyperWarpPass.Available
            && FindAnyObjectByType<SpaceLevel>() != null;

        // ---- settling first -----------------------------------------------------------------------------------------

        /// <summary>The planet a seamless jump waits on while the ship settles (BeginHyperJump), null otherwise.</summary>
        public Target HyperSettling { get; private set; }
        /// <summary>The nose within this of the planet, the speed steady this long: the jump starts; or after SettleMaxMs.</summary>
        const float SettleAlignDegrees = 1.5f, SettleSteadyMs = 300f, SettleMaxMs = 5000f;
        float settleMs, settleSteadyMs, settleSpeed;
        Vector3 settleGoal;
        bool settleLocked, settleBlocked;
        System.Func<Vector3> settleSteer;

        /// <summary>The ship isn't at its own steady speed: a boost (or its look) runs, Chorus flight's travel boost, the
        /// fast-forward cruise or the cruise drive, a heavy hull still running down from one.</summary>
        bool ShipUnsettled => ship.Model != null && (ship.Model.LooksBoosting || ship.Model.BoostVisualPercent > 0f || ship.Model.TravelBoosting
                                                     || CruiseFactor > 1.001f || ship.Model.MoveSpeed > ship.Model.TopSpeed * 1.02f);

        /// <summary>The seamless jump asked for (StartJump). Remake (the user, 2026-12-13): a ship boosting or cruising doesn't
        /// drop to its own speed at once with the drive's boost look on; its afterburner ends now (FlightModel.WindDownBoost: the
        /// look easing out, the fast-forward and the cruise drive running down on their own), the autopilot brings the nose
        /// onto the planet, and once it flies steady on it the jump begins (StartHyperJump). The cloak starts coming off at once.</summary>
        void BeginHyperJump(Target planet)
        {
            if (!ShipUnsettled) { StartHyperJump(planet); return; }
            SetAutopilot(null);
            Extender?.Cancel();
            SetFastForward(false);
            HyperSettling = planet;
            settleMs = settleSteadyMs = 0f;
            settleSpeed = ship.SpeedMetersPerSecond;
            settleGoal = ship.transform.position + WayTo(planet).normalized * (RunApproachUnits * M);
            settleLocked = ship.inputLocked;
            ship.inputLocked = true;   // (free flight's held boost lets go with it)
            ship.Model.WindDownBoost();
            settleBlocked = weapons != null && weapons.BlockSet;
            ship.autopilotTarget = settleSteer = () => settleGoal;
            if (weapons != null) weapons.Blocked = true;
            ship.GetComponent<PlayerEngine>()?.FadeOutBoostSound();   // (the afterburner's sound goes with it)
            Cloak?.Disengage();
        }

        /// <summary>Every frame while settling: true holds Navigation's other work.</summary>
        bool UpdateHyperSettle(float dtMs)
        {
            if (HyperSettling == null) return false;
            var planet = HyperSettling;
            if (!ReferenceEquals(ship.autopilotTarget, settleSteer))
            {
                EndHyperSettle();
                if (weapons != null) weapons.Blocked = settleBlocked;
                return false;
            }
            if (dtMs <= 0f) return true;   // paused
            settleMs += dtMs;
            float speed = ship.SpeedMetersPerSecond;
            bool steady = !ShipUnsettled && Mathf.Abs(speed - settleSpeed) <= 0.01f * dtMs;
            settleSpeed = speed;
            bool aligned = Vector3.Angle(ship.transform.forward, settleGoal - ship.transform.position) <= SettleAlignDegrees;
            settleSteadyMs = steady && aligned ? settleSteadyMs + dtMs : 0f;
            if (settleSteadyMs < SettleSteadyMs && settleMs < SettleMaxMs) return true;
            EndHyperSettle();
            if (HyperJumpPossible(planet)) StartHyperJump(planet);
            else if (!StartPlanetRun(planet)) JumpToPlanet(planet);
            return true;
        }

        void EndHyperSettle()
        {
            HyperSettling = null;
            ship.inputLocked = settleLocked;
            if (ReferenceEquals(ship.autopilotTarget, settleSteer)) ship.autopilotTarget = null;
            settleSteer = null;
        }

        /// <summary>PlayerEgo::dockToPlanet as a seamless flight: the original's hold, "Activating hyperdrive." on the HUD, the
        /// jump handed to World.HyperJump.</summary>
        void StartHyperJump(Target planet)
        {
            var level = FindAnyObjectByType<SpaceLevel>();
            SetAutopilot(null);
            Extender?.Cancel();   // a running slow-down would stretch the 8 s (TimeExtender: it carries on through the other jumps)
            SetFastForward(false);
            jumpTarget = planet;
            Jumping = true;
            hyperDriven = true;
            weapons?.ResetGunDelay();
            jumpMs = 0f;
            ship.externalControl = true;
            if (weapons != null) weapons.Blocked = true;
            ship.GetComponent<PlayerEngine>()?.FadeOutBoostSound();   // (a boost's sound still running doesn't go on into the jump)
            Cloak?.Disengage();   // the cloak comes off as the drive engages (its sound, the hull fading back), not in the next orbit
            if (Settings.SeamlessJumpVoice) Say(Localization.Get(1686));   // "Activating hyperdrive." (with its voice, HyperJump)
            level.gameObject.AddComponent<HyperJump>().Depart(level, this, planet.station, WayTo(planet), planet.transform);
        }

        /// <summary>The jump at its peak (World.HyperJump): MGame::OnUpdate's departStation as in UpdateJump, the next orbit
        /// swapped in without a load (SpaceLevel.SwapScene).</summary>
        public void LeaveForHyperArrival(int station)
        {
            weapons?.StoreAmmo();
            Session.PreviousStationIndex = Session.StationIndex;
            Session.StationIndex = station;
            Session.ArrivedByTravel = true;
            Session.LaunchedFromStation = false;
            enabled = false;
            SpaceLevel.SwapScene(spaceScene);
        }

        /// <summary>The arrival's hold (World.HyperJump): on as the next orbit takes over, off at the stop.</summary>
        public void HoldForHyperArrival(bool on)
        {
            HyperArriving = on;
            if (ship != null) ship.externalControl = on;
            if (weapons != null) weapons.Blocked = on;
            if (on) SetAutopilot(null);
        }
    }
}
