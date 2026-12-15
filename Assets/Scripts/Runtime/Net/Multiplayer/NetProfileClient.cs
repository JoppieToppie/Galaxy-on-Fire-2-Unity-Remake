// NetProfileClient.cs
// Remake-only: a player's side of the server-kept profiles (NetProfiles). On a server with profiles (NetState.ProfilesOn)
// the game doesn't start at once when it connects: it signs in (NetState.LoginRpc: its token for this server, if it has
// one, and a hash of the device id), waits for the profile, applies it (SaveGame.ApplyProfile; an empty one = the fresh
// free-play start NetGame.PrepareSession made) and only then enters the world (NetGame.EnterWorld).
// The token is kept per server id in PlayerPrefs ("mp_token_<server>", a -mpname suffix so two games on one machine are
// two players). While this device controls its profile it uploads it (SaveGame.ProfileJson, gzipped in chunks): on every
// docking (SaveGame.AutoSave), every UploadSeconds while playing, and when leaving the session. An observer (another
// device controls the profile) stays docked: Refusal is the station menu's answer to Launch, Hangar, Lounge and Map.
// Promoted later (/control, the controller left) or linked to another profile (/link CODE), the new profile arrives and
// the station reloads with it.

using System;
using GoF2Remake.Data;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NetProfileClient
    {
        const float UploadSeconds = 60f;
        const string StationScene = "Station";

        static float profileDeadline;
        static bool waiting;      // signed in, the profile not here yet (the world not entered)
        static int seed;
        static float uploadTimer = UploadSeconds;
        static int outSeq;
        static long economyRevision;
        internal static long EconomyRevision => economyRevision;
        internal static bool CanRequestCompactTrade => CanResolveModJump && !NetStock.PriceTradePending &&
            NetPlayer.Local?.StationStoragePending != true && !ModJumpPending() && !WreckPickupPending();

        internal static void OnEconomyRevision(long revision)
        {
            if (revision > economyRevision) economyRevision = revision;
        }
        static int pendingWreckPickup, lastFreightResult;
        static float wreckPickupSentAt;
        static int pendingJumpSequence;
        static Action<GameHooks.ModJumpResult?> pendingJump;
        static NetState pendingJumpServer;
        // The profile coming in.
        static int inSeq = -1, inGot;
        static byte[][] inParts;
        static string inToken;
        static bool inController, inGuest, inIdentityRequired;
        static string inSavedRace, inSavedPortrait;
        internal static string SelectedRace { get; private set; }
        internal static string SelectedPortrait { get; private set; }
        internal static bool IdentityRequired { get; private set; }
        internal static string IdentityRace { get; private set; }
        internal static string IdentityMessage { get; private set; }
        internal static bool IdentitySubmitting
        {
            get
            {
                if (!IdentityRequired || identityRequestUntil <= 0) return false;
                if (Time.realtimeSinceStartup < identityRequestUntil) return true;
                identityRequestUntil = 0;
                IdentityMessage = "No confirmation received. Retry or reconnect; any saved identity will be retained.";
                return false;
            }
        }
        static float identityRequestUntil;

        internal static void ChooseIdentity(string race, string portrait)
        {
            if (!IdentityRequired || !Controller || IdentitySubmitting || NetState.Instance == null) return;
            IdentityMessage = "Saving your permanent identity…";
            identityRequestUntil = Time.realtimeSinceStartup + 10f;
            NetState.Instance.ChoosePlayerIdentityRpc(race, portrait);
        }

        internal static void LinkIdentity(string code)
        {
            if (!IdentityRequired || IdentitySubmitting || NetState.Instance == null) return;
            IdentityMessage = "Linking your existing profile…";
            identityRequestUntil = Time.realtimeSinceStartup + 10f;
            NetState.Instance.LinkIdentityRpc(code);
        }

        internal static void OnIdentityResult(string result)
        {
            identityRequestUntil = 0;
            IdentityMessage = result;
        }

        internal static void ClearIdentitySetup()
        {
            IdentityRequired = false;
            IdentityRace = IdentityMessage = null;
            identityRequestUntil = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            waiting = false; NeedsLegacyTrust = false;
            SelectedRace = SelectedPortrait = null;
            ClearIdentitySetup();
            uploadTimer = UploadSeconds;
            outSeq = 0;
            economyRevision = 0;
            pendingWreckPickup = lastFreightResult = 0;
            pendingJumpSequence = 0;
            pendingJump = null;
            pendingJumpServer = null;
            inSeq = -1; inGot = 0; inParts = null;
            Controller = true;
            Guest = false;
            serverId = null;
        }

        static string serverId;

        /// <summary>The session's server keeps profiles.</summary>
        public static bool Active => NetGame.Active && NetState.Instance != null && NetState.Instance.ProfilesOn;

        /// <summary>This device controls its profile (always true without profiles).</summary>
        public static bool Controller { get; private set; } = true;

        /// <summary>The server had no room for a profile: nothing of this game is saved.</summary>
        public static bool Guest { get; private set; }

        /// <summary>The station menu: why an observer can't leave the main view (null = it can).</summary>
        public static string Refusal => Active && !Controller
            ? Localization.Extra("mpObserverRefusal", "Another device of yours controls this profile. Type /control in the chat once it is docked.")
            : null;

        /// <summary>NetState reached this client on a server with profiles: sign in, the world waits for the profile.</summary>
        public static void Begin(string server, int worldSeed)
        {
            SelectedRace = SelectedPortrait = null;
            ClearIdentitySetup();
            economyRevision = 0;
            outSeq = 0;
            pendingWreckPickup = 0;
            lastFreightResult = 0;
            serverId = server ?? "";
            seed = worldSeed;
            waiting = true;
            profileDeadline = Time.realtimeSinceStartup + 20f;
            Controller = true;
            Guest = false;
            inSeq = -1; inGot = 0; inParts = null;
            string token = PlayerPrefs.GetString(TokenKey, "");
            string legacy = PlayerPrefs.GetString(LegacyTokenKey, "");
            NeedsLegacyTrust = token.Length == 0 && legacy.Length > 0 && !NetGame.IsServer;
            if (NeedsLegacyTrust) return;
            if (token.Length == 0 && legacy.Length > 0 && NetGame.IsServer) { token = legacy; PlayerPrefs.SetString(TokenKey, token); }
            Login(token);
        }

        public static bool NeedsLegacyTrust { get; private set; }
        public static void ResolveLegacyTrust(bool usePreviousProfile)
        {
            if (!NeedsLegacyTrust || !Active || NetState.Instance == null) return;
            NeedsLegacyTrust = false;
            string token = usePreviousProfile ? PlayerPrefs.GetString(LegacyTokenKey, "") : "";
            if (token.Length > 0) { PlayerPrefs.SetString(TokenKey, token); PlayerPrefs.Save(); }
            profileDeadline = Time.realtimeSinceStartup + 20f;
            Login(token);
        }
        static void Login(string token) => NetState.Instance.LoginRpc(token, DeviceId(), NetGame.Clean(NetGame.PlayerName));

        static string LegacyTokenKey
        {
            get
            {
                string key = "mp_token_" + serverId;
                string name = NetGame.NameOverride;
                return string.IsNullOrEmpty(name) ? key : key + "_" + NetProfiles.Hash(name).Substring(0, 8);
            }
        }

        static string TokenKey
        {
            get
            {
                string key = "mp_token_v2_" + NetAdmission.HostIdentity + "_" + serverId;
                string name = NetGame.NameOverride;
                return string.IsNullOrEmpty(name) ? key : key + "_" + NetProfiles.Hash(name).Substring(0, 8);
            }
        }

        /// <summary>A label for this device: a hash of its id (the hardware id itself never leaves the device), the -mpname
        /// suffix for two games on one machine. Platforms without an id get a random one, kept.</summary>
        static string DeviceId()
        {
            string id = PlayerPrefs.GetString("mp_device", "");
            if (string.IsNullOrEmpty(id) || id == SystemInfo.unsupportedIdentifier)
            {
                id = PlayerPrefs.GetString("mp_device", "");
                if (id.Length == 0) { id = Guid.NewGuid().ToString("N"); PlayerPrefs.SetString("mp_device", id); PlayerPrefs.Save(); }
            }
            string label = NetProfiles.Hash(id).Substring(0, 16);
            string name = NetGame.NameOverride;
            return string.IsNullOrEmpty(name) ? label : label + "#" + NetProfiles.Hash(name).Substring(0, 6);
        }

        // ---- the profile coming in --------------------------------------------------------------------------

        internal static void OnProfileHeader(int seq, int count, string token, bool controller, bool guest, int home, bool identityRequired, string savedRace, string savedPortrait)
        {
            if (count < 0 || count > NetProfiles.MaxChunks || token == null || token.Length > 128 || seq <= inSeq) return;
            profileDeadline = Time.realtimeSinceStartup + 20f;
            inSeq = seq;
            inGot = 0;
            inParts = new byte[count][];
            inToken = token;
            inController = controller;
            inGuest = guest;
            inIdentityRequired = identityRequired;
            inSavedRace = savedRace;
            inSavedPortrait = savedPortrait;
            if (count <= 0) Complete(null);
        }

        internal static void OnProfileChunk(int seq, int part, byte[] data)
        {
            if (seq != inSeq || inParts == null || part < 0 || part >= inParts.Length || inParts[part] != null || data == null || data.Length > NetProfiles.ChunkBytes) return;
            inParts[part] = data;
            if (++inGot != inParts.Length) return;
            string json = NetProfiles.Unpack(inParts);
            if (json == null) { inParts = null; NetGame.RefuseJoin("The server sent an invalid player profile."); return; }
            Complete(json);
        }

        static void Complete(string json)
        {
            inParts = null;
            if (!string.IsNullOrEmpty(inToken)) { PlayerPrefs.SetString(TokenKey, inToken); PlayerPrefs.Save(); }
            Controller = inController;
            Guest = inGuest;
            SelectedRace = !inIdentityRequired && !inGuest ? inSavedRace : null;
            SelectedPortrait = !inIdentityRequired && !inGuest ? inSavedPortrait : null;
            if (inIdentityRequired)
            {
                IdentityRequired = true;
                IdentityRace = inSavedRace;
                identityRequestUntil = 0;
                // Keep the token, but do not enter or apply the gameplay profile until the server saves both choices.
                waiting = true;
                return;
            }
            ClearIdentitySetup();
            bool applied = false;
            if (!string.IsNullOrEmpty(json))
            {
                if (SaveGame.TryParse(json, NetGame.Db, out var save, out string problem)) { SaveGame.ApplyProfile(save); applied = true; }
                else Debug.LogWarning("NetProfileClient: the server's profile didn't load: " + problem);
            }
            uploadTimer = UploadSeconds;
            if (waiting)
            {
                waiting = false;
                // The game starts docked where the profile last docked (SaveGame.ApplyProfile; a new pilot: Dis). Not the
                // faction's home any more: signing out and in was a free trip home. No profile yet: the start picker first.
                NetGame.EnterWorld(seed, !applied);
                return;
            }
            // Already playing (promoted, linked): the station again with the new profile.
            if (applied)
            {
                Session.DockedFromSpace = false;
                Session.LaunchedFromStation = false;
                SceneManager.LoadScene(StationScene);
            }
        }

        /// <summary>The server: this device controls its profile now, or not any more.</summary>
        internal static void OnRole(bool controller) => Controller = controller;

        // ---- uploads ----------------------------------------------------------------------------------------

        /// <summary>Sends the profile to the server (a controller only; 'handover' = asked to by the server while handing
        /// control to another device of the profile).</summary>
        public static void Upload(bool handover = false)
        {
            if (ModJumpPending() || (!handover && WreckPickupPending())) return;
            UploadSnapshot(handover);
        }

        internal static bool CanResolveModJump =>
            Active && !waiting && !Guest && Controller && !SaveGame.HostSaves && !NetArenaClient.InMatch;

        internal static bool RequestModJump(int origin, int destination, int drive,
            Action<GameHooks.ModJumpResult?> done)
        {
            if (!CanResolveModJump || ModJumpPending() || WreckPickupPending()) return false;
            int sequence = UploadSnapshot(handover: false);
            if (sequence == 0) return false;
            pendingJumpSequence = sequence;
            pendingJump = done;
            pendingJumpServer = NetState.Instance;
            pendingJumpServer.RequestModJumpRpc(origin, destination, drive, sequence);
            return true;
        }

        static bool ModJumpPending()
        {
            if (pendingJump == null) return false;
            if (NetGame.Active && pendingJumpServer != null && pendingJumpServer == NetState.Instance) return true;
            ReceiveModJump(pendingJumpSequence, null);
            return false;
        }

        internal static void ReceiveModJump(int sequence, GameHooks.ModJumpResult? outcome)
        {
            if (sequence != pendingJumpSequence || pendingJump == null) return;
            var callback = pendingJump;
            pendingJumpSequence = 0;
            pendingJump = null;
            pendingJumpServer = null;
            callback(outcome);
        }

        internal static void RequestWreckSalvage(int orbit, int room, bool jumpgate)
        {
            if (ModJumpPending() || WreckPickupPending()) return;
            int sequence = UploadSnapshot(handover: false);
            if (sequence == 0) return;
            pendingWreckPickup = sequence;
            wreckPickupSentAt = Time.realtimeSinceStartup;
            NetState.Instance.RequestWreckSalvageRpc(orbit, room, jumpgate, sequence);
        }

        internal static void RequestFreightClaim(int tag, ulong proxy, int room)
        {
            if (!Active || !Controller || Guest || room <= 0 || NetState.Instance == null ||
                ModJumpPending() || WreckPickupPending()) return;
            int sequence = NetGame.IsServer && NetGame.PersistentHost ? ++outSeq : UploadSnapshot(handover: false);
            if (sequence == 0) return;
            pendingWreckPickup = sequence;
            wreckPickupSentAt = Time.realtimeSinceStartup;
            NetState.Instance.RequestFreightClaimRpc(tag, proxy, room, sequence);
        }

        internal static void ApplyFreightClaim(int sequence, int item, int amount)
        {
            if (sequence <= lastFreightResult || sequence > outSeq) return;
            lastFreightResult = sequence;
            AcknowledgeWreckSalvage(sequence);
            if (amount <= 0 || item < 0) return;
            if (!(NetGame.IsServer && NetGame.PersistentHost)) Shop.AddToCargo(item, amount);
            GoF2Remake.UI.UiHooks.StationCargoChanged?.Invoke();
            NetChat.Notice($"Recovered {amount:N0} t of {GameNames.Item(item)} from freight.");
        }

        static bool WreckPickupPending()
        {
            if (pendingWreckPickup == 0) return false;
            if (Time.realtimeSinceStartup - wreckPickupSentAt < 8f) return true;
            pendingWreckPickup = 0;
            return false;
        }

        internal static void AcknowledgeWreckSalvage(int sequence)
        {
            if (pendingWreckPickup == sequence) pendingWreckPickup = 0;
        }

        internal static int UploadForStationStorage() =>
            ModJumpPending() || WreckPickupPending() ? 0 : UploadSnapshot(handover: false, latencySensitive: true);

        static int UploadSnapshot(bool handover, bool latencySensitive = false)
        {
            if (NetFactionsClient.TollPending || NetFactionsClient.WorldPaymentPending || NetStock.PriceTradePending || NetPlayer.Local?.StationStoragePending == true || !Active || waiting || Guest || (!Controller && !handover) || NetState.Instance == null || !NetState.Instance.IsSpawned) return 0;
            if (SaveGame.HostSaves) return 0;   // the co-op host's game is in its save slots
            if (NetArenaClient.InMatch) return 0;   // nothing of an arena match is saved (its start uploaded the profile)
            uploadTimer = UploadSeconds;
            var parts = NetProfiles.Pack(SaveGame.ProfileJson(), latencySensitive);
            if (parts == null || parts.Count > NetProfiles.MaxChunks)
            {
                NetChat.Notice("Your saved profile is too large to upload to this server.");
                return 0;
            }
            if (parts.Count == 0) return 0;
            int seq = ++outSeq;
            for (int i = 0; i < parts.Count; i++) NetState.Instance.UploadChunkRpc(seq, i, parts.Count, economyRevision, parts[i]);
            return seq;
        }

        /// <summary>A persistent hosted world's host leaving: its game straight into its profile (NetProfiles.SaveHost). The
        /// co-op host's into the auto-save when docked (a save is made docked only, as in single player).</summary>
        public static void SaveHostNow()
        {
            if (!Active || waiting || Guest || !Controller || NetArenaClient.InMatch) return;
            if (SaveGame.HostSaves)
            {
                if (SceneManager.GetActiveScene().name == StationScene) SaveGame.AutoSave();
                return;
            }
            NetProfiles.SaveHost(SaveGame.ProfileJson());
        }

        /// <summary>NetPlayer (the owner, every frame): the periodic upload.</summary>
        public static void Tick()
        {
            if (waiting && !NeedsLegacyTrust && Time.realtimeSinceStartup >= profileDeadline)
            { waiting = false; inParts = null; NetGame.RefuseJoin("The server did not finish sending your player profile."); return; }
            if (!Active || waiting || !Controller) return;
            if ((uploadTimer -= Time.unscaledDeltaTime) <= 0f) Upload();
        }
    }
}
