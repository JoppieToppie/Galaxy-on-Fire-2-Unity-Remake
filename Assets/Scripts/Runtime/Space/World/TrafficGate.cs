// TrafficGate.cs
// Remake (Discord suggestion "Random NPCs using jumpgates", 2026-12-01): ships come and go through the orbit's jumpgate
// (the rules: TrafficPlanGate). Every 50-110 s one roll (TrafficPlan.GateRoll): the gate flashes (SystemJump.PlayGateJump,
// sound 31) and a second later a ship or a convoy comes out of it, facing the station: a freighter docks at the station
// (NpcOrder Dock), a fighter docks as a trader or flies to a point in front of the station and patrols there; a convoy's
// escorts follow their freighters (Traffic.Create's Follow order). Or a calm ship of the orbit's flies into the gate and
// is gone with its flash (a local comes back from the station as dead locals do). A gate ship whose order is done stays
// 60-150 s, then leaves the same way. Not while the gate's jump plays (the player's or another's), and only where the
// traffic is this game's own (IsStoryOrbit: also a multiplayer orbit another player runs; its proxies show the ships, not
// the flash).

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using UnityEngine;

namespace GoF2Remake.World
{
    public partial class Traffic
    {
        /// <summary>The orbit's visible jumpgate (SpaceLevel), null = none: no gate traffic.</summary>
        [System.NonSerialized] public GameObject Gate;
        /// <summary>The player is taking the gate (its autopilot leg or jump scene): the gate is theirs.</summary>
        public System.Func<bool> GateBusy;

        /// <summary>A second between the flash's start and the ship out of the gate (SystemJump: a jumping ship is gone at 1000).</summary>
        const float GateOutMs = 1000f;
        float gateEventMs = -1f, gateResetMs, gateOutMs;
        readonly List<SpawnSpec> gateIncoming = new List<SpawnSpec>();
        readonly List<NpcShip> gateLeaving = new List<NpcShip>();
        readonly Dictionary<NpcShip, float> gateStay = new Dictionary<NpcShip, float>();
        readonly List<SpawnSpec> gateSpecs = new List<SpawnSpec>();

        void UpdateGate(float dtMs)
        {
            if (Gate == null || !Gate.activeInHierarchy) return;
            if (gateResetMs > 0f && (gateResetMs -= dtMs) <= 0f) SystemJump.ResetGate(Gate);
            if (gateIncoming.Count > 0 && (gateOutMs -= dtMs) <= 0f) ComeOutOfGate();
            UpdateGateShips(dtMs);
            if (IsStoryOrbit) return;
            if (gateEventMs < 0f) gateEventMs = Random.Range(TrafficPlan.GateEventMinS, TrafficPlan.GateEventMaxS) * 1000f;
            if ((gateEventMs -= dtMs) > 0f) return;
            gateEventMs = -1f;
            if (GateFlashing || gateIncoming.Count > 0) return;
            gateSpecs.Clear();
            int here = 0;
            bool convoyHere = false, capitalHere = false;
            foreach (var s in Ships)
            {
                gateSpecs.Add(s.Spec);
                if (s.Gone) continue;
                if (s.Spec.group == NpcGroup.Gate) here++;
                if (s.Spec.escortLeader != null && s.Spec.group == NpcGroup.Gate) convoyHere = true;
                if (s.Spec.capital != 0) capitalHere = true;
            }
            var sys = db.Systems.Find(x => x.index == systemIndex);
            if (!TrafficPlan.GateTrafficHere(StationIndex, sys, IsStoryOrbit, gateSpecs)) return;
            var at = OrbitScale.ToGame(Gate.transform.position);
            switch (TrafficPlan.GateRoll(Random.value, convoyHere))
            {
                case TrafficPlan.GateEvent.Arrival:
                    if (here < TrafficPlan.GateShipCap) OutOfGate(new List<SpawnSpec> { TrafficPlan.GateArrival(StationIndex, sys, at) });
                    break;
                case TrafficPlan.GateEvent.Convoy:
                    if (here + 6 <= TrafficPlan.GateShipCap)
                    {
                        var ahead = OrbitScale.ToGame(Gate.transform.position + GateOut) - at;
                        ahead = ahead.sqrMagnitude > 1f ? ahead.normalized : Vector3.forward;
                        OutOfGate(TrafficPlan.GateConvoy(db, sys, at, ahead, Vector3.Cross(Vector3.up, ahead).normalized, !capitalHere));
                    }
                    break;
                case TrafficPlan.GateEvent.Departure:
                    var leaving = new List<NpcShip>();
                    foreach (var s in Ships) if (!s.Gone && GateCalm(s) && TrafficPlan.MayLeaveByGate(s.Spec)) leaving.Add(s);
                    if (leaving.Count > 0) IntoGate(leaving[Random.Range(0, leaving.Count)]);
                    break;
            }
        }

