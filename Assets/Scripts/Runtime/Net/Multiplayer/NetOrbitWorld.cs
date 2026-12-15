// NetOrbitWorld.cs
// Remake (docs/notes/multiplayer-progression.md "World events"): a world event's battle in this orbit, built by the orbit's
// authority (the game that runs its traffic; another player's game sees the ships as NetProxies, and a new authority
// takes the battle over with the orbit). Every ship carries the event's batch tag (SpawnSpec.eventTag: enemies, the boss /
// enemy capital ship, allies, the allied capital ship), which the server counts (NetWorld.RunEvent).
// - "waves": enemies kept flying (more with more pilots there) until the event's budget is destroyed, then its boss.
// - "fleet": a Terran and a Vossk capital ship with their wings (TrafficPlan.AddFleetBattle), the Vossk side the enemy and
//   reinforced by fighters until its capital ship goes.
// - "nemesis": no waves, only its boss (NetWorldNemesis); "heist": hunters kept flying where the hot cargo is (NetWorldHeist).
// - "random": a random event's ships (Data.RandomEvents, TrafficPlan.AddRandomEventShips) at once, hostile from the start,
//   then fighters of the event's race until its budget is destroyed; the ships it protects are its allied capital ships.
// The battle's zone is 3 km in front of the station; reinforcements come in 2.5 to 4 km out from it.

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    internal sealed class NetOrbitWorld
    {
        readonly SpaceLevel level;
        int eventId = -1;
        bool fleetSpawned, bossSpawned, alliesSpawned;
        float timer;

        public NetOrbitWorld(SpaceLevel level) { this.level = level; }

        /// <summary>The middle of the battle (Unity), 3 km in front of the station.</summary>
        Vector3 Zone()
        {
            var st = level.Station != null ? level.Station.transform : null;
            return st != null ? st.position + st.forward * 3000f + Vector3.up * 200f : (level.Player != null ? level.Player.transform.position + level.Player.transform.forward * 2000f : Vector3.zero);
        }

        Vector3 Inbound() => Zone() + Random.onUnitSphere * Random.Range(2500f, 4000f);

        internal void Tick(bool authority, int station)
        {
            if ((timer -= Time.unscaledDeltaTime) > 0f) return;
            timer = 1.5f;
            var e = NetWorldClient.RunningAt(station);
            if (e == null || e.kind == "graph") { eventId = -1; return; }
            if (e.id != eventId) { eventId = e.id; fleetSpawned = bossSpawned = alliesSpawned = false; }
            if (!authority || level == null || level.Player == null || level.Traffic == null) return;

            int pilots = 0;
            foreach (var p in NetPlayer.All) if (p != null && p.IsSpawned && p.InSpace && p.Station == station) pilots++;
            pilots = Mathf.Clamp(pilots, 1, 10);
            int enemies = 0, boss = 0, allies = 0;
            foreach (var s in level.Traffic.Ships)
            {
                if (s == null || s.Spec == null || s.Target == null || !s.Target.Alive) continue;
                int part = s.Spec.eventTag - e.tag;
                if (part == 0) enemies++;
                else if (part == 1) boss++;
                else if (part == 2) allies++;
            }
            int want = Mathf.Min(e.maxAlive, e.alive + e.alivePerPlayer * (pilots - 1));

            if (e.allyRace >= 0 && e.allies > 0 && !e.alliesSeen && !alliesSpawned && allies == 0)
            {
                alliesSpawned = true;
                SpawnFighters(e.allyRace, e.allies, DebugSpawner.Behaviour.Friendly, e.AllyTag, 1f, 1f, null);
            }

            if (e.kind == "heist")
            {
                // The hot cargo's hunters: only where the cargo is (NetWorldHeist), two at a time.
                if (e.carrierStation == station && enemies < want)
                    SpawnFighters(e.race, Mathf.Min(2, want - enemies), DebugSpawner.Behaviour.Hostile, e.EnemyTag, e.hull, e.guns, e.ships);
                return;
            }

            if (e.kind == "random")
            {
                if (!fleetSpawned && !e.bossSeen && !e.allyCapitalSeen && enemies == 0 && boss == 0) { fleetSpawned = true; SpawnScenario(e, station, pilots); return; }
                int left = e.budget - e.killed - enemies;
                if (left > 0 && enemies < want) SpawnFighters(e.race, Mathf.Min(3, Mathf.Min(want - enemies, left)), DebugSpawner.Behaviour.Hostile, e.EnemyTag, e.hull, e.guns, e.ships);
                return;
            }

            if (e.kind == "fleet")
            {
                if (!fleetSpawned && !e.enemyCapitalSeen && boss == 0) { fleetSpawned = SpawnFleet(e, station); return; }
                if (boss > 0 && enemies < want) SpawnFighters(e.race, Mathf.Min(3, want - enemies), DebugSpawner.Behaviour.Hostile, e.EnemyTag, e.hull, e.guns, e.ships);
                return;
            }

            int remaining = e.budget - e.killed - enemies;
            if (remaining > 0 && enemies < want)
                SpawnFighters(e.race, Mathf.Min(4, Mathf.Min(want - enemies, remaining)), DebugSpawner.Behaviour.Hostile, e.EnemyTag, e.hull, e.guns, e.ships);
            // (A nemesis comes back each time a pilot finds its orbit again, until somebody destroys it.)
            else if (e.killed >= e.budget && !string.IsNullOrEmpty(e.boss) && boss == 0 && (!e.bossSeen || e.kind == "nemesis") && !bossSpawned)
            {
                bossSpawned = true;
                SpawnBoss(e);
            }
        }

        void SpawnFighters(int race, int count, DebugSpawner.Behaviour behaviour, int tag, float hull, float guns, List<int> hulls)
        {
            for (int i = 0; i < count; i++)
            {
                int ship = hulls != null && hulls.Count > 0 ? hulls[Random.Range(0, hulls.Count)] : NpcTables.RandomFighter(race);
                if (level.Database.Ship(ship) == null) continue;
                DebugSpawner.SpawnShip(level, race, ship, behaviour, 1, Inbound(), tag, null, null, hull, guns);
            }
        }

        /// <summary>The boss (an NPC ship type: its turrets and escorts too) at the battle's middle, every ship of it an enemy;
        /// the type itself the boss tag, its escorts plain enemies.</summary>
        void SpawnBoss(WorldEventPublic e)
        {
            var type = Modding.ModNpcShips.Get(e.boss);
            if (type == null) { Debug.LogWarning($"World event {e.key}: no NPC ship type \"{e.boss}\"."); return; }
            var list = new List<SpawnSpec>();
            int race = type.race >= 0 ? type.race : e.race;
            int first = TrafficPlan.AddNpcType(level.Database, list, type, race, OrbitScale.ToGame(Zone()));
            for (int i = first; i < list.Count; i++)
            {
                var s = list[i];
                s.alwaysEnemy = true; s.alwaysFriend = false; s.alwaysNeutral = false;
                s.eventTag = i == first ? e.BossTag : e.EnemyTag;
                if (i == first && !string.IsNullOrEmpty(e.bossName)) { s.name = e.bossName; s.nameText = -1; }
                if (i == first) DebugSpawner.Scale(s, e.hull, e.guns);
                level.Traffic.SpawnShip(s);
            }
            level.Traffic.ConnectPlayers();
        }

        /// <summary>A random event's ships (TrafficPlan.AddRandomEventShips) in the battle's zone, hostile at once (a world event
        /// is joined by coming), tagged by their side: its boss, its enemies, its helpers as allies and the ships it protects
        /// as allied capital ships; a fleet battle's in the brawl are nobody's (no tag, no random event: Traffic leaves them).</summary>
        void SpawnScenario(WorldEventPublic e, int station, int pilots)
        {
            var kind = RandomEvents.Get(e.scenario);
            if (kind == null) { Debug.LogWarning($"World event {e.key}: no random event \"{e.scenario}\"."); return; }
            var list = new List<SpawnSpec>();
            TrafficPlan.AddRandomEventShips(level.Database, list, kind.id, station, level.Traffic.SystemRace, OrbitScale.ToGame(Zone()), pilots);
            foreach (var s in list)
            {
                int side = s.eventSide;
                s.alwaysNeutral = false;
                if (side == RandomEvents.Hostile || side == RandomEvents.Boss) { s.alwaysEnemy = true; s.alwaysFriend = false; }
                else if (side == RandomEvents.Protect || side == RandomEvents.Helper) { s.alwaysFriend = true; s.alwaysEnemy = false; }
                s.eventTag = side == RandomEvents.Boss ? e.BossTag : side == RandomEvents.Hostile ? e.EnemyTag
                           : side == RandomEvents.Protect ? e.AllyCapitalTag : side == RandomEvents.Helper ? e.AllyTag : 0;
                if (s.eventTag == 0) s.randomEvent = 0;
                if (side == RandomEvents.Boss) DebugSpawner.Scale(s, e.hull, e.guns);
                level.Traffic.SpawnShip(s);
            }
            level.Traffic.ConnectPlayers();
        }

        /// <summary>The fleet battle: the Vossk side the enemy (its capital ship the boss), the Terran side with the players.</summary>
        bool SpawnFleet(WorldEventPublic e, int station)
        {
            var list = new List<SpawnSpec>();
            TrafficPlan.AddFleetBattle(level.Database, list, station, null);
            if (list.Count == 0) return false;
            foreach (var s in list)
            {
                var host = s.capitalHost ?? s;
                bool vossk = host.race == 1;   // Vossk
                bool isHost = s.capitalHost == null && s.capital != 0;
                s.alwaysEnemy = vossk; s.alwaysFriend = !vossk; s.alwaysNeutral = false;
                s.eventTag = vossk ? (isHost ? e.BossTag : e.EnemyTag) : (isHost ? e.AllyCapitalTag : e.AllyTag);
                if (vossk && isHost) DebugSpawner.Scale(s, e.hull, e.guns);
                level.Traffic.SpawnShip(s);
            }
            level.Traffic.ConnectPlayers();
            return true;
        }
    }
}
