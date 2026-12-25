// NetProfiles.cs
// Remake-only: player profiles kept by a dedicated server (DedicatedServer; -noprofiles switches them off), so a player's
// credits, ship, equipment, cargo, Kaamo Club and squad survive between sessions on that server.
//   Identity: a profile (account) is proven by a random secret token the server gives each device on its first visit
//     (only its SHA-256 hash is stored); the device's own id is a label (NetProfileClient sends a hash of it). A device
//     without a known token gets a new profile. No limit on their number: a profile nobody signed in to for PruneDays (30)
//     is pruned (Prune: at the start and every hour; never one that is online or staff), moved to Pruned/ (the newest
//     KeepPruned kept) so a mistake can be undone by hand.
//   Linking: "/link" in the chat gives a 6-letter code for 5 minutes; another device types "/link CODE" and from then on
//     signs in to the same profile with its own token. A device whose own profile has progress needs "/link CODE force".
//   Several devices of one profile online: the first is the controller, the others observers (docked only: no launch,
//     hangar, lounge or map, NetProfileClient.Refusal; their uploads are ignored). "/control" on an observer takes over
//     once the controller is docked: the controller uploads first (RequestUpload), the observer then gets that profile.
//     A controller that leaves hands control to the profile's next device online. One connection per device: signing
//     in again from the same device drops the older connection.
//   Storage: <persistentDataPath>/ServerProfiles (or -profiledir): accounts.json (the accounts, the server's id) and one
//     <account>.json per profile, a SaveData without the shop memory (SaveGame.ProfileJson). Written atomically, the
//     previous file kept as .bak.
//   Trust: the client's game runs the economy, so an upload is what the client says. Every upload is parsed and checked
//     like an imported save (SaveGame.TryParse: indices, no negative amounts). With the Debug menu allowed (-allowdebug)
//     that is all (client-authoritative); without it an upload is also turned away when the profile's worth (credits +
//     ships + items at their lowest price, Worth) grew faster than EarnBurst + EarnPerMinute per minute online
//     (-maxearn), or when it flies a hull nobody can own (13 / 14 / 15). Not a real server authority: that needs the
//     trades and rewards decided by the server (the plan's phase 2). Kaamo upgrades past Session.MaxModLevel per mod and
//     hull (a day's builds stacked them without a cap) are cut back on every upload and at every sign-in (ClampMods).
//     A refused upload is logged once per RejectLogSeconds per profile (with the count since), and the online staff
//     (ops and up) hear about it as often.
//   Reconnects: a profile (or a device without one) signing in more than ReconnectMax times in ReconnectWindow is
//     turned away for ReconnectBlockSeconds (a relog loop floods the log and the others' chat, and re-runs whatever the
//     sign-in gives).
//   Squads: an account remembers its squad (a key); joining / leaving one updates it, a disconnect doesn't, and a
//     controller signing in joins a squadmate who is online (NetState.RestoreSquad).
// Profiles go over the network gzipped in 4000-byte chunks (Pack / Unpack): Unity Transport's default payload limit is
// 6144 bytes per message.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class NetProfiles
    {
        /// <summary>A profile unused this long is pruned (Prune).</summary>
        public const int PruneDays = 30;
        const int KeepPruned = 50;                  // the newest pruned profile files kept in Pruned/
        const float PruneEverySeconds = 3600f;
        public const int DefaultEarnPerMinute = 1_000_000;
        const long EarnBurst = 2_000_000;
        public const int ChunkBytes = 4000;
        public const int MaxChunks = 64;                    // 256 KB gzipped: far more than a profile needs
        const int MaxJsonBytes = 4 * 1024 * 1024;
        const float LinkCodeSeconds = 300f, HandoverSeconds = 5f;
        const string LinkAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";   // no 0 / O, 1 / I
        const int MaxDeviceLength = 64;
        const int ReconnectMax = 8;
        const float ReconnectWindow = 600f, ReconnectBlockSeconds = 600f, RejectLogSeconds = 600f;

        [Serializable] class Device { public string device, tokenHash, added; }

        [Serializable]
        class Account
        {
            public string id, name, squad, created, lastSeen;
            public List<string> friends = new List<string>();
            public List<string> friendRequests = new List<string>();
            // The original profile is slot one and owns credentials. Additional characters have
            // independent profile IDs and never own device tokens.
            public string characterRoot;
            public int characterSlot, selectedCharacterSlot;
            // Retain deleted IDs as tombstones: credentials, bans and old world references must never be reassigned.
            public bool characterDeleted;
            public long lastCharacterSelectionUtc;
            public string stationPolicyRace, playerPortrait;
            public List<string> originCompletedMissions = new List<string>();
            // Server-owned progression, not included in client save uploads.
            public List<RacialMissionCount> racialMissionService = new List<RacialMissionCount>();
            public List<long> freelanceCompletionReceipts = new List<long>();
            public List<string> completedStoryMissions = new List<string>();
            public List<Device> devices = new List<Device>();
            public long worth;     // at the last accepted upload (Worth)
            public float playSeconds;
            public int arenaKills, arenaDeaths, arenaWins;   // NetArena's matches (the leaderboard, /top)
            public int role;   // NetModeration: 0 player, 1 op, 2 admin
            // Gate interactions permanently reveal their destination for this profile, even if a client uploads
            // an older save snapshot before the discovery RPC's local update arrives.
            public List<int> gateDiscoveredSystems = new List<int>();
        }

        [Serializable] class AccountIndex { public List<string> pendingDeletions = new List<string>(); public string serverId; public List<Account> accounts = new List<Account>(); }

        /// <summary>One connected player: their profile (null = a guest) and whether this device controls it.</summary>
        class Login
        {
            public ulong client;
            public Account account;
            public string device;
            public bool controller;
            public float acceptedAt;   // real time of the login or the last accepted upload (the earning allowance)
            public int acceptedUploadSequence, lastAcceptedUploadSequence;
            public long lastCommodityRequest;
            public long economyRevision;
            public bool economyRevisionDirty;
        }

        class Incoming { public int seq, count, got; public long economyRevision; public byte[][] parts; }

        static bool configured;
        static string folder;
        static AccountIndex index;
        static readonly Dictionary<ulong, Login> logins = new Dictionary<ulong, Login>();
        static readonly Dictionary<ulong, Incoming> incoming = new Dictionary<ulong, Incoming>();
        static readonly Dictionary<string, List<float>> recentLogins = new Dictionary<string, List<float>>();   // profile / device -> sign-in times
        static readonly Dictionary<string, float> reconnectBlocked = new Dictionary<string, float>();           // profile / device -> until
        static readonly Dictionary<string, (float at, int count)> rejectLog = new Dictionary<string, (float, int)>();   // profile -> last logged refusal
        static readonly Dictionary<string, (string account, float until)> links = new Dictionary<string, (string, float)>();
        // A /control in progress, per account: the old controller uploads, then the new one gets the profile.
        static readonly Dictionary<string, (ulong from, ulong to, float until)> handovers = new Dictionary<string, (ulong, ulong, float)>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            configured = false;
            folder = null;
            index = null;
            nextPrune = 0f;
            EarnPerMinute = DefaultEarnPerMinute;
            logins.Clear();
            incoming.Clear();
            recentLogins.Clear(); reconnectBlocked.Clear(); rejectLog.Clear();
            links.Clear();
            handovers.Clear();
            recoveryDue.Clear();
            nextRecoveryTick = 0f;
        }

        static float nextPrune;
        static float nextRecoveryTick;
        static readonly Dictionary<string, long> recoveryDue = new Dictionary<string, long>(StringComparer.Ordinal);

        /// <summary>Without the Debug menu: how much worth a profile may gain per minute online (-maxearn), on top of EarnBurst.</summary>
        public static int EarnPerMinute { get; internal set; } = DefaultEarnPerMinute;

        /// <summary>This process keeps profiles: a dedicated server started without -noprofiles, or a persistent world hosted
        /// from the menu (NetGame.PersistentHost: the host signs in to its own profile like any player).</summary>
        public static bool Enabled => configured && (NetGame.Dedicated || NetGame.PersistentHost);

        /// <summary>The hosting player's own game (a persistent hosted world): always a profile, always the master admin,
        /// never banned, its uploads never doubted (it runs the world).</summary>
        internal static bool IsHostClient(ulong client) => NetGame.PersistentHost && client == Unity.Netcode.NetworkManager.ServerClientId;

        /// <summary>This server's id (accounts.json), the key under which a client keeps its token; "" = none.</summary>
        public static string ServerId => index != null ? index.serverId : "";

        /// <summary>DedicatedServer.Boot: the command line's choices.</summary>
        public static void Configure(bool on, int earnPerMinute, string profileDir)
        {
            configured = on;
            EarnPerMinute = Mathf.Max(0, earnPerMinute);
            folder = string.IsNullOrEmpty(profileDir) ? Path.Combine(GoF2Remake.GamePaths.Data, "ServerProfiles") : profileDir;
        }

        /// <summary>NetGame.StartServer, before NetState spawns: the accounts loaded (and the server's id made once).</summary>
        public static bool Start()
        {
            logins.Clear(); incoming.Clear(); links.Clear(); handovers.Clear();
            recentLogins.Clear(); reconnectBlocked.Clear(); rejectLog.Clear();
            if (!configured) return true;
            index = null;
            try
            {
                Directory.CreateDirectory(folder);
                string path = IndexPath;
                if (File.Exists(path))
                {
                    index = JsonUtility.FromJson<AccountIndex>(File.ReadAllText(path));
                    if (index?.accounts == null) throw new IOException("Invalid account list");
                }
                else if (File.Exists(path + ".bak")) throw new IOException("Primary account index missing");
            }
            catch (Exception e)
            {
                // A previous index may predate role revocations or device unlinking. Leave both files for recovery.
                Debug.LogError($"NetProfiles: cannot load accounts.json ({e.Message}). Restore a verified current index before hosting.");
                index = null;
                return false;
            }
            if (index == null) index = new AccountIndex();
            index.pendingDeletions ??= new List<string>();
            if (index.accounts == null) index.accounts = new List<Account>();
            if (string.IsNullOrEmpty(index.serverId)) index.serverId = RandomHex(16);
            SaveIndex();
            NetFactions.Load();
            NetModeration.Load();
            recoveryDue.Clear();
            nextRecoveryTick = 0f;
            foreach (var account in index.accounts)
                if (account != null) ScheduleRecoveries(account.id, ReadSave(account.id)?.deathRecoveries);
            Debug.Log($"Server: player profiles on: {index.accounts.Count} in {folder}.");
            return true;
        }

        static string IndexPath => Path.Combine(folder, "accounts.json");

        /// <summary>Where the profiles are kept (NetFactions keeps factions.json there too).</summary>
        internal static string Folder => folder;

        /// <summary>A connected player's profile id, null = a guest or not signed in.</summary>
        /// <summary>Send the server's just-updated profile back to its controller while it is docked.</summary>
        internal static void RefreshProfile(ulong client)
        {
            if (logins.TryGetValue(client, out var login) && login.account != null && login.controller)
                SendProfile(login, null);
        }

        // Friendships are character-scoped and server-owned, never accepted in profile uploads.
        const int MaxFriends = 100, MaxFriendRequests = 50;

        internal static List<NetState.FriendRow> FriendRows(ulong client)
        {
            var rows = new List<NetState.FriendRow>();
            if (!Controls(client)) return rows;
            var me = logins[client].account;
            var online = new Dictionary<string, NetPlayer>();
            foreach (var p in NetPlayer.All)
                if (p != null && p.IsSpawned && Controls(p.OwnerClientId))
                    online[AccountOf(p.OwnerClientId)] = p;
            void Add(string id, bool request)
            {
                var other = index?.accounts.Find(x => x != null && x.id == id);
                if (other == null || (!request && other.friends?.Contains(me.id) != true)) return;
                online.TryGetValue(id, out var pilot);
                rows.Add(new NetState.FriendRow { id = id, name = other.name ?? "Pilot", request = request,
                    online = pilot != null, client = pilot != null ? pilot.OwnerClientId.ToString() : "",
                    location = !request && pilot != null ? NetCommands.WhereText(pilot) : "",
                    orbit = !request && pilot != null && pilot.Where != NetPlayer.Place.None && !NetArena.IsArenaOrbit(pilot.Station) ? pilot.Station : -1 });
            }
            if (me.friends != null) foreach (var id in me.friends) Add(id, false);
            if (me.friendRequests != null) foreach (var id in me.friendRequests) Add(id, true);
            return rows;
        }

        internal static string ChangeFriend(ulong client, byte action, ulong target, string id, out string changedId)
        {
            changedId = null;
            if (!Controls(client) || NetPlayerStations.ProfileWritesBlocked) return "Friends require an active server profile.";
            var me = logins[client].account;
            if (action == 0)
            {
                if (!Controls(target)) return "That pilot is unavailable.";
                id = AccountOf(target);
            }
            if (string.IsNullOrEmpty(id) || id == me.id || id.Length > 64) return "Invalid pilot.";
            var other = index?.accounts.Find(x => x != null && x.id == id);
            if (other == null) return "That pilot no longer has a profile.";
            var mine = new List<string>(me.friends ?? new List<string>());
            var theirs = new List<string>(other.friends ?? new List<string>());
            var incoming = new List<string>(me.friendRequests ?? new List<string>());
            var outgoing = new List<string>(other.friendRequests ?? new List<string>());
            string result;
            switch (action)
            {
                case 0: // request
                    if (mine.Contains(id) && theirs.Contains(me.id)) return "Already friends.";
                    if (outgoing.Contains(me.id)) return "Friend request already sent.";
                    if (incoming.Contains(id)) return "Accept their incoming request instead.";
                    if (mine.Count >= MaxFriends || outgoing.Count >= MaxFriendRequests) return "Friend list or request inbox is full.";
                    outgoing.Add(me.id);
                    result = "Friend request sent.";
                    break;
                case 1: // accept
                    if (!incoming.Contains(id)) return "No pending request from that pilot.";
                    if (mine.Count >= MaxFriends || theirs.Count >= MaxFriends) return "A friend list is full.";
                    if (!mine.Contains(id)) mine.Add(id);
                    if (!theirs.Contains(me.id)) theirs.Add(me.id);
                    incoming.RemoveAll(x => x == id);
                    outgoing.RemoveAll(x => x == me.id);
                    result = "Friend request accepted.";
                    break;
                case 2: // decline
                    if (!incoming.Remove(id)) return "No pending request from that pilot.";
                    result = "Friend request declined.";
                    break;
                case 3: // remove
                    if (!mine.Remove(id)) return "Not on your friend list.";
                    theirs.RemoveAll(x => x == me.id);
                    incoming.RemoveAll(x => x == id);
                    outgoing.RemoveAll(x => x == me.id);
                    result = "Friend removed.";
                    break;
                default: return "Invalid friend action.";
            }
            var oldMine = me.friends; var oldTheirs = other.friends;
            var oldIncoming = me.friendRequests; var oldOutgoing = other.friendRequests;
            me.friends = mine; other.friends = theirs;
            me.friendRequests = incoming; other.friendRequests = outgoing;
            if (!Write(IndexPath, JsonUtility.ToJson(index, true)))
            {
                me.friends = oldMine; other.friends = oldTheirs;
                me.friendRequests = oldIncoming; other.friendRequests = oldOutgoing;
                return "Friend change could not be saved.";
            }
            changedId = id;
            return result;
        }

        internal static string AccountOf(ulong client) => logins.TryGetValue(client, out var l) && l.account != null ? l.account.id : null;

        /// <summary>A profile's last pilot name, null = unknown.</summary>
        internal static string AccountName(string id)
        {
            var a = index?.accounts.Find(x => x.id == id);
            return a == null || string.IsNullOrEmpty(a.name) ? null : a.name;
        }

        internal static List<(string id, string name)> StationPilotDirectory()
        {
            var result = new List<(string, string)>();
            if (index?.accounts == null) return result;
            foreach (var account in index.accounts)
                if (account != null && !string.IsNullOrEmpty(account.id) && !string.IsNullOrEmpty(account.name))
                    result.Add((account.id, account.name + (IsOnline(account.id) ? " · Online" : " · Offline")));
            result.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Item2, b.Item2));
            return result;
        }

        /// <summary>The connected devices of a profile.</summary>
        internal static IEnumerable<ulong> ClientsOf(string id)
        {
            var result = new List<ulong>();
            foreach (var l in logins.Values) if (l.account != null && l.account.id == id) result.Add(l.client);
            return result;
        }

        /// <summary>The player's device controls its profile (a signed-in controller, not a guest or an observer).</summary>
        internal static bool OriginMissionBlocked(ulong client, string mission) =>
            Enabled && logins.TryGetValue(client, out var login) &&
            login.account?.originCompletedMissions?.Contains(mission) == true;

        static Account MissionAccount(ulong client) =>
            Enabled && Controls(client) && logins.TryGetValue(client, out var login) ? login.account : null;

        internal static bool HasMissionProgressionProfile(ulong client) => MissionAccount(client) != null;

        internal static int MissionRank(ulong client)
        {
            if (MissionAccount(client) == null) return -1;
            if (IsHostClient(client)) return Session.Rank;
            var save = ReadSave(AccountOf(client));
            if (save == null) return -1;
            long xp = (long)save.oreMined / 50 + save.kills + save.wingmenHired / 3 + save.coresMined +
                2L * save.freelanceCompleted + (save.freePlay ? 0 : save.campaignMission) +
                (save.visitedStations?.Count ?? 0) + save.xpBonus;
            int rank = 0;
            for (int i = 0; i <= Session.MaxRank; i++)
                if (xp >= Session.RankStartXp(i)) rank = i;
            return rank;
        }

        internal static int RacialService(ulong client, int race) =>
            RacialMissionCount.Get(MissionAccount(client)?.racialMissionService, race);

        internal static bool StoryMissionCompleted(ulong client, string mission)
        {
            var a = MissionAccount(client);
            return a != null && (a.completedStoryMissions?.Contains(mission) == true ||
                                 a.originCompletedMissions?.Contains(mission) == true);
        }

        // Called only after the server accepts a tracked mission's successful result.
        internal static void RecordRacialService(ulong client, int race, long receipt)
        {
            var a = MissionAccount(client);
            if (a == null || receipt == 0 || !(race >= 0 && race <= 10 || Modding.ModRaces.Is(race))) return;
            if (a.freelanceCompletionReceipts == null) a.freelanceCompletionReceipts = new List<long>();
            if (a.freelanceCompletionReceipts.Contains(receipt)) return;
            if (a.racialMissionService == null) a.racialMissionService = new List<RacialMissionCount>();
            a.freelanceCompletionReceipts.Add(receipt);
            RacialMissionCount.Add(a.racialMissionService, race);
            SaveIndex();
        }

        // Only native successful event graph termination calls this; never trust an uploaded completion list.
        internal static void RecordStoryMission(ulong client, string mission)
        {
            var a = MissionAccount(client);
            if (a == null || string.IsNullOrWhiteSpace(mission)) return;
            if (a.completedStoryMissions == null) a.completedStoryMissions = new List<string>();
            if (a.completedStoryMissions.Contains(mission)) return;
            a.completedStoryMissions.Add(mission);
            SaveIndex();
        }

        static bool NeedsIdentity(Account account) => account != null && Modding.ModPlayerInfrastructure.Current.PlayerIdentityEnabled &&
            !PlayerIdentity.IsComplete(account.stationPolicyRace, account.playerPortrait);

        internal static bool IdentityPending(ulong client) => Enabled && logins.TryGetValue(client, out var login) && NeedsIdentity(login.account);

        internal static bool Controls(ulong client) => logins.TryGetValue(client, out var l) && l.account != null && l.controller && !NeedsIdentity(l.account);

        /// <summary>Credits the server moved in or out of a profile (the faction bank): its recorded worth moves too, so the
        /// next upload is measured against what the game should have now.</summary>
        internal static void AdjustWorth(string id, long delta)
        {
            var a = index?.accounts.Find(x => x.id == id);
            if (a == null) return;
            a.worth = Math.Max(0L, Session.SaturatingAdd(a.worth, delta));
            SaveIndex();
        }

        // Credits the server moves itself (the faction bank, tolls, trades) are checked against the profile's saved game,
        // not the player's own: a game is client-authoritative, and one that only claimed to pay (an edited credit count)
        // fed a faction bank billions while its own uploads were turned away. The saved game is the last accepted upload,
        // so the server moves the credits in it too: closing the game before the next upload no longer gets them back.

        /// <summary>The credits a profile may spend through the server: its saved game's. The hosting player's own game
        /// (never doubted) any amount.</summary>
        internal static long SpendableCredits(ulong client, string id)
        {
            if (IsHostClient(client)) return long.MaxValue;
            return ReadSave(id)?.credits ?? 0;
        }

        /// <summary>Credits the server moved out of (negative) or into a profile: its saved game and its recorded worth.
        /// False, nothing changed, when the saved game hasn't that many. The hosting player's own game only moves the worth
        /// (its profile is written when it leaves).</summary>
        internal static bool TryApplyCreditDelta(long balance, long delta, out long next)
        {
            next = balance;
            if (balance < 0 || (delta > 0 && balance > long.MaxValue - delta) || delta < -balance) return false;
            next = balance + delta;
            return true;
        }

        internal static bool MoveCredits(ulong client, string id, long delta)
        {
            if (id == null || NetPlayerStations.ProfileWritesBlocked) return false;
            if (IsHostClient(client)) { AdjustWorth(id, delta); return true; }
            var save = ReadSave(id);
            if (save == null)
            {
                // The advanced economy must not acknowledge a transfer which exists only
                // in the client's future upload; a durable profile is required first.
                if (delta < 0 || Modding.ModAdvancedEconomy.DynamicPricing) return false;
                AdjustWorth(id, delta);   // legacy: no saved game yet
                return true;
            }
            long now = Session.SaturatingAdd(save.credits, delta);
            if (Modding.ModAdvancedEconomy.DynamicPricing && !TryApplyCreditDelta(save.credits, delta, out now)) return false;
            if (now < 0) return false;
            save.credits = now;
            if (!Write(ProfilePath(id), JsonUtility.ToJson(save, false))) return false;
            AdjustWorth(id, delta);
            InvalidateEconomyUploads(id);
            return true;
        }

        // The profile is the authoritative baseline for server-imposed changes. Never
        // compute a second penalty from the owner's delayed network snapshot.
        internal static Dictionary<string, int> SavedReputation(SaveData save)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            if (save == null) return result;
            var entries = save.modRaceStanding != null && save.modRaceStanding.Count > 0 ? save.modRaceStanding : save.factionStanding;
            if (entries != null)
                foreach (string entry in entries)
                {
                    int bar = entry?.LastIndexOf('|') ?? -1;
                    if (bar > 0 && int.TryParse(entry.Substring(bar + 1), out int value))
                        result[entry.Substring(0, bar)] = Mathf.Clamp(value, -100, 100);
                }
            return result;
        }

        internal static int SavedStanding(SaveData save, int race, IReadOnlyDictionary<string, int> standings)
        {
            int axis0 = save?.standing != null && save.standing.Length == 2 ? save.standing[0] : 0;
            int axis1 = save?.standing != null && save.standing.Length == 2 ? save.standing[1] : 0;
            return Flight.Standing.EarnedWith(race, Mathf.Clamp(axis0, -100, 100), Mathf.Clamp(axis1, -100, 100), standings);
        }

        internal static int ProfileStanding(NetPlayer pilot, int race)
        {
            if (Flight.Standing.Independent && pilot.IsPirate) return -100;
            if (IsHostClient(pilot.OwnerClientId)) return Flight.Standing.RawToward(race);
            if (Flight.Standing.Independent && Controls(pilot.OwnerClientId))
            {
                var save = ReadSave(AccountOf(pilot.OwnerClientId));
                if (save != null) return SavedStanding(save, race, SavedReputation(save));
            }
            return Flight.Standing.EarnedWith(race, pilot.Standing0, pilot.Standing1, pilot.ModRaceStandings);
        }

        internal static int ReputationDifficultyMultiplier(string account) =>
            ReadSave(account)?.difficulty > 1.25f ? 2 : 1;

        internal static bool HasReputationSignature(string account)
        {
            var equipment = ReadSave(account)?.equipment;
            return equipment != null && equipment.Exists(e => e != null && e.item >= 189 && e.item <= 192);
        }

        internal static bool ApplyReputationEvent(string account, string kind, int race, int systemRace,
            int amount, bool set, bool signature, string revision)
        {
            if (string.IsNullOrEmpty(account) || NetPlayerStations.ProfileWritesBlocked) return false;
            var prior = ReadSave(account);
            if (prior?.reputationRevision == revision) return true;
            var pilot = ControllerForReputation(account);
            bool host = pilot != null && IsHostClient(pilot.OwnerClientId);
            var save = host ? JsonUtility.FromJson<SaveData>(SaveGame.ProfileJson()) : prior;
            if (save == null) return false;
            if (NetFactions.IsPirateAccount(account)) return true;
            var standings = SavedReputation(save);
            int Read(int side) => SavedStanding(save, side, standings);
            bool changed = false;
            void Store(int side, int value)
            {
                value = Mathf.Clamp(value, -100, 100);
                if (Read(side) == value) return;
                changed = true;
                standings[Flight.Standing.ReputationKey(side)] = value;
                SetSavedReputation(save, Flight.Standing.ReputationKey(side), value);
            }
            if (kind == "kill") Flight.Standing.IndependentKill(race, systemRace, signature, Mathf.Clamp(amount, 1, 2), Read, Store);
            else if (kind == "move" && Flight.Standing.ReputationRace(race)) Store(race, set ? amount : Read(race) + amount);
            else return false;
            if (!changed) return true;
            save.reputationRevision = revision;
            if (!Write(ProfilePath(account), JsonUtility.ToJson(save, false))) return false;
            PublishReputation(pilot, save, notifyOwner: true, penalty: false);
            return true;
        }

        internal static void PreserveServerReputation(SaveData save, SaveData prior, bool history, bool pirate)
        {
            save.standing = prior?.standing != null && prior.standing.Length == 2 ? (int[])prior.standing.Clone() : new[] { 30, 0 };
            var entries = prior?.modRaceStanding != null && prior.modRaceStanding.Count > 0 ? prior.modRaceStanding : prior?.factionStanding;
            save.modRaceStanding = entries != null ? new List<string>(entries) : new List<string>();
            save.factionStanding = null;
            save.reputationRevision = prior?.reputationRevision;
            if (history || pirate || SavedReputation(prior).ContainsKey(Flight.Standing.PiracyHistoryKey))
                SetSavedReputation(save, Flight.Standing.PiracyHistoryKey, 1);
            if (pirate)
                foreach (int race in Flight.Standing.ReputationRaces())
                    SetSavedReputation(save, Flight.Standing.ReputationKey(race), -100);
        }

        internal static void RefreshServerReputation(NetPlayer pilot)
        {
            if (pilot == null || !Flight.Standing.Independent || IsHostClient(pilot.OwnerClientId)) return;
            string account = AccountOf(pilot.OwnerClientId);
            if (string.IsNullOrEmpty(account)) return;
            var prior = ReadSave(account);
            var save = new SaveData();
            PreserveServerReputation(save, prior, NetFactions.HasPiracyHistory(account), NetFactions.IsPirateAccount(account));
            PublishReputation(pilot, save, false);
        }

        internal static void PublishReputation(NetPlayer pilot, SaveData save, bool notifyOwner, bool penalty = false)
        {
            if (pilot == null || save == null || !Flight.Standing.Independent) return;
            var standings = SavedReputation(save);
            var snapshot = new System.Text.StringBuilder();
            var canonical = new Dictionary<string, int>(StringComparer.Ordinal);
            if (standings.TryGetValue(Flight.Standing.PiracyHistoryKey, out int marker) && marker > 0)
                canonical[Flight.Standing.PiracyHistoryKey] = 1;
            foreach (int race in Flight.Standing.ReputationRaces())
                canonical[Flight.Standing.ReputationKey(race)] = SavedStanding(save, race, standings);
            pilot.SetServerReputation(canonical);
            foreach (var entry in canonical) snapshot.Append(entry.Key).Append('=').Append(entry.Value).Append(';');
            if (notifyOwner) NetState.Instance?.SendReputationPenalty(pilot.OwnerClientId, snapshot.ToString(), save.reputationRevision ?? "", penalty);
        }

        internal static bool ApplyReputationPenalty(string account, bool pirate, int penalty, string revision)
        {
            if (account == null || NetPlayerStations.ProfileWritesBlocked) return false;
            var prior = ReadSave(account);
            if (prior?.reputationRevision == revision) return true;
            var host = ControllerForReputation(account);
            bool local = host != null && IsHostClient(host.OwnerClientId);
            var save = local ? JsonUtility.FromJson<SaveData>(SaveGame.ProfileJson()) : prior;
            if (save == null) return false;
            ApplySavedPenalty(save, pirate, penalty);
            save.reputationRevision = revision;
            if (!Write(ProfilePath(account), JsonUtility.ToJson(save, false))) return false;
            InvalidateEconomyUploads(account);
            PublishReputation(host, save, notifyOwner: true, penalty: true);
            return true;
        }

        internal static void ApplySavedPenalty(SaveData save, bool pirate, int penalty)
        {
            var standings = SavedReputation(save);
            if (pirate) SetSavedReputation(save, Flight.Standing.PiracyHistoryKey, 1);
            foreach (int race in Flight.Standing.ReputationRaces())
            {
                string key = Flight.Standing.ReputationKey(race);
                int value = pirate ? -100 : Mathf.Max(-100, SavedStanding(save, race, standings) - Mathf.Clamp(penalty, 1, 100));
                SetSavedReputation(save, key, value);
            }
        }

        static NetPlayer ControllerForReputation(string account)
        {
            foreach (var login in logins.Values)
                if (login.controller && login.account?.id == account) return NetSquad.Find(login.client);
            return null;
        }

        static void SetSavedReputation(SaveData save, string key, int value)
        {
            if (save.modRaceStanding == null || save.modRaceStanding.Count == 0)
                save.modRaceStanding = save.factionStanding == null ? new List<string>() : new List<string>(save.factionStanding);
            save.modRaceStanding.RemoveAll(entry => entry != null && entry.StartsWith(key + "|", StringComparison.Ordinal));
            save.modRaceStanding.Add(key + "|" + value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        internal static void SetPardonReputation(SaveData save, int race, bool wasPirate)
        {
            if (wasPirate)
            {
                SetSavedReputation(save, Flight.Standing.PiracyHistoryKey, 1);
                foreach (int other in Flight.Standing.ReputationRaces())
                    SetSavedReputation(save, Flight.Standing.ReputationKey(other), -100);
            }
            SetSavedReputation(save, Flight.Standing.ReputationKey(race), Modding.ModRaces.Is(race) ? 0 : -35);
        }

        // Credits and rehabilitation are one atomic profile write, identified by the
        // durable intent id. A replay may finish the bounty side without charging twice.
        internal static bool CommitReputationPardon(string account, int race, bool wasPirate, int price, string revision)
        {
            if (account == null || price < 0 || NetPlayerStations.ProfileWritesBlocked) return false;
            var prior = ReadSave(account);
            var pilot = ControllerForReputation(account);
            bool local = pilot != null && IsHostClient(pilot.OwnerClientId);
            if (prior?.reputationRevision == revision)
            {
                if (local && Session.ReputationRevision != revision)
                {
                    Session.Credits = prior.credits;
                    PublishReputation(pilot, prior, true);
                }
                return true;
            }
            var save = local ? JsonUtility.FromJson<SaveData>(SaveGame.ProfileJson()) : prior;
            if (save == null || !TryApplyCreditDelta(save.credits, -price, out long balance)) return false;
            save.credits = balance;
            SetPardonReputation(save, race, wasPirate);
            save.reputationRevision = revision;
            if (!Write(ProfilePath(account), JsonUtility.ToJson(save, false))) return false;
            AdjustWorth(account, -price);
            InvalidateEconomyUploads(account);
            if (local) Session.Credits = balance;
            PublishReputation(pilot, save, notifyOwner: local);
            return true;
        }

        static void ScheduleRecoveries(string account, List<DeathRecovery> recoveries)
        {
            if (string.IsNullOrEmpty(account)) return;
            long due = long.MaxValue;
            if (recoveries != null)
                foreach (var recovery in recoveries)
                    if (recovery != null) due = Math.Min(due, recovery.dueUtc);
            if (due == long.MaxValue) recoveryDue.Remove(account);
            else recoveryDue[account] = due;
        }

        static List<ItemStack> RecoveryStacks(List<ItemStack> source)
        {
            var result = new List<ItemStack>();
            if (source != null)
                foreach (var stack in source)
                    if (stack != null && !stack.builtIn && stack.amount > 0 && NetGame.Db.Item(stack.item) != null)
                        result.Add(new ItemStack(stack.item, stack.amount));
            return result;
        }

        static bool AddRecoveryStacks(List<ItemStack> target, List<ItemStack> source)
        {
            if (source == null) return true;
            foreach (var stack in source)
            {
                if (stack == null || stack.amount <= 0 || NetGame.Db.Item(stack.item) == null) return false;
                var row = target.Find(x => x != null && x.item == stack.item && !x.builtIn);
                if (row == null) target.Add(new ItemStack(stack.item, stack.amount));
                else
                {
                    if (row.amount > int.MaxValue - stack.amount) return false;
                    row.amount += stack.amount;
                }
            }
            return true;
        }

        static long RecoveryRefund(int ship, bool hasHull, List<ItemStack> cargo)
        {
            long value = hasHull ? Math.Max(0, NetGame.Db.Ship(ship)?.price ?? 0) : 0;
            foreach (var stack in cargo)
                value = Session.SaturatingAdd(value, (long)Math.Max(0, NetGame.Db.Item(stack.item)?.minPrice ?? 0) * stack.amount);
            return value;
        }

        static bool PersistRecoveryProfile(string account, SaveData save)
        {
            if (NetPlayerStations.ProfileWritesBlocked || !Write(ProfilePath(account), JsonUtility.ToJson(save, false))) return false;
            var owner = index?.accounts.Find(x => x.id == account);
            if (owner != null)
            {
                owner.worth = Worth(save);
                SaveIndex();
            }
            ScheduleRecoveries(account, save.deathRecoveries);
            InvalidateEconomyUploads(account);
            return true;
        }

        [Serializable]
        sealed class PendingDeathPenalty
        {
            public string id;
            public long dueUtc, deathUtc, cargoDueUtc, equipmentDueUtc;
            public int origin, respawn, emergencyShip;
            public int deathOrbit;
            public bool hasDeathOrbit;
            // False for older journal entries: preserve their original recovery behavior.
            public bool discardCargo;
        }

        static string PendingDeathPath(string account) => ProfilePath(account) + ".pending-death";
        static bool HasDeathFile(string account) => !string.IsNullOrEmpty(account) && File.Exists(PendingDeathPath(account));

        static bool HasPendingDeath(string account)
        {
            if (!HasDeathFile(account)) return false;
            return !ReadPendingDeath(account, out var pending) ||
                (pending != null && ReadSave(account)?.lastDeathPenaltyId != pending.id);
        }

        static bool ReadPendingDeath(string account, out PendingDeathPenalty pending)
        {
            pending = null;
            try
            {
                if (!HasDeathFile(account)) return true;
                pending = JsonUtility.FromJson<PendingDeathPenalty>(File.ReadAllText(PendingDeathPath(account)));
                return pending != null && !string.IsNullOrEmpty(pending.id) && pending.dueUtc > 0;
            }
            catch (Exception e)
            {
                Debug.LogError($"NetProfiles: pending death for {account} could not be read: {e.Message}");
                return false;
            }
        }

        static bool ClearPendingDeath(string account)
        {
            try { File.Delete(PendingDeathPath(account)); return true; }
            catch (Exception e)
            {
                Debug.LogError($"NetProfiles: pending death for {account} could not be cleared: {e.Message}");
                return false;
            }
        }

        // The intent is durable before any assets change. The profile's transaction ID makes
        // replay safe even if the server stopped after writing the profile but before cleanup.
        static bool SettlePendingDeath(string account, SaveData save, PendingDeathPenalty pending,
            bool canSpawnLoot, out List<int> droppedItems)
        {
            droppedItems = new List<int>();
            if (save == null || pending == null || NetPlayerStations.ProfileWritesBlocked) return false;
            if (save.lastDeathPenaltyId == pending.id) { ClearPendingDeath(account); return true; }
            int emergencyShip = pending.emergencyShip;
            if (!NetGuard.Ship(emergencyShip)) emergencyShip = PlayerIdentity.EmergencyShip(NetGame.Db, save.playerIdentityRace);
            if (!NetGuard.Ship(emergencyShip)) return false;
            int respawn = pending.respawn;
            if (!NetFactions.CanUseDeathRespawnStation(account, respawn))
                respawn = NetFactions.DeathRespawnStationForAccount(account, pending.origin,
                    pending.hasDeathOrbit ? pending.deathOrbit : pending.origin);
            // Keep the durable intent even if every possible respawn is currently unavailable.
            if (respawn < 0) return false;
            save.deathRecoveries ??= new List<DeathRecovery>();
            save.equipment ??= new List<ItemStack>();
            // The loss roll is stable across retries of the same durable death intent.
            int lossSeed = 17;
            foreach (char ch in pending.id) lossSeed = unchecked(lossSeed * 31 + ch);
            var lossRandom = new System.Random(lossSeed);
            if (!save.deathLoaner || Modding.ModPvpPiracy.RentalDeathEquipmentLoss)
            {
                for (int n = 0; n < Modding.ModPvpPiracy.EquipmentLossCount; n++)
                {
                    if (lossRandom.Next(100) >= Modding.ModPvpPiracy.EquipmentLossChancePercent) continue;
                    var drop = save.equipment.Find(x => x != null && !x.builtIn && x.amount > 0 && NetGuard.Item(x.item) &&
                        (!Modding.ModPvpPiracy.ProtectEquippedWeapons || NetGame.Db.Item(x.item)?.TypeId == 3) &&
                        save.unsaleable?.Contains(x.item) != true);
                    if (drop == null) break;
                    if (canSpawnLoot) droppedItems.Add(drop.item);
                    if (--drop.amount == 0) save.equipment.Remove(drop);
                }
            }
            var returnedEquipment = new List<ItemStack>();
            var gear = RecoveryStacks(save.equipment);
            // Honor the recorded policy on retries; surviving fitted gear is handled separately.
            var cargo = pending.discardCargo ? new List<ItemStack>() : RecoveryStacks(save.cargo);
            long deathUtc = pending.deathUtc > 0 ? pending.deathUtc : pending.dueUtc - Modding.ModPvpPiracy.ShipRecoverySeconds;
            long gearDue = pending.deathUtc > 0 ? pending.equipmentDueUtc : deathUtc + Modding.ModPvpPiracy.EquipmentRecoverySeconds;
            long cargoDue = pending.deathUtc > 0 ? pending.cargoDueUtc : deathUtc + Modding.ModPvpPiracy.CargoRecoverySeconds;
            // Each distinct deadline gets its own durable record. Equal deadlines share a record.
            var records = new Dictionary<long, DeathRecovery>();
            DeathRecovery At(long due)
            {
                if (!records.TryGetValue(due, out var record))
                {
                    record = new DeathRecovery { id = pending.id + "-" + due, dueUtc = due, originStation = pending.origin,
                        cargo = new List<ItemStack>(), equipment = new List<ItemStack>() };
                    records.Add(due, record);
                }
                return record;
            }
            if (!save.deathLoaner)
            {
                var hull = At(pending.dueUtc);
                hull.hasHull = true;
                hull.hull = new StoredShip(save.ship, 0, save.shipMods);
                hull.refundCredits = RecoveryRefund(save.ship, true, hull.cargo);
            }
            if (cargo.Count > 0)
            {
                if (cargoDue <= deathUtc)
                {
                    if (!AddRecoveryStacks(returnedEquipment, cargo)) { droppedItems = new List<int>(); return false; }
                }
                else
                {
                    var record = At(cargoDue);
                    record.cargo = cargo;
                    record.refundCredits = Session.SaturatingAdd(record.refundCredits, RecoveryRefund(save.ship, false, cargo));
                }
            }
            var fitted = new List<ItemStack>();
            if (gear.Count > 0)
            {
                if (gearDue <= deathUtc)
                {
                    var overflow = new List<ItemStack>();
                    if (Modding.ModPvpPiracy.AutoMountRecoveredEquipment)
                        fitted = Hangar.FitRecoveredLoanerEquipment(NetGame.Db, emergencyShip, gear, overflow);
                    else overflow = gear;
                    if (!AddRecoveryStacks(returnedEquipment, overflow)) { droppedItems = new List<int>(); return false; }
                }
                else At(gearDue).equipment = gear;
            }
            foreach (var record in records.Values) save.deathRecoveries.Add(record);
            save.ship = emergencyShip;
            save.deathLoaner = true;
            save.shipMods = new List<int>();
            var builtIn = Hangar.HullBuiltInItems(NetGame.Db, emergencyShip, true, fitted);
            save.equipment = builtIn.FindAll(e => !Hangar.Replaceable(NetGame.Db.Item(e.item)) ||
                !fitted.Exists(f => Shop.KindOf(NetGame.Db.Item(f.item)) == Shop.KindOf(NetGame.Db.Item(e.item))))
                .ConvertAll(e => new ItemStack(e.item, e.amount) { builtIn = true, slot = e.slot });
            save.equipment.AddRange(fitted);
            save.cargo = returnedEquipment;
            save.selectedSecondary = -1;
            save.station = save.lastDockedStation = respawn;
            save.lastDeathPenaltyId = pending.id;
            if (!PersistRecoveryProfile(account, save)) { droppedItems = new List<int>(); return false; }
            // A failed cleanup is safe: the persisted ID prevents replay from charging again.
            ClearPendingDeath(account);   // The profile already committed. Cleanup can retry independently.
            return true;
        }

        static bool ReplayPendingDeath(string account)
        {
            if (!HasDeathFile(account)) return true;
            return ReadPendingDeath(account, out var pending) &&
                SettlePendingDeath(account, ReadSave(account), pending, false, out _);
        }

        internal static bool BeginDeathRecovery(NetPlayer pilot, bool canSpawnLoot, out List<int> droppedItems, bool refresh = true)
        {
            droppedItems = new List<int>();
            if (pilot == null || !Controls(pilot.OwnerClientId)) return false;
            ulong client = pilot.OwnerClientId;
            string account = AccountOf(client);
            bool host = IsHostClient(client);
            var persisted = ReadSave(account);
            var save = host ? JsonUtility.FromJson<SaveData>(SaveGame.ProfileJson()) : persisted;
            if (save == null) return false;
            save.deathRecoveries = persisted?.deathRecoveries ?? new List<DeathRecovery>();
            save.lastDeathPenaltyId = persisted?.lastDeathPenaltyId;
            if (!ReadPendingDeath(account, out var pending)) return false;
            // A committed file left by failed cleanup cannot stand in for a later death.
            if (pending != null && persisted?.lastDeathPenaltyId == pending.id && pilot.RecordedDeathPenaltyId != pending.id)
                pending = null;
            // A reconnect or startup replay may have settled this same recorded death already.
            if (pending == null && !string.IsNullOrEmpty(pilot.RecordedDeathPenaltyId) &&
                persisted?.lastDeathPenaltyId == pilot.RecordedDeathPenaltyId)
            {
                pilot.SetRecordedDeathDestination(persisted.lastDockedStation);
                return true;
            }
            if (pending == null)
            {
                // Story and event loaners are not the player's property.
                if (save.hasParkedShip) return true;
                int emergencyShip = PlayerIdentity.EmergencyShip(NetGame.Db, save.playerIdentityRace);
                int respawn = pilot.DeathRespawnDestination >= 0 ? pilot.DeathRespawnDestination :
                    NetFactions.DeathRespawnStation(pilot, save.lastDockedStation, pilot.DeathOrigin);
                // Record the death before requiring a valid emergency hull or docking destination.
                // Recovery will retry when the world/mod configuration becomes usable again.
                long deathUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                pending = new PendingDeathPenalty
                {
                    id = pilot.RecordedDeathPenaltyId ?? Guid.NewGuid().ToString("N"),
                    deathUtc = deathUtc,
                    dueUtc = deathUtc + Modding.ModPvpPiracy.ShipRecoverySeconds,
                    cargoDueUtc = deathUtc + Modding.ModPvpPiracy.CargoRecoverySeconds,
                    discardCargo = !Modding.ModPvpPiracy.RecoverCargoOnDeath,
                    equipmentDueUtc = deathUtc + Modding.ModPvpPiracy.EquipmentRecoverySeconds,
                    origin = save.lastDockedStation >= 0 ? save.lastDockedStation : pilot.DeathOrigin,
                    respawn = respawn, emergencyShip = emergencyShip,
                    deathOrbit = pilot.DeathOrigin, hasDeathOrbit = true
                };
                if (!Write(PendingDeathPath(account), JsonUtility.ToJson(pending))) return false;
            }
            pilot.SetRecordedDeathPenaltyId(pending.id);
            // If the profile transaction previously completed, restore the authoritative copy.
            if (persisted?.lastDeathPenaltyId == pending.id) save = persisted;
            if (!SettlePendingDeath(account, save, pending, canSpawnLoot, out droppedItems)) return false;
            pilot.SetRecordedDeathDestination(save.lastDockedStation);
            if (host)
            {
                Session.ShipIndex = save.ship;
                Session.DeathLoaner = save.deathLoaner;
                Session.LastDeathPenaltyId = save.lastDeathPenaltyId;
                Session.ShipMods = save.shipMods;
                Session.Equipment = save.equipment;
                Session.Cargo = save.cargo;
                Session.SelectedSecondary = -1;
                Session.DeathRecoveries = save.deathRecoveries;
                Session.LastDockedStation = save.lastDockedStation;
            }
            else if (refresh) RefreshProfile(client);
            if (refresh) NetState.Instance?.Notify(client, "Death recovery applied according to server rules. Your emergency hull has no trade-in value.");
            return true;
        }

        // Rebuild the due index on startup, then read only accounts with expired records.
        static void TickDeathRecoveries()
        {
            if (Time.realtimeSinceStartup < nextRecoveryTick || NetPlayerStations.ProfileWritesBlocked) return;
            nextRecoveryTick = Time.realtimeSinceStartup + 2f;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var due = new List<string>();
            foreach (var entry in recoveryDue)
                if (entry.Value <= now) due.Add(entry.Key);
            foreach (string account in due)
            {
                Login controller = null;
                foreach (var login in logins.Values)
                    if (login.account?.id == account && login.controller) { controller = login; break; }
                if (HasDeathFile(account))
                {
                    if (!ReadPendingDeath(account, out var pending)) continue;
                    if (pending != null && ReadSave(account)?.lastDeathPenaltyId == pending.id) ClearPendingDeath(account);
                    else
                    {
                        if (controller == null) ReplayPendingDeath(account);
                        else if (NetSquad.Find(controller.client) is NetPlayer pilot) NetState.Instance?.EnsureDeathPenalty(pilot);
                        continue;
                    }
                }
                bool host = controller != null && IsHostClient(controller.client);
                var persisted = ReadSave(account);
                if (persisted == null)
                {
                    if (!File.Exists(ProfilePath(account))) recoveryDue.Remove(account);
                    else recoveryDue[account] = now + 60;
                    continue;
                }
                var save = host ? JsonUtility.FromJson<SaveData>(SaveGame.ProfileJson()) : persisted;
                save.deathRecoveries = persisted.deathRecoveries ?? new List<DeathRecovery>();
                var recovery = save.deathRecoveries.Find(x => x != null && x.dueUtc <= now);
                if (recovery == null) { ScheduleRecoveries(account, save.deathRecoveries); continue; }
                var remaining = new List<DeathRecovery>(save.deathRecoveries);
                remaining.Remove(recovery);
                if (NetPlayerStations.TryDeliverDeathRecovery(account, recovery, remaining, out string destination, out bool attempted))
                {
                    ScheduleRecoveries(account, remaining);
                    if (controller != null) NetState.Instance?.SendDeathRecoveryCompleted(controller.client, recovery.id,
                        $"Your recovered assets are in storage at {destination}.");
                    continue;
                }
                if (attempted || NetPlayerStations.ProfileWritesBlocked) continue;
                save.kaamoShips ??= new List<StoredShip>();
                bool kaamo = save.kaamoState >= 3 && (!recovery.hasHull ||
                    (recovery.hull != null && save.kaamoShips.Count < 100 &&
                     !save.kaamoShips.Exists(x => x != null && x.ship == recovery.hull.ship)));
                var gear = recovery.equipment ?? new List<ItemStack>();
                var cargo = recovery.cargo ?? new List<ItemStack>();
                long refund = 0;
                if (kaamo)
                {
                    save.kaamoItems ??= new List<ItemStack>();
                    if (!AddRecoveryStacks(save.kaamoItems, gear) || !AddRecoveryStacks(save.kaamoItems, cargo)) continue;
                    if (recovery.hasHull) save.kaamoShips.Add(recovery.hull);
                }
                else
                {
                    save.cargo ??= new List<ItemStack>();
                    if (!AddRecoveryStacks(save.cargo, gear)) continue;
                    long before = save.credits;
                    save.credits = Session.SaturatingAdd(before, Math.Max(0L, recovery.refundCredits));
                    refund = save.credits - before;
                }
                save.deathRecoveries = remaining;
                if (!PersistRecoveryProfile(account, save)) continue;
                if (host)
                {
                    Session.DeathRecoveries = remaining;
                    Session.Cargo = save.cargo;
                    Session.Credits = save.credits;
                    Session.KaamoItems = save.kaamoItems ?? new List<ItemStack>();
                    Session.KaamoShips = save.kaamoShips;
                    GoF2Remake.UI.UiHooks.RefreshStationCredits?.Invoke();
                    GoF2Remake.UI.UiHooks.StationCargoChanged?.Invoke();
                }
                else if (controller != null)
                {
                    foreach (var item in gear) NetState.Instance?.SendDeathRecoveryItem(controller.client, kaamo, item.item, item.amount);
                    if (kaamo)
                    {
                        foreach (var item in cargo) NetState.Instance?.SendDeathRecoveryItem(controller.client, true, item.item, item.amount);
                        if (recovery.hasHull) NetState.Instance?.SendDeathRecoveryHull(controller.client, recovery.hull);
                    }
                    else if (refund > 0) NetState.Instance?.SendStationCreditDelta(controller.client, refund, "Ship and cargo recovery refund");
                }
                if (controller != null) NetState.Instance?.SendDeathRecoveryCompleted(controller.client, recovery.id,
                    kaamo ? "Your recovered assets are in Kaamo Club storage." :
                    "No eligible storage was available. Surviving equipment was returned to your hold and the ship and cargo were refunded.");
            }
        }

        internal static int LastDeathDock(ulong client) => IsHostClient(client) ? Session.LastDockedStation : ReadSave(AccountOf(client))?.lastDockedStation ?? -1;

        internal static int KaamoStateFor(ulong client) => IsHostClient(client) ? Session.KaamoState : ReadSave(AccountOf(client))?.kaamoState ?? 0;

        internal static bool TakeBountyEquipment(NetPlayer pilot, out int item)
        {
            item = -1;
            if (Modding.ModPvpPiracy.EquipmentLossCount == 0 || UnityEngine.Random.Range(0, 100) >= Modding.ModPvpPiracy.EquipmentLossChancePercent) return false;
            ulong client = pilot.OwnerClientId;
            if (!Controls(client) || NetPlayerStations.ProfileWritesBlocked) return false;
            string account = AccountOf(client);
            bool host = IsHostClient(client);
            var save = host ? null : ReadSave(account);
            if (!host && (save == null || save.ship != pilot.ShipIndex)) return false;
            var equipment = host ? Session.Equipment : save.equipment;
            // Integrated equipment is part of the hull and regenerated when docking. Dropping it would mint loot.
            var mount = equipment?.Find(s => s != null && !s.builtIn && s.amount > 0 && NetGuard.Item(s.item) &&
                (!Modding.ModPvpPiracy.ProtectEquippedWeapons || NetGame.Db.Item(s.item)?.TypeId == 3) &&
                !(host ? Session.Unsaleable.Contains(s.item) : save.unsaleable?.Contains(s.item) == true));
            if (mount == null) return false;
            item = mount.item;
            if (!RemoveBountyEquipment(equipment, item)) return false;
            if (!host && !Write(ProfilePath(account), JsonUtility.ToJson(save, false))) return false;
            if (!host) InvalidateEconomyUploads(account);
            AdjustWorth(account, -Math.Max(0, NetGame.Db.Item(item)?.minPrice ?? 0));
            return true;
        }

        internal static bool RemoveBountyEquipment(List<ItemStack> equipment, int item)
        {
            var mount = equipment?.Find(s => s != null && !s.builtIn && s.item == item && s.amount > 0);
            if (mount == null) return false;
            if (--mount.amount == 0) equipment.Remove(mount);
            return true;
        }

        /// <summary>Server-moved cargo for a docked station project or marketplace. The active host's live hold is the
        /// authority for its own save; another player's last uploaded profile is changed before its game is updated.</summary>
        // Credits, equipment and the claim receipt are one atomic profile write. A surviving
        // campaign entitlement can be replayed after a crash without issuing the reward twice.
        internal static bool PayVictoryReward(NetPlayer pilot, SaveData save, NpcFactionWar.VictoryReward reward, List<ItemStack> loot)
        {
            string account = AccountOf(pilot.OwnerClientId);
            if (!Controls(pilot.OwnerClientId) || account == null || NetPlayerStations.ProfileWritesBlocked) return false;
            long quantity = 0;
            foreach (var row in loot) quantity += row.amount;
            if (quantity > WreckSalvageCargoRoom(pilot, account))
            {
                NetState.Instance?.Notify(pilot.OwnerClientId, "Make cargo room at this station to collect your victory reward.");
                return false;
            }
            save.cargo ??= new List<ItemStack>();
            foreach (var row in loot)
            {
                var stack = save.cargo.Find(s => s != null && s.item == row.item);
                if (stack != null && (long)stack.amount + row.amount > int.MaxValue) return false;
            }
            foreach (var row in loot)
            {
                var stack = save.cargo.Find(s => s != null && s.item == row.item);
                if (stack == null) save.cargo.Add(new ItemStack(row.item, row.amount));
                else stack.amount += row.amount;
            }
            save.credits = Session.SaturatingAdd(save.credits, reward.credits);
            save.factionWarRewardReceipts ??= new List<string>();
            save.factionWarRewardReceipts.Add(reward.id);
            return PersistRecoveryProfile(account, save);
        }

        internal static bool MoveCargo(ulong client, string id, int item, int delta)
        {
            if (id == null || item < 0 || delta == 0 || NetGame.Db.Item(item) == null ||
                NetPlayerStations.ProfileWritesBlocked) return false;
            if (IsHostClient(client))
            {
                int have = Shop.CargoOf(item);
                if (delta < 0 && have < -delta) return false;
                if (delta < 0) Shop.RemoveFromCargo(item, -delta);
                else Shop.AddToCargo(item, delta);
                GoF2Remake.UI.UiHooks.StationCargoChanged?.Invoke();
                return true;
            }
            var save = ReadSave(id);
            if (save == null) return false;
            save.cargo ??= new List<ItemStack>();
            var stack = save.cargo.Find(s => s != null && s.item == item);
            int haveSaved = stack?.amount ?? 0;
            long next = (long)haveSaved + delta;
            if (next < 0 || next > int.MaxValue) return false;
            if (stack == null && next > 0) save.cargo.Add(stack = new ItemStack(item, (int)next));
            else if (stack != null)
            {
                stack.amount = (int)next;
                if (stack.amount == 0) save.cargo.Remove(stack);
            }
            if (!Write(ProfilePath(id), JsonUtility.ToJson(save, false))) return false;
            int unitValue = Math.Max(0, NetGame.Db.Item(item)?.minPrice ?? 0);
            AdjustWorth(id, (long)unitValue * delta);
            InvalidateEconomyUploads(id);
            return true;
        }

        internal static GameHooks.ModJumpResult? CommitModJump(ulong client, int origin, int destination,
            int driveItem, int sequence)
        {
            if (!Enabled || !NetGuard.InOrbit(client, origin) || !NetGuard.Station(origin) ||
                !NetGuard.Station(destination) || !ConsumeActionUpload(client, sequence)) return null;

            var login = logins[client];
            var save = ReadSave(login.account.id);
            var pilot = NetSquad.Find(client);
            if (pilot == null || pilot.Hull <= 0f || save == null || save.station != origin ||
                save.ship != pilot.ShipIndex || save.equipment == null || save.cargo == null)
                return null;

            var db = NetGame.Db;
            var drive = Modding.ModJumpFx.ActiveDrive(save.ship, save.equipment);
            if (drive?.hasJumpRules != true || drive.item != driveItem ||
                save.cargo.Exists(stack => stack != null && stack.amount > 0 && (stack.item == 209 || stack.item == 204)))
                return null;

            bool Visible(int system)
            {
                if (system < 0) return false;
                return (save.systemVisible != null && system < save.systemVisible.Length && save.systemVisible[system]) ||
                    login.account.gateDiscoveredSystems?.Contains(system) == true ||
                    db.Systems.Find(entry => entry.index == system)?.initiallyVisible == true || system == GalaxyMap.LomaSystem;
            }

            int from = db.Stations.Find(station => station.index == origin)?.system ?? -1;
            int to = db.Stations.Find(station => station.index == destination)?.system ?? -1;
            if (from < 0 || from == to || !Visible(to) ||
                !NetPlayerStations.CanVisitStation(destination, login.account.id)) return null;

            // Network profiles play on Normal. Fuel and the outcome are derived on the server.
            int cells = GalaxyMap.EnergyCells(db, from, to, false, drive, drive.freeJumps, out _);
            var fuel = save.cargo.Find(stack => stack != null && stack.item == GalaxyMap.EnergyCellItem);
            if (cells > (fuel?.amount ?? 0)) return null;

            var path = GalaxyMap.SystemPath(db, from, to);
            float risk = Modding.ModJumpFx.FailureProbability(drive, path != null ? path.Count - 1 : 0,
                path != null, false);
            int arrival = destination, lostItem = -1, hullLimit = -1;
            bool misjump = false;
            if (UnityEngine.Random.value < risk)
            {
                var candidates = World.SystemJump.MisjumpDestinations(db, origin, destination, Session.WorldIndex,
                    Visible, requireConnected: true);
                candidates.RemoveAll(station => !NetPlayerStations.CanVisitStation(station, login.account.id));
                if (candidates.Count > 0)
                {
                    misjump = true;
                    arrival = candidates[UnityEngine.Random.Range(0, candidates.Count)];
                    if (UnityEngine.Random.value < drive.failEquipmentLossChance)
                    {
                        var equipment = save.equipment.FindAll(item => item != null && item.amount > 0 && !item.builtIn &&
                            db.Item(item.item)?.TypeId == 3 && (drive.failEquipmentIncludesDrive || item.item != drive.item));
                        if (equipment.Count > 0)
                        {
                            var lost = equipment[UnityEngine.Random.Range(0, equipment.Count)];
                            lostItem = lost.item;
                            if (--lost.amount == 0) save.equipment.Remove(lost);
                        }
                    }
                    int maximum = Mathf.Max(1, Modding.ModShipKits.Armor(db.Ship(save.ship), 100) +
                        40 * Session.ModLevel(save.shipMods, 0));
                    int hull = Mathf.Clamp(Mathf.RoundToInt(pilot.Hull * maximum), 1, maximum);
                    int remaining = Modding.ModJumpFx.HullAfterFailure(hull, maximum, drive.failHullDamage, drive.failMinimumHull);
                    if (remaining < hull) hullLimit = remaining;
                }
            }

            if (cells > 0)
            {
                fuel.amount -= cells;
                if (fuel.amount == 0) save.cargo.Remove(fuel);
            }
            save.previousStation = origin;
            save.station = arrival;
            if (!Write(ProfilePath(login.account.id), JsonUtility.ToJson(save, false))) return null;
            login.account.worth = Worth(save);
            SaveIndex();
            InvalidateEconomyUploads(login.account.id);
            return new GameHooks.ModJumpResult(arrival, cells, lostItem, hullLimit, misjump);
        }

        // Invalidate uploads immediately; publish the barrier on the next server tick, after
        // synchronous transaction callers have sent their existing reliable economy updates.
        internal static void InvalidateEconomyUploads(string account)
        {
            if (string.IsNullOrEmpty(account)) return;
            foreach (var login in logins.Values)
            {
                if (login.account == null || login.account.id != account || IsHostClient(login.client)) continue;
                login.economyRevision++;
                login.economyRevisionDirty = true;
                login.acceptedUploadSequence = 0;
                incoming.Remove(login.client);
            }
        }

        // The receipt sequence is scoped to the connected login; a repeated request can never
        // settle another purchase, even when it has a valid quote and unchanged stock.
        internal static bool BeginCommodityRequest(ulong client, long request)
        {
            if (!Controls(client) || request <= 0 || !logins.TryGetValue(client, out var login) ||
                request <= login.lastCommodityRequest) return false;
            login.lastCommodityRequest = request;
            return true;
        }

        internal enum TradeBaseline { Match, NeedsUpload, Unavailable }

        // Values sent by the client are only preconditions, not balances to be trusted or stored.
        // If any trade-relevant value has changed locally, use the normal validated upload once.
        static TradeBaseline ReadTradeBaseline(ulong client, long revision, int ship, long credits,
            out Login login, out NetPlayer pilot, out SaveData save)
        {
            login = null; pilot = null; save = null;
            if (!Controls(client) || !logins.TryGetValue(client, out login) ||
                NetPlayerStations.ProfileWritesBlocked || revision != login.economyRevision || login.economyRevisionDirty ||
                HasPendingDeath(login.account.id) || NetFactions.HasPendingReputation(login.account.id) ||
                handovers.ContainsKey(login.account.id) || incoming.ContainsKey(client)) return TradeBaseline.Unavailable;
            pilot = NetSquad.Find(client);
            if (pilot == null || pilot.HasRecordedDeath && pilot.RecordedDeathRequiresPenalty) return TradeBaseline.NeedsUpload;
            save = ReadSave(login.account.id);
            if (save == null || save.ship != ship || pilot.ShipIndex != ship || save.credits != credits)
                return TradeBaseline.NeedsUpload;
            return TradeBaseline.Match;
        }

        internal static TradeBaseline CheckTradeBaseline(ulong client, int item, long revision,
            int ship, long credits, int cargo, int room, bool saleable)
        {
            var status = ReadTradeBaseline(client, revision, ship, credits, out var login, out var pilot, out var save);
            if (status != TradeBaseline.Match) return status;
            if (SavedCargoAmount(save.cargo, item) != cargo || (save.unsaleable?.Contains(item) != true) != saleable ||
                SavedCargoRoom(pilot, save) != room) return TradeBaseline.NeedsUpload;
            // Do not leave a previously accepted upload available for a second action.
            login.acceptedUploadSequence = 0;
            return TradeBaseline.Match;
        }

        // A fixed-size digest of only the stored fleet. Order is significant; lengths
        // delimit each serialized hull. The digest is a precondition, never an asset grant.
        internal static string FleetDigest(List<StoredShip> fleet)
        {
            var input = new StringBuilder();
            if (fleet != null)
                foreach (var hull in fleet)
                {
                    string row = hull == null ? "null" : JsonUtility.ToJson(hull, false);
                    input.Append(row.Length).Append(':').Append(row);
                }
            using var sha = SHA256.Create();
            return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(input.ToString())));
        }

        internal static TradeBaseline CheckFleetBaseline(ulong client, long revision, int ship, long credits, string digest)
        {
            var status = ReadTradeBaseline(client, revision, ship, credits, out var login, out _, out var save);
            if (status != TradeBaseline.Match) return status;
            if (digest == null || digest.Length != 64 || !string.Equals(FleetDigest(save.kaamoShips), digest, StringComparison.Ordinal))
                return TradeBaseline.NeedsUpload;
            login.acceptedUploadSequence = 0;
            return TradeBaseline.Match;
        }

        internal static bool ConsumeActionUpload(ulong client, int sequence)
        {
            if (NetPlayerStations.ProfileWritesBlocked || sequence == 0 || !logins.TryGetValue(client, out var login) ||
                !login.controller || login.account == null || login.acceptedUploadSequence != sequence) return false;
            login.acceptedUploadSequence = 0;
            return true;
        }

        internal static bool HasScanEquipment(NetPlayer pilot)
        {
            var db = NetGame.Db;
            if (pilot == null || db?.Ship(pilot.ShipIndex) == null) return false;
            if (pilot.OwnerClientId == Unity.Netcode.NetworkManager.ServerClientId && NetPlayer.Local == pilot)
                return Session.ShipIndex == pilot.ShipIndex && Session.Equipment.Exists(m =>
                    m != null && m.amount > 0 && Shop.KindOf(db.Item(m.item)) == 17 &&
                    Modding.ModContent.ItemAvailableFor(m.item, "equipment"));
            if (!Enabled) return true; // ordinary sessions have no server-side equipment snapshot
            if (!Controls(pilot.OwnerClientId)) return false;
            var account = AccountOf(pilot.OwnerClientId);
            if (string.IsNullOrEmpty(account)) return false;
            var save = ReadSave(account);
            return save != null && save.ship == pilot.ShipIndex && save.equipment != null &&
                save.equipment.Exists(m => m != null && m.amount > 0 && Shop.KindOf(db.Item(m.item)) == 17 &&
                    Modding.ModContent.ItemAvailableFor(m.item, "equipment"));
        }

        internal static float WreckSalvageTractorReach(NetPlayer pilot)
        {
            var db = NetGame.Db;
            if (db?.Ship(pilot.ShipIndex) == null) return 0;
            if (IsHostClient(pilot.OwnerClientId))
                return pilot.ShipIndex == Session.ShipIndex
                    ? Flight.CombatRadar.TractorReachUnits(Shop.FirstMounted(db, 13)) * World.OrbitLayout.MetersPerUnit
                    : 0;

            var save = ReadSave(AccountOf(pilot.OwnerClientId));
            if (save == null || save.ship != pilot.ShipIndex || save.equipment == null) return 0;
            foreach (var mount in save.equipment)
            {
                if (mount == null) continue;
                var item = db.Item(mount.item);
                if (item != null && Shop.KindOf(item) == 13)
                    return Flight.CombatRadar.TractorReachUnits(item) * World.OrbitLayout.MetersPerUnit;
            }
            return 0;
        }

        internal static int WreckSalvageCargoRoom(NetPlayer pilot, string account)
        {
            var db = NetGame.Db;
            var ship = db?.Ship(pilot.ShipIndex);
            if (ship == null) return 0;
            if (IsHostClient(pilot.OwnerClientId))
                return Session.ShipIndex == ship.index ? Math.Max(0, Shop.FreeCargo(db)) : 0;

            return SavedCargoRoom(pilot, ReadSave(account));
        }

        static int SavedCargoRoom(NetPlayer pilot, SaveData save)
        {
            var db = NetGame.Db;
            var ship = db?.Ship(pilot.ShipIndex);
            if (ship == null || save == null || save.ship != ship.index) return 0;
            int baseCargo = ship.cargo;
            var kit = Modding.ModShipKits.CustomizationOf(ship.index);
            if (kit != null)
            {
                string prefix = Modding.ModShipKits.BuildKey(ship.index) + "|";
                string buildText = null;
                if (save.shipBuilds != null)
                    foreach (string entry in save.shipBuilds)
                        if (entry != null && entry.StartsWith(prefix, StringComparison.Ordinal))
                            buildText = entry.Substring(prefix.Length);
                var build = Modding.ModShipKits.RemoteBuild(ship.index, buildText);
                if (build == null) return 0;
                float bonus = Modding.ModShipKits.EffectOf(kit, build).cargo;
                baseCargo = Mathf.Max(0, Mathf.RoundToInt(ship.cargo * (1f + bonus / 100f)));
            }

            int capacity = Shop.CargoCapacity(db, baseCargo, Session.ModLevel(save.shipMods, 1), save.equipment);
            long load = 0;
            if (save.cargo != null)
                foreach (var stack in save.cargo)
                    if (stack != null) load += Math.Max(0, stack.amount);
            return (int)Math.Max(0L, capacity - load);
        }

        /// <summary>Absolute cargo count used by the station transaction journal. Reapplying a target is safe after a crash.</summary>
        internal static bool EconomySaleable(ulong client, int item)
        {
            if (!Controls(client)) return false;
            if (IsHostClient(client)) return Hangar.IsSaleable(item);
            var save = ReadSave(AccountOf(client));
            return save != null && save.unsaleable?.Contains(item) != true;
        }

        internal static int CargoAmount(string id, int item)
        {
            if (id == null || item < 0) return -1;
            foreach (var login in logins.Values)
                if (login.account != null && login.account.id == id && IsHostClient(login.client))
                    return Shop.CargoOf(item);
            var save = ReadSave(id);
            if (save == null) return -1;
            return SavedCargoAmount(save.cargo, item);
        }

        internal static int SavedCargoAmount(List<ItemStack> cargo, int item)
        {
            long total = 0;
            if (cargo != null)
                foreach (var stack in cargo)
                    if (stack != null && stack.item == item)
                    {
                        if (stack.amount < 0) return -1;
                        total += stack.amount;
                        if (total > int.MaxValue) return -1;
                    }
            return (int)total;
        }

        // Absolute targets remove every duplicate row, including on replay after a partial write.
        internal static void ApplyAbsoluteCargoTarget(List<ItemStack> cargo, int item, int amount)
        {
            cargo.RemoveAll(x => x != null && x.item == item);
            if (amount > 0) cargo.Add(new ItemStack(item, amount));
        }

        /// <summary>Set, rather than increment, a saved cargo count. This makes journal replay idempotent.</summary>
        internal static bool SetCargoAmount(string id, int item, int amount)
        {
            if (id == null || item < 0 || amount < 0 || NetGame.Db?.Item(item) == null) return false;
            var save = ReadSave(id);
            if (save == null) return false;
            bool host = false;
            int liveBefore = 0;
            foreach (var login in logins.Values)
                if (login.account != null && login.account.id == id && IsHostClient(login.client))
                {
                    host = true;
                    liveBefore = Shop.CargoOf(item);
                    break;
                }
            save.cargo ??= new List<ItemStack>();
            int previous = host ? liveBefore : SavedCargoAmount(save.cargo, item);
            if (previous < 0) return false;
            ApplyAbsoluteCargoTarget(save.cargo, item, amount);
            if (!Write(ProfilePath(id), JsonUtility.ToJson(save, false))) return false;

            if (host)
            {
                if (liveBefore < amount) Shop.AddToCargo(item, amount - liveBefore);
                else if (liveBefore > amount) Shop.RemoveFromCargo(item, liveBefore - amount);
                GoF2Remake.UI.UiHooks.StationCargoChanged?.Invoke();
            }
            int unitValue = Math.Max(0, NetGame.Db.Item(item)?.minPrice ?? 0);
            AdjustWorth(id, (long)unitValue * (amount - previous));
            return true;
        }

        /// <summary>The durable credits available to a station transaction (the live host's balance when applicable).</summary>
        internal static long CreditAmount(string id)
        {
            if (id == null) return -1;
            foreach (var login in logins.Values)
                if (login.account != null && login.account.id == id && IsHostClient(login.client))
                    return Session.Credits;
            return ReadSave(id)?.credits ?? -1;
        }

        /// <summary>Set an absolute saved credit balance so a station journal can safely replay a purchase.</summary>
        internal static bool SetCreditsAmount(string id, long amount)
        {
            if (id == null || amount < 0) return false;
            var save = ReadSave(id);
            if (save == null) return false;
            bool host = false;
            long liveBefore = 0;
            foreach (var login in logins.Values)
                if (login.account != null && login.account.id == id && IsHostClient(login.client))
                {
                    host = true;
                    liveBefore = Session.Credits;
                    break;
                }
            long previous = host ? liveBefore : save.credits;
            save.credits = amount;
            if (!Write(ProfilePath(id), JsonUtility.ToJson(save, false))) return false;
            if (host) Session.Credits = amount;
            AdjustWorth(id, amount - previous);
            return true;
        }

        internal static bool HasDiscoveredSystem(string id, int system)
        {
            if (string.IsNullOrEmpty(id) || system < 0 || NetGame.Db?.Systems?.Find(x => x != null && x.index == system) == null)
                return false;
            foreach (var login in logins.Values)
                if (login.account != null && string.Equals(login.account.id, id, StringComparison.Ordinal) && IsHostClient(login.client))
                {
                    GalaxyMap.Visibility(NetGame.Db);
                    if (Session.SystemVisible != null && system < Session.SystemVisible.Length && Session.SystemVisible[system]) return true;
                    return index?.accounts?.Find(x => x != null && string.Equals(x.id, id, StringComparison.Ordinal))
                        ?.gateDiscoveredSystems?.Contains(system) == true;
                }
            var save = ReadSave(id);
            if (save?.systemVisible != null && system < save.systemVisible.Length && save.systemVisible[system]) return true;
            if (index?.accounts?.Find(x => x != null && string.Equals(x.id, id, StringComparison.Ordinal))
                ?.gateDiscoveredSystems?.Contains(system) == true) return true;
            var definition = NetGame.Db.Systems.Find(x => x != null && x.index == system);
            return definition?.initiallyVisible == true || system == GalaxyMap.LomaSystem;
        }

        internal static HashSet<int> DiscoveredConstructionSystems(ulong client)
        {
            var result = new HashSet<int>();
            var db = NetGame.Db;
            if (db?.Systems == null || !Controls(client)) return result;
            string account = AccountOf(client);
            bool host = IsHostClient(client);
            var visible = host ? GalaxyMap.Visibility(db) : ReadSave(account)?.systemVisible;
            var gateDiscoveries = index?.accounts?.Find(entry => entry != null && entry.id == account)?.gateDiscoveredSystems;
            foreach (var system in db.Systems)
            {
                if (system == null || system.index < 0 || Modding.ModWorld.IsMissingSystem(system.index)) continue;
                int id = system.index;
                if ((visible != null && id < visible.Length && visible[id]) || gateDiscoveries?.Contains(id) == true ||
                    (!host && (system.initiallyVisible || id == GalaxyMap.LomaSystem)))
                    result.Add(id);
            }
            return result;
        }

        internal static bool HasFactionDiscoveredSystem(string factionId, int system)
        {
            var faction = NetFactions.FindById(factionId);
            if (faction?.members == null) return false;
            foreach (string member in faction.members)
                if (HasDiscoveredSystem(member, system)) return true;
            return false;
        }

        internal static bool DiscoverSystem(string id, int system)
        {
            if (NetPlayerStations.ProfileWritesBlocked || string.IsNullOrEmpty(id) || NetGame.Db?.Systems == null ||
                NetGame.Db.Systems.Find(x => x != null && x.index == system) == null) return false;
            var account = index?.accounts?.Find(x => x != null && string.Equals(x.id, id, StringComparison.Ordinal));
            if (account == null) return false;
            account.gateDiscoveredSystems ??= new List<int>();
            if (!account.gateDiscoveredSystems.Contains(system))
            {
                account.gateDiscoveredSystems.Add(system);
                if (!Write(IndexPath, JsonUtility.ToJson(index, true)))
                {
                    account.gateDiscoveredSystems.Remove(system);
                    return false;
                }
            }
            var save = ReadSave(id);
            bool host = false;
            foreach (var login in logins.Values)
                if (login.account != null && string.Equals(login.account.id, id, StringComparison.Ordinal) && IsHostClient(login.client))
                { host = true; break; }
            if (save == null && host)
            {
                try { save = JsonUtility.FromJson<SaveData>(SaveGame.ProfileJson()); }
                catch (Exception e) { Debug.LogError($"NetProfiles: could not seed host discovery for {id}: {e.Message}"); }
            }
            if (save != null)
            {
                MergeGateDiscoveries(save, account);
                if (!Write(ProfilePath(id), JsonUtility.ToJson(save, false)))
                    Debug.LogWarning("NetProfiles: jumpgate discovery remains persisted in the account index; profile snapshot refresh failed.");
            }
            if (host) GalaxyMap.Reveal(NetGame.Db, system);
            return true;
        }

        static void MergeGateDiscoveries(SaveData save, Account account)
        {
            if (save == null || NetGame.Db?.Systems == null) return;
            int count = 0;
            foreach (var system in NetGame.Db.Systems) if (system != null) count = Math.Max(count, system.index + 1);
            if (count <= 0) return;
            bool[] visible = save.systemVisible;
            if (visible == null || visible.Length != count)
            {
                int oldLength = visible?.Length ?? 0;
                var resized = new bool[count];
                if (visible != null) Array.Copy(visible, resized, Math.Min(oldLength, count));
                foreach (var definition in NetGame.Db.Systems)
                    if (definition != null && definition.index >= oldLength && definition.index < count)
                        resized[definition.index] = definition.initiallyVisible;
                visible = resized;
            }
            if (GalaxyMap.LomaSystem >= 0 && GalaxyMap.LomaSystem < visible.Length) visible[GalaxyMap.LomaSystem] = true;
            if (account?.gateDiscoveredSystems != null)
                foreach (int discovered in account.gateDiscoveredSystems)
                    if (discovered >= 0 && discovered < visible.Length) visible[discovered] = true;
            save.systemVisible = visible;
        }

        static SaveData ReadSave(string id)
        {
            if (id == null || folder == null || index?.accounts.Find(x => x.id == id)?.characterDeleted == true) return null;
            try
            {
                string path = ProfilePath(id);
                if (!File.Exists(path)) return null;
                var save = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                var account = index?.accounts?.Find(x => x != null && string.Equals(x.id, id, StringComparison.Ordinal));
                if (save != null && account != null) MergeGateDiscoveries(save, account);
                return save;
            }
            catch (Exception e) { Debug.LogError($"NetProfiles: profile {id} unreadable: {e.Message}"); return null; }
        }
        /// <summary>The profile's saved game as the server has it (null: none yet, or unreadable).</summary>
        internal static SaveData SavedGame(string id) => ReadSave(id);

        /// <summary>'client' still plays the profile its payment was asked of (a device link can put another one on the same
        /// connection meanwhile). A server without profiles: always.</summary>
        internal static bool PlaysAs(ulong client, string account) => !Enabled || (account != null && AccountOf(client) == account);

        /// <summary>This game hosts the world its own profile is in: the server moves its goods and credits in the running
        /// game itself (ApplyStationProfileTargets), so a trade's payment and delivery only tell the player.</summary>
        internal static bool ServerMovesOwnGoods => Enabled && NetGame.IsServer && NetGame.PersistentHost && Controls(NetGame.LocalId);

        internal static SaveData CargoScanProfile(ulong client)
        {
            if (!Enabled || !Controls(client)) return null;
            if (!IsHostClient(client)) return ReadSave(AccountOf(client));
            return new SaveData { ship = Session.ShipIndex, equipment = Session.Equipment, cargo = Session.Cargo };
        }

        internal static List<StoredShip> StoredShipsOf(string id, ulong client)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (IsHostClient(client)) { Session.KaamoShips ??= new List<StoredShip>(); return Session.KaamoShips; }
            return ReadSave(id)?.kaamoShips;
        }

        internal static bool RemoveStoredShip(string id, ulong client, int index, out StoredShip ship)
        {
            ship = null;
            if (string.IsNullOrEmpty(id)) return false;
            if (IsHostClient(client))
            {
                Session.KaamoShips ??= new List<StoredShip>();
                if (index < 0 || index >= Session.KaamoShips.Count || Session.KaamoShips[index] == null) return false;
                ship = Session.KaamoShips[index]; Session.KaamoShips.RemoveAt(index); return true;
            }
            var save = ReadSave(id);
            if (save?.kaamoShips == null || index < 0 || index >= save.kaamoShips.Count || save.kaamoShips[index] == null) return false;
            ship = save.kaamoShips[index]; save.kaamoShips.RemoveAt(index);
            if (!Write(ProfilePath(id), JsonUtility.ToJson(save, false))) { ship = null; return false; }
            return true;
        }

        internal static bool AddStoredShip(string id, ulong client, StoredShip ship)
        {
            if (string.IsNullOrEmpty(id) || ship == null || ship.ship < 0) return false;
            if (IsHostClient(client))
            {
                Session.KaamoShips ??= new List<StoredShip>();
                if (Session.KaamoShips.Count >= 100) return false;
                Session.KaamoShips.Add(ship); return true;
            }
            var save = ReadSave(id);
            if (save == null) return false;
            save.kaamoShips ??= new List<StoredShip>();
            if (save.kaamoShips.Count >= 100) return false;
            save.kaamoShips.Add(ship);
            return Write(ProfilePath(id), JsonUtility.ToJson(save, false));
        }

        /// <summary>Apply one journal account's absolute targets in a single durable profile write.</summary>
        /// <remarks>'moveHost' false: the hosting player's running game has them already (MoveHostGame at the commit), only
        /// the saved game is behind.</remarks>
        internal static bool ApplyStationProfileTargets(string id, Dictionary<int, int> cargo, long? credits, List<StoredShip> ships, List<DeathRecovery> recoveries = null,
            bool moveHost = true)
        {
            if (string.IsNullOrEmpty(id) || (credits.HasValue && credits.Value < 0)) return false;
            if (ships != null && (ships.Count > 100 || ships.Exists(x => x == null || x.ship < 0))) return false;
            foreach (var pair in cargo)
                if (pair.Key < 0 || pair.Value < 0 || NetGame.Db?.Item(pair.Key) == null) return false;

            bool host = false;
            foreach (var login in logins.Values)
                if (login.account != null && login.account.id == id && IsHostClient(login.client))
                { host = true; break; }
            var save = ReadSave(id);
            if (save == null && host)
            {
                try { save = JsonUtility.FromJson<SaveData>(SaveGame.ProfileJson()); }
                catch (Exception e) { Debug.LogError($"NetProfiles: could not seed station profile: {e.Message}"); }
            }
            if (save == null) return false;
            save.cargo ??= new List<ItemStack>();
            var moved = new List<(int item, long delta)>();
            foreach (var pair in cargo)
            {
                moved.Add((pair.Key, (long)pair.Value - Math.Max(0, SavedCargoAmount(save.cargo, pair.Key))));
                ApplyAbsoluteCargoTarget(save.cargo, pair.Key, pair.Value);
            }
            if (credits.HasValue) save.credits = credits.Value;
            if (ships != null) save.kaamoShips = new List<StoredShip>(ships);
            if (recoveries != null) save.deathRecoveries = new List<DeathRecovery>(recoveries);
            if (!Write(ProfilePath(id), JsonUtility.ToJson(save, false))) return false;

            foreach (var (item, delta) in moved) NetSaleLedger.OnServerMove(id, item, delta);
            if (recoveries != null) ScheduleRecoveries(id, recoveries);
            if (host && moveHost) MoveHostGame(id, cargo, credits, ships, recoveries);
            // Recompute from the durable target, rather than applying a delta twice on replay.
            var account = index?.accounts.Find(x => x.id == id);
            if (account != null)
            {
                account.worth = Worth(save);
                SaveIndex();
            }
            return true;
        }

        /// <summary>A commit's targets into the running game of the player hosting this world (nothing when 'id' isn't
        /// theirs).</summary>
        internal static void MoveHostGame(string id, Dictionary<int, int> cargo, long? credits, List<StoredShip> ships, List<DeathRecovery> recoveries)
        {
            bool host = false;
            foreach (var login in logins.Values)
                if (login.account != null && login.account.id == id && IsHostClient(login.client)) { host = true; break; }
            if (!host) return;
            if (recoveries != null) Session.DeathRecoveries = new List<DeathRecovery>(recoveries);
            foreach (var pair in cargo)
            {
                int before = Shop.CargoOf(pair.Key);
                if (before < pair.Value) Shop.AddToCargo(pair.Key, pair.Value - before);
                else if (before > pair.Value) Shop.RemoveFromCargo(pair.Key, before - pair.Value);
            }
            if (credits.HasValue)
            {
                Session.Credits = credits.Value;
                GoF2Remake.UI.UiHooks.RefreshStationCredits?.Invoke();
            }
            if (ships != null)
            {
                Session.KaamoShips ??= new List<StoredShip>();
                Session.KaamoShips.Clear();
                Session.KaamoShips.AddRange(ships);
            }
            if (cargo.Count > 0) GoF2Remake.UI.UiHooks.StationCargoChanged?.Invoke();
        }

        /// <summary>Replace a profile's complete stored-hull list with an absolute target for journal replay.</summary>
        internal static bool SetStoredShips(string id, List<StoredShip> ships)
        {
            if (string.IsNullOrEmpty(id)) return false;
            var save = ReadSave(id);
            bool host = false;
            foreach (var login in logins.Values)
                if (login.account != null && string.Equals(login.account.id, id, StringComparison.Ordinal) && IsHostClient(login.client))
                { host = true; break; }
            // The host's first profile upload may not have created a server-side file yet. Seed it from
            // the live game profile so the transaction journal always has a durable replay target.
            if (save == null && host)
            {
                try { save = JsonUtility.FromJson<SaveData>(SaveGame.ProfileJson()); }
                catch (Exception e) { Debug.LogError($"NetProfiles: could not seed the host profile for a stored-ship transaction: {e.Message}"); }
            }
            if (save == null) return false;
            var target = ships != null ? new List<StoredShip>(ships) : new List<StoredShip>();
            if (target.Count > 100 || target.Exists(x => x == null || x.ship < 0)) return false;
            save.kaamoShips = new List<StoredShip>(target);
            if (!Write(ProfilePath(id), JsonUtility.ToJson(save, false))) return false;
            foreach (var login in logins.Values)
                if (login.account != null && string.Equals(login.account.id, id, StringComparison.Ordinal) &&
                    IsHostClient(login.client))
                {
                    Session.KaamoShips ??= new List<StoredShip>();
                    Session.KaamoShips.Clear();
                    Session.KaamoShips.AddRange(target);
                    break;
                }
            return true;
        }


        /// <summary>A profile's worth at its last accepted upload (credits + ships + items), 0 = unknown.</summary>
        internal static long WorthOf(string id) => id == null ? 0 : index?.accounts.Find(x => x.id == id)?.worth ?? 0;

        /// <summary>A profile's role (NetModeration), 0 for none / a guest.</summary>
        internal static string CharacterRootId(string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            var account = index?.accounts.Find(x => x.id == id);
            return string.IsNullOrEmpty(account?.characterRoot) ? id : account.characterRoot;
        }

        // Personal station rights and storage are shared by authenticated character siblings.
        // Never use this for save, reputation, faction or discovery transactions.
        internal static bool SameStationAccount(string a, string b) =>
            !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) &&
            string.Equals(CharacterRootId(a), CharacterRootId(b), StringComparison.Ordinal);

        static Account CharacterRoot(Account account) => account == null ? null :
            index?.accounts.Find(x => x.id == CharacterRootId(account.id));

        static bool HasCharacterSlots(Account account) => account != null &&
            (account.characterDeleted || !string.IsNullOrEmpty(account.characterRoot) ||
             index.accounts.Exists(x => x.characterRoot == account.id));

        static int CharacterSlot(Account account) => account == null ? 0 : Math.Max(1, account.characterSlot);

        static Account CharacterAt(Account root, int slot) => root == null ? null :
            slot == 1 && !root.characterDeleted ? root : index.accounts.Find(x => !x.characterDeleted && x.characterRoot == root.id && x.characterSlot == slot);

        internal static IEnumerable<ulong> CharacterAccountClients(string id)
        {
            string root = CharacterRootId(id);
            var result = new List<ulong>();
            if (root == null) return result;
            foreach (var l in logins.Values)
                if (l.account != null && CharacterRootId(l.account.id) == root) result.Add(l.client);
            return result;
        }

        internal static int RoleOf(string id) => id == null ? 0 :
            index?.accounts.Find(x => x.id == CharacterRootId(id))?.role ?? 0;

        internal static void SetRole(string id, int role)
        {
            var a = index?.accounts.Find(x => x.id == CharacterRootId(id));
            if (a == null || a.role == role) return;
            a.role = role;
            SaveIndex();
        }

        /// <summary>A profile by its id or its last pilot name (null = none).</summary>
        internal static string FindAccount(string idOrName)
        {
            if (index == null || string.IsNullOrEmpty(idOrName)) return null;
            var a = index.accounts.Find(x => x.id == idOrName) ?? index.accounts.Find(x => !x.characterDeleted && string.Equals(x.name, idOrName, StringComparison.OrdinalIgnoreCase));
            return a?.id;
        }

        /// <summary>The device labels a profile signed in from (a ban holds them all).</summary>
        internal static List<string> DevicesOf(string id)
        {
            var a = index?.accounts.Find(x => x.id == CharacterRootId(id));
            var list = new List<string>();
            if (a != null) foreach (var d in a.devices) if (!string.IsNullOrEmpty(d.device) && !list.Contains(d.device)) list.Add(d.device);
            return list;
        }

        /// <summary>The admins' window: every profile (the most recent first, at most 200).</summary>
        internal static void FillProfiles(NetPanel.State s)
        {
            if (index == null) return;
            var all = index.accounts.FindAll(x => !x.characterDeleted);
            all.Sort((a, b) => string.CompareOrdinal(b.lastSeen ?? "", a.lastSeen ?? ""));
            for (int i = 0; i < all.Count && i < 200; i++)
            {
                var a = all[i];
                string label = HasCharacterSlots(a) ? $"{a.name ?? a.id} · Slot {CharacterSlot(a)}" : a.name ?? "";
                s.profileRows.Add(new NetPanel.ProfileRow { id = a.id, name = label, role = RoleOf(a.id), devices = CharacterRoot(a)?.devices.Count ?? 0, online = IsOnline(a.id),
                                                         lastSeen = (a.lastSeen ?? "").Length >= 10 ? a.lastSeen.Substring(0, 10) : "" });
            }
        }

        /// <summary>A connected game's device label (a guest's too).</summary>
        internal static string DeviceOf(ulong client) => logins.TryGetValue(client, out var l) ? l.device : null;

        /// <summary>The admins and ops: name, role, online.</summary>
        internal static List<(string name, int role, bool online)> Staff()
        {
            var list = new List<(string, int, bool)>();
            if (index != null)
                foreach (var a in index.accounts)
                    if (a.role > 0 && string.IsNullOrEmpty(a.characterRoot))
                    {
                        bool online = false;
                        foreach (var client in CharacterAccountClients(a.id)) { online = true; break; }
                        list.Add((string.IsNullOrEmpty(a.name) ? a.id : a.name, a.role, online));
                    }
            return list;
        }

        internal static bool IsOnline(string id)
        {
            foreach (var l in logins.Values) if (l.account != null && l.account.id == id) return true;
            return false;
        }
        static string ProfilePath(string id) => Path.Combine(folder, id + ".json");

        // ---- files and helpers ------------------------------------------------------------------------------

        internal static string StationPolicyRaceOf(string id) => string.IsNullOrEmpty(id)
            ? null : index?.accounts.Find(account => account != null && account.id == id)?.stationPolicyRace;

        internal static bool TrySetStationPolicyRace(string id, string race)
        {
            if (!NetGame.IsServer || string.IsNullOrEmpty(id)) return false;
            var account = index?.accounts.Find(entry => entry != null && entry.id == id);
            if (Modding.ModPlayerInfrastructure.Current.PlayerIdentityEnabled && !string.IsNullOrEmpty(race) &&
                !PlayerIdentity.TryResolveSelectableRace(race, out _)) return false;
            if (account == null || PlayerIdentity.IsComplete(account.stationPolicyRace, account.playerPortrait) ||
                (Modding.ModPlayerInfrastructure.Current.PlayerIdentityEnabled && IsOnline(id))) return false;
            return SavePlayerIdentity(account, race, race == account.stationPolicyRace ? account.playerPortrait : null);
        }

        static bool SavePlayerIdentity(Account account, string race, string portrait)
        {
            string previousRace = account.stationPolicyRace;
            string previousPortrait = account.playerPortrait;
            account.stationPolicyRace = race;
            account.playerPortrait = portrait;
            if (Write(IndexPath, JsonUtility.ToJson(index, true)))
            {
                if (previousRace != race) NetPlayerStations.RefreshAccessForFactionChange();
                return true;
            }
            account.stationPolicyRace = previousRace;
            account.playerPortrait = previousPortrait;
            return false;
        }

        static bool SaveIndex() => index != null && Write(IndexPath, JsonUtility.ToJson(index, true));

        /// <summary>Write a complete same-directory temporary file, retain the previous .bak, then replace the active path in one move.</summary>
        internal static bool Write(string path, string text) => WriteFile(path, text, path + ".bak");
        internal static bool WriteKeepingBackup(string path, string text) => WriteFile(path, text, null);

        static bool WriteFile(string path, string text, string backup)
        {
            try
            {
                string tmp = path + ".tmp";
                // Flush file contents before the atomic rename, including transaction intent files.
                using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, leaveOpen: true))
                        writer.Write(text);
                    stream.Flush(flushToDisk: true);
                }
                // Replace the destination atomically. Deleting it before moving the temporary
                // file leaves a crash window with no primary profile or transaction journal.
                if (File.Exists(path)) File.Replace(tmp, path, backup);
                else File.Move(tmp, path);
                return true;
            }
            catch (Exception e) { Debug.LogError($"NetProfiles: writing {path} failed: {e.Message}"); return false; }
        }

        static void BackUp(string path)
        {
            try { if (File.Exists(path)) { File.Copy(path, path + ".bak", true); File.Delete(path); } }
            catch (Exception e) { Debug.LogError($"NetProfiles: moving {path} aside failed: {e.Message}"); }
        }

        static string AddDevice(Account account, string device)
        {
            string token = RandomToken();
            account.devices.Add(new Device { device = device, tokenHash = Hash(token), added = Now() });
            return token;
        }

        static string NewAccountId()
        {
            string id;
            do id = RandomHex(8); while (index.accounts.Exists(a => a.id == id));
            return id;
        }

        static string CleanDevice(string device)
        {
            var sb = new StringBuilder();
            foreach (char c in device ?? "") if (char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '#') sb.Append(c);
            string d = sb.ToString();
            return d.Length > MaxDeviceLength ? d.Substring(0, MaxDeviceLength) : d;
        }

        static string Now() => DateTime.UtcNow.ToString("o");

        static string RandomToken()
        {
            var bytes = new byte[32];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(bytes);
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        static string RandomHex(int bytes)
        {
            var b = new byte[bytes];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            return Hex(b);
        }

        /// <summary>SHA-256 as lower-case hex (tokens are stored only this way; NetProfileClient hashes the device id too).</summary>
        public static string Hash(string text)
        {
            using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? "")));
        }

        static string Hex(byte[] b)
        {
            var sb = new StringBuilder(b.Length * 2);
            foreach (byte x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }

        /// <summary>A profile's JSON gzipped and cut into network-sized chunks (none for an empty text).</summary>
        public static List<byte[]> Pack(string json, bool latencySensitive = false)
        {
            var parts = new List<byte[]>();
            if (string.IsNullOrEmpty(json)) return parts;
            byte[] packed;
            using (var ms = new MemoryStream())
            {
                using (var gz = new GZipStream(ms, latencySensitive ? System.IO.Compression.CompressionLevel.Fastest : System.IO.Compression.CompressionLevel.Optimal, true))
                {
                    byte[] raw = Encoding.UTF8.GetBytes(json);
                    gz.Write(raw, 0, raw.Length);
                }
                packed = ms.ToArray();
            }
            for (int i = 0; i < packed.Length; i += ChunkBytes)
            {
                var chunk = new byte[Math.Min(ChunkBytes, packed.Length - i)];
                Buffer.BlockCopy(packed, i, chunk, 0, chunk.Length);
                parts.Add(chunk);
            }
            // Keep the existing wire format and size limit. If fast compression cannot fit,
            // retry with the original compression level instead of sending a rejected upload.
            if (parts.Count > MaxChunks && latencySensitive) return Pack(json);
            if (parts.Count > MaxChunks)
            {
                Debug.LogError($"NetProfiles: a profile of {packed.Length} bytes gzipped is too big to send.");
                return null;
            }
            return parts;
        }

        /// <summary>The chunks back into the JSON (null = broken or too big).</summary>
        public static string Unpack(byte[][] parts)
        {
            try
            {
                using (var packed = new MemoryStream())
                {
                    if (parts == null || parts.Length == 0 || parts.Length > MaxChunks) return null;
                    foreach (var p in parts) { if (p == null || p.Length > ChunkBytes) return null; packed.Write(p, 0, p.Length); }
                    packed.Position = 0;
                    using (var gz = new GZipStream(packed, CompressionMode.Decompress))
                    using (var output = new MemoryStream())
                    {
                        var buffer = new byte[16384];
                        int n;
                        while ((n = gz.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            output.Write(buffer, 0, n);
                            if (output.Length > MaxJsonBytes) return null;
                        }
                        return new UTF8Encoding(false, true).GetString(output.ToArray());
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("NetProfiles: a profile didn't unpack: " + e.Message); return null; }
        }
    }
}
