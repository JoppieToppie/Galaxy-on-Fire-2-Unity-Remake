// TrafficPlanGate.cs
// Remake (Discord suggestion "Random NPCs using jumpgates", 2026-12-01; players' wish for escorted freighter convoys): the
// orbit's jumpgate carries traffic of its own, run by Traffic.UpdateGate (TrafficGate.cs). The rules: where it may happen,
// what the next gate event is, what comes through. Positions in game units.

using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public static partial class TrafficPlan
    {
        /// <summary>Seconds between two gate events (each one roll: GateRoll).</summary>
        public const float GateEventMinS = 50f, GateEventMaxS = 110f;
        /// <summary>At most this many gate ships in the orbit at once (out of the gate and not gone yet).</summary>
        public const int GateShipCap = 8;
        /// <summary>How far past the gate (game units) a convoy's capital ship parks: its hull clear of the ring.</summary>
        public const float GateCapitalClearance = 45000f;

        public enum GateEvent { None, Arrival, Departure, Convoy }

        /// <summary>The orbit's gate carries traffic: the game's rule on (Settings.GateTraffic, SavedGameRules.GateTraffic: part
        /// of the remake extras, off in a vanilla game; every gate event, arrival, departure or convoy, asks here first), where
        /// this game runs the orbit's own traffic ('storyOrbit' false: not a
        /// story, mission, quest or siege orbit, not a multiplayer orbit another player runs) and the orbit has some
        /// ('ships' holds a local, freighter or jumper of its plan: none in a "traffic": "none" system, the special empty
        /// orbits, the supernova system before step 0x9e). Never the Void's orbit, an Informer's, step 59's convoy orbits,
        /// Loma, the pirate loot orbits or hideouts, or a system flown by mods' ships only.</summary>
        public static bool GateTrafficHere(int station, SystemData system, bool storyOrbit, IEnumerable<SpawnSpec> ships)
        {
            if (ManagedAmbientOrbit(station, system)) return false;
            if (!Settings.GateTraffic || storyOrbit || system == null || station == Session.VoidOrbit || InformerOrbit(station)) return false;
            int sys = system.index;
            if (sys == 25 || sys == 32 || sys == 33 || Modding.ModWorld.PirateHideout(sys) || Modding.ModWorld.ModTrafficOnly(sys)) return false;
            if (!Session.FreePlay && sys == 27 && Session.CampaignMission < 0x9e) return false;
            if (!Session.FreePlay && Session.StoryMission != null && Session.StoryMission.type == StoryType.TargetList && Session.StoryTargets.Contains(station))
                return false;
            foreach (var s in ships)
                if (s != null && s.eventTag == 0 && (s.group == NpcGroup.Local || s.group == NpcGroup.Freighter || s.group == NpcGroup.Jumper)) return true;
            return false;
        }

        /// <summary>The next gate event for a roll 'r' in [0, 1): 40 % a ship comes out, 35 % one leaves, 12 % a convoy comes
        /// out (not while one is still here, 'convoyHere'), else nothing.</summary>
        public static GateEvent GateRoll(float r, bool convoyHere) =>
            r < 0.40f ? GateEvent.Arrival : r < 0.75f ? GateEvent.Departure : r < 0.87f && !convoyHere ? GateEvent.Convoy : GateEvent.None;

        /// <summary>A ship of the orbit's that may leave through the gate: a freighter or a fighter of its own traffic (a
        /// local, a gate ship), never one a story, an event, a mission, a capital ship or a convoy needs.</summary>
        public static bool MayLeaveByGate(SpawnSpec s) =>
            (s.group == NpcGroup.Local || s.group == NpcGroup.Freighter || s.group == NpcGroup.Gate)
            && s.eventTag == 0 && s.wantedIndex < 0 && s.convoyRole == 0 && s.capital == 0 && !s.capitalPart && s.escortLeader == null
            && s.pirateEvent == 0 && !s.stationary && !s.modCapital && s.npcType == null && s.nameText < 0 && s.name == null
            && !s.alwaysEnemy && s.fixedObject == null && s.turretAssembly == null && s.dockingType == 0;

        static int GateRace(SystemData system) => Modding.ModRaces.Is(system.raceId) ? system.raceId : Mathf.Clamp(system.raceId, 0, 3);

        /// <summary>One ship out of the gate at 'at': half the time a freighter (the system's, NpcTables.RandomFreighter), else
        /// a fighter of the orbit's locals (its "locals", else the system race).</summary>
        public static SpawnSpec GateArrival(int station, SystemData system, Vector3 at, bool allowFreighter = true)
        {
            int sysRace = GateRace(system);
            if (allowFreighter && Random.value < 0.5f)
            {
                var (ship, race) = NpcTables.RandomFreighter(sysRace);
                return new SpawnSpec { group = NpcGroup.Gate, race = race, ship = ship, freighter = true, position = at };
            }
            var locals = Modding.ModWorld.Locals(system.index, station);
            int r = locals != null ? locals[Random.Range(0, locals.Count)] : sysRace;
            return new SpawnSpec { group = NpcGroup.Gate, race = r, ship = NpcTables.RandomFighter(r), position = at };
        }

        /// <summary>A convoy out of the gate at 'at' ('right': the gate's side, game units, normalised): 1-2 freighters side by
        /// side, then 2-4 system-race fighters, each escorting one of them (escortLeader: Traffic.Create gives it a Follow
        /// order that fights on the way). With the Capital ships rule, in a Terran system or a Vossk one past step 0x8c, a
        /// quarter of the convoys are a capital ship with its wing instead (AddCapitalShipAt, enhanced), parked
        /// GateCapitalClearance along 'ahead'; not with one already in the orbit ('capitalAllowed' false).</summary>
        public static List<SpawnSpec> GateConvoy(Database db, SystemData system, Vector3 at, Vector3 ahead, Vector3 right, bool capitalAllowed, bool allowCivilian = true)
        {
            var list = new List<SpawnSpec>();
            int sysRace = GateRace(system);
            bool capitalRace = sysRace == 0 || (sysRace == 1 && (Session.FreePlay || Session.CampaignMission > 0x8c));
            if (capitalAllowed && Settings.CapitalShips && capitalRace && Random.value < 0.25f)
            {
                AddCapitalShipAt(db, list, sysRace == 0 ? SpawnSpec.CapitalBattleship : SpawnSpec.CapitalVossk, at + ahead * GateCapitalClearance, true);
                return list;
            }
            if (!allowCivilian) return list;
            int freighters = Random.Range(1, 3), escorts = Random.Range(2, 5);
            for (int i = 0; i < freighters; i++)
            {
                var (ship, race) = NpcTables.RandomFreighter(sysRace);
                float side = freighters == 1 ? 0f : i == 0 ? -2500f : 2500f;
                list.Add(new SpawnSpec { group = NpcGroup.Gate, race = race, ship = ship, freighter = true, position = at + right * side });
            }
            for (int i = 0; i < escorts; i++)
            {
                float side = (i % 2 == 0 ? 1f : -1f) * (2500f + 1000f * (i / 2));
                var leader = list[i % freighters];
                var offset = new Vector3(side, 800f * (i % 3), -3000f - 1000f * (i / 2));
                var up = Vector3.Cross(ahead, right).normalized;
                list.Add(new SpawnSpec
                {
                    group = NpcGroup.Gate, race = sysRace, ship = NpcTables.RandomFighter(sysRace),
                    position = leader.position + right * offset.x + up * offset.y + ahead * offset.z,
                    escortLeader = leader, escortOffset = offset,
                });
            }
            return list;
        }
    }
}
