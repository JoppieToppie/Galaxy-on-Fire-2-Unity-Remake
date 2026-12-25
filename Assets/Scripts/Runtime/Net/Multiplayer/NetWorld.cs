// NetWorld.cs
// Remake (the user's request 2026-11-29: server-wide events, long-running events players come back for, content the
// community can make; docs/notes/multiplayer-progression.md "World director"): the server's world director.
// - Operations: a long arc of community goals (deliver goods to a station, destroy ships or pirates, mine ore, finish
//   missions, make trade profit), each phase open until its target is reached or its days run out, paid to every pilot who
//   helped by how far the server got and how much they gave; the last phase ends in its climax battle, announced for the
//   next full hour, and a short rest before the next operation.
// - World events: battles at a station (pirate armadas, Vossk strikes, fleet battles, a graph of the community's) every
//   few hours and as an operation's climax, announced 10 minutes ahead, paid by points (kills, the boss) and presence; a
//   win gives the whole server a renown bonus for some hours.
// - The weekly renown board from the pilots' cards, last week's top three kept.
// The orbit's authority builds the battle's ships (NetOrbitWorld); the server counts them through their NetProxies'
// batch tags (EventHost.EventShips, as the event graphs count theirs). What runs is data (WorldDefs, .gof2world files).
// Saved in world.json beside the profiles when the server keeps them; a session without profiles runs it in memory.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Events;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class NetWorld
    {
        /// <summary>Batch tags of the world events: TagBase + id x 4 (the event graphs' own batches stay far below).</summary>
        public const int TagBase = 2000000;
        const double AnnounceSeconds = 600, RestSeconds = 6 * 3600, KeepEndedSeconds = 900;
        const float PresenceForReward = 120f;

        static WorldSave save;
        static bool running, dirty;
        static float tickTimer, saveTimer, boardTimer, pendingTimer;
        static string published;
        static readonly System.Random rng = new System.Random();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { save = null; running = dirty = false; published = null; }

        static double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        static string PathOf => Path.Combine(NetProfiles.Folder ?? "", "world.json");
        static string X(string key, string english) => Localization.Extra(key, english);

        /// <summary>The director runs: a free-roam session's server (not a co-op campaign).</summary>
        public static bool Active => running;

        // ---- start, save

        /// <summary>Server: the session began (NetState.OnNetworkSpawn).</summary>
        internal static void ServerStart()
        {
            running = !NetGame.CoopSession;
            published = null;
            dirty = false;
            charges.Clear();
            downed.Clear(); pvpDowned.Clear(); marketPays.Clear(); latePays.Clear(); memoryRecords.Clear(); bounties.Clear();   // a new session's client ids
            if (!running) { save = null; return; }
            WorldDefs.Load();
            save = null;
            if (NetProfiles.Enabled && File.Exists(PathOf))
            {
                try { save = JsonUtility.FromJson<WorldSave>(File.ReadAllText(PathOf)); }
                catch (Exception e) { Debug.LogError($"Server: world.json couldn't be read ({e.Message}); the world starts anew."); }
            }
            save ??= new WorldSave();
            Fix(save);
            double now = Now;
            var rules = Modding.ModContent.WorldRules;
            if (rules.skirmishHours >= 0) save.skirmishHours = rules.skirmishHours;
            if (rules.goalScale >= 0) save.goalScale = rules.goalScale;
            if (save.nextSkirmish < now) save.nextSkirmish = now + rules.initialSkirmishDelayMinutes * 60.0;
            if (!save.hasOp && save.nextOp < now) save.nextOp = now + rules.initialOperationDelayMinutes * 60.0;
            foreach (var p in WorldDefs.Problems) Debug.LogWarning("Server: world events: " + p);
            Debug.Log($"Server: world director, {WorldDefs.Events.Count} events and {WorldDefs.Operations.Count} operations.");
            Publish();
        }

        static void Fix(WorldSave s)
        {
            s.events ??= new List<WorldEventState>();
            s.events.RemoveAll(e => e == null);
            foreach (var e in s.events)
            {
                if (e.graphStarted && e.state == 1) e.interrupted = true;
                e.keys ??= new List<string>(); e.names ??= new List<string>(); e.points ??= new List<int>();
                e.presence ??= new List<float>(); e.counted ??= new List<long>(); e.squads ??= new List<int>();
                e.title ??= ""; e.bossName ??= ""; e.carrier ??= ""; e.carrierName ??= "";
                if (e.hull <= 0f) e.hull = 1f;
                if (e.guns <= 0f) e.guns = 1f;
                int n = e.keys.Count;
                if (e.names.Count != n || e.points.Count != n || e.presence.Count != n) { e.keys.Clear(); e.names.Clear(); e.points.Clear(); e.presence.Clear(); }
            }
            if (s.op != null)
            {
                s.op.keys ??= new List<string>(); s.op.names ??= new List<string>(); s.op.amounts ??= new List<long>();
                if (s.op.names.Count != s.op.keys.Count || s.op.amounts.Count != s.op.keys.Count) { s.op.keys.Clear(); s.op.names.Clear(); s.op.amounts.Clear(); }
            }
            if (s.op != null && s.op.state == 0 && string.IsNullOrEmpty(s.op.definition?.key))
                s.op.definition = WorldDefs.Operation(s.op.key);
            if (s.hasOp && (s.op == null || (string.IsNullOrEmpty(s.op.definition?.key) && WorldDefs.Operation(s.op.key) == null))) { s.hasOp = false; s.op = null; }
            s.pending ??= new List<WorldPending>();
            s.board ??= new List<string>(); s.lastBoard ??= new List<string>(); s.history ??= new List<string>();
            s.donations ??= new List<string>(); s.records ??= new List<string>(); s.market ??= new List<MarketOrder>();
            if (s.goalScale <= 0f) s.goalScale = 1f;
        }

        static void Save()
        {
            if (save == null || !NetProfiles.Enabled || string.IsNullOrEmpty(NetProfiles.Folder)) { dirty = false; return; }
            try { dirty = !NetProfiles.Write(PathOf, JsonUtility.ToJson(save, true)); }
            catch (Exception e) { Debug.LogError($"Server: world.json couldn't be written: {e.Message}"); }
        }

        internal static void ServerStop()
        {
            if (dirty) Save();
            running = false;
        }

        // ---- the tick

        /// <summary>Server, every frame (NetState.Update).</summary>
        internal static void Tick()
        {
            if (!running || save == null) return;
            float dt = Time.unscaledDeltaTime;
            if ((tickTimer -= dt) > 0f) return;
            float step = 1f - tickTimer;
            tickTimer = 1f;
            double now = Now;
            if (save.bonusUntil > 0 && now >= save.bonusUntil) { save.bonus = 0f; save.bonusUntil = 0; dirty = true; }
            TickEvents(now, step);
            TickNemeses(now);
            TickBounties(now);
            TickOperation(now);
            TickSkirmish(now);
            if ((boardTimer -= step) <= 0f) { boardTimer = 10f; TickBoard(); }
            if ((pendingTimer -= step) <= 0f) { pendingTimer = 5f; DeliverPending(); ExpireCharges(); ExpireMarketPays(); }
            Publish();
            if ((saveTimer -= step) <= 0f || (dirty && saveTimer < 25f)) { saveTimer = 30f; if (dirty) Save(); }
        }

        // ---- who's who

        /// <summary>A player's key for the director's books: their profile, else their name.</summary>
        static string KeyOf(NetPlayer p)
        {
            if (p == null) return null;
            string id = NetProfiles.Enabled ? NetProfiles.AccountOf(p.OwnerClientId) : null;
            return id ?? "name:" + p.DisplayName;
        }

        static NetPlayer Online(string key)
        {
            foreach (var p in NetPlayer.All) if (p != null && p.IsSpawned && !p.Observer && KeyOf(p) == key) return p;
            return null;
        }

        /// <summary>A reward now (online) or when they next are.</summary>
        static void Pay(string key, long credits, int renown, int tokens, string text)
        {
            var p = Online(key);
            // (While the saved games can't be written it waits, as for a pilot who is away.)
            if (p != null && !PayWaits) NetCareer.Reward(p.OwnerClientId, credits, renown, tokens, text);
            else
            {
                bool note = credits == 0 && renown == 0 && tokens == 0;   // only news: kept as it is, the last few
                if (note)
                {
                    var notes = save.pending.FindAll(r => r.key == key && r.credits == 0 && r.renown == 0 && r.tokens == 0);
                    if (notes.Count >= MaxNotesEach) save.pending.Remove(notes[0]);
                }
                var pending = note ? null : save.pending.Find(r => r.key == key && (r.credits != 0 || r.renown != 0 || r.tokens != 0) && r.credits <= long.MaxValue - credits &&
                    r.renown <= int.MaxValue - renown && r.tokens <= int.MaxValue - tokens);
                if (pending == null) save.pending.Add(new WorldPending { key = key, credits = credits, renown = renown, tokens = tokens, text = text });
                else
                {
                    pending.credits += credits;
                    pending.renown += renown;
                    pending.tokens += tokens;
                    pending.text = $"World rewards: +{pending.credits:N0} credits, +{pending.renown:N0} renown, +{pending.tokens:N0} merits.";
                }
            }
            dirty = true;
        }

        const int MaxNotesEach = 10;
        static bool PayWaits => NetProfiles.Enabled && NetPlayerStations.ProfileWritesBlocked;

        static void DeliverPending()
        {
            if (save.pending.Count == 0 || PayWaits) return;
            for (int i = save.pending.Count - 1; i >= 0; i--)
            {
                var r = save.pending[i];
                var p = Online(r.key);
                if (p == null) continue;
                NetCareer.Reward(p.OwnerClientId, r.credits, r.renown, r.tokens, r.text);
                save.pending.RemoveAt(i);
                dirty = true;
            }
        }

        static void History(string line)
        {
            save.history.Insert(0, line);
            if (save.history.Count > 8) save.history.RemoveRange(8, save.history.Count - 8);
            dirty = true;
        }

        static void Announce(string text, int station = -1, NetNews.Kind kind = NetNews.Kind.War)
        {
            NetState.Instance?.Announce(text);
            NetNews.Post(kind, text, station);
        }

        static string Place(int station) => NetNews.Place(station);

        // ---- stations and goods

        /// <summary>A station for an event: half the time in the system of a pilot online (so somebody is near), never
        /// Loma (25) or the Void.</summary>
        static int PickStation()
        {
            var db = NetGame.Db;
            var stations = db.Stations.Where(s => s != null && s.system != 25 && !string.IsNullOrEmpty(s.systemName) && s.index != Session.VoidOrbit).ToList();
            if (stations.Count == 0) return NetSession.StartStation;
            var online = NetPlayer.All.Where(p => p != null && p.IsSpawned && p.Station >= 0).ToList();
            if (online.Count > 0 && rng.Next(2) == 0)
            {
                int system = Shop.SystemOf(db, online[rng.Next(online.Count)].Station);
                var near = stations.Where(s => s.system == system).ToList();
                if (near.Count > 0) return near[rng.Next(near.Count)].index;
            }
            return stations[rng.Next(stations.Count)].index;
        }

        /// <summary>A bulk commodity to deliver: cheap enough to haul by the hundred.</summary>
        static int PickCommodity()
        {
            var list = NetGame.Db.Items.Where(i => i != null && !i.modded && i.type == "commodity" && i.minPrice >= 20 && i.maxPrice <= 3000 && i.maxPrice > 0
                                                   && Hangar.IsSaleable(i.index) && !NetGame.ItemBanned(i.index)).ToList();
            return list.Count > 0 ? list[rng.Next(list.Count)].index : -1;
        }

        // ---- deeds (NetCareer) and sales (NetState.StockItemRpc)

        /// <summary>Server: a pilot's deeds, for the operation's goal.</summary>
        internal static void OnDeed(ulong client, NetPlayer from, Deed deed, long amount)
        {
            if (!running || save == null || !save.hasOp || save.op.state != 0) return;
            var phase = CurrentPhase();
            if (phase == null) return;
            long add = phase.goal switch
            {
                "kills" => deed == Deed.Kill ? amount : 0,
                "pirates" => deed == Deed.PirateKill ? amount : 0,
                "ore" => deed == Deed.Ore ? amount : 0,
                "missions" => deed == Deed.Mission ? amount : 0,
                "profit" => deed == Deed.TradeProfit ? amount / 1000 : 0,   // ("fund": the war chest's donations, NetWorldChest)
                _ => 0,
            };
            if (add > 0) Contribute(from, add);
        }

        /// <summary>The operation's goal now is delivering 'item' to 'station'.</summary>
        internal static bool Delivers(int station, int item) =>
            running && save != null && save.hasOp && save.op.state == 0 && CurrentPhase()?.goal == "deliver" &&
            station == save.op.station && item == save.op.item;

        /// <summary>Server: a pilot sold 'units' of 'item' at 'station' that the server knows it brought (NetSaleLedger, or a
        /// server-priced sale out of its saved game).</summary>
        internal static void OnSold(ulong client, int station, int item, int units)
        {
            if (units > 0 && Delivers(station, item)) Contribute(NetSquad.Find(client), units);
        }

        static void Contribute(NetPlayer p, long amount)
        {
            if (amount <= 0 || Now >= save.op.phaseEnds) return;
            string key = KeyOf(p);
            if (key == null) return;
            var op = save.op;
            int i = op.keys.IndexOf(key);
            if (i < 0) { op.keys.Add(key); op.names.Add(p.DisplayName); op.amounts.Add(0); i = op.keys.Count - 1; }
            op.amounts[i] += amount;
            op.names[i] = p.DisplayName;
            long before = op.total;
            op.total += amount;
            dirty = true;
            // Milestones: every quarter of the way.
            int q0 = op.target > 0 ? (int)(4 * before / op.target) : 0, q1 = op.target > 0 ? (int)(4 * op.total / op.target) : 0;
            if (q1 > q0 && q1 < 4)
                Announce(string.Format(X("worldGoalMilestone", "{0}: {1} % of \"{2}\" done."), OpTitle(), q1 * 25, PhaseTitle()), op.station, NetNews.Kind.Galnet);
        }
    }
}
