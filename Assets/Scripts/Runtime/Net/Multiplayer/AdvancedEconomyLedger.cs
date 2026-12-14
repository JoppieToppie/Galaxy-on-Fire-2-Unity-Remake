// Host-owned inventory snapshot, independent of the vanilla shop list's lifetime.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class AdvancedEconomyLedger
    {
        public sealed class Balance
        {
            public int Amount { get; private set; }
            public int Resale { get; private set; }
            public int ImportHops { get; internal set; }
            public Balance(int amount, int resale, int maximum) => Set(amount, resale, maximum);
            public bool Set(int amount, int resale, int maximum)
            {
                amount = Math.Clamp(amount, 0, maximum);
                resale = Math.Clamp(resale, 0, amount);
                bool changed = amount != Amount || resale != Resale;
                Amount = amount;
                Resale = resale;
                return changed;
            }
        }

        // Stable mod keys, not allocated runtime indices; zero is a real saved balance.
        readonly struct Key : IEquatable<Key>
        {
            public readonly string Station, Item;
            public Key(string station, string item) { Station = station; Item = item; }
            public bool Equals(Key other) => Station == other.Station && Item == other.Item;
            public override bool Equals(object other) => other is Key key && Equals(key);
            public override int GetHashCode() => (Station, Item).GetHashCode();
        }

        static readonly Dictionary<Key, Balance> balances = new Dictionary<Key, Balance>();
        static readonly Dictionary<(int station, int item), Balance> live = new Dictionary<(int, int), Balance>();
        sealed class CargoLine
        {
            public string Item;
            public int Amount, Resale;
            public CargoLine(string item, int amount, int resale) { Item = item; Amount = amount; Resale = resale; }
            public CargoLine Copy() => new CargoLine(Item, Amount, Resale);
        }
        sealed class Shipment
        {
            public int Amount, Resale, Ticks, Hops;
            public List<CargoLine> Cargo;
            // The tag is a server-issued identity, never a cargo quantity supplied by an orbit client.
            public int FreightTag, Orbit = -1, TotalTicks;
            public bool Bulk;
            public int Hull = 65535;
            // -1 is a legacy tick-based shipment. Nonnegative values are active server seconds.
            public int RemainingSeconds = -1;
            public string FleetRace, FleetHull;
            public string PilotId;
            public int CompletedTrips;
            public int FleetSpeed = 100;
            // Per-orbit raid state. No outcome is rolled until the cargo departs or unloads.
            public int RaidOrbit = -1, RaidBase, RaidDead, RaidPlayerKills, RaidObservationSeconds;
            public bool RaidDistressPosted;
            public string RaidCrewId;
            public bool EscortPaid;
            public readonly HashSet<string> EscortExcluded = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> EscortInvited = new HashSet<string>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> EscortSeconds = new Dictionary<string, int>(StringComparer.Ordinal);
            // Persistent delay notification state; ordinary travel time is not a delay.
            public int DelayReason, DelaySeconds;
            public readonly List<string> RaidContributors = new List<string>();
            public readonly HashSet<string> RaidThieves = new HashSet<string>(StringComparer.Ordinal);
        }
        static readonly Dictionary<string, Shipment> shipments = new Dictionary<string, Shipment>();

        // A pilot registration outlives a freight job. Event tags remain job-scoped so
        // stale death, theft or hull reports can never target the next assignment.
        internal const int MaxIdleFreightPilots = 4096;
        internal sealed class FreightPilot
        {
            public string Id, Station, Race, Hull;
            public int Trips;
            public long ReadyAt;
        }
        static readonly List<FreightPilot> idlePilots = new List<FreightPilot>();

        internal static bool ValidFreightPilotId(string id) =>
            Guid.TryParseExact(id, "N", out var value) && value != Guid.Empty && id == value.ToString("N");

        internal static FreightPilot TakeIdlePilot(List<FreightPilot> pool, string station, string race, string hull, long now)
        {
            // Oldest available matching registration first; stable tie-breaking.
            int best = -1;
            for (int i = 0; i < pool.Count; i++)
            {
                var p = pool[i];
                if (p.Station != station || p.Race != race || p.Hull != hull || p.ReadyAt > now) continue;
                if (best < 0 || p.ReadyAt < pool[best].ReadyAt ||
                    (p.ReadyAt == pool[best].ReadyAt && string.CompareOrdinal(p.Id, pool[best].Id) < 0)) best = i;
            }
            if (best < 0) return null;
            var pilot = pool[best];
            pool.RemoveAt(best);
            return pilot;
        }

        static string PilotStation(int station) =>
            ModWorld.StationKey(station) ?? station.ToString(System.Globalization.CultureInfo.InvariantCulture);

        static void AssignPilot(Shipment ship, int source, bool reuse)
        {
            if (ship.PilotId != null) return;
            var pilot = reuse ? TakeIdlePilot(idlePilots, PilotStation(source), ship.FleetRace, ship.FleetHull, DateTime.UtcNow.Ticks) : null;
            ship.PilotId = pilot?.Id ?? Guid.NewGuid().ToString("N");
            ship.CompletedTrips = pilot?.Trips ?? 0;
            dirty = true;
        }

        static void ParkPilot(Shipment ship, int destination)
        {
            if (ship.PilotId == null || idlePilots.Count >= MaxIdleFreightPilots) return;
            // Docking completes the assignment. A short turnaround prevents a freshly
            // unloaded hull being immediately respawned beside its departing proxy.
            idlePilots.Add(new FreightPilot { Id = ship.PilotId, Station = PilotStation(destination),
                Race = ship.FleetRace, Hull = ship.FleetHull, Trips = ship.CompletedTrips == int.MaxValue ? int.MaxValue : ship.CompletedTrips + 1,
                ReadyAt = DateTime.UtcNow.AddSeconds(30).Ticks });
            dirty = true;
        }

        static List<FreightPilot> ReadIdlePilots(JObject root, Dictionary<string, Shipment> cargo)
        {
            var result = new List<FreightPilot>();
            var identities = new HashSet<string>(StringComparer.Ordinal);
            foreach (var ship in cargo.Values)
                if (ship.PilotId != null && !identities.Add(ship.PilotId))
                    throw new JsonException("Duplicate active freight pilot.");
            if (root["idleFreightPilots"] == null) return result;
            if (!(root["idleFreightPilots"] is JArray rows) || rows.Count > MaxIdleFreightPilots)
                throw new JsonException("Invalid idle freight roster.");
            foreach (var token in rows)
            {
                if (!(token is JObject row) || row["id"]?.Type != JTokenType.String ||
                    row["station"]?.Type != JTokenType.String || row["race"]?.Type != JTokenType.String ||
                    row["hull"]?.Type != JTokenType.String || row["trips"]?.Type != JTokenType.Integer ||
                    row["readyAt"]?.Type != JTokenType.Integer)
                    throw new JsonException("Invalid idle freight pilot.");
                string id = (string)row["id"], station = (string)row["station"], race = (string)row["race"], hull = (string)row["hull"];
                long trips = (long)row["trips"], readyAt = (long)row["readyAt"];
                if (!ValidFreightPilotId(id) || !identities.Add(id) || string.IsNullOrEmpty(station) || station.Length > 256 ||
                    string.IsNullOrEmpty(race) || race.Length > 256 || string.IsNullOrEmpty(hull) || hull.Length > 256 ||
                    trips < 1 || trips > int.MaxValue || readyAt < 0 || readyAt > DateTime.MaxValue.Ticks)
                    throw new JsonException("Invalid or duplicate freight pilot identity.");
                result.Add(new FreightPilot { Id = id, Station = station, Race = race, Hull = hull, Trips = (int)trips, ReadyAt = readyAt });
            }
            return result;
        }

        // The shipment key retains its initial route identity even when that commodity
        // is stolen or unloaded first. Every line has a stable item reference.
        static List<CargoLine> CargoRows(string key, Shipment ship)
        {
            if (ship.Cargo == null)
                ship.Cargo = new List<CargoLine> { new CargoLine(key.Split('|')[2], ship.Amount, ship.Resale) };
            return ship.Cargo;
        }

        static void SyncCargo(Shipment ship)
        {
            ship.Cargo.RemoveAll(c => c.Amount <= 0);
            ship.Amount = ship.Cargo.Sum(c => c.Amount);
            ship.Resale = ship.Cargo.Sum(c => c.Resale);
        }

        static string CargoRouteKey(string anchor, string item) =>
            anchor.Substring(0, anchor.LastIndexOf('|') + 1) + item;

        static HashSet<string> ActiveCargoRoutes()
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pair in shipments)
            {
                keys.Add(pair.Key);
                foreach (var line in CargoRows(pair.Key, pair.Value)) keys.Add(CargoRouteKey(pair.Key, line.Item));
            }
            return keys;
        }

        // Proportional allocation with exact mass conservation, including rounding.
        internal static int[] AllocateFreightMass(IReadOnlyList<int> amounts, int requested)
        {
            var result = new int[amounts.Count];
            long mass = amounts.Sum(a => (long)Math.Max(0, a));
            int remaining = (int)Math.Min(Math.Max(0, requested), mass);
            for (int i = 0; i < amounts.Count && mass > 0; i++)
            {
                int amount = Math.Max(0, amounts[i]);
                result[i] = (int)((long)remaining * amount / mass);
                remaining -= result[i];
                mass -= amount;
            }
            return result;
        }

        static void ReduceCargo(string key, Shipment ship, int loss,
            Dictionary<(int station, int item), int> incoming, int destination)
        {
            var lines = CargoRows(key, ship);
            var removed = AllocateFreightMass(lines.Select(c => c.Amount).ToArray(), loss);
            for (int i = 0; i < lines.Count; i++)
            {
                if (removed[i] > 0 && ModContent.TryResolveItem(lines[i].Item, out int item))
                    AdjustIncoming(incoming, destination, item, -removed[i]);
                lines[i].Amount -= removed[i];
                lines[i].Resale = Math.Min(lines[i].Resale, lines[i].Amount);
            }
            SyncCargo(ship);
        }

        static void AdjustIncoming(Dictionary<(int station, int item), int> incoming, int station, int item, int delta)
        {
            var key = (station, item);
            incoming.TryGetValue(key, out int old);
            incoming[key] = (int)Math.Clamp((long)old + delta, 0L, ModAdvancedEconomy.MaxStock);
        }

        static readonly List<(int station, int destination, string text)> freightNews = new List<(int, int, string)>();
        static readonly Dictionary<string, long> rescueRewards = new Dictionary<string, long>(StringComparer.Ordinal);
        static readonly Dictionary<int, HashSet<ulong>> distressSent = new Dictionary<int, HashSet<ulong>>();
        static readonly Dictionary<ulong, float> nextDistress = new Dictionary<ulong, float>();
        static float nextRescueSettlement;
        sealed class FreightWreck
        {
            public int Orbit, Amount, Race;
            public string Item;
            public Vector3 Position;
            public long Expires;
        }
        static readonly Dictionary<int, FreightWreck> wrecks = new Dictionary<int, FreightWreck>();
        static readonly Dictionary<(int orbit, int tag), (int race, Vector3 position)> pendingFreightLosses =
            new Dictionary<(int, int), (int, Vector3)>();
        static float nextLossRetry;
        // Cumulative receipts live in the same atomic snapshot as the material credit.
        static readonly Dictionary<string, long> npcOreReceipts = new Dictionary<string, long>(StringComparer.Ordinal);
        static bool loaded, dirty, readFailed;
        static float nextSave;
        static string path;
        const string LocalSaveKey = "__native_advanced_economy";
        public static bool LocalActive => ModAdvancedEconomy.Enabled && ModAdvancedEconomy.PersistentInventory &&
            ModAdvancedEconomy.SinglePlayerEnabled && !NetSession.SessionGame && !NetGame.Active && !CoopCampaign.Active;
        public static bool Active => LocalActive || (ModAdvancedEconomy.Enabled && ModAdvancedEconomy.PersistentInventory &&
            NetGame.Active && !NetGame.CoopSession && !CoopCampaign.Active);
        static bool WritesBlocked => !LocalActive && NetPlayerStations.ProfileWritesBlocked;

        internal static void Reset()
        {
            balances.Clear();
            live.Clear();
            shipments.Clear(); idlePilots.Clear(); life = new LifeRoster(); miningManaged.Clear(); freightNews.Clear(); rescueRewards.Clear(); distressSent.Clear(); nextDistress.Clear(); nextRescueSettlement = 0;
            wrecks.Clear(); pendingFreightLosses.Clear(); nextLossRetry = 0;
            npcOreReceipts.Clear();
            loaded = dirty = readFailed = false;
            path = null;
            nextSave = 0;
        }

        static Key StableKey(int station, int item) => new Key(
            ModWorld.StationKey(station) ?? station.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ModContent.ItemKey(item) ?? item.ToString(System.Globalization.CultureInfo.InvariantCulture));

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            if (LocalActive)
            {
                if (!ModAdvancedEconomy.SaveInventory || !Session.ScriptData.TryGetValue(LocalSaveKey, out var json)) return;
                try
                {
                    var root = JObject.Parse(json);
                    var parsed = ReadRows(root);
                    var cargo = ReadShipments(root);
                    var parked = ReadIdlePilots(root, cargo);
                    var roster = ReadLifeRoster(root, cargo);
                    var debris = ReadWrecks(root);
                    var losses = ReadPendingLosses(root);
                    var rewards = ReadRescueRewards(root);
                    var oreReceipts = ReadNpcOreReceipts(root);
                    ValidateFreightIdentities(cargo, debris);
                    foreach (var pair in parsed) balances.Add(pair.Key, pair.Value);
                    foreach (var pair in cargo) shipments.Add(pair.Key, pair.Value);
                    idlePilots.AddRange(parked);
                    life = roster;
                    foreach (var pair in debris) wrecks.Add(pair.Key, pair.Value);
                    RestorePendingLosses(losses);
                    foreach (var pair in rewards) rescueRewards.Add(pair.Key, pair.Value);
                    foreach (var pair in oreReceipts) npcOreReceipts.Add(pair.Key, pair.Value);
                }
                catch (Exception ex)
                {
                    readFailed = true;
                    Debug.LogError("Single-player advanced economy snapshot unreadable: " + ex.Message);
                }
                return;
            }
            if (!ModAdvancedEconomy.SaveInventory || !NetProfiles.Enabled) return;
            LoadSnapshots(NetProfiles.Folder);
        }

        static void LoadSnapshots(string folder)
        {
            path = Path.Combine(folder, "advanced-economy-stock.json");
            if (!File.Exists(path) && !File.Exists(path + ".bak")) return;
            foreach (string candidate in new[] { path, path + ".bak" })
            {
                try
                {
                    if (!File.Exists(candidate)) continue;
                    string json = File.ReadAllText(candidate);
                    var root = JObject.Parse(json);
                    var parsed = ReadRows(root);
                    var cargo = ReadShipments(root);
                    var parked = ReadIdlePilots(root, cargo);
                    var roster = ReadLifeRoster(root, cargo);
                    var debris = ReadWrecks(root);
                    var losses = ReadPendingLosses(root);
                    var rewards = ReadRescueRewards(root);
                    var oreReceipts = ReadNpcOreReceipts(root);
                    ValidateFreightIdentities(cargo, debris);
                    foreach (var pair in parsed) balances.Add(pair.Key, pair.Value);
                    foreach (var pair in cargo) shipments.Add(pair.Key, pair.Value);
                    idlePilots.AddRange(parked);
                    life = roster;
                    foreach (var pair in debris) wrecks.Add(pair.Key, pair.Value);
                    RestorePendingLosses(losses);
                    foreach (var pair in rewards) rescueRewards.Add(pair.Key, pair.Value);
                    foreach (var pair in oreReceipts) npcOreReceipts.Add(pair.Key, pair.Value);
                    if (candidate != path)
                    {
                        Debug.LogWarning("Advanced economy: recovered the backup snapshot.");
                        dirty = true;
                    }
                    return;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
                    e is JsonException || e is ArgumentException || e is OverflowException || e is FormatException || e is InvalidCastException)
                {
                    Debug.LogError($"Advanced economy: cannot read {candidate}: {e.Message}");
                }
            }
            readFailed = true;
            Debug.LogError("Advanced economy: snapshots are unreadable. Disk saving is suspended for this session to preserve recovery data.");
        }

        static Dictionary<Key, Balance> ReadRows(JObject root)
        {
            if (root["version"]?.Type != JTokenType.Integer || ((long)root["version"] != 1 && (long)root["version"] != 2 && (long)root["version"] != 3) ||
                !(root["rows"] is JArray rows))
                throw new JsonException("Unsupported advanced economy snapshot.");
            var result = new Dictionary<Key, Balance>();
            foreach (var token in rows)
            {
                if (!(token is JObject row) || row["station"]?.Type != JTokenType.String ||
                    row["item"]?.Type != JTokenType.String || row["amount"]?.Type != JTokenType.Integer ||
                    row["resale"]?.Type != JTokenType.Integer)
                    throw new JsonException("Invalid advanced economy stock row.");
                string station = (string)row["station"], item = (string)row["item"];
                long amount = (long)row["amount"], resale = (long)row["resale"];
                if (string.IsNullOrEmpty(station) || string.IsNullOrEmpty(item) || amount < 0 ||
                    amount > ModAdvancedEconomy.MaxStock || resale < 0 || resale > amount)
                    throw new JsonException("Invalid advanced economy stock balance.");
                var key = new Key(station, item);
                if (result.ContainsKey(key)) throw new JsonException("Duplicate advanced economy stock row.");
                int hops = row["importHops"] == null ? 0 : (int)row["importHops"];
                if (hops < 0 || hops > 96) throw new JsonException("Invalid import distance.");
                result.Add(key, new Balance((int)amount, (int)resale, ModAdvancedEconomy.MaxStock) { ImportHops = hops });
            }
            return result;
        }

        static Dictionary<string, Shipment> ReadShipments(JObject root)
        {
            var result = new Dictionary<string, Shipment>();
            if (root["shipments"] == null) return result; // old version-1 snapshots
            if (!(root["shipments"] is JArray rows)) throw new JsonException("Invalid shipments.");
            var freightTags = new HashSet<int>();
            var raidTags = new HashSet<int>();
            foreach (var token in rows)
            {
                if (!(token is JObject row) || row["key"]?.Type != JTokenType.String ||
                    row["amount"]?.Type != JTokenType.Integer || row["resale"]?.Type != JTokenType.Integer ||
                    row["ticks"]?.Type != JTokenType.Integer)
                    throw new JsonException("Invalid shipment.");
                string key = (string)row["key"];
                long amount = (long)row["amount"], resale = (long)row["resale"], ticks = (long)row["ticks"];
                if (string.IsNullOrEmpty(key) || key.Split('|').Length != 3 || key.Split('|').Any(string.IsNullOrEmpty) || amount < 1 || amount > ModAdvancedEconomy.MaxStock ||
                    resale < 0 || resale > amount || ticks < 0 || ticks > 96 || result.ContainsKey(key))
                    throw new JsonException("Invalid shipment balance.");
                int hops = row["hops"] == null ? 0 : (int)row["hops"];
                if (hops < 0 || hops > 96) throw new JsonException("Invalid shipment distance.");
                int tag = row["freightTag"] == null ? 0 : ModAdvancedEconomy.MigrateFreightTag((int)row["freightTag"]);
                int orbit = row["orbit"] == null ? -1 : (int)row["orbit"];
                int totalTicks = row["totalTicks"] == null ? 0 : (int)row["totalTicks"];
                if ((tag != 0 && (!ModAdvancedEconomy.IsFreightTag(tag) || !freightTags.Add(tag))) ||
                    orbit < -1 || totalTicks < 0 || totalTicks > 96 || (totalTicks != 0 && totalTicks < ticks))
                    throw new JsonException("Invalid physical freight identity or progress.");
                int remainingSeconds = row["remainingSeconds"] == null ? -1 : (int)row["remainingSeconds"];
                if (remainingSeconds < -1 || remainingSeconds > ModAdvancedEconomy.MaxFreightSeconds)
                    throw new JsonException("Invalid freight travel countdown.");
                string fleetRace = (string)row["fleetRace"], fleetHull = (string)row["fleetHull"];
                int fleetSpeed = row["fleetSpeed"] == null ? 100 : (int)row["fleetSpeed"];
                if ((string.IsNullOrEmpty(fleetRace) != string.IsNullOrEmpty(fleetHull)) ||
                    fleetSpeed < 10 || fleetSpeed > 500 || (fleetRace?.Length ?? 0) > 256 || (fleetHull?.Length ?? 0) > 256)
                    throw new JsonException("Invalid freight fleet identity.");
                string pilotId = (string)row["pilotId"];
                long completedTrips = (long?)row["completedTrips"] ?? 0;
                if ((pilotId != null && (!ValidFreightPilotId(pilotId) || tag == 0 || string.IsNullOrEmpty(fleetRace))) ||
                    completedTrips < 0 || completedTrips > int.MaxValue || (pilotId == null && completedTrips != 0))
                    throw new JsonException("Invalid freight pilot registration.");
                int hull = row["hull"] == null ? 65535 : (int)row["hull"];
                if (hull < 1 || hull > 65535) throw new JsonException("Invalid freight hull fraction.");
                // Legacy saves tracked the system; an in-progress attempt belongs to the saved freight orbit.
                int legacyRaidSystem = (int?)row["raidSystem"] ?? -1;
                int raidOrbit = (int?)row["raidOrbit"] ?? (legacyRaidSystem >= 0 ? orbit : -1);
                int raidBase = (int?)row["raidBase"] ?? 0;
                string crewId = (string)row["raidCrewId"];
                if (crewId != null && (raidBase == 0 || !ValidFreightPilotId(crewId))) throw new JsonException("Invalid pirate crew assignment.");
                int raidDead = (int?)row["raidDead"] ?? 0, raidKills = (int?)row["raidPlayerKills"] ?? 0;
                int raidObserved = (int?)row["raidObservationSeconds"] ?? 0;
                bool raidDistressPosted = (bool?)row["raidDistressPosted"] ?? false;
                int delayReason = (int?)row["delayReason"] ?? 0, delaySeconds = (int?)row["delaySeconds"] ?? 0;
                int deadCount = (raidDead & 1) + ((raidDead >> 1) & 1) + ((raidDead >> 2) & 1);
                if (delayReason < 0 || delayReason > 3 || delaySeconds < 0 || delaySeconds > 120 || (delayReason == 0 && delaySeconds != 0))
                    throw new JsonException("Invalid freight delay state.");
                if (legacyRaidSystem < -1 || raidOrbit < -1 || (raidOrbit >= 0 && raidOrbit != orbit) || raidDead < 0 || raidDead > 7 || raidKills < 0 || raidKills > deadCount ||
                    raidObserved < 0 || raidObserved > 20 || (raidBase == 0 && (raidDead != 0 || raidKills != 0 || raidObserved != 0 || raidDistressPosted)) ||
                    (raidBase != 0 && (raidOrbit < 0 || !ModAdvancedEconomy.IsFreightRaidTag(raidBase) || raidBase % 4 != 0 ||
                    !raidTags.Add(raidBase)))) throw new JsonException("Invalid freight raid state.");
                var contributors = new List<string>();
                if (row["raidContributors"] != null)
                {
                    if (!(row["raidContributors"] is JArray accounts) || accounts.Count > raidKills) throw new JsonException("Invalid raid contributors.");
                    foreach (var account in accounts)
                    {
                        string id = (string)account;
                        if (account.Type != JTokenType.String || string.IsNullOrEmpty(id) || id.Length > 256) throw new JsonException("Invalid raid contributor.");
                        contributors.Add(id);
                    }
                }
                result.Add(key, new Shipment { Amount = (int)amount, Resale = (int)resale, Ticks = (int)ticks, Hops = hops,
                    FreightTag = tag, Orbit = orbit, TotalTicks = totalTicks,
                    Bulk = row["bulk"] == null ? amount > ModAdvancedEconomy.CormorantCapacity : (bool)row["bulk"],
                    Hull = hull, RemainingSeconds = remainingSeconds, FleetRace = fleetRace, FleetHull = fleetHull, FleetSpeed = fleetSpeed, PilotId = pilotId, CompletedTrips = (int)completedTrips,
                    RaidOrbit = raidOrbit, RaidBase = raidBase, RaidDead = raidDead, RaidPlayerKills = raidKills, RaidObservationSeconds = raidObserved, RaidDistressPosted = raidDistressPosted, RaidCrewId = crewId,
                    DelayReason = delayReason, DelaySeconds = delaySeconds });
                ReadEscortState(row, result[key]);
                if (row["cargo"] != null)
                {
                    if (!(row["cargo"] is JArray cargoRows) || cargoRows.Count < 1 ||
                        cargoRows.Count > ModAdvancedEconomy.MaxFreightCargoKinds)
                        throw new JsonException("Invalid mixed freight manifest.");
                    var lines = new List<CargoLine>();
                    var items = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var entry in cargoRows)
                    {
                        if (!(entry is JObject line) || line["item"]?.Type != JTokenType.String ||
                            line["amount"]?.Type != JTokenType.Integer || line["resale"]?.Type != JTokenType.Integer)
                            throw new JsonException("Invalid freight cargo line.");
                        string item = (string)line["item"];
                        long n = (long)line["amount"], r = (long)line["resale"];
                        if (string.IsNullOrEmpty(item) || item.Length > 256 || item.Contains("|") ||
                            !items.Add(item) || n < 1 || n > ModAdvancedEconomy.MaxStock || r < 0 || r > n)
                            throw new JsonException("Invalid freight cargo balance.");
                        lines.Add(new CargoLine(item, (int)n, (int)r));
                    }
                    if (lines.Sum(line => (long)line.Amount) != amount || lines.Sum(line => (long)line.Resale) != resale)
                        throw new JsonException("Freight manifest totals do not match shipment.");
                    result[key].Cargo = lines;
                }
                else if ((long)root["version"] >= 2)
                    throw new JsonException("Missing freight cargo manifest.");
                result[key].RaidContributors.AddRange(contributors);
                if (row["raidThieves"] != null)
                {
                    if (!(row["raidThieves"] is JArray thieves)) throw new JsonException("Invalid raid thieves.");
                    foreach (var thief in thieves)
                    {
                        if (thief.Type != JTokenType.String || raidBase == 0) throw new JsonException("Invalid raid thief.");
                        string id = (string)thief;
                        if (string.IsNullOrEmpty(id) || id.Length > 256 || !result[key].RaidThieves.Add(id)) throw new JsonException("Invalid raid thief.");
                    }
                }
            }
            return result;
        }

        static Dictionary<string, long> ReadRescueRewards(JObject root)
        {
            var result = new Dictionary<string, long>(StringComparer.Ordinal);
            if (root["rescueRewards"] == null) return result;
            if (!(root["rescueRewards"] is JArray rows)) throw new JsonException("Invalid freight rescue rewards.");
            foreach (var token in rows)
            {
                if (!(token is JObject row) || row["account"]?.Type != JTokenType.String || row["credits"]?.Type != JTokenType.Integer) throw new JsonException("Invalid freight rescue reward.");
                string account = (string)row["account"]; long credits = (long)row["credits"];
                if (string.IsNullOrEmpty(account) || account.Length > 256 || credits <= 0 || result.ContainsKey(account)) throw new JsonException("Invalid freight rescue reward balance.");
                result.Add(account, credits);
            }
            return result;
        }

        static Dictionary<int, FreightWreck> ReadWrecks(JObject root)
        {
            var result = new Dictionary<int, FreightWreck>();
            if (root["freightWrecks"] == null) return result;
            if (!(root["freightWrecks"] is JArray rows)) throw new JsonException("Invalid freight wrecks.");
            foreach (var token in rows)
            {
                if (!(token is JObject row)) throw new JsonException("Invalid freight wreck.");
                int tag = ModAdvancedEconomy.MigrateFreightTag((int)row["tag"]), orbit = (int)row["orbit"], amount = (int)row["amount"], race = (int)row["race"];
                string item = (string)row["item"];
                long expiry = (long)row["expires"];
                var position = new Vector3((float)row["x"], (float)row["y"], (float)row["z"]);
                if (!ModAdvancedEconomy.IsFreightTag(tag) || orbit < 0 || amount <= 0 || amount > ModAdvancedEconomy.MaxStock ||
                    string.IsNullOrEmpty(item) || !NetGuard.Position(position) || expiry <= 0 || result.ContainsKey(tag))
                    throw new JsonException("Invalid freight wreck record.");
                result.Add(tag, new FreightWreck { Orbit = orbit, Amount = amount, Race = race, Item = item, Position = position, Expires = expiry });
            }
            return result;
        }

        static void ValidateFreightIdentities(Dictionary<string, Shipment> cargo, Dictionary<int, FreightWreck> debris)
        {
            var routes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pair in cargo)
            {
                var shipment = pair.Value;
                if (shipment.FreightTag != 0 && debris.ContainsKey(shipment.FreightTag))
                    throw new JsonException("A freight identity cannot be both in transit and wrecked.");
                var ownRoutes = new HashSet<string>(StringComparer.Ordinal) { pair.Key };
                foreach (var line in CargoRows(pair.Key, shipment)) ownRoutes.Add(CargoRouteKey(pair.Key, line.Item));
                foreach (var route in ownRoutes)
                    if (!routes.Add(route)) throw new JsonException("A commodity route cannot have two active freight shipments.");
            }
        }

        static string RouteKey(ModAdvancedEconomy.Route route)
        {
            var a = StableKey(route.Source, route.Item);
            var b = StableKey(route.Destination, route.Item);
            return a.Station + "|" + b.Station + "|" + a.Item;
        }

        static bool Physical => Active && ModAdvancedEconomy.PhysicalFreight && (LocalActive || NetProfiles.Enabled) && CanJournal;
        internal static bool IndependentFreightClock => Physical;

        static int NewFreightTag()
        {
            int tag;
            do { tag = UnityEngine.Random.Range(ModAdvancedEconomy.FreightTagStart, ModAdvancedEconomy.FreightTagEnd); }
            while (shipments.Values.Any(s => s.FreightTag == tag) || wrecks.ContainsKey(tag));
            return tag;
        }

        internal static int FreightLeg(int totalTicks, int ticks, int pathCount)
        {
            if (pathCount <= 1) return 0;
            return Math.Clamp((int)((long)Math.Max(0, totalTicks - ticks) * pathCount / Math.Max(1, totalTicks)), 0, pathCount - 1);
        }

        static void UpdateFreight(Database db, ModAdvancedEconomy.Route route, Shipment ship, IReadOnlyList<int> systems)
        {
            if (!Physical) return;
            if (ship.FreightTag == 0) { ship.FreightTag = NewFreightTag(); ship.Bulk = ship.Amount > ModAdvancedEconomy.CormorantCapacity; dirty = true; }
            if (ship.TotalTicks == 0) { ship.TotalTicks = Math.Max(1, ship.Ticks); dirty = true; }
            int leg = FreightLeg(ship.TotalTicks, ship.Ticks, systems.Count);
            int orbit = leg == 0 ? route.Source : leg == systems.Count - 1 ? route.Destination :
                (db.Systems.Find(s => s.index == systems[leg])?.jumpgateStation ?? -1);
            if (orbit < 0) orbit = db.Stations.Where(s => s.system == systems[leg] && !Shop.UsesPlayerMarketplace(s.index))
                .Select(s => s.index).DefaultIfEmpty(-1).Min();
            if (systems.Count == 1 && ship.Ticks < ship.TotalTicks) orbit = route.Destination;
            if (ship.Orbit != orbit) { ship.Orbit = orbit; dirty = true; }
        }

        static int OriginRace(Database db, int station)
        {
            int system = Shop.SystemOf(db, station);
            int race = NpcFactionWar.OrbitOwner(db.Systems.Find(s => s.index == system), station);
            return race >= 0 && race <= 10 || ModRaces.Get(race) != null ? race : 0;
        }

        static void AssignFleet(Shipment ship, int race, ModAdvancedEconomy.FreightHull hull)
        {
            ship.FleetRace = ModRaces.Get(race)?.key ?? race.ToString(System.Globalization.CultureInfo.InvariantCulture);
            ship.FleetHull = hull.Reference;
            ship.FleetSpeed = hull.SpeedPercent;
            dirty = true;
        }

        static bool CanManifest(Database db, Shipment ship, int source, List<CargoLine> lines)
        {
            if (ship.Hull <= 0 || lines.Count == 0 || lines.Exists(line => !ModContent.TryResolveItem(line.Item, out _)) ||
                pendingFreightLosses.ContainsKey((ship.Orbit, ship.FreightTag))) return false;
            if (string.IsNullOrEmpty(ship.FleetHull))
            {
                var fleet = ModAdvancedEconomy.FreightFleet(OriginRace(db, source)).Where(h => db.Ship(h.Ship) != null).ToList();
                return ModAdvancedEconomy.PickFreightHull(fleet, ship.Amount, 0) != null;
            }
            if (!ModRaces.TryResolve(ship.FleetRace, null, out int race)) return false;
            if (ship.FleetHull == "native") return db.Ship(ModAdvancedEconomy.NativeFreighter(race)) != null;
            return ModContent.TryResolveShip(ship.FleetHull, out int hull) && db.Ship(hull) != null;
        }

        static bool ResolveFleet(Database db, Shipment ship, int source, out int race, out int hull)
        {
            race = OriginRace(db, source);
            hull = ModAdvancedEconomy.NativeFreighter(race);
            if (string.IsNullOrEmpty(ship.FleetHull))
            {
                var selected = ModAdvancedEconomy.PickFreightHull(ModAdvancedEconomy.FreightFleet(race).Where(h => db.Ship(h.Ship) != null).ToList(), ship.Amount,
                    UnityEngine.Random.Range(0, int.MaxValue));
                if (selected == null) return false;
                AssignFleet(ship, race, selected); // old shipments keep all of their already reserved cargo
            }
            if (!ModRaces.TryResolve(ship.FleetRace, null, out race)) return false;
            if (ship.FleetHull == "native") hull = ModAdvancedEconomy.NativeFreighter(race);
            else if (!ModContent.TryResolveShip(ship.FleetHull, out hull)) return false;
            if (db.Ship(hull) == null) return false;
            AssignPilot(ship, source, false); // migrate an in-flight legacy assignment, never take a parked pilot
            return true;
        }

        static int RandomSeconds(int min, int max) => UnityEngine.Random.Range(min, max + 1);
        static int TravelSeconds() => RandomSeconds(ModAdvancedEconomy.FreightTravelMinSeconds, ModAdvancedEconomy.FreightTravelMaxSeconds);
        static int UnloadSeconds() => RandomSeconds(ModAdvancedEconomy.FreightUnloadMinSeconds, ModAdvancedEconomy.FreightUnloadMaxSeconds);

        // Preserve the last saved orbit when migrating older shipments; do not re-debit stock.
        static void StartFreightClock(Database db, ModAdvancedEconomy.Route route, Shipment ship, IReadOnlyList<int> systems)
        {
            if (ship.RemainingSeconds >= 0) return;
            if (ship.FreightTag == 0 || ship.Orbit < 0)
            {
                if (ship.Ticks == 0 && ship.FreightTag == 0)
                {
                    ship.FreightTag = NewFreightTag();
                    ship.Bulk = ship.Amount > ModAdvancedEconomy.CormorantCapacity;
                    ship.Orbit = route.Destination;
                }
                else UpdateFreight(db, route, ship, systems);
            }
            ship.TotalTicks = 0;
            ship.RemainingSeconds = ship.Orbit == route.Destination ? UnloadSeconds() : TravelSeconds();
            dirty = true;
        }

        // One server pulse, no offline catch-up. Physical approach time replaces abstract travel time.
        internal static int FreightCountdown(int remaining, bool materialized, bool ready, bool unloading)
        {
            if (materialized && !ready) return remaining;
            if (materialized && !unloading) return 0;
            return Math.Max(0, remaining - 1);
        }

        static void EnsureFreightRaid(Database db, Shipment ship)
        {
            if (!Physical) return;
            if (!ModAdvancedEconomy.FreightPirateRaids || (ship.RaidCrewId != null && (CrewOf(ship) is not PirateCrew crewAtRaid || !CrewCanRaid(db, crewAtRaid))))
            {
                if (ship.RaidBase != 0 || ship.RaidCrewId != null) { distressSent.Remove(ship.RaidBase); ship.RaidContributors.Clear(); ship.RaidThieves.Clear(); ship.RaidBase = ship.RaidDead = ship.RaidPlayerKills = ship.RaidObservationSeconds = 0; ship.RaidDistressPosted = false; ship.RaidCrewId = null; dirty = true; }
                return;
            }
            int system = db.Stations.Find(s => s.index == ship.Orbit)?.system ?? -1;
            if (system < 0 || ship.RaidOrbit == ship.Orbit || !(LocalActive ? PirateReports.HasFreightRaidPresence(system, ship.Orbit) : PirateReports.ServerHasFreightRaidPresence(system, ship.Orbit))) return;
            var crew = PirateCrewEnabled ? AvailablePirateCrew(db, ship) : null;
            if (PirateCrewEnabled && crew == null) return;
            ship.RaidCrewId = null;
            ship.RaidOrbit = ship.Orbit; ship.RaidContributors.Clear(); ship.RaidThieves.Clear(); ship.RaidBase = ship.RaidDead = ship.RaidPlayerKills = ship.RaidObservationSeconds = 0; ship.RaidDistressPosted = false;
            if (UnityEngine.Random.Range(0, 100) < ModAdvancedEconomy.FreightPirateAttemptPercent)
            {
                int tag;
                do { tag = UnityEngine.Random.Range(ModAdvancedEconomy.FreightRaidTagStart / 4, ModAdvancedEconomy.FreightRaidTagEnd / 4) * 4; }
                while (shipments.Values.Any(s => s.RaidBase == tag));
                ship.RaidBase = tag;
                AssignPirateCrew(ship, crew);
                Debug.Log($"[AdvancedEconomy] pirate raid begun: freight={ship.FreightTag}, system={system}, orbit={ship.Orbit}, raid={tag}");
                if (LifeActive) ModScripts.Raise("aLifeFreightRaidStarted", ship.FreightTag, ship.Orbit, tag);
            }
            dirty = true;
        }

        // Record each confirmed NPC death once. NPC-on-NPC losses remove a fighter but do not count as player intervention.
        internal static void RecordFreightRaidDeath(int orbit, int tag, ulong killer)
        {
            if (!Physical || !ModAdvancedEconomy.IsFreightRaidTag(tag)) return;
            int root = ModAdvancedEconomy.FreightRaidBase(tag), bit = 1 << (tag - root);
            var ship = shipments.Values.FirstOrDefault(s => s.Orbit == orbit && s.RaidBase == root);
            if (ship == null || (ship.RaidDead & bit) != 0) return;
            ship.RaidDead |= bit;
            RecordCrewDeath(ship, tag - root);
            if (killer != ulong.MaxValue && (LocalActive || NetGuard.InOrbit(killer, orbit)))
            {
                ship.RaidPlayerKills++;
                string account = LocalActive ? "local" : NetProfiles.AccountOf(killer);
                if (!string.IsNullOrEmpty(account) && (LocalActive || NetProfiles.Controls(killer))) ship.RaidContributors.Add(account);
            }
            dirty = true;
            Debug.Log($"[AdvancedEconomy] pirate raid casualty: freight={ship.FreightTag}, playerKills={ship.RaidPlayerKills}, deadMask={ship.RaidDead}");
            Flush(true);
        }

        // Compare actual destination stock against the expected delivery, not a speculative price forecast.
        internal static int FreightLossShortfall(int stock, int target, int shipment) =>
            Math.Max(0, target - Math.Max(0, stock)) - (int)Math.Max(0L, (long)target - Math.Max(0, stock) - Math.Max(0, shipment));

        static void SendDistress(Database db, ModAdvancedEconomy.Route route, Shipment ship)
        {
            if (!ModAdvancedEconomy.FreightDistressCalls || ship.RaidBase == 0 || (!LocalActive && NetState.Instance == null) || !UseAbstractFreightRaidOutcome(false, ship.RaidDead)) return;
            var station = db.Stations.Find(s => s.index == ship.Orbit);
            var destination = db.Stations.Find(s => s.index == route.Destination);
            if (station == null || destination == null) return;
            if (!distressSent.TryGetValue(ship.RaidBase, out var sent)) distressSent[ship.RaidBase] = sent = new HashSet<ulong>();
            var recipients = new List<ulong>();
            if (LocalActive)
            {
                if (NetOrbit.LocalFreightOrbit != null && !sent.Contains(0UL) && (!nextDistress.TryGetValue(0UL, out float next) || Time.unscaledTime >= next) &&
                    db.Stations.Find(s => s.index == Session.StationIndex)?.system == station.system) recipients.Add(0UL);
            }
            else foreach (var pilot in NetPlayer.All)
            {
                if (pilot == null || !pilot.IsSpawned || !pilot.InSpace || pilot.Station < 0) continue;
                ulong client = pilot.OwnerClientId;
                if (sent.Contains(client) || (nextDistress.TryGetValue(client, out float next) && Time.unscaledTime < next)) continue;
                if ((db.Stations.Find(s => s.index == pilot.Station)?.system ?? -1) == station.system) recipients.Add(client);
            }
            if (recipients.Count == 0 && ship.RaidDistressPosted) return;
            var rule = ModAdvancedEconomy.At(route.Destination);
            var lines = CargoRows(RouteKey(route), ship);
            string commodity = lines.Count == 1 && ModContent.TryResolveItem(lines[0].Item, out int singleItem)
                ? GameNames.Item(singleItem) : "mixed freight";
            int shortageWithout = 0, shortageWith = 0;
            foreach (var line in lines)
            {
                if (rule == null || !ModContent.TryResolveItem(line.Item, out int item) || !rule.TryGetValue(item, out var row)) continue;
                int stock = Get(route.Destination, row).Amount;
                int deficit = Math.Max(0, row.Target - stock);
                shortageWithout += deficit;
                shortageWith += deficit - FreightLossShortfall(stock, row.Target, line.Amount);
            }
            string impact = shortageWithout > shortageWith
                ? $"Without us, the affected markets in {destination.systemName} remain {shortageWithout} t below target instead of {shortageWith} t; scarcity may raise prices."
                : $"Losing this cargo will remove {ship.Amount} t from expected imports.";
            string reward = ModAdvancedEconomy.FreightRescueReward <= 0 ? "" :
                $" Rescue reward: {ModAdvancedEconomy.FreightRescueReward:N0} credits ({ModAdvancedEconomy.FreightRescueRewardMode}).";
            int race = ModRaces.TryResolve(ship.FleetRace, null, out int owner) ? owner : OriginRace(db, route.Source);
            string message = ModAdvancedEconomy.FreightDistressMessage(race, ship.RaidBase, new Dictionary<string, string>
            {
                ["faction"] = GameNames.Race(race), ["orbit"] = NetNews.Place(ship.Orbit),
                ["system"] = station.systemName ?? "", ["origin"] = NetNews.Place(route.Source),
                ["destination"] = NetNews.Place(route.Destination), ["commodity"] = commodity,
                ["amount"] = ship.Amount.ToString(), ["shortageWithout"] = shortageWithout.ToString(),
                ["shortageWith"] = shortageWith.ToString(), ["impact"] = impact,
                ["reward"] = ModAdvancedEconomy.FreightRescueReward.ToString("N0"),
                ["rewardMode"] = ModAdvancedEconomy.FreightRescueRewardMode, ["rewardText"] = reward
            });
            string title = ModAdvancedEconomy.FreightDistressTitle(race);
            // Publish even when nobody is in the system. The news is a dated report, not a live status indicator.
            if (!ship.RaidDistressPosted && NetNews.PostFreightDistress(db, ship.Orbit, ship.RaidBase,
                NetNews.FreightDistressPrefix + GameNames.Race(race) + " freight near " + NetNews.Place(ship.Orbit) + ": " + message))
            {
                ship.RaidDistressPosted = true;
                dirty = true;
            }
            foreach (ulong client in recipients)
            {
                if (LocalActive) NetOrbit.LocalFreightOrbit?.FreightDistressRadio(title, message, race);
                else NetState.Instance.SendFreightDistress(client, title, message, race);
                sent.Add(client); nextDistress[client] = Time.unscaledTime + 15f;
            }
        }

        internal static Dictionary<string, long> FreightRescueShares(IEnumerable<string> accounts, int reward, string mode)
        {
            var result = new Dictionary<string, long>(StringComparer.Ordinal);
            if (reward <= 0 || accounts == null) return result;
            var groups = accounts.Where(a => !string.IsNullOrEmpty(a)).GroupBy(a => a, StringComparer.Ordinal)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
            if (groups.Count == 0) return result;
            mode = ModAdvancedEconomy.NormalizeFreightRewardMode(mode);
            if (mode == "single") { result[groups[0].Key] = reward; return result; }
            long weight = mode == "weighted" ? groups.Sum(g => g.Count()) : groups.Count;
            long remaining = reward;
            foreach (var g in groups)
            {
                long share = mode == "flat" ? reward : (long)reward * (mode == "weighted" ? g.Count() : 1) / weight;
                if (share > 0) result[g.Key] = share;
                remaining -= share;
            }
            if (mode != "flat" && remaining > 0)
                foreach (var g in groups.Take((int)remaining)) result[g.Key] = (result.TryGetValue(g.Key, out long share) ? share : 0) + 1;
            return result;
        }

        static void QueueRescueReward(Shipment ship)
        {
            foreach (var entry in FreightRescueShares(ship.RaidContributors.Where(a => !ship.RaidThieves.Contains(a)), ModAdvancedEconomy.FreightRescueReward, ModAdvancedEconomy.FreightRescueRewardMode))
            {
                rescueRewards.TryGetValue(entry.Key, out long prior);
                rescueRewards[entry.Key] = prior > long.MaxValue - entry.Value ? long.MaxValue : prior + entry.Value;
            }
        }

        // Remove the pending reward in the same absolute journal snapshot that credits the profile.
        // A restart cannot replay a paid reward, and disconnected contributors are still eligible.
        static void SettleRescueRewards()
        {
            if (rescueRewards.Count == 0 || WritesBlocked || Time.unscaledTime < nextRescueSettlement) return;
            nextRescueSettlement = Time.unscaledTime + 10f;
            foreach (var entry in rescueRewards.ToList())
            {
                if (WritesBlocked) break;
                rescueRewards.Remove(entry.Key);
                if (!NetPlayerStations.CommitFreightRescueReward(entry.Key, entry.Value, Snapshot()))
                {
                    rescueRewards[entry.Key] = entry.Value;
                    Debug.LogWarning("[AdvancedEconomy] freight rescue reward pending; profile settlement unavailable.");
                    continue;
                }
                NetPlayerStations.NotifyProfileCreditChange(entry.Key, entry.Value, "Freight operation reward");
                Debug.Log($"[AdvancedEconomy] freight rescue reward committed: credits={entry.Value}");
            }
        }

        static void ObserveFreightDelay(ModAdvancedEconomy.Route route, Shipment ship, int reason)
        {
            if (reason == 0)
            {
                if (ship.DelayReason == 0) return;
                if (ship.DelaySeconds >= 120)
                    freightNews.Add((ship.Orbit, route.Destination, $"Delayed freight bound for {NetNews.Place(route.Destination)} is moving again near {NetNews.Place(ship.Orbit)}."));
                ship.DelayReason = ship.DelaySeconds = 0; dirty = true;
                return;
            }
            if (ship.DelayReason != reason) { ship.DelayReason = reason; ship.DelaySeconds = 0; dirty = true; }
            if (ship.DelaySeconds >= 120) return;
            ship.DelaySeconds++; dirty = true;
            if (ship.DelaySeconds == 120)
            {
                string cause = reason == 1 ? "disconnected trade route" : reason == 2 ? "disabled freighter" : "destination inventory full";
                freightNews.Add((ship.Orbit, route.Destination, $"Shipment of {ship.Amount} t bound for {NetNews.Place(route.Destination)} delayed near {NetNews.Place(ship.Orbit)}: {cause}."));
                Debug.Log($"[AdvancedEconomy] freight delayed: freight={ship.FreightTag}, reason={cause}");
            }
        }

        // Live combat already determines survival; never roll a second destruction/theft
        // outcome for a freighter that physically reached its endpoint.
        internal static bool UseAbstractFreightRaidOutcome(bool materialized, int deadMask) =>
            !materialized && (deadMask & ((1 << ModAdvancedEconomy.FreightRaidSize) - 1)) != ((1 << ModAdvancedEconomy.FreightRaidSize) - 1);

        static void ResolveFreightRaid(ModAdvancedEconomy.Route route, Shipment ship,
            Dictionary<(int station, int item), int> incoming, bool materialized)
        {
            if (ship.RaidBase == 0) return;
            distressSent.Remove(ship.RaidBase);
            int orbit = ship.Orbit, original = ship.Amount;
            int result = ModAdvancedEconomy.FreightPirateRaids && UseAbstractFreightRaidOutcome(materialized, ship.RaidDead) ? ModAdvancedEconomy.FreightRaidOutcome(UnityEngine.Random.Range(0, 10000),
                ModAdvancedEconomy.FreightPirateTheftPercent, ModAdvancedEconomy.FreightPirateDestructionPercent,
                ModAdvancedEconomy.FreightPirateKillRemainingPercent, ship.RaidPlayerKills) : 0;
            if (result == 2) ReduceCargo(RouteKey(route), ship, ship.Amount, incoming, route.Destination);
            else if (result == 1) ReduceCargo(RouteKey(route), ship,
                Math.Min(ship.Amount, Math.Max(1, ship.Amount * UnityEngine.Random.Range(40, 101) / 100)), incoming, route.Destination);
            if (result == 0 && ModAdvancedEconomy.FreightPirateRaids && ship.RaidPlayerKills > 0) QueueRescueReward(ship);
            ship.RaidContributors.Clear(); ship.RaidThieves.Clear();
            string outcome = result == 2 ? $"destroyed; {original} t lost" : result == 1 ? $"raided; {original - ship.Amount} t stolen, {ship.Amount} t remaining" : "escaped a pirate attack";
            freightNews.Add((orbit, ship.Amount < original ? route.Destination : -1, $"Freight bound for {NetNews.Place(route.Destination)} {outcome} near {NetNews.Place(orbit)}. Player pirate kills: {ship.RaidPlayerKills}."));
            Debug.Log($"[AdvancedEconomy] pirate raid resolved: freight={ship.FreightTag}, orbit={ship.RaidOrbit}, live={materialized}, outcome={result}, lost={original - ship.Amount}, playerKills={ship.RaidPlayerKills}");
            ship.RaidBase = ship.RaidDead = ship.RaidPlayerKills = ship.RaidObservationSeconds = 0; ship.RaidDistressPosted = false;
            ship.RaidCrewId = null;
            dirty = true;
            if (LifeActive) ModScripts.Raise("aLifeFreightRaidResolved", ship.FreightTag, orbit, result, original - ship.Amount);
        }

        static bool AdvanceFreight(Database db, ModAdvancedEconomy.Route route, Shipment ship,
            IReadOnlyList<int> systems, Dictionary<(int orbit, int tag), NetProxy> proxies,
            Dictionary<(int station, int item), int> incoming, bool unloadRoom)
        {
            if (pendingFreightLosses.ContainsKey((ship.Orbit, ship.FreightTag))) return false;
            if (ship.RemainingSeconds < 0)
            {
                StartFreightClock(db, route, ship, systems);
                return false;
            }
            // Freeze physical progress if the saved hull or race was removed by a mod change.
            if (!ResolveFleet(db, ship, route.Source, out _, out _)) return false;
            EnsureFreightRaid(db, ship);
            SendDistress(db, route, ship);
            bool unloading = ship.Orbit == route.Destination;
            bool materialized = proxies.ContainsKey((ship.Orbit, ship.FreightTag));
            bool ready = !materialized || FreightLegReady(db, ship, proxies);
            if (LocalActive && NetOrbit.LocalFreightOrbit != null)
                NetOrbit.LocalFreightOrbit.LocalFreightLeg(ship.Orbit, ship.FreightTag, out materialized, out ready);
            ObserveFreightEscorts(ship, materialized, proxies);
            // The caller resolves the route from the current saved orbit, rather than the supplier.
            var remainingPath = systems;
            if (!unloading && (remainingPath == null || remainingPath.Count == 0)) return false;
            int next = FreightCountdown(ship.RemainingSeconds, materialized, ready, unloading);
            if (next != ship.RemainingSeconds) { ship.RemainingSeconds = next; dirty = true; }
            // An arriving pilot gets a brief opportunity to see the manifest and intervene even if
            // the abstract leg is nearly over. Leaving the orbit removes this hold immediately.
            bool observingRaid = ship.RaidBase != 0 && (LocalActive ? NetOrbit.LocalFreightOrbit != null && NetOrbit.LocalFreightOrbit.Station == ship.Orbit : NetState.RunnerOf(ship.Orbit) != null) && UseAbstractFreightRaidOutcome(false, ship.RaidDead);
            if (observingRaid && ship.RaidObservationSeconds < 20)
            {
                ship.RaidObservationSeconds++; dirty = true;
                return false;
            }
            if (next > 0 || !ready) return false;
            if (unloading)
            {
                if (unloadRoom)
                {
                    ResolveFreightRaid(route, ship, incoming, materialized);
                    CompleteFreightEscorts(ship, materialized);
                }
                return true;
            }

            int orbit = route.Destination;
            if (remainingPath.Count > 2)
            {
                int system = remainingPath[1];
                orbit = db.Systems.Find(s => s.index == system)?.jumpgateStation ?? -1;
                if (orbit < 0 || !db.Stations.Exists(s => s.index == orbit && s.system == system))
                    orbit = db.Stations.Where(s => s.system == system && !Shop.UsesPlayerMarketplace(s.index))
                        .Select(s => s.index).DefaultIfEmpty(-1).Min();
                if (orbit < 0) return false;
            }
            if (ship.Orbit != orbit)
            {
                ResolveFreightRaid(route, ship, incoming, materialized);
                if (ship.Amount == 0) return true;
                CompleteFreightEscorts(ship, materialized);
                if (LifeActive) ModScripts.Raise("aLifeFreightDeparted", ship.FreightTag, ship.Orbit, orbit);
                ResetEscortLeg(ship);
                ship.RaidOrbit = -1;
            }
            ship.Orbit = orbit;
            ship.Ticks = Math.Max(0, remainingPath.Count - 2); // fallback if physical freight is later disabled
            ship.RemainingSeconds = orbit == route.Destination ? UnloadSeconds() : TravelSeconds();
            dirty = true;
            return false;
        }

        internal static IEnumerable<(int orbit, int destination, int tag, int item, int amount, int shortage, bool inspect)>
            FreightResponseTargets(Database db)
        {
            if (!Physical || WritesBlocked) yield break;
            var manifestedAt = new Dictionary<int, int>();
            foreach (var pair in shipments.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                var ship = pair.Value;
                if (ship.Orbit < 0 || ship.FreightTag == 0 || ship.Hull <= 0 || ship.Amount <= 0) continue;
                manifestedAt.TryGetValue(ship.Orbit, out int manifested);
                if (manifested >= ModAdvancedEconomy.FreightPerOrbit) continue;
                var keys = pair.Key.Split('|');
                if (keys.Length != 3 || !ModWorld.TryResolveStation(keys[0], out int source) ||
                    !ModWorld.TryResolveStation(keys[1], out int destination)) continue;
                var lines = CargoRows(pair.Key, ship);
                if (!CanManifest(db, ship, source, lines)) continue;
                manifestedAt[ship.Orbit] = manifested + 1;
                var rules = ModAdvancedEconomy.At(destination);
                if (rules == null) continue;
                int item = -1, amount = 0, shortage = 0;
                foreach (var cargo in lines)
                {
                    if (cargo.Amount <= 0 || !ModContent.TryResolveItem(cargo.Item, out int id) ||
                        !ModAdvancedEconomy.Eligible(db, id) || !rules.TryGetValue(id, out var rule)) continue;
                    int need = FreightLossShortfall(Get(destination, rule).Amount, rule.Target, cargo.Amount);
                    if (need < shortage || (need == shortage && cargo.Amount <= amount)) continue;
                    item = id;
                    amount = cargo.Amount;
                    shortage = need;
                }
                if (item < 0) continue;
                bool inspect = ship.DelaySeconds >= 30 || ship.Hull <= 65535 * 3 / 4;
                yield return (ship.Orbit, destination, ship.FreightTag, item, amount, shortage, inspect);
            }
        }

        internal static Dictionary<(int station, int item), int> IncomingForSupply(Database db, Func<int, bool> market,
            int withinSeconds, int nextEconomySeconds)
        {
            Load();
            var incoming = new Dictionary<(int, int), int>();
            var graph = AdvancedEconomyRoutes.Cached(db);
            bool physical = Physical;
            foreach (var pair in shipments)
            {
                var ship = pair.Value;
                var endpoints = pair.Key.Split('|');
                if (endpoints.Length != 3 || !ModWorld.TryResolveStation(endpoints[0], out int origin) ||
                    !ModWorld.TryResolveStation(endpoints[1], out int destination) || !market(origin) || !market(destination)) continue;
                bool flying = physical && ship.RemainingSeconds >= 0;
                int start = flying ? ship.Orbit : origin;
                if (start < 0) continue;
                int hops = graph.Distance(Shop.SystemOf(db, start), Shop.SystemOf(db, destination));
                if (hops < 0 || ship.Amount <= 0 || ship.DelayReason != 0 ||
                    (flying && pendingFreightLosses.ContainsKey((ship.Orbit, ship.FreightTag)))) continue;
                long eta = flying ? ship.RemainingSeconds + (start == destination ? 0 :
                    (long)Math.Max(0, hops - 1) * ModAdvancedEconomy.FreightTravelMaxSeconds + ModAdvancedEconomy.FreightUnloadMaxSeconds) :
                    nextEconomySeconds + (long)Math.Max(0, ship.Ticks - 1) * ModAdvancedEconomy.TickSeconds;
                if (eta > withinSeconds) continue;
                var sourceRules = ModAdvancedEconomy.At(origin);
                var destinationRules = ModAdvancedEconomy.At(destination);
                if (sourceRules == null || destinationRules == null) continue;
                foreach (var line in CargoRows(pair.Key, ship))
                    if (ModContent.TryResolveItem(line.Item, out int item) && sourceRules.ContainsKey(item) &&
                        destinationRules.ContainsKey(item) && ModAdvancedEconomy.Eligible(db, item))
                        AdjustIncoming(incoming, destination, item, line.Amount);
            }
            return incoming;
        }

        // Only persisted, in-transit shipments are exposed; the amount is a manifest, not a grant.
        internal static string FreightManifest(int orbit)
        {
            if (!Physical || WritesBlocked) return null;
            var rows = new List<string>();
            var db = LocalActive ? Database.Shared : NetGame.Db;
            if (db == null) return null;
            foreach (var pair in shipments.Where(p => p.Value.Orbit == orbit && p.Value.FreightTag != 0 && p.Value.Amount > 0)
                .OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                var ship = pair.Value;
                if (ship.Orbit != orbit || ship.FreightTag == 0 || ship.Amount <= 0) continue;
                var keys = pair.Key.Split('|');
                if (keys.Length != 3 || !ModWorld.TryResolveStation(keys[0], out int source) ||
                    !ModWorld.TryResolveStation(keys[1], out int destination)) continue;
                var lines = CargoRows(pair.Key, ship);
                if (!CanManifest(db, ship, source, lines)) continue;
                var manifest = new List<string>();
                int item = -1;
                foreach (var line in lines)
                {
                    if (!ModContent.TryResolveItem(line.Item, out int resolved)) { manifest.Clear(); break; }
                    if (item < 0) item = resolved;
                    manifest.Add($"{resolved}:{line.Amount}");
                }
                if (manifest.Count == 0) continue;
                if (!ResolveFleet(db, ship, source, out int race, out int hull)) continue;
                EnsureFreightRaid(db, ship);
                // Keep the cargo field reserved even for single-commodity rows, then append the pilot registration.
                string row = $"{ship.FreightTag},{item},{ship.Amount},{source},{destination},{(ship.Bulk ? 1 : 0)},{ship.Hull},{race},{hull},{ship.FleetSpeed},{ship.RaidBase},{ship.RaidDead}";
                rows.Add(row + "," + (manifest.Count > 1 ? string.Join("/", manifest) : "") + "," + ship.PilotId + PirateCrewManifest(db, ship));
                if (rows.Count >= ModAdvancedEconomy.FreightPerOrbit) break;
            }
            Flush(true);
            return dirty ? null : string.Join(";", rows);
        }

        internal static void RecordFreightHull(int orbit, int tag, int hull)
        {
            if (!Physical || hull <= 0 || WritesBlocked) return;
            var ship = shipments.Values.FirstOrDefault(s => s.FreightTag == tag && s.Orbit == orbit);
            if (ship == null) return;
            hull = Math.Clamp(hull, 1, 65535);
            if (ship.Hull == hull) return;
            ship.Hull = hull;
            dirty = true;
        }

        // A death can arrive while a station journal blocks profile writes. Do not let
        // the economic clock deliver that cargo before the death can be settled.
        static Dictionary<(int orbit, int tag), (int race, Vector3 position)> ReadPendingLosses(JObject root)
        {
            var pending = new Dictionary<(int, int), (int, Vector3)>();
            if (root["pendingFreightLosses"] == null && (long)root["version"] < 3) return pending;
            if (!(root["pendingFreightLosses"] is JArray losses)) throw new JsonException("Invalid pending freight losses.");
            foreach (var row in losses)
            {
                if (!(row is JObject o)) throw new JsonException("Invalid pending freight loss.");
                int orbit = (int)o["orbit"], tag = (int)o["tag"];
                var position = new Vector3((float)o["x"], (float)o["y"], (float)o["z"]);
                if (orbit < 0 || !ModAdvancedEconomy.IsFreightTag(tag) || !NetGuard.Finite(position))
                    throw new JsonException("Invalid freight loss position or tag.");
                pending.Add((orbit, tag), ((int)o["race"], position));
            }
            return pending;
        }

        static void RestorePendingLosses(Dictionary<(int orbit, int tag), (int race, Vector3 position)> losses)
        {
            pendingFreightLosses.Clear();
            foreach (var pair in losses) pendingFreightLosses.Add(pair.Key, pair.Value);
            nextLossRetry = 0;
        }

        internal static void ReportFreightLoss(int orbit, int tag, int race, Vector3 position)
        {
            if (!ModAdvancedEconomy.PhysicalFreight || !ModAdvancedEconomy.IsFreightTag(tag)) return;
            pendingFreightLosses[(orbit, tag)] = (race, position);
            dirty = true;
            RetryFreightLosses();
        }

        internal static bool RetryFreightLosses()
        {
            if (pendingFreightLosses.Count == 0) return true;
            if (WritesBlocked || Time.unscaledTime < nextLossRetry) return false;
            nextLossRetry = Time.unscaledTime + 1f;
            foreach (var pair in pendingFreightLosses.ToList())
            {
                pendingFreightLosses.Remove(pair.Key);   // The successful loss snapshot must not queue it again.
                dirty = true;
                if (!shipments.Values.Any(s => s.FreightTag == pair.Key.tag && s.Orbit == pair.Key.orbit)) continue;
                bool settled = false;
                try { settled = LoseFreight(pair.Key.orbit, pair.Key.tag, pair.Value.race, pair.Value.position); }
                finally { if (!settled) pendingFreightLosses.TryAdd(pair.Key, pair.Value); }
            }
            return pendingFreightLosses.Count == 0;
        }

        // A destroyed physical ship cannot later deliver. The absolute ledger is written before
        // accepting the loss; repeated reports and late reports from earlier orbits do nothing.
        static bool LoseFreight(int orbit, int tag, int race, Vector3 position)
        {
            // A saved death still has to settle after physical spawning is switched off.
            if (!Active || !ModAdvancedEconomy.IsFreightTag(tag) || WritesBlocked) return false;
            var pair = shipments.FirstOrDefault(p => p.Value.FreightTag == tag && p.Value.Orbit == orbit);
            if (pair.Value == null) return false;
            string[] keys = pair.Key.Split('|');
            int recoverable = ModAdvancedEconomy.FreightSalvageAmount(pair.Value.Amount, ModAdvancedEconomy.FreightSalvagePercent);
            var lines = CargoRows(pair.Key, pair.Value);
            var salvage = AllocateFreightMass(lines.Select(line => line.Amount).ToArray(), recoverable);
            var created = new List<int>();
            // All recoverable commodities get individual server-owned crates, committed
            // atomically with the loss of the original shipment.
            if (NetGuard.Position(position))
                for (int i = 0; i < lines.Count; i++)
                {
                    if (salvage[i] <= 0) continue;
                    int wreckTag = created.Count == 0 ? tag : NewFreightTag();
                    wrecks[wreckTag] = new FreightWreck { Orbit = orbit, Item = lines[i].Item, Amount = salvage[i], Race = race,
                        Position = position, Expires = DateTime.UtcNow.AddSeconds(ModAdvancedEconomy.FreightWreckLifetimeSeconds).Ticks };
                    created.Add(wreckTag);
                }
            shipments.Remove(pair.Key);
            dirty = true;
            Flush(true);
            if (!dirty)
            {
                if (keys.Length == 3 && ModWorld.TryResolveStation(keys[1], out int destination))
                    {
                    string report = $"Freighter destroyed near {NetNews.Place(orbit)}: {pair.Value.Amount} t bound for {NetNews.Place(destination)} lost.";
                    if (LocalActive) NetNews.Post(NetNews.Kind.Freight, report, destination);
                    else NetNews.Post(NetNews.Kind.Commerce, report, destination);
                }
                if (LifeActive) ModScripts.Raise("aLifeFreightDestroyed", tag, orbit, pair.Value.Amount);
                return true;
            }
            foreach (int wreckTag in created) wrecks.Remove(wreckTag);
            shipments.Add(pair.Key, pair.Value);
            return false;
        }

        internal static string FreightWreckManifest(int orbit)
        {
            if (!Physical || WritesBlocked) return null;
            long now = DateTime.UtcNow.Ticks;
            foreach (int tag in wrecks.Where(p => p.Value.Expires <= now).Select(p => p.Key).ToList())
            { wrecks.Remove(tag); dirty = true; }
            Flush(true);
            if (dirty) return null;
            var rows = new List<string>();
            foreach (var pair in wrecks.Where(p => p.Value.Orbit == orbit).OrderBy(p => p.Key).Take(16))
            {
                var w = pair.Value;
                if (!ModContent.TryResolveItem(w.Item, out int item)) continue;
                rows.Add(FormattableString.Invariant($"{pair.Key},{item},{w.Amount},{w.Race},{w.Position.x:R},{w.Position.y:R},{w.Position.z:R}"));
            }
            return string.Join(";", rows);
        }

        // Theft and wreck recovery use the same write-ahead journal as commodity purchases.
        // The client supplies only a requested amount; cargo is resolved from the live ledger.
        internal static void ClaimLocalFreight(int orbit, int tag, int requested, bool wreck)
        {
            if (!LocalActive || !Physical || requested <= 0) return;
            int room = Math.Min(requested, Math.Max(0, Shop.FreeCargo(Database.Shared)));
            if (room <= 0) return;
            if (wreck)
            {
                if (!wrecks.TryGetValue(tag, out var debris) || debris.Orbit != orbit ||
                    debris.Expires <= DateTime.UtcNow.Ticks || !ModContent.TryResolveItem(debris.Item, out int item)) return;
                int take = Math.Min(room, debris.Amount);
                debris.Amount -= take;
                if (debris.Amount == 0) wrecks.Remove(tag);
                Shop.AddToCargo(item, take);
            }
            else
            {
                var pair = shipments.FirstOrDefault(p => p.Value.Orbit == orbit && p.Value.FreightTag == tag);
                if (pair.Value == null) return;
                var ship = pair.Value;
                var row = CargoRows(pair.Key, ship).FirstOrDefault(c => c.Amount > 0 && ModContent.TryResolveItem(c.Item, out _));
                if (row == null || !ModContent.TryResolveItem(row.Item, out int item)) return;
                int take = Math.Min(room, row.Amount);
                row.Amount -= take; row.Resale = Math.Min(row.Resale, row.Amount);
                if (ship.RaidBase != 0) ship.RaidThieves.Add("local");
                ExcludeFreightEscort(ship, "local");
                SyncCargo(ship);
                if (ship.Amount == 0) shipments.Remove(pair.Key);
                Shop.AddToCargo(item, take);
                var keys = pair.Key.Split('|');
                if (ModWorld.TryResolveStation(keys[1], out int destination))
                    NetNews.Post(NetNews.Kind.Freight, $"Pirates stole {take} t of freight near {NetNews.Place(orbit)}, bound for {NetNews.Place(destination)}.", destination);
            }
            dirty = true;
            Flush(true);
        }

        internal static int ClaimFreight(NetPlayer pilot, string account, int tag, NetProxy proxy, int requested, out int item)
        {
            item = -1;
            if (!Physical || WritesBlocked || pilot == null || string.IsNullOrEmpty(account) ||
                requested <= 0 || !ModAdvancedEconomy.IsFreightTag(tag)) return 0;
            int orbit = pilot.Station;
            int room = NetProfiles.WreckSalvageCargoRoom(pilot, account);
            float reach = NetProfiles.WreckSalvageTractorReach(pilot);
            if (room <= 0 || reach <= 0f || !NetGuard.Position(pilot.Position)) return 0;
            int amount;
            if (proxy != null)
            {
                if (!proxy.IsSpawned || proxy.Station != orbit || proxy.EventTag != tag ||
                    !proxy.ScanVisible || !proxy.Status.Has(NetProxyStatus.EmpDisabled) ||
                    NetState.RunnerOf(orbit)?.OwnerClientId != proxy.OwnerClientId ||
                    !NetGuard.Position(proxy.WorldPosition) || (pilot.Position - proxy.WorldPosition).sqrMagnitude > reach * reach) return 0;
                var pair = shipments.FirstOrDefault(p => p.Value.FreightTag == tag && p.Value.Orbit == orbit);
                if (pair.Value == null) return 0;
                var keys = pair.Key.Split('|');
                var ship = pair.Value;
                var lines = CargoRows(pair.Key, ship);
                var line = lines.FirstOrDefault(row => ModContent.TryResolveItem(row.Item, out _));
                if (line == null || !ModContent.TryResolveItem(line.Item, out item)) return 0;
                // The existing claim RPC transfers one commodity per request.
                amount = ModAdvancedEconomy.FreightClaimAmount(line.Amount, room, requested);
                if (amount <= 0) return 0;
                var oldCargo = lines.Select(row => row.Copy()).ToList();
                bool newThief = ship.RaidBase != 0 && ship.RaidThieves.Add(account);
                bool oldEscortPaid = ship.EscortPaid;
                bool newEscortExcluded = ExcludeFreightEscort(ship, account);
                line.Amount -= amount; line.Resale = Math.Min(line.Resale, line.Amount);
                SyncCargo(ship);
                if (ship.Amount == 0) shipments.Remove(pair.Key);
                dirty = true;
                if (!NetPlayerStations.CommitEconomyTrade(account, item, amount, 0, null, 0, Snapshot()))
                {
                    ship.Cargo = oldCargo; SyncCargo(ship); shipments[pair.Key] = ship;
                    if (newThief) ship.RaidThieves.Remove(account);
                    if (newEscortExcluded) ship.EscortExcluded.Remove(account);
                    ship.EscortPaid = oldEscortPaid;
                    return 0;
                }
                if (amount > 0 && ModWorld.TryResolveStation(keys[1], out int destination))
                    NetNews.Post(NetNews.Kind.Commerce, $"Pirates stole {amount} t of freight near {NetNews.Place(orbit)}, bound for {NetNews.Place(destination)}.", destination, $"freight-theft:{tag}", 30f);
            }
            else
            {
                if (!wrecks.TryGetValue(tag, out var w) || w.Orbit != orbit || w.Expires <= DateTime.UtcNow.Ticks ||
                    (pilot.Position - w.Position).sqrMagnitude > reach * reach || !ModContent.TryResolveItem(w.Item, out item)) return 0;
                amount = ModAdvancedEconomy.FreightClaimAmount(w.Amount, room, requested);
                int oldAmount = w.Amount;
                w.Amount -= amount;
                if (w.Amount == 0) wrecks.Remove(tag);
                dirty = true;
                if (!NetPlayerStations.CommitEconomyTrade(account, item, amount, 0, null, 0, Snapshot()))
                {
                    w.Amount = oldAmount; wrecks[tag] = w;
                    return 0;
                }
            }
            return amount;
        }

        // Occupied legs do not advance while a freighter is disabled or still approaching its
        // lane endpoint. Unmaterialized legs use the ordinary lightweight economic clock.
        static Dictionary<(int orbit, int tag), NetProxy> PhysicalFreightProxies()
        {
            var result = new Dictionary<(int, int), NetProxy>();
            if (!Physical || LocalActive) return result;
            foreach (var proxy in NetProxy.FreightProxies)
            {
                if (proxy == null || !proxy.IsSpawned || !proxy.FlyingNow || !ModAdvancedEconomy.IsFreightTag(proxy.EventTag) ||
                    NetState.RunnerOf(proxy.Station)?.OwnerClientId != proxy.OwnerClientId) continue;
                result[(proxy.Station, proxy.EventTag)] = proxy;
            }
            return result;
        }

        static bool FreightLegReady(Database db, Shipment ship, Dictionary<(int orbit, int tag), NetProxy> proxies)
        {
            if (!proxies.TryGetValue((ship.Orbit, ship.FreightTag), out var proxy)) return true;
            if (proxy.Status.Has(NetProxyStatus.EmpDisabled)) return false;
            var route = proxy.Spec?.spec?.route;
            if (route == null || route.points.Count == 0 || !proxy.ScanVisible) return false;
            var layout = GoF2Remake.World.OrbitLayout.Build(db, ship.Orbit);
            Vector3 end = GoF2Remake.World.OrbitLayout.ToUnity(layout.Place(route.points[0]));
            return NetGuard.Position(proxy.WorldPosition) && (proxy.WorldPosition - end).sqrMagnitude < 500f * 500f;
        }

        // Same-system commerce is an atomic ledger transfer: no freighter, jumpgate, route or travel timer.
        // Preserve stock, resale provenance and import distance; no artificial production or duplicated cargo.
        internal static void TickLocalOrbitTrade(Database db, Func<int, bool> participates, HashSet<int> changed)
        {
            if (!ModAdvancedEconomy.LocalOrbitTrade) return;
            Load();
            var incoming = new Dictionary<(int station, int item), int>();
            foreach (var pair in shipments)
            {
                var endpoints = pair.Key.Split('|');
                if (endpoints.Length != 3 || !ModWorld.TryResolveStation(endpoints[1], out int destination)) continue;
                foreach (var line in CargoRows(pair.Key, pair.Value))
                    if (ModContent.TryResolveItem(line.Item, out int item)) AdjustIncoming(incoming, destination, item, line.Amount);
            }

            var markets = new Dictionary<(int system, int item), List<(int station, ModAdvancedEconomy.Rule rule, Balance balance)>>();
            foreach (int station in ModAdvancedEconomy.Stations)
            {
                if (!participates(station)) continue;
                int system = Shop.SystemOf(db, station);
                foreach (var rule in ModAdvancedEconomy.At(station).Values)
                {
                    if (!ModAdvancedEconomy.Eligible(db, rule.Item)) continue;
                    var key = (system, rule.Item);
                    if (!markets.TryGetValue(key, out var rows))
                        markets[key] = rows = new List<(int, ModAdvancedEconomy.Rule, Balance)>();
                    rows.Add((station, rule, Get(station, rule)));
                }
            }
            foreach (var rows in markets.Values)
            {
                if (rows.Count < 2) continue;
                // Most undersupplied markets buy first. Suppliers retain their own target inventory.
                var sources = rows.Where(x => x.balance.Amount > x.rule.Target)
                    .OrderByDescending(x => (double)x.balance.Amount / x.rule.Target).ThenBy(x => x.station).ToArray();
                if (sources.Length == 0) continue;
                var destinations = rows.Where(x => x.balance.Amount < x.rule.Target)
                    .OrderBy(x => (double)x.balance.Amount / x.rule.Target).ThenBy(x => x.station).ToArray();
                foreach (var dest in destinations)
                {
                    incoming.TryGetValue((dest.station, dest.rule.Item), out int reserved);
                    int budget = Math.Max(1, (int)((long)dest.rule.Target * ModAdvancedEconomy.LocalTradeCapacityPercent / 100));
                    foreach (var source in sources)
                    {
                        if (budget <= 0) break;
                        int count = Math.Min(budget, ModAdvancedEconomy.LocalTransferAmount(source.balance.Amount,
                            source.rule.Target, dest.balance.Amount, dest.rule.Target, reserved, ModAdvancedEconomy.LocalTradeCapacityPercent));
                        if (count <= 0) continue;
                        int resale = Math.Min(count, source.balance.Resale);
                        int old = dest.balance.Amount;
                        int hops = (int)Math.Round(((long)old * dest.balance.ImportHops +
                            (long)count * source.balance.ImportHops) / (double)(old + count));
                        Set(source.station, source.rule, source.balance.Amount - count, source.balance.Resale - resale);
                        Set(dest.station, dest.rule, old + count, dest.balance.Resale + resale);
                        dest.balance.ImportHops = hops;
                        budget -= count;
                        changed.Add(source.station); changed.Add(dest.station);
                    }
                }
            }
        }

        // A route carries at most one finite shipment. Debits, cargo in transit and arrivals live in the same snapshot.
        // A disabled or removed route freezes its shipment; it never silently redirects cargo to another endpoint.
        internal static Dictionary<(int station, int item), int> TickTrade(Database db, Func<int, bool> participates, Func<int, int> pressure, HashSet<int> changed, AdvancedEconomyRoutes graph, bool advance = true, bool dispatch = true)
        {
            if (!ModAdvancedEconomy.RegionalTrade) return new Dictionary<(int station, int item), int>();
            Load();
            if (!dispatch && shipments.Count == 0) return new Dictionary<(int station, int item), int>();
            var routes = ModAdvancedEconomy.Routes.Where(r => dispatch || shipments.ContainsKey(RouteKey(r))).ToList();
            var keys = new HashSet<string>(routes.Select(RouteKey));
            var configuredKeys = new HashSet<string>(ModAdvancedEconomy.Routes.Select(RouteKey));
            // Restore previously dispatched automatic routes even if they no longer have
            // a surplus. A disconnected route keeps its cargo until a path reopens.
            if (ModAdvancedEconomy.AutomaticRoutes)
            {
                foreach (string key in shipments.Keys)
                {
                    var parts = key.Split('|');
                    if (parts.Length != 3 || !ModWorld.TryResolveStation(parts[0], out int source) ||
                        !ModWorld.TryResolveStation(parts[1], out int destination) ||
                        !ModContent.TryResolveItem(parts[2], out int item)) continue;
                    var route = new ModAdvancedEconomy.Route(source, destination, item,
                        ModAdvancedEconomy.AutoCapacity, 1, ModAdvancedEconomy.AutoWarLoss);
                    if (keys.Add(key)) routes.Add(route);
                }
                if (dispatch)
                {
                    // Discover destinations with deficits and sources with surpluses, grouped
                    // by commodity. Only one automatically selected supplier per deficit per tick.
                    var suppliers = new Dictionary<int, List<int>>();
                    var deficits = new List<(int station, int item)>();
                    foreach (int station in ModAdvancedEconomy.Stations.OrderBy(s => s))
                    {
                        if (!participates(station)) continue;
                        foreach (var rule in ModAdvancedEconomy.At(station).Values.OrderBy(r => r.Item))
                        {
                            if (!ModAdvancedEconomy.Eligible(db, rule.Item)) continue;
                            int amount = Get(station, rule).Amount;
                            if (amount > rule.Target)
                            {
                                if (!suppliers.TryGetValue(rule.Item, out var sources))
                                    suppliers[rule.Item] = sources = new List<int>();
                                sources.Add(station);
                            }
                            else if (amount < rule.Target) deficits.Add((station, rule.Item));
                        }
                    }
                    foreach (var deficit in deficits)
                    {
                        if (!suppliers.TryGetValue(deficit.item, out var sources)) continue;
                        int destinationSystem = Shop.SystemOf(db, deficit.station);
                        int best = -1, bestHops = int.MaxValue;
                        foreach (int source in sources)
                        {
                            int sourceSystem = Shop.SystemOf(db, source);
                            if (ModAdvancedEconomy.LocalOrbitTrade && sourceSystem == destinationSystem) continue;
                            int hops = graph.Distance(sourceSystem, destinationSystem);
                            if (hops < 0 || hops > ModAdvancedEconomy.MaxAutoHops || hops >= bestHops) continue;
                            best = source; bestHops = hops;
                        }
                        if (best < 0) continue;
                        var route = new ModAdvancedEconomy.Route(best, deficit.station, deficit.item,
                            ModAdvancedEconomy.AutoCapacity, 1, ModAdvancedEconomy.AutoWarLoss);
                        if (keys.Add(RouteKey(route))) routes.Add(route);
                    }
                }
            }
            var incoming = new Dictionary<(int station, int item), int>();
            foreach (var pair in shipments)
            {
                var endpoints = pair.Key.Split('|');
                if (!ModWorld.TryResolveStation(endpoints[0], out int source) || !participates(source) ||
                    !ModWorld.TryResolveStation(endpoints[1], out int destination) || !participates(destination)) continue;
                foreach (var line in CargoRows(pair.Key, pair.Value))
                    if (ModContent.TryResolveItem(line.Item, out int item)) AdjustIncoming(incoming, destination, item, line.Amount);
            }
            var activeCargo = dispatch ? ActiveCargoRoutes() : null;
            var systemPressure = new Dictionary<int, int>();
            bool physical = Physical;
            var freightProxies = advance && physical ? PhysicalFreightProxies() : null;
            foreach (var route in routes)
            {
                if (!participates(route.Source) || !participates(route.Destination) ||
                    !ModAdvancedEconomy.Eligible(db, route.Item)) continue;
                var from = ModAdvancedEconomy.At(route.Source);
                var to = ModAdvancedEconomy.At(route.Destination);
                if (from == null || to == null || !from.TryGetValue(route.Item, out var sourceRule) ||
                    !to.TryGetValue(route.Item, out var destinationRule)) continue;
                string key = RouteKey(route);
                shipments.TryGetValue(key, out var shipment);
                // Keep already launched shipments alive, but never launch another same-system freighter.
                if (shipment == null && ModAdvancedEconomy.LocalOrbitTrade && Shop.SystemOf(db, route.Source) == Shop.SystemOf(db, route.Destination)) continue;
                if (shipment != null && !advance) continue;
                if (shipment == null && (!dispatch || activeCargo.Contains(key) || (physical && ModAdvancedEconomy.FreightMixedShipments))) continue;
                int origin = physical && shipment != null && shipment.RemainingSeconds >= 0 ? shipment.Orbit : route.Source;
                var originStation = db.Stations.Find(s => s.index == origin);
                var destinationStation = db.Stations.Find(s => s.index == route.Destination);
                if (originStation == null || destinationStation == null) continue;
                var path = graph.Path(originStation.system, destinationStation.system);
                if (path == null)
                {
                    if (physical && shipment != null) { EnsureFreightRaid(db, shipment); SendDistress(db, route, shipment); ObserveFreightDelay(route, shipment, 1); }
                    continue;
                }
                var source = Get(route.Source, sourceRule);
                var destination = Get(route.Destination, destinationRule);
                var incomingKey = (route.Destination, route.Item);
                incoming.TryGetValue(incomingKey, out int reserved);
                if (shipment != null)
                {
                    var cargo = CargoRows(key, shipment);
                    // A removed commodity rule or route freezes the manifest, rather
                    // than silently destroying or redirecting the cargo.
                    if (cargo.Any(line => !ModContent.TryResolveItem(line.Item, out int item) ||
                        !ModAdvancedEconomy.Eligible(db, item) || !from.ContainsKey(item) || !to.ContainsKey(item) ||
                        (!ModAdvancedEconomy.AutomaticRoutes && !configuredKeys.Contains(CargoRouteKey(key, line.Item))))) continue;
                    bool unloadRoom = cargo.Any(line => ModContent.TryResolveItem(line.Item, out int item) &&
                        Get(route.Destination, to[item]).Amount < to[item].Maximum);
                    if (physical)
                    {
                        int delay = freightProxies.TryGetValue((shipment.Orbit, shipment.FreightTag), out var freightProxy) && freightProxy.Status.Has(NetProxyStatus.EmpDisabled) ? 2 :
                            shipment.Orbit == route.Destination && !unloadRoom ? 3 : 0;
                        ObserveFreightDelay(route, shipment, delay);
                        // Cargo reservations are adjusted only when a raid actually removes cargo.
                        bool arrived = AdvanceFreight(db, route, shipment, path, freightProxies, incoming, unloadRoom);
                        if (shipment.Amount == 0) { shipments.Remove(key); dirty = true; continue; }
                        if (!arrived) continue;
                    }
                    else
                    {
                        if (shipment.RemainingSeconds >= 0) { shipment.RemainingSeconds = -1; dirty = true; }
                        if (shipment.Ticks > 0) { shipment.Ticks--; dirty = true; }
                        if (shipment.Ticks > 0) continue;
                    }
                    foreach (var line in cargo)
                    {
                        if (!ModContent.TryResolveItem(line.Item, out int item) || !to.TryGetValue(item, out var rule)) continue;
                        var balance = Get(route.Destination, rule);
                        int delivered = Math.Min(line.Amount, rule.Maximum - balance.Amount);
                        if (delivered <= 0) continue;
                        int resale = Math.Min(delivered, line.Resale);
                        int hops = (int)Math.Round(((long)balance.Amount * balance.ImportHops +
                            (long)delivered * shipment.Hops) / (double)(balance.Amount + delivered));
                        Set(route.Destination, rule, balance.Amount + delivered, balance.Resale + resale);
                        balance.ImportHops = hops;
                        line.Amount -= delivered; line.Resale -= resale;
                        AdjustIncoming(incoming, route.Destination, item, -delivered);
                        changed.Add(route.Destination);
                        dirty = true;
                    }
                    SyncCargo(shipment);
                    if (shipment.Amount == 0)
                    {
                        if (physical)
                        {
                            ParkPilot(shipment, route.Destination);
                            if (LifeActive) ModScripts.Raise("aLifeFreightDelivered", shipment.FreightTag, route.Source, route.Destination);
                        }
                        shipments.Remove(key); dirty = true;
                    }
                    // A full market holds only its undelivered commodity aboard.
                    continue;
                }
                int routePressure = Math.Max(pressure(route.Source), pressure(route.Destination));
                foreach (int system in path)
                {
                    if (!systemPressure.TryGetValue(system, out int p))
                        systemPressure[system] = p = ModAdvancedEconomy.SystemPressure(db, system);
                    routePressure = Math.Max(routePressure, p);
                }
                int send = ModAdvancedEconomy.DispatchAmount(source.Amount, sourceRule.Target,
                    destination.Amount + reserved, destinationRule.Target, route.Capacity);
                if (send <= 0) continue;
                int fleetRace = -1;
                ModAdvancedEconomy.FreightHull fleetHull = null;
                if (physical)
                {
                    fleetRace = OriginRace(db, route.Source);
                    var available = ModAdvancedEconomy.FreightFleet(fleetRace).Where(hull => db.Ship(hull.Ship) != null).ToArray();
                    bool emergency = ModAdvancedEconomy.FreightEmergencyDispatch &&
                        ModAdvancedEconomy.FreightStockCritical(destination.Amount, reserved, destinationRule.Target,
                            ModAdvancedEconomy.FreightCriticalStock);
                    fleetHull = ModAdvancedEconomy.PickDispatchHull(available, send, route.Capacity, destinationRule.Target,
                        ModAdvancedEconomy.FreightMinimumShipment, ModAdvancedEconomy.FreightMinimumUtilization,
                        emergency, UnityEngine.Random.Range(0, int.MaxValue));
                    if (fleetHull == null) continue;
                    send = Math.Min(send, fleetHull.Capacity);
                }
                int resaleSent = Math.Min(send, source.Resale);
                int survive = ModAdvancedEconomy.SurvivingCargo(send, route.WarLossPercent,
                    routePressure);
                Set(route.Source, sourceRule, source.Amount - send, source.Resale - resaleSent);
                changed.Add(route.Source);
                if (survive > 0)
                {
                    int resaleSurvives = Math.Min(resaleSent, survive);
                    var dispatched = new Shipment { Amount = survive, Resale = resaleSurvives,
                        Ticks = Math.Min(96, Math.Max(route.TravelTicks, Math.Max(1, path.Count - 1) * ModAdvancedEconomy.TicksPerHop)),
                        Hops = Math.Min(96, path.Count - 1) };
                    if (physical)
                    {
                        dispatched.FreightTag = NewFreightTag();
                        dispatched.Bulk = survive > ModAdvancedEconomy.CormorantCapacity;
                        dispatched.Orbit = route.Source;
                        dispatched.RemainingSeconds = TravelSeconds();
                        AssignFleet(dispatched, fleetRace, fleetHull);
                        AssignPilot(dispatched, route.Source, true);
                        EnsureFreightRaid(db, dispatched);
                        SendDistress(db, route, dispatched);
                    }
                    shipments[key] = dispatched;
                    if (physical && LifeActive) ModScripts.Raise("aLifeFreightDispatched", dispatched.FreightTag, route.Source, route.Destination, dispatched.Amount);
                    incoming[incomingKey] = reserved + survive;
                    dirty = true;
                }
            }
            if (physical && dispatch && ModAdvancedEconomy.FreightMixedShipments)
                DispatchMixedFreight(db, routes, participates, pressure, changed, graph, incoming, systemPressure);
            return incoming;
        }

        // Consolidate identical endpoints. Preserve individual source balances,
        // destination deficits, route capacity and war losses.
        static void DispatchMixedFreight(Database db, List<ModAdvancedEconomy.Route> routes,
            Func<int, bool> participates, Func<int, int> pressure, HashSet<int> changed,
            AdvancedEconomyRoutes graph, Dictionary<(int station, int item), int> incoming, Dictionary<int, int> systemPressure)
        {
            var active = ActiveCargoRoutes();
            foreach (var group in routes.GroupBy(r => (source: r.Source, destination: r.Destination)))
            {
                int source = group.Key.source, destination = group.Key.destination;
                if (!participates(source) || !participates(destination)) continue;
                if (ModAdvancedEconomy.LocalOrbitTrade && Shop.SystemOf(db, source) == Shop.SystemOf(db, destination)) continue;
                var from = ModAdvancedEconomy.At(source);
                var to = ModAdvancedEconomy.At(destination);
                if (from == null || to == null) continue;
                var path = graph.Path(Shop.SystemOf(db, source), Shop.SystemOf(db, destination));
                if (path == null || path.Count == 0) continue;

                var candidates = new List<(ModAdvancedEconomy.Route route, ModAdvancedEconomy.Rule rule, int amount, bool critical, int possible, int need)>();
                foreach (var route in group)
                {
                    if (active.Contains(RouteKey(route)) || !ModAdvancedEconomy.Eligible(db, route.Item) ||
                        !from.TryGetValue(route.Item, out var sourceRule) || !to.TryGetValue(route.Item, out var targetRule)) continue;
                    int stock = Get(destination, targetRule).Amount;
                    incoming.TryGetValue((destination, route.Item), out int reserved);
                    int amount = ModAdvancedEconomy.DispatchAmount(Get(source, sourceRule).Amount, sourceRule.Target,
                        stock + reserved, targetRule.Target, route.Capacity);
                    if (amount <= 0) continue;
                    bool critical = ModAdvancedEconomy.FreightEmergencyDispatch &&
                        ModAdvancedEconomy.FreightStockCritical(stock, reserved, targetRule.Target, ModAdvancedEconomy.FreightCriticalStock);
                    int need = (int)((long)Math.Max(0, targetRule.Target - stock - reserved) * 100 / Math.Max(1, targetRule.Target));
                    candidates.Add((route, sourceRule, amount, critical, Math.Min(route.Capacity, targetRule.Target), need));
                }
                var selected = candidates.OrderByDescending(x => x.critical).ThenByDescending(x => x.need)
                    .ThenByDescending(x => x.amount).ThenBy(x => x.route.Item).Take(ModAdvancedEconomy.MaxFreightCargoKinds).ToArray();
                if (selected.Length == 0) continue;
                int requested = (int)Math.Min(ModAdvancedEconomy.MaxStock, selected.Sum(x => (long)x.amount));
                int possible = (int)Math.Min(ModAdvancedEconomy.MaxStock, selected.Sum(x => (long)x.possible));
                int race = OriginRace(db, source);
                var fleet = ModAdvancedEconomy.FreightFleet(race).Where(h => db.Ship(h.Ship) != null).ToArray();
                var hull = ModAdvancedEconomy.PickDispatchHull(fleet, requested, possible, possible,
                    ModAdvancedEconomy.FreightMinimumShipment, ModAdvancedEconomy.FreightMinimumUtilization,
                    selected.Any(x => x.critical), UnityEngine.Random.Range(0, int.MaxValue));
                if (hull == null) continue;

                int routePressure = Math.Max(pressure(source), pressure(destination));
                foreach (int system in path)
                {
                    if (!systemPressure.TryGetValue(system, out int p))
                        systemPressure[system] = p = ModAdvancedEconomy.SystemPressure(db, system);
                    routePressure = Math.Max(routePressure, p);
                }

                // Emergency goods take precedence; remaining hold space is shared
                // proportionally so a big commodity does not crowd out all smaller loads.
                int room = Math.Min(requested, hull.Capacity);
                var urgent = AllocateFreightMass(selected.Select(x => x.critical ? x.amount : 0).ToArray(), room);
                var normal = AllocateFreightMass(selected.Select(x => x.critical ? 0 : x.amount).ToArray(), room - urgent.Sum());
                var dispatched = new Shipment { Cargo = new List<CargoLine>(), Hops = Math.Min(96, path.Count - 1) };
                ModAdvancedEconomy.Route anchor = null;
                for (int i = 0; i < selected.Length; i++)
                {
                    var candidate = selected[i];
                    int send = urgent[i] + normal[i];
                    if (send <= 0) continue;
                    var balance = Get(source, candidate.rule);
                    int resale = Math.Min(send, balance.Resale);
                    int survive = ModAdvancedEconomy.SurvivingCargo(send, candidate.route.WarLossPercent, routePressure);
                    Set(source, candidate.rule, balance.Amount - send, balance.Resale - resale);
                    changed.Add(source);
                    if (survive <= 0) continue;
                    if (anchor == null) anchor = candidate.route;
                    dispatched.Cargo.Add(new CargoLine(StableKey(source, candidate.route.Item).Item, survive, Math.Min(resale, survive)));
                    dispatched.Ticks = Math.Max(dispatched.Ticks, Math.Min(96, Math.Max(candidate.route.TravelTicks,
                        Math.Max(1, path.Count - 1) * ModAdvancedEconomy.TicksPerHop)));
                    active.Add(RouteKey(candidate.route));
                    AdjustIncoming(incoming, destination, candidate.route.Item, survive);
                }
                if (anchor == null) continue;
                SyncCargo(dispatched);
                dispatched.FreightTag = NewFreightTag();
                dispatched.Bulk = dispatched.Amount > ModAdvancedEconomy.CormorantCapacity;
                dispatched.Orbit = source;
                dispatched.RemainingSeconds = TravelSeconds();
                AssignFleet(dispatched, race, hull);
                AssignPilot(dispatched, source, true);
                shipments.Add(RouteKey(anchor), dispatched);
                if (LifeActive) ModScripts.Raise("aLifeFreightDispatched", dispatched.FreightTag, source, destination, dispatched.Amount);
                EnsureFreightRaid(db, dispatched);
                SendDistress(db, anchor, dispatched);
                dirty = true;
            }
        }

        static Dictionary<string, long> ReadNpcOreReceipts(JObject root)
        {
            var receipts = new Dictionary<string, long>(StringComparer.Ordinal);
            var token = root["npcOreReceipts"];
            if (token == null) return receipts;
            if (!(token is JObject rows)) throw new JsonException("Invalid NPC ore receipts.");
            foreach (var row in rows.Properties())
            {
                if (row.Value.Type != JTokenType.Integer || (long)row.Value < 0)
                    throw new JsonException("Invalid NPC ore receipt.");
                receipts.Add(row.Name, (long)row.Value);
            }
            return receipts;
        }

        internal static int ReceiveNpcOre(int station, int item, string route, long delivered, string legacy = null)
        {
            if (!Active || WritesBlocked || delivered <= 0 ||
                ModAdvancedEconomy.At(station)?.TryGetValue(item, out var rule) != true) return 0;
            Load();
            if (readFailed) return 0;
            npcOreReceipts.TryGetValue(route, out long credited);
            if (legacy != null && npcOreReceipts.TryGetValue(legacy, out long previous))
            {
                npcOreReceipts[route] = credited = Math.Max(credited, previous);
                npcOreReceipts.Remove(legacy);
                dirty = true;
            }
            if (credited >= delivered) return 0;

            var balance = Get(station, rule);
            int amount = (int)Math.Min(delivered - credited, rule.Maximum - balance.Amount);
            if (amount <= 0) return 0;
            Set(station, rule, balance.Amount + amount, balance.Resale);
            npcOreReceipts[route] = credited + amount;
            dirty = true;
            return amount;
        }

        internal static Balance Get(int station, ModAdvancedEconomy.Rule rule)
        {
            Load();
            var runtimeKey = (station, rule.Item);
            if (live.TryGetValue(runtimeKey, out var balance)) return balance;
            var stable = StableKey(station, rule.Item);
            if (!balances.TryGetValue(stable, out balance))
            {
                balance = new Balance(rule.Initial, 0, rule.Maximum);
                balances.Add(stable, balance);
                dirty = true;
            }
            else if (balance.Set(balance.Amount, balance.Resale, rule.Maximum)) dirty = true;
            live[runtimeKey] = balance;
            return balance;
        }

        internal static void Set(int station, ModAdvancedEconomy.Rule rule, int amount, int resale)
        {
            if (Get(station, rule).Set(amount, resale, rule.Maximum)) dirty = true;
        }

        internal static bool CanJournal
        {
            get { Load(); return (LocalActive ? ModAdvancedEconomy.SaveInventory : path != null) && !readFailed; }
        }

        internal static string Snapshot()
        {
            var rows = new JArray();
            foreach (var pair in balances)
                rows.Add(new JObject { ["station"] = pair.Key.Station, ["item"] = pair.Key.Item,
                    ["amount"] = pair.Value.Amount, ["resale"] = pair.Value.Resale, ["importHops"] = pair.Value.ImportHops });
            var cargo = new JArray();
            foreach (var pair in shipments)
                cargo.Add(new JObject { ["key"] = pair.Key, ["amount"] = pair.Value.Amount,
                    ["resale"] = pair.Value.Resale, ["ticks"] = pair.Value.Ticks, ["hops"] = pair.Value.Hops, ["freightTag"] = pair.Value.FreightTag,
                    ["cargo"] = new JArray(CargoRows(pair.Key, pair.Value).Select(line => new JObject { ["item"] = line.Item, ["amount"] = line.Amount, ["resale"] = line.Resale })),
                    ["orbit"] = pair.Value.Orbit, ["totalTicks"] = pair.Value.TotalTicks, ["bulk"] = pair.Value.Bulk, ["hull"] = pair.Value.Hull,
                    ["remainingSeconds"] = pair.Value.RemainingSeconds, ["fleetRace"] = pair.Value.FleetRace,
                    ["fleetHull"] = pair.Value.FleetHull, ["fleetSpeed"] = pair.Value.FleetSpeed,
                    ["pilotId"] = pair.Value.PilotId, ["completedTrips"] = pair.Value.CompletedTrips,
                    ["escortPaid"] = pair.Value.EscortPaid, ["escortExcluded"] = new JArray(pair.Value.EscortExcluded),
                    ["raidOrbit"] = pair.Value.RaidOrbit, ["raidBase"] = pair.Value.RaidBase, ["raidCrewId"] = pair.Value.RaidCrewId, ["raidDistressPosted"] = pair.Value.RaidDistressPosted,
                    ["raidDead"] = pair.Value.RaidDead, ["raidPlayerKills"] = pair.Value.RaidPlayerKills,
                    ["raidContributors"] = new JArray(pair.Value.RaidContributors), ["raidThieves"] = new JArray(pair.Value.RaidThieves),
                    ["raidObservationSeconds"] = pair.Value.RaidObservationSeconds, ["delayReason"] = pair.Value.DelayReason, ["delaySeconds"] = pair.Value.DelaySeconds });
            var debris = new JArray();
            foreach (var pair in wrecks)
            {
                var w = pair.Value;
                debris.Add(new JObject { ["tag"] = pair.Key, ["orbit"] = w.Orbit, ["amount"] = w.Amount, ["item"] = w.Item,
                    ["race"] = w.Race, ["expires"] = w.Expires, ["x"] = w.Position.x, ["y"] = w.Position.y, ["z"] = w.Position.z });
            }
            var rewards = new JArray(rescueRewards.Select(pair => new JObject { ["account"] = pair.Key, ["credits"] = pair.Value }));
            var parked = new JArray(idlePilots.Select(p => new JObject { ["id"] = p.Id, ["station"] = p.Station,
                ["race"] = p.Race, ["hull"] = p.Hull, ["trips"] = p.Trips, ["readyAt"] = p.ReadyAt }));
            var root = new JObject { ["version"] = pendingFreightLosses.Count == 0 ? 2 : 3, ["rows"] = rows, ["shipments"] = cargo, ["freightWrecks"] = debris,
                ["rescueRewards"] = rewards, ["idleFreightPilots"] = parked, ["npcOreReceipts"] = JObject.FromObject(npcOreReceipts) };
            WriteLosses(root, pendingFreightLosses);
            WriteLifeRoster(root);
            return root.ToString(Formatting.None);
        }

        static void WriteLosses(JObject root, Dictionary<(int orbit, int tag), (int race, Vector3 position)> losses)
        {
            if (losses.Count > 0 && (long)root["version"] == 2) root["version"] = 3;
            root["pendingFreightLosses"] = new JArray(losses.Select(p => new JObject {
                ["orbit"] = p.Key.orbit, ["tag"] = p.Key.tag, ["race"] = p.Value.race,
                ["x"] = p.Value.position.x, ["y"] = p.Value.position.y, ["z"] = p.Value.position.z }));
        }

        static bool WriteSnapshot(string target, string json, bool pending)
        {
            if (!pending) return NetProfiles.Write(target, json);
            // Older hosts also try .bak. Prepare the compatible backup before committing the primary.
            return NetProfiles.Write(target + ".bak", json) && NetProfiles.WriteKeepingBackup(target, json);
        }

        // The station/profile write-ahead journal includes the entire economy snapshot.
        // Recovery uses absolute targets and therefore cannot debit or credit stock twice.
        // Validate and decode before applying any participant's durable balances.
        // Keep the validated snapshot for the subsequent write rather than parsing it
        // a second time. The journal still contains the complete absolute state.
        internal static bool TryPrepareJournalSnapshot(string json, out Func<bool, bool> persist)
        {
            persist = null;
            try
            {
                var root = JObject.Parse(json);
                var parsed = ReadRows(root);
                var cargo = ReadShipments(root);
                var parked = ReadIdlePilots(root, cargo);
                var roster = ReadLifeRoster(root, cargo);
                var debris = ReadWrecks(root);
                var losses = ReadPendingLosses(root);
                var rewards = ReadRescueRewards(root);
                var oreReceipts = ReadNpcOreReceipts(root);
                ValidateFreightIdentities(cargo, debris);
                persist = recover =>
                {
                    if (string.IsNullOrEmpty(NetProfiles.Folder)) return false;
                    string target = Path.Combine(NetProfiles.Folder, "advanced-economy-stock.json");
                    var merged = new Dictionary<(int orbit, int tag), (int race, Vector3 position)>(losses);
                    // A ship can die while the journal blocks writes. Publish those reports with the recovered state.
                    if (loaded)
                        foreach (var pair in pendingFreightLosses) merged[pair.Key] = pair.Value;
                    var snapshot = (JObject)root.DeepClone();
                    WriteLosses(snapshot, merged);
                    if (!WriteSnapshot(target, snapshot.ToString(Formatting.None), merged.Count > 0)) return false;
                    if (recover && loaded)
                    {
                        balances.Clear(); live.Clear(); shipments.Clear(); idlePilots.Clear(); wrecks.Clear(); rescueRewards.Clear();
                        npcOreReceipts.Clear();
                        foreach (var pair in parsed) balances.Add(pair.Key, pair.Value);
                        foreach (var pair in cargo) shipments.Add(pair.Key, pair.Value);
                        idlePilots.AddRange(parked);
                        life = roster;
                        foreach (var pair in debris) wrecks.Add(pair.Key, pair.Value);
                        RestorePendingLosses(merged);
                        foreach (var pair in rewards) rescueRewards.Add(pair.Key, pair.Value);
                        foreach (var pair in oreReceipts) npcOreReceipts.Add(pair.Key, pair.Value);
                    }
                    dirty = false;
                    return true;
                };
                return true;
            }
            catch (Exception e) { Debug.LogWarning($"Advanced economy: invalid journal snapshot ({e.Message})."); return false; }
        }

        internal static bool ValidateJournalSnapshot(string json) => TryPrepareJournalSnapshot(json, out _);

        internal static bool PersistJournalSnapshot(string json, bool recover) =>
            TryPrepareJournalSnapshot(json, out var persist) && persist(recover);

        internal static void Flush(bool force = false)
        {
            if (LocalActive)
            {
                if (!loaded || readFailed) return;
                if (rescueRewards.TryGetValue("local", out long reward))
                {
                    rescueRewards.Remove("local");
                    Session.AddCredits(reward);
                    GoF2Remake.UI.UiHooks.RefreshStationCredits?.Invoke();
                    dirty = true;
                }
                if (dirty && (force || freightNews.Count > 0 || Time.unscaledTime >= nextSave))
                {
                    if (ModAdvancedEconomy.SaveInventory) Session.ScriptData[LocalSaveKey] = Snapshot();
                    dirty = false; nextSave = Time.unscaledTime + 10f;
                }
                foreach (var entry in freightNews)
                    if (entry.destination >= 0 && entry.text.StartsWith("Freight bound for ", StringComparison.Ordinal) &&
                        (entry.text.Contains(" destroyed; ") || entry.text.Contains(" raided; ")))
                        NetNews.Post(NetNews.Kind.Freight, entry.text, entry.destination);
                freightNews.Clear();
                return;
            }
            if (!loaded || readFailed || path == null || WritesBlocked ||
                (!force && (!Active || !ModAdvancedEconomy.SaveInventory || (freightNews.Count == 0 && Time.unscaledTime < nextSave)))) return;
            if (dirty)
            {
                nextSave = Time.unscaledTime + 10f;
                if (WriteSnapshot(path, Snapshot(), pendingFreightLosses.Count > 0)) dirty = false;
            }
            if (dirty) return;
            foreach (var entry in freightNews) NetNews.PostFreight(entry.text, entry.station, entry.destination);
            freightNews.Clear();
            SettleRescueRewards();
            if (distressSent.Count > shipments.Count + 16)
            {
                var active = new HashSet<int>(shipments.Values.Where(s => s.RaidBase != 0).Select(s => s.RaidBase));
                foreach (int tag in distressSent.Keys.Where(t => !active.Contains(t)).ToList()) distressSent.Remove(tag);
            }
        }
    }
}
