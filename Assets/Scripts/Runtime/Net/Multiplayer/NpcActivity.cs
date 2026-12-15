using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace GoF2Remake.Multiplayer
{
    // Server-owned identities and jobs. Orbit references are stable mod keys or original station IDs.
    internal sealed class NpcActivity
    {
        internal const int FirstTag = 300000000;
        internal const int TagLimit = 500000000;
        internal static bool IsTag(int tag) => tag > FirstTag && tag < TagLimit;

        internal enum Task { Departing, Mining, Returning, Recovering, Arriving, Inbound }

        internal sealed class Pilot
        {
            static readonly string[] Given = { "Arin", "Dara", "Iven", "Jori", "Kessa", "Maro", "Neri", "Tavin" };
            static readonly string[] Family = { "Ash", "Cairn", "Doran", "Kest", "Renn", "Sere", "Venn", "Yarrow" };

            public long Id;
            public string Name;
            public string Faction;
            public int Hull = 100;
            public string Ship;
            [JsonIgnore] public int Tag => FirstTag + (int)Id;

            public Pilot() { }

            public Pilot(long id, string faction)
            {
                Id = id;
                Faction = faction;
                Name = $"{Given[(int)(id % Given.Length)]} {Family[(int)(id / Given.Length % Family.Length)]}";
            }
        }

        internal sealed class Group
        {
            public string Home;
            public string Mine;
            public string Faction;
            public string Raiders;
            public bool Patrol;
            public Pilot Miner;
            public Pilot Escort;
            public Pilot Raider;
            public Task Job;
            public bool Interception;
            public bool EncounteredLive;
            public int TransitHop;
            public int Ore;
            public long Delivered;
            public string OreKey, LegacyReceipt;
            public int OreItem = -1;   // Read the old number only when no stable key has been resolved.
            public bool ShouldSerializeOreItem() => OreKey == null;
            [JsonIgnore] public string DeliveryKey => JsonConvert.SerializeObject(new object[] { Home, Mine, Faction, Raiders, Patrol, OreKey });
        }

        internal sealed class Route
        {
            public string Home;
            public string Mine;
            public string Faction;
            public string Raiders;
            public bool Patrol;
            public string OreKey;
            public int HomeOrbit;
            public int MineOrbit;
            public int OreItem = -1;
            public int[] Outbound = Array.Empty<int>(), Inbound = Array.Empty<int>();
        }

        internal enum AmbientJob { Patrol = 1, Haul, Raid }

        internal sealed class AmbientPilot
        {
            public Pilot Pilot;
            public string Home;
            public string Orbit;
            public AmbientJob Job;
            public int Stay;
        }

        public List<AmbientPilot> Ambient = new List<AmbientPilot>();
        public int NextResponseId = 1;
        public List<NpcResponseJob> Responses = new List<NpcResponseJob>();
        public List<int> DefeatedRaiders = new List<int>();

        internal void RecordRaidDefeat(int tag)
        {
            if (!IsTag(tag) || DefeatedRaiders.Contains(tag)) return;
            DefeatedRaiders.Add(tag);
            if (DefeatedRaiders.Count > 256) DefeatedRaiders.RemoveAt(0);
        }

        internal Pilot RecruitAmbient(string faction)
        {
            return NextId >= TagLimit - FirstTag ? null : new Pilot(NextId++, faction);
        }

        public long NextId = 1;
        public List<Group> Groups = new List<Group>();

        internal static NpcActivity Read(string text)
        {
            var activity = JsonConvert.DeserializeObject<NpcActivity>(text);
            if (activity == null || activity.NextId < 1 || activity.NextId > TagLimit - FirstTag || activity.Groups == null || activity.Ambient == null || activity.DefeatedRaiders == null || activity.Responses == null || activity.NextResponseId < 1 ||
                activity.Responses.Count > 128 || activity.Responses.Exists(job => job?.Offer == null || job.Offer.id < 1))
                throw new JsonSerializationException("Invalid NPC activity snapshot.");

            var responses = new HashSet<int>();
            foreach (var job in activity.Responses)
                if (job.Offer.id >= activity.NextResponseId || !responses.Add(job.Offer.id))
                    throw new JsonSerializationException("Invalid or repeated NPC response identifier.");

            if (activity.DefeatedRaiders.Count > 256 || activity.DefeatedRaiders.Exists(tag => !IsTag(tag)))
                throw new JsonSerializationException("Invalid defeated raider list.");
            var ids = new HashSet<long>();
            foreach (var group in activity.Groups)
            {
                if (group == null || string.IsNullOrEmpty(group.Home) || string.IsNullOrEmpty(group.Mine) ||
                    string.IsNullOrEmpty(group.Faction) || (group.Interception && group.Raider == null) || !Enum.IsDefined(typeof(Task), group.Job) ||
                    group.Miner == null || group.Escort == null || group.TransitHop < 0 || group.Ore < 0 || group.Ore > 15 || group.Delivered < 0)
                    throw new JsonSerializationException("Invalid NPC activity group.");

                foreach (var pilot in new[] { group.Miner, group.Escort, group.Raider })
                {
                    if (pilot == null) continue;
                    if (pilot.Id < 1 || pilot.Id >= activity.NextId || !ids.Add(pilot.Id) ||
                        string.IsNullOrEmpty(pilot.Name) || string.IsNullOrEmpty(pilot.Faction) ||
                        pilot.Hull < 0 || pilot.Hull > 100)
                        throw new JsonSerializationException("Invalid NPC activity pilot.");
                }
            }
            foreach (var entry in activity.Ambient)
            {
                var pilot = entry?.Pilot;
                if (pilot == null || pilot.Id < 1 || pilot.Id >= activity.NextId || !ids.Add(pilot.Id) ||
                    string.IsNullOrEmpty(pilot.Name) || string.IsNullOrEmpty(pilot.Faction) ||
                    string.IsNullOrEmpty(entry.Home) || string.IsNullOrEmpty(entry.Orbit) ||
                    !Enum.IsDefined(typeof(AmbientJob), entry.Job) || pilot.Hull < 0 || pilot.Hull > 100 ||
                    entry.Stay < 0)
                    throw new JsonSerializationException("Invalid ambient NPC activity pilot.");
            }
            return activity;
        }

        internal string Snapshot() => JsonConvert.SerializeObject(this, Formatting.Indented);

        internal bool ResolveOre(List<Route> routes)
        {
            bool changed = false;
            foreach (var group in Groups)
            {
                var candidates = routes.FindAll(r => r.Home == group.Home && r.Mine == group.Mine &&
                    r.Faction == group.Faction && r.Raiders == group.Raiders && r.Patrol == group.Patrol);
                if (group.OreKey == null)
                {
                    var match = candidates.Count == 1 ? candidates[0] :
                        group.OreItem >= 0 ? candidates.Find(r => r.OreItem == group.OreItem) : null;
                    if (match == null) continue;   // Don't guess between legacy routes.
                    group.LegacyReceipt = group.OreItem < 0
                        ? JsonConvert.SerializeObject(new[] { group.Home, group.Mine, group.Faction, group.Raiders })
                        : JsonConvert.SerializeObject(new object[] { group.Home, group.Mine, group.Faction, group.Raiders, group.Patrol, group.OreItem });
                    group.OreKey = match.OreKey;
                    changed = true;
                }
                group.OreItem = candidates.Find(r => r.OreKey == group.OreKey)?.OreItem ?? -2;
            }
            return changed;
        }

        internal static int GroupOrbit(Group group, Route route)
        {
            if (group.Job == Task.Departing)
                return group.TransitHop > 0 && group.TransitHop <= route.Outbound.Length
                    ? route.Outbound[group.TransitHop - 1] : route.HomeOrbit;
            if (group.Job == Task.Inbound && group.TransitHop > 0 && group.TransitHop <= route.Inbound.Length)
                return route.Inbound[group.TransitHop - 1];
            return group.Job == Task.Mining || group.Job == Task.Returning ? route.MineOrbit : route.HomeOrbit;
        }

        internal bool Step(Route route, Func<int, bool> liveInterception, Func<int, int> roll,
            Func<int, Pilot, Pilot, bool> patrolIntervenes = null, Action<Route, int, int> cargoLost = null)
        {
            var group = Groups.Find(g => g.Home == route.Home && g.Mine == route.Mine &&
                g.Faction == route.Faction && g.Raiders == route.Raiders && g.Patrol == route.Patrol && g.OreItem == route.OreItem);
            if (group == null)
            {
                if (NextId > TagLimit - FirstTag - 2 || roll(100) >= 25) return false;
                group = new Group { Home = route.Home, Mine = route.Mine, Faction = route.Faction, Raiders = route.Raiders, Patrol = route.Patrol, OreKey = route.OreKey, OreItem = route.OreItem };
                Recruit(group);
                Groups.Add(group);
                return true;
            }


            if (group.Job == Task.Returning && group.Interception && liveInterception(group.Raider.Tag)) group.EncounteredLive = true;
            switch (group.Job)
            {
                case Task.Departing:
                    if (++group.TransitHop <= route.Outbound.Length) break;
                    group.TransitHop = 0;
                    group.Job = Task.Mining;
                    break;
                case Task.Mining:
                    if (group.Miner.Hull > 0)
                    {
                        group.Ore = group.Patrol ? 0 : 5 + roll(11);
                        group.Interception = !string.IsNullOrEmpty(group.Raiders) && roll(100) < 30;
                        if (group.Interception && (group.Raider == null || group.Raider.Hull == 0))
                        {
                            if (NextId >= TagLimit - FirstTag) group.Interception = false;
                            else group.Raider = new Pilot(NextId++, group.Raiders);
                        }
                    }
                    group.Job = Task.Returning;
                    break;
                case Task.Returning:
                    int cargoAtRisk = group.Ore;
                    if (group.Interception && !group.EncounteredLive && group.Raider.Hull > 0 && group.Miner.Hull > 0 &&
                        patrolIntervenes?.Invoke(route.MineOrbit, group.Raider, group.Miner) != true)
                        ResolveInterception(group, roll);
                    if (group.Miner.Hull == 0 && cargoAtRisk > 0)
                    {
                        group.Ore = 0;
                        cargoLost?.Invoke(route, route.MineOrbit, cargoAtRisk);
                    }
                    group.Interception = group.EncounteredLive = false;
                    group.TransitHop = route.Inbound.Length > 0 ? 1 : 0;
                    group.Job = group.TransitHop > 0 ? Task.Inbound : Task.Arriving;
                    break;
                case Task.Inbound:
                    if (group.Miner.Hull == 0 && group.Ore > 0)
                    {
                        cargoLost?.Invoke(route, GroupOrbit(group, route), group.Ore);
                        group.Ore = 0;
                    }
                    if (++group.TransitHop <= route.Inbound.Length) break;
                    group.TransitHop = 0;
                    group.Job = Task.Arriving;
                    break;
                case Task.Arriving:
                    if (group.Miner.Hull == 0 && group.Ore > 0)
                    {
                        cargoLost?.Invoke(route, route.HomeOrbit, group.Ore);
                        group.Ore = 0;
                    }
                    group.Delivered += Math.Min(group.Ore, long.MaxValue - group.Delivered);
                    group.Ore = 0;
                    group.Job = Task.Recovering;
                    break;
                case Task.Recovering:
                    int needed = (group.Miner.Hull == 0 ? 1 : 0) + (group.Escort.Hull == 0 ? 1 : 0);
                    if (needed > 0 && (NextId > TagLimit - FirstTag - needed || roll(100) >= 25))
                        return false;
                    Recruit(group);
                    group.Job = Task.Departing;
                    break;
            }
            return true;
        }

        void Recruit(Group group)
        {
            if (group.Miner == null || group.Miner.Hull == 0) group.Miner = new Pilot(NextId++, group.Faction);
            if (group.Escort == null || group.Escort.Hull == 0) group.Escort = new Pilot(NextId++, group.Faction);
            group.Miner.Hull = Math.Min(100, group.Miner.Hull + 25);
            group.Escort.Hull = Math.Min(100, group.Escort.Hull + 25);
        }

        internal static bool PatrolIntercepts(Pilot raider, Pilot patrol, Func<int, int> roll)
        {
            if (raider == null || patrol == null || raider.Hull == 0 || patrol.Hull == 0 ||
                raider.Faction == patrol.Faction) return false;
            raider.Hull = Math.Max(0, raider.Hull - 20 - roll(26));
            patrol.Hull = Math.Max(0, patrol.Hull - 15 - roll(21));
            return raider.Hull == 0 || (patrol.Hull > 0 && roll(100) < 75);
        }

        void ResolveInterception(Group group, Func<int, int> roll)
        {
            if (group.Raider == null || group.Raider.Hull == 0 || group.Miner.Hull == 0) return;

            group.Raider.Hull = Math.Max(0, group.Raider.Hull - 20 - roll(61));
            if (group.Raider.Hull == 0) return;
            group.Escort.Hull = Math.Max(0, group.Escort.Hull - 15 - roll(36));
            if (group.Escort.Hull > 0) return;
            group.Miner.Hull = Math.Max(0, group.Miner.Hull - 25 - roll(51));
            if (group.Miner.Hull == 0) group.Ore = 0;
        }
    }
}
