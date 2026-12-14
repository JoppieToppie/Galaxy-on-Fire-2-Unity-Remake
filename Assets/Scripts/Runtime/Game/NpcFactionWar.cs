// NpcFactionWar.cs
using System;
using System.Collections.Generic;
using System.Globalization;
using GoF2Remake.Flight;
using GoF2Remake.Modding;
using UnityEngine;

namespace GoF2Remake.Data
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NpcFactionWar
    {
        public const int FirstTag = 0x20000000;
        public const int MaxShipsPerSide = 100;
        // Keep the original reserved event-tag namespace while allowing 200 distinct fleet slots.
        const int SlotsPerBattle = 256;
        const int LastBattleId = 0x1ffffe;
        public static Campaign NetworkCampaign { get; private set; }
        // The local campaign lives in the individual save, not the server's profile ledger.
        public const string LocalRewardAccount = "profile:local-pilot";
        public static bool LocalVictoryRewardsEnabled => true;
        static string localJson;
        static Campaign local;
        public static Campaign LocalCampaign
        {
            get
            {
                if (local == null || localJson != Session.NpcFactionWarJson)
                {
                    localJson = Session.NpcFactionWarJson;
                    local = Campaign.Read(localJson);
                }
                return local;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            local = NetworkCampaign = null;
            localJson = null;
        }

        public static void ResetLocal() { local = null; localJson = null; }

        public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        public static long StatusNow => NetSession.Active ? (long)NetSession.UtcSeconds : Now;
        public static void SetNetworkCampaign(Campaign campaign) => NetworkCampaign = campaign;
        public static void SaveLocal() => Session.NpcFactionWarJson = localJson = LocalCampaign.Snapshot();

        // Claim only on a real station arrival. Credits and cargo share the same local save as the entitlement.
        public static void ClaimLocalVictoryRewards(Database db, int orbit)
        {
            if (NetSession.Active || !ModNpcFactionWar.Enabled || db == null) return;
            var campaign = LocalCampaign;
            bool changed = false;
            foreach (var reward in campaign.RewardsAt(LocalRewardAccount, orbit))
            {
                if (Session.FactionWarRewardReceipts.Contains(reward.id))
                {
                    campaign.RemoveReward(reward);
                    changed = true;
                    continue;
                }
                var loot = new Dictionary<int, int>();
                long quantity = 0;
                bool valid = true;
                foreach (var row in reward.loot ?? new List<RewardItem>())
                {
                    if (row == null || row.amount <= 0 || !ModContent.TryResolveItem(row.item, out int item) ||
                        ModContent.IsMissingItem(item) || db.Item(item) == null) { valid = false; break; }
                    loot.TryGetValue(item, out int have);
                    if ((long)have + row.amount + Shop.CargoOf(item) > int.MaxValue) { valid = false; break; }
                    loot[item] = have + row.amount;
                    quantity += row.amount;
                }
                if (!valid || quantity > Math.Max(0, Shop.FreeCargo(db)))
                {
                    Debug.Log($"NPC faction war: local reward at {orbit} awaits valid loot and cargo room.");
                    continue;
                }
                foreach (var row in loot) Shop.AddToCargo(row.Key, row.Value);
                Session.AddCredits(reward.credits);
                Session.FactionWarRewardReceipts.Add(reward.id);
                campaign.RemoveReward(reward);
                changed = true;
                SaveLocal();
                Debug.Log($"NPC faction war: local victory reward claimed at {orbit}: {reward.credits} credits.");
                ModScripts.Raise("npcFactionWarRewardClaimed", orbit, reward.race, reward.credits);
            }
            if (changed) SaveLocal();
        }

        static Campaign Visible => !ModNpcFactionWar.Enabled ? null : NetSession.Active ? NetworkCampaign : LocalCampaign;
        public static int OrbitOwner(SystemData system, int station) => Visible?.OrbitOwner(system, station) ?? system?.raceId ?? -1;
        public static int SystemOwner(SystemData system) => Visible?.SystemOwner(system) ?? system?.raceId ?? -1;
        public static bool HasCapturedOrbit(SystemData system, int orbit) =>
            ModNpcFactionWar.Enabled && system != null && OrbitOwner(system, orbit) != system.raceId;
        public static bool IsFrontline(Database db, SystemData system) => Visible?.IsFrontline(db, system) == true;
        public static bool TryGetBattleStatus(int system, int orbit, out BattleStatus status)
        {
            status = default;
            return Visible?.TryGetStatus(system, orbit, StatusNow, out status) == true;
        }

        // A compact server snapshot for the map. A negative pausedSeconds means the deadline is running.
        [Serializable]
        public struct BattleStatus
        {
            public int id, orbit, system, defender, attacker, shipsPerSide, defendersLost, attackersLost, defenderHull, attackerHull;
            public int defenderSupply, attackerSupply;
            public long expires, pausedSeconds;
            public bool Paused => pausedSeconds >= 0;
            public int DefendersAlive => shipsPerSide - defendersLost;
            public int AttackersAlive => shipsPerSide - attackersLost;
            public long Remaining(long now) => Paused ? pausedSeconds : Math.Max(0L, expires - now);
        }

        public static bool IsWarTag(int tag) => tag >= FirstTag && tag < FirstTag + SlotsPerBattle * LastBattleId;
        // Every attachment shares the reserved final slot of its engagement, never a casualty slot.
        public static bool IsAuxiliaryTag(int tag) => IsWarTag(tag) && (tag - FirstTag) % SlotsPerBattle == SlotsPerBattle - 1;
        public static int AuxiliaryTag(int tag) => IsWarTag(tag) ? tag - (tag - FirstTag) % SlotsPerBattle + SlotsPerBattle - 1 : tag;

        // Preserve the winning-side contribution requirement, but never reward a pilot who substantially
        // damaged both fleets. Zero disables only this exclusion; the normal participation rule remains.
        public static bool QualifiesForCapture(int winningContributions, int losingContributions,
            double damageAgainstDefenders, double damageAgainstAttackers,
            int thresholdPercent = ModNpcFactionWar.DefaultDoubleSidedDamageThresholdPercent)
        {
            double threshold = thresholdPercent / 100d;
            // A tiny tolerance corrects summation at the exact configured threshold.
            return winningContributions > losingContributions &&
                (thresholdPercent <= 0 || !(damageAgainstDefenders >= threshold - 1e-9d &&
                                            damageAgainstAttackers >= threshold - 1e-9d));
        }

        public readonly struct Battle
        {
            public readonly int id, orbit, system, defender, attacker, shipsPerSide, defenderHull, attackerHull, defenderSupply, attackerSupply;
            public readonly long expires;

            public Battle(int id, int orbit, int system, int defender, int attacker, int shipsPerSide, long expires, int defenderHull = 0, int attackerHull = 0, int defenderSupply = 100, int attackerSupply = 100)
            {
                this.id = id;
                this.orbit = orbit;
                this.system = system;
                this.defender = defender;
                this.attacker = attacker;
                this.shipsPerSide = shipsPerSide;
                this.expires = expires;
                this.defenderHull = defenderHull; this.attackerHull = attackerHull;
                this.defenderSupply = defenderSupply <= 0 ? 100 : Math.Clamp(defenderSupply, 50, 150);
                this.attackerSupply = attackerSupply <= 0 ? 100 : Math.Clamp(attackerSupply, 50, 150);
            }

            public float EquipmentFactor(bool defender) => 1f + ((defender ? defenderSupply : attackerSupply) - 100) / 200f;

            public int Tag(int slot) => FirstTag + (id - 1) * SlotsPerBattle + slot;
            public int Slot(int tag) => tag - Tag(0);
            public bool OwnsTag(int tag) => Slot(tag) >= 0 && Slot(tag) < SlotsPerBattle;
            public bool IsRosterTag(int tag) => Slot(tag) >= 0 && Slot(tag) < 2 * shipsPerSide;
        }

        [Serializable]
        sealed class HeldOrbit
        {
            public string orbit, raceKey;
            public int race;
        }

        [Serializable]
        public sealed class RewardItem
        {
            public string item;
            public int amount;
        }

        [Serializable]
        public sealed class VictoryReward
        {
            public string id, account, orbitKey, raceKey;
            public int race;
            public long credits;
            public List<RewardItem> loot = new List<RewardItem>();
        }

        [Serializable]
        sealed class Participation
        {
            public string account, raceKey;
            public int race, count;
        }

        [Serializable]
        sealed class WarSave
        {
            public List<HeldOrbit> held = new List<HeldOrbit>();
            public long nextBattle;
            public List<BattleStatus> active;
            public List<VictoryReward> rewards;
            public List<Participation> participation;
        }

        sealed class Engagement
        {
            public Battle battle;
            public readonly HashSet<int> casualties = new HashSet<int>();
            public int defendersLost, attackersLost;
            public long pausedSeconds = -1;
            public int localAgainstDefenders, localAgainstAttackers, localAttackerReputation, localDefenderReputation;
            public double localHullAgainstDefenders, localHullAgainstAttackers;
            public readonly Dictionary<int, float> localRecentHits = new Dictionary<int, float>();

            public BattleStatus Status => new BattleStatus
            {
                id = battle.id, orbit = battle.orbit, system = battle.system, defender = battle.defender,
                attacker = battle.attacker, shipsPerSide = battle.shipsPerSide, expires = battle.expires,
                defendersLost = defendersLost, attackersLost = attackersLost, pausedSeconds = pausedSeconds,
                defenderHull = battle.defenderHull, attackerHull = battle.attackerHull,
                defenderSupply = battle.defenderSupply, attackerSupply = battle.attackerSupply
            };
        }

        public sealed class Campaign
        {
            readonly Dictionary<string, int> held = new Dictionary<string, int>(StringComparer.Ordinal);
            // Keep unresolved stable keys on disk when a content mod is temporarily absent.
            readonly List<HeldOrbit> dormantHeld = new List<HeldOrbit>();
            readonly List<VictoryReward> dormantRewards = new List<VictoryReward>();
            readonly List<Participation> dormantParticipation = new List<Participation>();
            readonly Dictionary<int, Engagement> battles = new Dictionary<int, Engagement>();
            readonly List<VictoryReward> rewards = new List<VictoryReward>();
            readonly Dictionary<(string account, int race), int> participation = new Dictionary<(string account, int race), int>();
            int nextBattleId;

            public int RecordParticipation(string account, int race)
            {
                var key = (account, race);
                participation.TryGetValue(key, out int previous);
                participation[key] = previous == int.MaxValue ? previous : previous + 1;
                return previous;
            }

            public void ReplaceOrbitRewards(int orbit, IEnumerable<VictoryReward> pending)
            {
                string key = Key(orbit);
                rewards.RemoveAll(r => r.orbitKey == key);
                dormantRewards.RemoveAll(r => r.orbitKey == key);
                AddOrbitRewards(orbit, pending);
            }

            // Defensive wins must not erase previously earned, unclaimed rewards.
            public void AddOrbitRewards(int orbit, IEnumerable<VictoryReward> pending)
            {
                string key = Key(orbit);
                foreach (var reward in pending)
                {
                    reward.orbitKey = key;
                    rewards.Add(reward);
                }
            }

            internal List<VictoryReward> RewardsAt(string account, int orbit) =>
                rewards.FindAll(r => r.account == account && r.orbitKey == Key(orbit));

            public VictoryReward RewardAt(string account, int orbit) =>
                string.IsNullOrEmpty(account) ? null :
                rewards.Find(r => r.account == account && r.orbitKey == Key(orbit));

            public void RemoveReward(VictoryReward reward) => rewards.Remove(reward);

            public static long CreditShare(long pool, int count, int position) =>
                count <= 0 || position < 0 || position >= count ? 0 :
                Math.Max(0L, pool) / count + (position < Math.Max(0L, pool) % count ? 1L : 0L);
            long nextBattle;

            static string Key(int orbit) => ModWorld.StationKey(orbit) ?? orbit.ToString(CultureInfo.InvariantCulture);
            static bool Major(int race) => ModNpcFactionWar.ValidRace(race);
            static string RaceKey(int race) => ModRaces.Get(race)?.key;
            static int SavedRace(string key, int race) => string.IsNullOrEmpty(key) ? race : ModRaces.TryResolve(key, null, out int resolved) ? resolved : -1;

            public static Campaign Read(string json)
            {
                var campaign = new Campaign();
                if (string.IsNullOrEmpty(json)) return campaign;
                try
                {
                    var saved = JsonUtility.FromJson<WarSave>(json);
                    if (saved == null) return campaign;
                    campaign.nextBattle = saved.nextBattle;
                    if (saved.held != null)
                        foreach (var entry in saved.held)
                            if (entry != null && !string.IsNullOrEmpty(entry.orbit))
                            {
                                int race = SavedRace(entry.raceKey, entry.race);
                                if (Major(race)) campaign.held[entry.orbit] = race;
                                else if (!string.IsNullOrEmpty(entry.raceKey)) campaign.dormantHeld.Add(entry);
                            }
                    if (saved.rewards != null)
                        foreach (var reward in saved.rewards)
                            if (reward != null && !string.IsNullOrEmpty(reward.id) &&
                                !string.IsNullOrEmpty(reward.account) && reward.account.StartsWith("profile:", StringComparison.Ordinal) &&
                                !string.IsNullOrEmpty(reward.orbitKey) && reward.credits >= 0)
                            {
                                int race = SavedRace(reward.raceKey, reward.race);
                                if (Major(race)) { reward.race = race; campaign.rewards.Add(reward); }
                                else if (!string.IsNullOrEmpty(reward.raceKey)) campaign.dormantRewards.Add(reward);
                            }
                    if (saved.participation != null)
                        foreach (var entry in saved.participation)
                            if (entry != null && entry.account != null && entry.account.StartsWith("profile:", StringComparison.Ordinal) && entry.count > 0)
                            {
                                int race = SavedRace(entry.raceKey, entry.race);
                                if (Major(race)) campaign.participation[(entry.account, race)] = entry.count;
                                else if (!string.IsNullOrEmpty(entry.raceKey)) campaign.dormantParticipation.Add(entry);
                            }
                    // Active entries are sent to clients only, not written to the profile save.
                    if (saved.active != null)
                        foreach (var entry in saved.active)
                        {
                            if (entry.id <= 0 || entry.id > LastBattleId || entry.system < 0 || !ModNpcFactionWar.IsWarOrbit(entry.orbit) ||
                                !Major(entry.defender) || !Major(entry.attacker) || entry.shipsPerSide < 4 || entry.shipsPerSide > MaxShipsPerSide ||
                                entry.defendersLost < 0 || entry.defendersLost >= entry.shipsPerSide ||
                                entry.attackersLost < 0 || entry.attackersLost >= entry.shipsPerSide) continue;
                            var battle = new Battle(entry.id, entry.orbit, entry.system, entry.defender, entry.attacker, entry.shipsPerSide, entry.expires, entry.defenderHull, entry.attackerHull, entry.defenderSupply, entry.attackerSupply);
                            campaign.battles[entry.system] = new Engagement { battle = battle, pausedSeconds = entry.pausedSeconds,
                                defendersLost = entry.defendersLost, attackersLost = entry.attackersLost };
                            campaign.nextBattleId = Math.Max(campaign.nextBattleId, entry.id);
                        }
                }
                catch (ArgumentException e) { Debug.LogWarning($"NPC faction war save could not be read: {e.Message}"); }
                return campaign;
            }

            public string Snapshot(bool includeActive = false)
            {
                var saved = new WarSave { nextBattle = nextBattle };
                foreach (var entry in held) saved.held.Add(new HeldOrbit { orbit = entry.Key, race = entry.Value, raceKey = RaceKey(entry.Value) });
                if (!includeActive) saved.held.AddRange(dormantHeld);
                // Never broadcast private reward entitlements in the public map snapshot.
                if (!includeActive)
                {
                    saved.rewards = rewards.FindAll(r => r.account.StartsWith("profile:", StringComparison.Ordinal));
                    foreach (var reward in saved.rewards) reward.raceKey = RaceKey(reward.race);
                    saved.rewards.AddRange(dormantRewards);
                }
                if (!includeActive)
                {
                    saved.participation = new List<Participation>();
                    foreach (var entry in participation)
                        if (entry.Key.account.StartsWith("profile:", StringComparison.Ordinal))
                            saved.participation.Add(new Participation { account = entry.Key.account, race = entry.Key.race, raceKey = RaceKey(entry.Key.race), count = entry.Value });
                    saved.participation.AddRange(dormantParticipation);
                }
                if (includeActive)
                {
                    saved.active = new List<BattleStatus>(battles.Count);
                    foreach (var entry in battles.Values) saved.active.Add(entry.Status);
                }
                return JsonUtility.ToJson(saved);
            }

            public bool TryGetStatus(int system, int orbit, long now, out BattleStatus status)
            {
                status = default;
                if (!battles.TryGetValue(system, out var active) || (orbit >= 0 && active.battle.orbit != orbit) ||
                    active.battle.expires < now) return false;
                status = active.Status;
                return true;
            }

            // Preserve the unoccupied time budget while a player is in the orbit. MaxValue keeps existing
            // campaign expiry/one-engagement checks valid while physical combat is in progress.
            public bool SetPaused(Battle battle, bool paused, long now, out Battle updated)
            {
                updated = battle;
                if (!battles.TryGetValue(battle.system, out var active) || active.battle.id != battle.id ||
                    active.battle.expires < now || (active.pausedSeconds >= 0) == paused) return false;
                long expires;
                if (paused)
                {
                    active.pausedSeconds = Math.Max(0L, active.battle.expires - now);
                    expires = long.MaxValue;
                }
                else
                {
                    expires = now + active.pausedSeconds;
                    active.pausedSeconds = -1;
                }
                active.battle = updated = new Battle(battle.id, battle.orbit, battle.system, battle.defender,
                    battle.attacker, battle.shipsPerSide, expires, battle.defenderHull, battle.attackerHull, battle.defenderSupply, battle.attackerSupply);
                return true;
            }

            public bool RemoveBattle(Battle battle)
            {
                return battles.TryGetValue(battle.system, out var active) && active.battle.id == battle.id && battles.Remove(battle.system);
            }

            public int OrbitOwner(SystemData system, int orbit)
            {
                if (system == null) return -1;
                return held.Count > 0 && held.TryGetValue(Key(orbit), out int race)
                    ? race : system.raceId;
            }

            public int SystemOwner(SystemData system)
            {
                if (system == null) return -1;
                if (held.Count == 0 || system.stations == null || system.stations.Count == 0)
                    return system.raceId;
                var totals = new Dictionary<int, int>();
                int orbits = 0;
                foreach (int station in system.stations)
                {
                    if (!ModNpcFactionWar.IsWarOrbit(station)) continue;
                    orbits++;
                    int race = OrbitOwner(system, station);
                    if (Major(race)) { totals.TryGetValue(race, out int count); totals[race] = count + 1; }
                }
                foreach (var pair in totals)
                    if (pair.Value > orbits / 2) return pair.Key;
                // No strict majority means the system is contested.
                return orbits == 0 ? system.raceId : -1;
            }

            // A planning snapshot is built once per scheduling pass, not once per candidate.
            // Supply is counted from NPC stock at currently held orbits; neutral/enemy markets
            // cannot provide a military supply corridor. Only majority-held systems relay supplies.
            sealed class Logistics
            {
                struct Supply
                {
                    public double stock, target, output, demand;
                    public void Add(Supply other, double weight)
                    {
                        stock += other.stock * weight; target += other.target * weight;
                        output += other.output * weight; demand += other.demand * weight;
                    }
                }
                readonly Dictionary<(int system, int race), Supply> supply = new Dictionary<(int, int), Supply>();
                readonly Dictionary<(int system, int race), int> readiness = new Dictionary<(int, int), int>();
                readonly Dictionary<int, int> owners = new Dictionary<int, int>();
                readonly Dictionary<int, int> nearestSystems = new Dictionary<int, int>();
                readonly Dictionary<int, HashSet<int>> links = new Dictionary<int, HashSet<int>>();
                readonly Dictionary<(int system, int race), int> chokepoints = new Dictionary<(int, int), int>();
                readonly Dictionary<int, double> industry = new Dictionary<int, double>();
                readonly Dictionary<int, double> systemIndustry = new Dictionary<int, double>();
                readonly HashSet<int> suppliedRaces = new HashSet<int>();
                readonly bool economic;
                public Logistics(Campaign campaign, Database db)
                {
                    economic = ModNpcFactionWar.LogisticalAdvantage && GameHooks.AdvancedEconomyStockAmount != null &&
                        GameHooks.AdvancedEconomyActive?.Invoke() == true;
                    bool assessIndustry = ModNpcFactionWar.StrategicPrioritization && ModAdvancedEconomy.Enabled && ModAdvancedEconomy.Production;
                    foreach (var system in db.Systems)
                    {
                        if (system == null) continue;
                        owners[system.index] = campaign.SystemOwner(system);
                        if (system.jumpRoutesTo != null) foreach (int to in system.jumpRoutesTo)
                        { Link(system.index, to); Link(to, system.index); }
                        if ((!economic && !assessIndustry) || system.stations == null) continue;
                        foreach (int orbit in system.stations)
                        {
                            if (!ModNpcFactionWar.IsWarOrbit(orbit) || Shop.UsesPlayerMarketplace(orbit) || KaamoClub.StorageAt(orbit)) continue;
                            int race = campaign.OrbitOwner(system, orbit);
                            var rules = ModAdvancedEconomy.At(orbit);
                            if (!Major(race) || rules == null) continue;
                            var key = (system.index, race);
                            supply.TryGetValue(key, out var row);
                            foreach (var rule in rules.Values)
                            {
                                if (!ModAdvancedEconomy.Eligible(db, rule.Item)) continue;
                                // Explicit war-demand goods have greater military relevance.
                                double weight = rule.WarDemand > 0 ? 3d : 1d;
                                double output = (ModAdvancedEconomy.Production ? rule.Produced : 0) * weight;
                                if (economic)
                                {
                                    row.stock += GameHooks.AdvancedEconomyStockAmount(orbit, rule) * weight;
                                    row.target += rule.Target * weight;
                                    row.output += output;
                                    row.demand += ((ModAdvancedEconomy.Consumption ? rule.Consumed : 0) + rule.WarDemand) * weight;
                                }
                                industry.TryGetValue(orbit, out double production);
                                industry[orbit] = production + output;
                                systemIndustry.TryGetValue(system.index, out double systemOutput);
                                systemIndustry[system.index] = systemOutput + output;
                            }
                            supply[key] = row;
                            if (row.target > 0) suppliedRaces.Add(race);
                        }
                    }
                }
                void Link(int from, int to)
                {
                    if (!links.TryGetValue(from, out var next)) links[from] = next = new HashSet<int>();
                    next.Add(to);
                }
                public int Chokepoint(int system, int race)
                {
                    var key = (system, race);
                    if (!chokepoints.TryGetValue(key, out int impact))
                        chokepoints[key] = impact = ChokepointImpact(system, race, links, owners);
                    return impact;
                }
                public int Owner(SystemData system) => owners[system.index];
                public int NearestSystem(Database db, SystemData system)
                {
                    if (!nearestSystems.TryGetValue(system.index, out int nearest))
                        nearestSystems[system.index] = nearest = Campaign.Nearest(db, system);
                    return nearest;
                }
                public int Degree(int system) => links.TryGetValue(system, out var next) ? next.Count : 0;
                public double Industry(int orbit) => industry.TryGetValue(orbit, out double output) ? output : 0;
                public double SystemIndustry(int system) => systemIndustry.TryGetValue(system, out double output) ? output : 0;
                public int Readiness(int system, int race)
                {
                    if (!economic) return 100;
                    var key = (system, race);
                    if (readiness.TryGetValue(key, out int cached)) return cached;
                    var total = new Supply();
                    double industrialDepth = 0d;
                    var queue = new Queue<(int system, int hops)>();
                    var visited = new HashSet<int> { system };
                    queue.Enqueue((system, 0));
                    while (queue.Count > 0)
                    {
                        var node = queue.Dequeue();
                        if (supply.TryGetValue((node.system, race), out var row))
                        {
                            total.Add(row, 1d / (1 + node.hops));
                            if (node.hops > 0 && row.output > 0) industrialDepth += 1d / node.hops;
                        }
                        if (node.hops >= ModNpcFactionWar.LogisticsSupplyHops || !links.TryGetValue(node.system, out var next)) continue;
                        foreach (int there in next)
                            if (owners.TryGetValue(there, out int owner) && owner == race && visited.Add(there))
                                queue.Enqueue((there, node.hops + 1));
                    }
                    // A faction with economic data but no reachable supplier is cut off.
                    if (total.target <= 0 && suppliedRaces.Contains(race))
                        return readiness[key] = 100 - ModNpcFactionWar.LogisticsMaxPercent / 2;
                    return readiness[key] = SupplyReadiness(total.stock, total.target, total.output, total.demand,
                        ModNpcFactionWar.LogisticsMaxPercent, industrialDepth);
                }
            }

            public static int SupplyReadiness(double stock, double target, double output, double demand, int limit, double industrialDepth = 0d)
            {
                if (target <= 0) return 100; // no configured economic data: no invented disadvantage
                double stockScore = Math.Clamp(stock / target - 1d, -1d, 1d);
                double flowScore = demand > 0 ? Math.Clamp(output / demand - 1d, -1d, 1d) : output > 0 ? 0.5d : 0d;
                double depthBonus = 0.15d * Math.Clamp(industrialDepth / 3d, 0d, 1d);
                double readiness = Math.Clamp(0.75d * stockScore + 0.25d * flowScore + depthBonus, -1d, 1d);
                return (int)Math.Round(100d + Math.Clamp(limit, 0, 50) * readiness);
            }

            public static double AttritionWeight(bool defender, int defenderSupply, int attackerSupply) =>
                Math.Clamp(defender ? attackerSupply : defenderSupply, 50, 150);

            // Weighted choice rather than always selecting the maximum: preserve contested fronts
            // and allow weaker factions to take opportunities.
            // Remove the target from the defender's majority-owned gate graph. Count only
            // components attached to it, not unrelated enclaves already isolated elsewhere.
            // Even after losing majority, a defender with an orbit left could restore this
            // corridor by recapturing the system; score that counterfactual until fully secured.
            public static int ChokepointImpact(int target, int race, IReadOnlyDictionary<int, HashSet<int>> graph,
                IReadOnlyDictionary<int, int> ownership)
            {
                if (!graph.TryGetValue(target, out var neighbours) || neighbours.Count < 2) return 0;
                var visited = new HashSet<int> { target };
                var queue = new Queue<int>();
                int total = 0, largest = 0;
                foreach (int neighbour in neighbours)
                {
                    if (!ownership.TryGetValue(neighbour, out int owner) || owner != race || !visited.Add(neighbour)) continue;
                    int size = 0;
                    queue.Enqueue(neighbour);
                    while (queue.Count > 0)
                    {
                        int here = queue.Dequeue();
                        size++;
                        if (!graph.TryGetValue(here, out var next)) continue;
                        foreach (int there in next)
                            if (ownership.TryGetValue(there, out int other) && other == race && visited.Add(there))
                                queue.Enqueue(there);
                    }
                    total += size;
                    largest = Math.Max(largest, size);
                }
                return total - largest;
            }

            public static double ChokepointMultiplier(int isolatedSystems, int priorityPercent)
                => 1d + Math.Clamp(priorityPercent, 0, 1000) / 100d *
                    Math.Min(3d, Math.Sqrt(Math.Max(0, isolatedSystems)));

            public static bool ConsolidationObjective(int own, int count, int degree, double systemIndustry, bool designated, int chokeImpact = 0)
                => own > 0 && own < count && (designated || degree >= 2 || systemIndustry > 0 || chokeImpact > 0);

            public static double StrategicWeight(int own, int count, int degree, double industry, int attackerSupply, int defenderSupply,
                double systemIndustry = 0, bool designated = false, int chokeImpact = 0, int chokePriority = 300)
            {
                bool strategic = designated || degree >= 2 || systemIndustry > 0 || industry > 0 || chokeImpact > 0;
                double progress = (double)own / Math.Max(1, count);
                double majority = own + 1 > count / 2 && own <= count / 2 ? 3d : 0d;
                double foothold = own > 0 ? 2d + 4d * progress : 0d;
                double secure = own > count / 2 && own < count ? (strategic ? 4d : 2d) : 0d;
                double completion = count > 0 && own == count - 1 ? (strategic ? 8d : 3d) : 0d;
                double hub = Math.Min(2d, degree * 0.35d);
                double industrial = Math.Min(2d, Math.Log(1d + Math.Max(0d, industry)) / 4d);
                double strategicValue = designated ? 2d : 0d;
                double advantage = Math.Clamp(attackerSupply / (double)Math.Max(1, defenderSupply), 0.5d, 2d);
                return (1d + majority + foothold + secure + completion + hub + industrial + strategicValue) * advantage *
                    ChokepointMultiplier(chokeImpact, chokePriority);
            }

            sealed class AttackCandidate
            {
                public SystemData system;
                public int orbit, defender, attacker;
                public double weight;
                public bool consolidation;
                public bool choke;
            }

            // A reserve of offensive opportunities for each faction, not a galaxy-wide veto.
            // If a strategic pocket cannot be attacked now (occupied battle, protection, etc.),
            // other objectives remain available.
            public static bool PreferConsolidation(bool hasConsolidation, int priorityPercent, double roll)
                => hasConsolidation && (priorityPercent >= 100 || roll < Math.Clamp(priorityPercent, 0, 100) / 100d);

            bool CanStartAt(SystemData system, int orbit, long now) =>
                ModNpcFactionWar.IsWarOrbit(orbit) && ModNpcFactionWar.CanContest(system) &&
                (!battles.TryGetValue(system.index, out var existing) || existing.battle.expires < now);

            bool CanSchedule(Database db, long now) => ModNpcFactionWar.Enabled && db?.Systems != null &&
                now >= nextBattle && nextBattleId != LastBattleId;

            Battle Start(SystemData system, int orbit, int defender, int attacker, long now, Logistics logistics)
            {
                var battle = new Battle(++nextBattleId, orbit, system.index, defender, attacker,
                    ModNpcFactionWar.ShipsPerSide, now + ModNpcFactionWar.BattleSeconds,
                    ModNpcFactionWar.RollBattleship(defender), ModNpcFactionWar.RollBattleship(attacker),
                    logistics.Readiness(system.index, defender), logistics.Readiness(system.index, attacker));
                battles[system.index] = new Engagement { battle = battle };
                nextBattle = now + ModNpcFactionWar.IntervalSeconds;
                return battle;
            }

            public bool TryStart(Database db, int orbit, long now, out Battle battle)
            {
                battle = default;
                if (!CanSchedule(db, now)) return false;
                var system = db.Systems.Find(s => s != null && s.stations != null && s.stations.Contains(orbit));
                if (!CanStartAt(system, orbit, now)) return false;
                int defender = OrbitOwner(system, orbit);
                var logistics = new Logistics(this, db);
                int attacker = -1;
                double total = 0;
                foreach (int enemy in ModNpcFactionWar.Opponents(defender))
                    if (Frontline(db, system, enemy, logistics))
                    {
                        double weight = ModNpcFactionWar.StrategicPrioritization ? logistics.Readiness(system.index, enemy) : 1d;
                        total += weight;
                        if (UnityEngine.Random.value * total < weight || attacker < 0) attacker = enemy;
                    }
                if (attacker < 0) return false;
                battle = Start(system, orbit, defender, attacker, now, logistics);
                return true;
            }

            // Select an eligible attack (orbit and attacker together) with strategic weighting.
            public bool TryStartAny(Database db, long now, Func<int, bool> allowed, out Battle battle)
            {
                battle = default;
                if (!CanSchedule(db, now)) return false;
                var logistics = new Logistics(this, db);
                bool strategic = ModNpcFactionWar.StrategicPrioritization;
                var candidates = new Dictionary<int, List<AttackCandidate>>();
                var targetCounts = new Dictionary<(int system, int attacker), int>();
                foreach (var system in db.Systems)
                {
                    if (!ModNpcFactionWar.CanContest(system) || system.stations == null ||
                        battles.TryGetValue(system.index, out var active) && active.battle.expires >= now) continue;
                    var counts = new Dictionary<int, int>();
                    int count = 0;
                    foreach (int orbit in system.stations)
                    {
                        if (!ModNpcFactionWar.IsWarOrbit(orbit)) continue;
                        count++;
                        int owner = OrbitOwner(system, orbit);
                        counts.TryGetValue(owner, out int n); counts[owner] = n + 1;
                    }
                    int degree = logistics.Degree(system.index);
                    double production = logistics.SystemIndustry(system.index);
                    bool designated = ModNpcFactionWar.IsStrategicSystem(system);
                    var frontier = new Dictionary<int, bool>();
                    foreach (int orbit in system.stations)
                    {
                        if (!CanStartAt(system, orbit, now) || allowed != null && !allowed(orbit)) continue;
                        int defender = OrbitOwner(system, orbit);
                        foreach (int attacker in ModNpcFactionWar.Opponents(defender))
                        {
                            if (!frontier.TryGetValue(attacker, out bool eligible))
                                frontier[attacker] = eligible = Frontline(db, system, attacker, logistics);
                            if (!eligible) continue;
                            counts.TryGetValue(attacker, out int own);
                            int choke = strategic && ModNpcFactionWar.ChokepointPriorityPercent > 0 ? logistics.Chokepoint(system.index, defender) : 0;
                            double weight = strategic
                                ? StrategicWeight(own, count, degree, logistics.Industry(orbit),
                                    logistics.Readiness(system.index, attacker), logistics.Readiness(system.index, defender), production, designated,
                                    choke, ModNpcFactionWar.ChokepointPriorityPercent)
                                : 1d;
                            if (!candidates.TryGetValue(attacker, out var list))
                                candidates[attacker] = list = new List<AttackCandidate>();
                            list.Add(new AttackCandidate { system = system, orbit = orbit, defender = defender, attacker = attacker,
                                weight = weight, choke = choke > 0,
                                consolidation = strategic && ConsolidationObjective(own, count, degree, production, designated, choke) });
                            var key = (system.index, attacker);
                            targetCounts.TryGetValue(key, out int targets); targetCounts[key] = targets + 1;
                        }
                    }
                }
                // First select the attacking faction. Average per-system opportunities when strategic
                // planning is enabled, so many enemy orbits do not drown out a nearly secured hub.
                List<AttackCandidate> selectedFaction = null;
                double total = 0;
                foreach (var list in candidates.Values)
                {
                    double weight = 0;
                    foreach (var target in list)
                    {
                        if (strategic) target.weight /= targetCounts[(target.system.index, target.attacker)];
                        weight += target.weight;
                    }
                    total += weight;
                    if (selectedFaction == null || UnityEngine.Random.value * total < weight) selectedFaction = list;
                }
                if (selectedFaction == null) return false;
                bool prefer = strategic && PreferConsolidation(selectedFaction.Exists(x => x.consolidation),
                    ModNpcFactionWar.ConsolidationPriorityPercent, UnityEngine.Random.value);
                // Finish securing an actual enemy corridor before ordinary strategic hubs
                // when the faction is on a consolidation turn. New choke offensives remain
                // in the ordinary weighted pool until a foothold has been established.
                bool finishChoke = prefer && selectedFaction.Exists(x => x.consolidation && x.choke);
                AttackCandidate selected = null;
                total = 0;
                foreach (var target in selectedFaction)
                {
                    if (prefer && !target.consolidation || finishChoke && !target.choke) continue;
                    total += target.weight;
                    if (selected == null || UnityEngine.Random.value * total < target.weight) selected = target;
                }
                if (selected == null) return false;
                battle = Start(selected.system, selected.orbit, selected.defender, selected.attacker, now, logistics);
                return true;
            }

            public bool IsFrontline(Database db, SystemData system)
            {
                if (db?.Systems == null || !ModNpcFactionWar.CanContest(system) || system.stations == null) return false;
                var heldFactions = new HashSet<int>();
                foreach (int station in system.stations)
                {
                    if (!ModNpcFactionWar.IsWarOrbit(station)) continue;
                    int owner = OrbitOwner(system, station);
                    if (Major(owner)) heldFactions.Add(owner);
                }
                foreach (int race in heldFactions)
                    foreach (int enemy in ModNpcFactionWar.Opponents(race))
                        if (Frontline(db, system, enemy)) return true;
                return false;
            }

            bool Frontline(Database db, SystemData system, int attacker, Logistics logistics = null)
            {
                if (!ModNpcFactionWar.CanContest(system) || system.stations == null) return false;
                if (ModNpcFactionWar.IsExplicitFrontline(system)) return true;
                if (!ModNpcFactionWar.DynamicFrontlines) return false;
                if (system.stations.Exists(station => ModNpcFactionWar.IsWarOrbit(station) && OrbitOwner(system, station) == attacker))
                    return true;
                bool gateOnly = ModNpcFactionWar.GateOnlyFrontlines;
                int nearest = !gateOnly && (system.jumpRoutesTo == null || system.jumpRoutesTo.Count == 0)
                    ? (logistics != null ? logistics.NearestSystem(db, system) : Nearest(db, system)) : -1;
                foreach (var other in db.Systems)
                {
                    if (other == null || other.index == system.index || !ModNpcFactionWar.Participates(other.raceId)) continue;
                    bool adjacent = system.jumpRoutesTo?.Contains(other.index) == true || other.jumpRoutesTo?.Contains(system.index) == true;
                    if (!adjacent && (gateOnly || (other.index != nearest && other.jumpRoutesTo?.Count > 0))) continue;
                    // A local foothold permits further battles in that system, but only a
                    // strict system majority can project the frontline into a neighbour.
                    if ((logistics != null ? logistics.Owner(other) : SystemOwner(other)) != attacker) continue;
                    if (adjacent || (!gateOnly && (other.index == nearest ||
                        (logistics != null ? logistics.NearestSystem(db, other) : Nearest(db, other)) == system.index))) return true;
                }
                return false;
            }

            static int Nearest(Database db, SystemData from)
            {
                int nearest = -1;
                double best = double.MaxValue;
                var pos = from.mapPosition;
                if (pos == null) return nearest;
                foreach (var other in db.Systems)
                {
                    if (other == null || other.index == from.index || !ModNpcFactionWar.Participates(other.raceId) || other.mapPosition == null) continue;
                    var p = other.mapPosition;
                    double x = (double)pos.x - p.x, y = (double)pos.y - p.y, z = (double)pos.z - p.z;
                    double distance = x * x + y * y + z * z;
                    if (distance > best || (distance == best && other.index >= nearest)) continue;
                    best = distance;
                    nearest = other.index;
                }
                return nearest;
            }

            bool TryLocalRosterSlot(Battle battle, int tag, int race, long now, out Engagement active, out int slot)
            {
                slot = battle.Slot(tag);
                return battles.TryGetValue(battle.system, out active) && active.battle.id == battle.id &&
                    active.battle.expires >= now && battle.IsRosterTag(tag) && !active.casualties.Contains(slot) &&
                    race == (slot < battle.shipsPerSide ? battle.defender : battle.attacker);
            }

            public void RecordLocalHit(Battle battle, int tag, int race, double hullFraction, bool recentHit)
            {
                if (NetSession.Active || !TryLocalRosterSlot(battle, tag, race, Now, out var active, out int slot)) return;
                if (recentHit) active.localRecentHits[slot] = Time.unscaledTime;
                if (!(hullFraction > 0d && hullFraction <= 1d)) return;
                if (slot < battle.shipsPerSide) active.localHullAgainstDefenders += hullFraction;
                else active.localHullAgainstAttackers += hullFraction;
            }

            public bool RecordLocalCasualty(Battle battle, int tag, int race, bool playerKill, long now, out int winner)
            {
                winner = -1;
                if (NetSession.Active || !TryLocalRosterSlot(battle, tag, race, now, out var active, out int slot)) return false;
                if (playerKill || (active.localRecentHits.TryGetValue(slot, out float hit) && Time.unscaledTime - hit <= 15f))
                {
                    if (slot < battle.shipsPerSide) active.localAgainstDefenders++;
                    else active.localAgainstAttackers++;
                    active.localAttackerReputation = Standing.RawToward(battle.attacker);
                    active.localDefenderReputation = Standing.RawToward(battle.defender);
                }
                active.localRecentHits.Remove(slot);
                if (!RecordCasualty(battle, tag, race, now, out winner)) return false;
                bool attacking = winner == battle.attacker;
                int winning = attacking ? active.localAgainstDefenders : active.localAgainstAttackers;
                int losing = attacking ? active.localAgainstAttackers : active.localAgainstDefenders;
                if (!QualifiesForCapture(winning, losing, active.localHullAgainstDefenders, active.localHullAgainstAttackers,
                    ModNpcFactionWar.DoubleSidedDamageThresholdPercent))
                {
                    Debug.Log($"NPC faction war: local victory at {battle.orbit}, no eligible contribution (winning={winning}, losing={losing}).");
                    return true;
                }
                int reputation = attacking ? active.localAttackerReputation : active.localDefenderReputation;
                int previous = RecordParticipation(LocalRewardAccount, winner);
                var settings = ModNpcFactionWar.RewardFor(winner);
                int bonus = settings.BonusPercent(reputation, previous);
                var reward = new VictoryReward { id = Guid.NewGuid().ToString("N"), account = LocalRewardAccount,
                    race = winner, credits = settings.Scale(settings.credits, bonus) };
                foreach (var item in settings.loot)
                {
                    if (!item.Eligible(reputation, previous) || UnityEngine.Random.Range(0, 100) >= item.Chance(reputation, previous)) continue;
                    long amount = (item.scaleQuantity ?? settings.scaleLoot) ? settings.Scale(item.amount, bonus) : item.amount;
                    if (amount > 0) reward.loot.Add(new RewardItem { item = item.item, amount = (int)Math.Min(int.MaxValue, amount) });
                }
                if (reward.credits > 0 || reward.loot.Count > 0)
                {
                    AddOrbitRewards(battle.orbit, new[] { reward });
                    SaveLocal();
                    Debug.Log($"NPC faction war: local victory reward available at {battle.orbit}: {reward.credits} credits.");
                    ModScripts.Raise("npcFactionWarRewardAvailable", battle.orbit, winner, reward.credits);
                }
                return true;
            }

            public bool RecordCasualty(Battle battle, int tag, int race, long now, out int winner)
            {
                winner = -1;
                if (!battle.IsRosterTag(tag)) return false;
                if (!battles.TryGetValue(battle.system, out var active) || active.battle.id != battle.id ||
                    active.battle.expires < now) return false;
                battle = active.battle;
                int slot = battle.Slot(tag);
                if (slot < 0 || slot >= 2 * battle.shipsPerSide) return false;
                bool defending = slot < battle.shipsPerSide;
                if (race != (defending ? battle.defender : battle.attacker) || !active.casualties.Add(slot)) return false;
                if (defending) active.defendersLost++;
                else active.attackersLost++;
                if (active.defendersLost < battle.shipsPerSide && active.attackersLost < battle.shipsPerSide) return false;
                winner = defending ? battle.attacker : battle.defender;
                if (winner == battle.attacker)
                {
                    string key = Key(battle.orbit);
                    dormantHeld.RemoveAll(x => x.orbit == key);
                    held[key] = winner;
                    // Invalidate old entitlements even if the new capture generates no rewards.
                    ReplaceOrbitRewards(battle.orbit, Array.Empty<VictoryReward>());
                }
                battles.Remove(battle.system);
                return true;
            }

            public int[] Casualties(Battle battle)
            {
                if (!battles.TryGetValue(battle.system, out var active) || active.battle.id != battle.id) return Array.Empty<int>();
                var result = new int[active.casualties.Count];
                active.casualties.CopyTo(result);
                return result;
            }

            public bool TryGetBattle(int orbit, long now, out Battle battle)
            {
                foreach (var active in battles.Values)
                    if (active.battle.orbit == orbit && active.battle.expires >= now)
                    {
                        battle = active.battle;
                        return true;
                    }
                battle = default;
                return false;
            }
        }
    }
}