        /// <summary>Out of the gate toward the station (Unity, normalised).</summary>
        Vector3 GateOut
        {
            get
            {
                var d = (HasStation ? StationPosition : Vector3.zero) - Gate.transform.position;
                return d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward;
            }
        }

        /// <summary>The gate's jump plays (ours, the player's, another player's) or the player is on the way into it.</summary>
        bool GateFlashing
        {
            get
            {
                if (gateResetMs > 0f || (GateBusy != null && GateBusy())) return true;
                foreach (var t in Gate.GetComponentsInChildren<Transform>(false))
                    if (t.name.EndsWith("_jump_anim_add")) return true;
                return false;
            }
        }

        /// <summary>Flying its own route, after nobody, nobody's enemy and nobody's job.</summary>
        static bool GateCalm(NpcShip s) => s.Current == NpcShip.State.Fly && !s.Inactive && !s.Asleep && !s.MissionShip && !s.IsWingman
                                           && s.Order == null && !s.Attacking && !s.Target.hostileToPlayer;

        void GateFlash()
        {
            float len = SystemJump.PlayGateJump(Gate);
            gateResetMs = len > 0f ? len : 0f;
            var sm = GoF2Remake.UI.StarMapAssets.Load();
            if (sm != null && sm.jumpgate != null && sm.jumpgate.Length > 0)
                Sfx.PlayAt(sm.jumpgate[Random.Range(0, sm.jumpgate.Length)], Gate.transform.position);
        }

        void OutOfGate(List<SpawnSpec> specs)
        {
            gateIncoming.AddRange(specs);
            gateOutMs = GateOutMs;
            GateFlash();
        }

        void ComeOutOfGate()
        {
            var face = Quaternion.LookRotation(GateOut, Vector3.up);
            foreach (var spec in gateIncoming)
            {
                var ship = Create(spec);
                if (spec.group != NpcGroup.Gate) continue;   // a capital ship and its wing: parked as the capital special is
                ship.transform.rotation = face;
                if (spec.escortLeader != null) continue;      // follows its freighter (Create)
                if (HasStation && (spec.freighter || Random.value < 0.5f))
                    ship.SetOrder(new NpcOrder { kind = NpcOrder.Kind.Dock });   // a trader: into the station
                else
                {
                    // A patrol: to a point in front of the station (TrafficPlan's locals' box), then its own AI there.
                    var p = new Vector3(Random.Range(-10000f, 10000f), Random.Range(-10000f, 10000f), Random.Range(20000f, 50000f));
                    var o = new NpcOrder { kind = NpcOrder.Kind.Move, then = NpcOrder.Then.Resume, fight = true, radius = 5000f };
                    o.points.Add(OrbitScale.ToUnity(p));
                    ship.SetOrder(o);
                }
            }
            gateIncoming.Clear();
            ConnectPlayers();   // Level::connectPlayers: the new ships' enemy lists
        }

        /// <summary>Off to the gate's centre, gone once inside its ring (UpdateGateShips).</summary>
        void IntoGate(NpcShip ship)
        {
            gateStay.Remove(ship);
            var o = new NpcOrder { kind = NpcOrder.Kind.Move, then = NpcOrder.Then.Vanish, radius = 500f };
            o.points.Add(Gate.transform.position);
            ship.SetOrder(o);
            gateLeaving.Add(ship);
        }

        void UpdateGateShips(float dtMs)
        {
            // Into the gate: gone with its flash within 1.2 radii of the centre (the gate's obstacle sphere turns ships away
            // only inside its radius).
            float reach = orbit != null ? orbit.JumpgateRadius * M * 1.2f : 0f;
            for (int i = gateLeaving.Count - 1; i >= 0; i--)
            {
                var s = gateLeaving[i];
                if (s == null || s.Gone || s.Current != NpcShip.State.Fly || s.Order == null) { gateLeaving.RemoveAt(i); continue; }   // shot down, or its order taken
                if ((s.transform.position - Gate.transform.position).sqrMagnitude > reach * reach) continue;
                gateLeaving.RemoveAt(i);
                if (!GateFlashing) GateFlash();
                s.Target.killedByNpc = true;   // nobody's kill
                s.Vanish();
            }
            if (IsStoryOrbit) return;
            // A gate ship with nothing more to do stays a while, then leaves the way it came.
            for (int i = 0; i < Ships.Count; i++)
            {
                var s = Ships[i];
                if (s.Spec.group != NpcGroup.Gate || s.Order != null) continue;
                if (s.Gone) { gateStay.Remove(s); continue; }
                if (!gateStay.TryGetValue(s, out float left)) left = Random.Range(60000f, 150000f);
                left -= dtMs;
                gateStay[s] = left;
                if (left <= 0f && GateCalm(s)) IntoGate(s);
            }
        }
    }
}
