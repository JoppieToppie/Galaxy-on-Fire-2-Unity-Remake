// Opt-in territorial warfare between configured NPC factions.
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Modding
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ModNpcFactionWar
    {
        public const string File = "npc-faction-war.json";
        // Also accept a staged config from older Mod Builder MCP versions that cannot write this root file.
        public const string StagedFile = "text/npc-faction-war.json";
        public static bool Enabled { get; private set; }
        public static bool BlockBattleRespawns { get; private set; }
        public static string BattleMusic { get; private set; }
        public static int PirateMoveMin { get; private set; } = 600;
        public static int PirateMoveMax { get; private set; } = 1200;
        public static int PirateEscapeSeconds { get; private set; } = 12;
        public static int PirateGuardCount { get; private set; } = 0;
        public static int PirateCapitalShip { get; private set; } = -1;
        public static int ShipsPerSide { get; private set; }
        public static int IntervalSeconds { get; private set; }
        public static int BattleSeconds { get; private set; }
        public static int FormationSeparationKm { get; private set; } = 48;
        public static int FormationSpacingKm { get; private set; } = 4;
        public static int FormationDistanceKm { get; private set; } = 85;
        public static int FormationCapitalOffsetKm { get; private set; } = 24;
        public const int DefaultDoubleSidedDamageThresholdPercent = 150;
        public const int MaxDoubleSidedDamageThresholdPercent = 10000;
        public static int DoubleSidedDamageThresholdPercent { get; private set; } = DefaultDoubleSidedDamageThresholdPercent;
        public static bool DynamicFrontlines { get; private set; } = true;
        public static bool GateOnlyFrontlines { get; private set; }
        public static bool StrategicPrioritization { get; private set; } = true;
        public static int ConsolidationPriorityPercent { get; private set; } = 90;
        public static int ChokepointPriorityPercent { get; private set; } = 300;
        public static bool LogisticalAdvantage { get; private set; } = true;
        public static int LogisticsMaxPercent { get; private set; } = 30;
        public static int LogisticsSupplyHops { get; private set; } = 3;

        public sealed class LootRule
        {
            public string item;
            public int amount, chancePercent = 100, minReputation = -100, minPriorVictories;
            public int reputationChanceBonusPercent, victoryChanceBonusPercent, victoryChanceCapPercent = 100;
            public bool? scaleQuantity;

            public bool Eligible(int reputation, int priorVictories) =>
                reputation >= minReputation && priorVictories >= minPriorVictories;

            public int Chance(int reputation, int priorVictories) =>
                Mathf.Clamp(chancePercent + Mathf.Clamp(reputation, 0, 100) * reputationChanceBonusPercent / 100 +
                    (int)System.Math.Min(victoryChanceCapPercent, (long)System.Math.Max(0, priorVictories) * victoryChanceBonusPercent), 0, 100);
        }

        public sealed class RewardSettings
        {
            public long credits;
            public string distribution = "legacy";
            public int reputationBonusPercent, participationBonusPercent, participationBonusCapPercent = 100;
            public bool scaleLoot;

            public int BonusPercent(int reputation, int previousWins) =>
                Mathf.Clamp(reputation, 0, 100) * reputationBonusPercent / 100 +
                (int)System.Math.Min(participationBonusCapPercent, (long)System.Math.Max(0, previousWins) * participationBonusPercent);

            public long Scale(long amount, int bonus) => amount * (100L + bonus) / 100L;
            public List<LootRule> loot = new List<LootRule>();
        }

        static RewardSettings defaultReward = new RewardSettings { credits = 100000 };
        static readonly Dictionary<int, RewardSettings> factionRewards = new Dictionary<int, RewardSettings>();
        public static RewardSettings RewardFor(int race) =>
            factionRewards.TryGetValue(race, out var reward) ? reward : defaultReward;

        static readonly Dictionary<int, HashSet<int>> opponents = new Dictionary<int, HashSet<int>>();
        static readonly Dictionary<int, (int chance, List<(int hull, int weight)> pool)> battleships = new Dictionary<int, (int, List<(int, int)>)>();
        public static bool ValidRace(int race) => (race >= 0 && race <= 10) || ModRaces.Get(race) != null;
        public static bool Participates(int race) => opponents.ContainsKey(race);
        public static bool AtWar(int a, int b) => opponents.TryGetValue(a, out var enemies) && enemies.Contains(b);
        public static IEnumerable<int> Opponents(int race) => opponents.TryGetValue(race, out var enemies) ? (IEnumerable<int>)enemies : System.Array.Empty<int>();
        static void Pair(int a, int b)
        {
            if (!opponents.TryGetValue(a, out var aa)) opponents[a] = aa = new HashSet<int>();
            if (!opponents.TryGetValue(b, out var bb)) opponents[b] = bb = new HashSet<int>();
            aa.Add(b); bb.Add(a);
        }
        // 0 = absent, 1/2 = native Terran/Vossk NPC type, 3+ = explicit ship index + 3.
        public static int RollBattleship(int race)
        {
            if (!battleships.TryGetValue(race, out var config) || config.pool.Count == 0 || Random.Range(0, 100) >= config.chance) return 0;
            int total = 0;
            foreach (var entry in config.pool) total += entry.weight;
            int roll = Random.Range(0, total);
            foreach (var entry in config.pool) { roll -= entry.weight; if (roll < 0) return entry.hull; }
            return 0;
        }
        static int RaceRef(string reference, ModInfo mod)
        {
            if (!ModRaces.TryResolve(reference, mod, out int race) || !ValidRace(race))
                throw new ModJsonException($"{File}: unknown faction {reference}.");
            return race;
        }
        static System.Action ReadFleetRules(JObject options, ModInfo mod, Database db)
        {
            System.Action apply = () => { };
            if (ModJson.Get(options, "warPairs") is JToken token)
            {
                if (!(token is JArray list) || list.Count > 1024) throw new ModJsonException($"{File}: warPairs must be an array (max 1024).");
                var parsed = new List<(int a, int b)>();
                foreach (var entry in list)
                {
                    if (!(entry is JArray pair) || pair.Count != 2) throw new ModJsonException($"{File}: each war pair requires two factions.");
                    int a = RaceRef(pair[0].ToString(), mod), b = RaceRef(pair[1].ToString(), mod);
                    if (a == b) throw new ModJsonException($"{File}: a faction cannot fight itself.");
                    parsed.Add((a,b));
                }
                bool clear = !ModJson.Bool(options, "includeDefaultWars", true, File);
                apply += () =>
                {
                    if (clear) opponents.Clear();
                    foreach (var pair in parsed) Pair(pair.a, pair.b);
                };
            }
            if (ModJson.Get(options, "battleships") is JToken fleets)
            {
                if (!(fleets is JObject map)) throw new ModJsonException($"{File}: battleships must be an object keyed by faction.");
                var parsed = new Dictionary<int, (int chance, List<(int hull, int weight)> pool)>();
                foreach (var prop in map.Properties())
                {
                    int race = RaceRef(prop.Name, mod);
                    if (!(prop.Value is JObject row) || !(row["hulls"] is JArray hulls) || hulls.Count > 64)
                        throw new ModJsonException($"{File}: battleship faction requires a hulls array (max 64).");
                    int chance = Mathf.Clamp(ModJson.Int(row, "chancePercent", 80, File), 0, 100);
                    var pool = new List<(int hull, int weight)>();
                    foreach (var h in hulls)
                    {
                        string key = h is JObject o ? ModJson.Str(o, "ship") : h.ToString();
                        int weight = h is JObject w ? Mathf.Clamp(ModJson.Int(w, "weight", 1, File), 1, 1000) : 1;
                        int hull;
                        if (key == "native_terran") hull = 1;
                        else if (key == "native_vossk") hull = 2;
                        else if (!string.IsNullOrEmpty(key) && (ModContent.TryResolveShip(key, out int ship) || ModContent.TryResolveShip(mod.Id + ":" + key, out ship)) && db.Ship(ship) != null && ship >= 0 && ship <= int.MaxValue - 3) hull = ship + 3;
                        else throw new ModJsonException($"{File}: unknown battleship hull {key}.");
                        pool.Add((hull, weight));
                    }
                    parsed[race] = (chance, pool);
                }
                apply += () => { foreach (var entry in parsed) battleships[entry.Key] = entry.Value; };
            }
            return apply;
        }

        // Default protected hubs. Additional core systems can be listed by active mods.
        static readonly HashSet<int> DefaultCores = new HashSet<int> { 3, 6, 9, 15, 25, 26 };
        static readonly HashSet<int> ExtraCores = new HashSet<int>();
        static readonly HashSet<int> UnprotectedDefaultCores = new HashSet<int>();
        static readonly HashSet<int> ExplicitFrontlines = new HashSet<int>();
        static readonly HashSet<int> StrategicSystems = new HashSet<int>();
        static readonly HashSet<int> ExcludedSystems = new HashSet<int>();
        public static bool IsStrategicSystem(SystemData system) => system != null && StrategicSystems.Contains(system.index);
        public static bool IsExplicitFrontline(SystemData system) => system != null && ExplicitFrontlines.Contains(system.index);
        public static bool IsWarOrbit(int orbit) => orbit >= 0 && orbit < 100000;
        public static bool CanContest(SystemData system) => system != null && Participates(system.raceId) &&
            system.securityLevel < 3 && !ExtraCores.Contains(system.index) && !ExcludedSystems.Contains(system.index) &&
            (!DefaultCores.Contains(system.index) || UnprotectedDefaultCores.Contains(system.index) || IsExplicitFrontline(system));

        internal static void Apply(Database db)
        {
            Enabled = false;
            BlockBattleRespawns = false;
            BattleMusic = null;
            defaultReward = new RewardSettings { credits = 100000 };
            factionRewards.Clear();
            opponents.Clear(); Pair(0, 1); Pair(2, 3);
            battleships.Clear();
            PirateMoveMin = 600; PirateMoveMax = 1200; PirateEscapeSeconds = 12; PirateGuardCount = 0; PirateCapitalShip = -1;
            ShipsPerSide = 12;
            IntervalSeconds = 1200;
            BattleSeconds = 480;
            FormationSeparationKm = 48; FormationSpacingKm = 4; FormationDistanceKm = 85; FormationCapitalOffsetKm = 24;
            DoubleSidedDamageThresholdPercent = DefaultDoubleSidedDamageThresholdPercent;
            DynamicFrontlines = true;
            GateOnlyFrontlines = false;
            StrategicPrioritization = LogisticalAdvantage = true;
            ConsolidationPriorityPercent = 90;
            ChokepointPriorityPercent = 300;
            LogisticsMaxPercent = 30; LogisticsSupplyHops = 3;
            UnprotectedDefaultCores.Clear();
            ExtraCores.Clear();
            ExplicitFrontlines.Clear();
            StrategicSystems.Clear();
            ExcludedSystems.Clear();
            foreach (var mod in ModManager.Active)
            {
                try
                {
                    var value = ModJson.Read(mod.Source, mod.Source.Exists(File) ? File : StagedFile);
                    if (value == null) continue;
                    if (!(value is JObject options)) throw new ModJsonException($"{File} must contain an object.");
                    int nextPirateMoveMin = Mathf.Clamp(ModJson.Int(options, "pirateMoveMin", PirateMoveMin, File), 60, 3600);
                    int nextPirateMoveMax = Mathf.Clamp(ModJson.Int(options, "pirateMoveMax", PirateMoveMax, File), nextPirateMoveMin, 7200);
                    int nextPirateEscapeSeconds = Mathf.Clamp(ModJson.Int(options, "pirateEscapeSeconds", PirateEscapeSeconds, File), 3, 120);
                    int nextPirateGuardCount = Mathf.Clamp(ModJson.Int(options, "pirateGuardCount", PirateGuardCount, File), 0, 24);
                    int nextPirateCapitalShip = ModJson.Int(options, "pirateCapitalShip", PirateCapitalShip, File);
                    bool enabled = ModJson.Bool(options, "enabled", false, File);
                    bool blockRespawns = ModJson.Bool(options, "blockBattleRespawns", BlockBattleRespawns, File);
                    string music = BattleMusic;
                    if (ModJson.Get(options, "battleMusic") is JToken track)
                    {
                        if (track.Type != JTokenType.String || ((string)track).Length > 128)
                            throw new ModJsonException($"{File}: battleMusic must be a track name (max 128 characters).");
                        music = ((string)track).Trim();
                    }
                    int ships = Mathf.Clamp(ModJson.Int(options, "shipsPerSide", ShipsPerSide, File), 4, NpcFactionWar.MaxShipsPerSide);
                    int interval = Mathf.Clamp(ModJson.Int(options, "intervalSeconds", IntervalSeconds, File), 60, 86400);
                    int duration = Mathf.Clamp(ModJson.Int(options, "battleSeconds", BattleSeconds, File), 60, 3600);
                    int doubleSidedThreshold = Mathf.Clamp(ModJson.Int(options, "doubleSidedDamageThresholdPercent", DoubleSidedDamageThresholdPercent, File), 0, MaxDoubleSidedDamageThresholdPercent);
                    bool dynamicFrontlines = ModJson.Bool(options, "dynamicFrontlines", DynamicFrontlines, File);
                    bool gateOnlyFrontlines = ModJson.Bool(options, "gateOnlyFrontlines", GateOnlyFrontlines, File);
                    bool strategic = ModJson.Bool(options, "strategicPrioritization", StrategicPrioritization, File);
                    int consolidation = Mathf.Clamp(ModJson.Int(options, "consolidationPriorityPercent", ConsolidationPriorityPercent, File), 0, 100);
                    int chokepoints = Mathf.Clamp(ModJson.Int(options, "chokepointPriorityPercent", ChokepointPriorityPercent, File), 0, 1000);
                    bool logistics = ModJson.Bool(options, "logisticalAdvantage", LogisticalAdvantage, File);
                    int logisticsMax = Mathf.Clamp(ModJson.Int(options, "logisticsMaxPercent", LogisticsMaxPercent, File), 0, 50);
                    int logisticsHops = Mathf.Clamp(ModJson.Int(options, "logisticsSupplyHops", LogisticsSupplyHops, File), 1, 8);
                    var unprotected = ReadSystems(options, "unprotectedDefaultCores", mod.Id);
                    var cores = ReadSystems(options, "coreSystems", mod.Id);
                    var frontlines = ReadSystems(options, "frontlineSystems", mod.Id);
                    var strategicSystems = ReadSystems(options, "strategicSystems", mod.Id);
                    var excluded = ReadSystems(options, "excludedSystems", mod.Id);
                    int nextFormationSeparationKm = Mathf.Clamp(ModJson.Int(options, "formationSeparationKm", FormationSeparationKm, File), 20, 120);
                    int nextFormationSpacingKm = Mathf.Clamp(ModJson.Int(options, "formationSpacingKm", FormationSpacingKm, File), 2, 12);
                    int nextFormationDistanceKm = Mathf.Clamp(ModJson.Int(options, "formationDistanceKm", FormationDistanceKm, File), 40, 180);
                    int nextFormationCapitalOffsetKm = Mathf.Clamp(ModJson.Int(options, "formationCapitalOffsetKm", FormationCapitalOffsetKm, File), 12, 80);
                    var applyFleet = enabled ? ReadFleetRules(options, mod, db) : null;
                    ReadRewards(options, mod);
                    applyFleet?.Invoke();
                    PirateMoveMin = nextPirateMoveMin;
                    PirateMoveMax = nextPirateMoveMax;
                    PirateEscapeSeconds = nextPirateEscapeSeconds;
                    PirateGuardCount = nextPirateGuardCount;
                    PirateCapitalShip = nextPirateCapitalShip;
                    UnprotectedDefaultCores.UnionWith(unprotected);
                    ExtraCores.UnionWith(cores);
                    ExplicitFrontlines.UnionWith(frontlines);
                    StrategicSystems.UnionWith(strategicSystems);
                    ExcludedSystems.UnionWith(excluded);
                    DynamicFrontlines = dynamicFrontlines;
                    GateOnlyFrontlines = gateOnlyFrontlines;
                    StrategicPrioritization = strategic; LogisticalAdvantage = logistics;
                    ConsolidationPriorityPercent = consolidation;
                    ChokepointPriorityPercent = chokepoints;
                    LogisticsMaxPercent = logisticsMax; LogisticsSupplyHops = logisticsHops;
                    Enabled |= enabled;
                    if (enabled) { BlockBattleRespawns = blockRespawns; BattleMusic = music; }
                    ShipsPerSide = ships;
                    IntervalSeconds = interval;
                    BattleSeconds = duration;
                    FormationSeparationKm = nextFormationSeparationKm;
                    FormationSpacingKm = nextFormationSpacingKm;
                    FormationDistanceKm = nextFormationDistanceKm;
                    FormationCapitalOffsetKm = nextFormationCapitalOffsetKm;
                    DoubleSidedDamageThresholdPercent = doubleSidedThreshold;
                }
                catch (ModJsonException e) { Debug.LogWarning($"[{mod.Id}] {e.Message}"); }
            }
        }

        // Numeric race IDs 0..3 refer to the existing NPC warfare factions. Faction entries override
        // the default credit pool and/or the complete loot list; omission inherits the default.
        static void ReadRewards(JObject options, ModInfo mod)
        {
            var token = ModJson.Get(options, "rewards");
            if (token == null) return;
            if (!(token is JObject root)) throw new ModJsonException($"{File}: rewards must be an object.");
            var nextDefault = root["default"] == null ? defaultReward : ReadReward(root["default"], defaultReward, mod.Id);
            var parsed = new Dictionary<int, RewardSettings>(factionRewards);
            foreach (var prop in root.Properties())
            {
                if (prop.Name == "default") continue;
                int race = RaceRef(prop.Name, mod);
                parsed[race] = ReadReward(prop.Value, parsed.TryGetValue(race, out var previous) ? previous : nextDefault, mod.Id);
            }
            defaultReward = nextDefault;
            foreach (var entry in parsed) factionRewards[entry.Key] = entry.Value;
        }

        static RewardSettings ReadReward(JToken token, RewardSettings fallback, string modId)
        {
            if (!(token is JObject obj)) throw new ModJsonException($"{File}: reward must be an object.");
            var reward = new RewardSettings
            {
                credits = Mathf.Clamp(ModJson.Int(obj, "credits", (int)fallback.credits, File), 0, int.MaxValue),
                distribution = ModJson.Str(obj, "distribution", fallback.distribution).ToLowerInvariant(),
                reputationBonusPercent = Mathf.Clamp(ModJson.Int(obj, "reputationBonusPercent", fallback.reputationBonusPercent, File), 0, 1000),
                participationBonusPercent = Mathf.Clamp(ModJson.Int(obj, "participationBonusPercent", fallback.participationBonusPercent, File), 0, 1000),
                participationBonusCapPercent = Mathf.Clamp(ModJson.Int(obj, "participationBonusCapPercent", fallback.participationBonusCapPercent, File), 0, 1000),
                scaleLoot = ModJson.Bool(obj, "scaleLoot", fallback.scaleLoot, File),
                loot = new List<LootRule>(fallback.loot)
            };
            if (reward.distribution != "legacy" && reward.distribution != "split" && reward.distribution != "flat")
                throw new ModJsonException($"{File}: distribution must be legacy, split or flat.");
            if (ModJson.Get(obj, "loot") == null) return reward;
            if (!(obj["loot"] is JArray entries) || entries.Count > 32)
                throw new ModJsonException($"{File}: reward loot must be an array of at most 32 entries.");
            reward.loot.Clear();
            foreach (var entry in entries)
            {
                if (!(entry is JObject row)) throw new ModJsonException($"{File}: invalid reward loot entry.");
                string key = row["item"]?.ToString();
                int amount = ModJson.Int(row, "amount", 1, File);
                if (string.IsNullOrEmpty(key) || amount < 1 || amount > 10000 ||
                    (!ModContent.TryResolveItem(key, out int item) &&
                     !ModContent.TryResolveItem(modId + ":" + key, out item)))
                    throw new ModJsonException($"{File}: unknown or invalid reward item {key}.");
                reward.loot.Add(new LootRule
                {
                    item = ModContent.ItemKey(item) ?? item.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    amount = amount,
                    chancePercent = Mathf.Clamp(ModJson.Int(row, "chancePercent", 100, File), 0, 100),
                    minReputation = Mathf.Clamp(ModJson.Int(row, "minReputation", -100, File), -100, 100),
                    minPriorVictories = Mathf.Clamp(ModJson.Int(row, "minPriorVictories", 0, File), 0, int.MaxValue),
                    reputationChanceBonusPercent = Mathf.Clamp(ModJson.Int(row, "reputationChanceBonusPercent", 0, File), 0, 100),
                    victoryChanceBonusPercent = Mathf.Clamp(ModJson.Int(row, "victoryChanceBonusPercent", 0, File), 0, 100),
                    victoryChanceCapPercent = Mathf.Clamp(ModJson.Int(row, "victoryChanceCapPercent", 100, File), 0, 100),
                    scaleQuantity = ModJson.Get(row, "scaleQuantity") == null ? (bool?)null : ModJson.Bool(row, "scaleQuantity", false, File)
                });
            }
            return reward;
        }

        static HashSet<int> ReadSystems(JObject options, string field, string modId)
        {
            var result = new HashSet<int>();
            var list = ModJson.Get(options, field);
            if (list == null) return result;
            if (!(list is JArray entries))
                throw new ModJsonException($"{File}: {field} must be an array of system IDs or keys.");
            foreach (var entry in entries)
            {
                if (entry.Type != JTokenType.Integer && entry.Type != JTokenType.String)
                {
                    Debug.LogWarning($"[{modId}] {File}: {field}: skipping invalid system {entry}.");
                    continue;
                }
                string key = entry.Type == JTokenType.Integer ? entry.ToString() : (string)entry;
                if (!string.IsNullOrEmpty(key) && (ModWorld.TryResolveSystem(key, out int id) ||
                    (!key.Contains(":") && ModWorld.TryResolveSystem(modId + ":" + key, out id))))
                    result.Add(id);
                else Debug.LogWarning($"[{modId}] {File}: {field}: unknown system {key}.");
            }
            return result;
        }
    }
}
