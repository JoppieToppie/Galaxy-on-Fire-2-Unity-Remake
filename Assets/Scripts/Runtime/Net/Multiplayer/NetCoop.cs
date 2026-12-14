// NetCoop.cs
// Remake multiplayer: the co-op campaign's networking (docs/notes/multiplayer-coop.md; the story rules: CoopCampaign).
//   A co-op session is the host's campaign for its crew (NetGame.CoopSession, the main menu's Co-op campaign; 4 players by
//     default, NetGame.CoopMaxPlayers): the host's own single-player game (a save slot it continued, or a new game; it
//     saves into the slots as in single player, SaveGame.HostSaves), the guests' games kept in NetGame.CoopFolder like a
//     persistent world's profiles; its world
//     the story's own (not the finished game's), every player in one squad (the crew: no friendly fire, shared bar
//     missions, distress calls), the host the leader (its story is published, NetState.coopStory; it runs the story
//     levels). The host leaving ends the session as always.
//   Each game: the leader publishes its story when it changes, a guest catches up and sends its progress (Tick).
//   The levels' hooks (SpaceHooks.Coop*): the leader's story level's state, route, radio, cutscene camera and moves go to
//     the crew in that orbit (NetState); a guest's story conversation holds the leader's level; a guest destroyed in the
//     leader's story orbit comes back beside the leader (RespawnDue / Respawn), anywhere else docked as usual.

using System;
using System.IO;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.World;
using Unity.Netcode;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NetCoop
    {
        const float StorySeconds = 0.1f, SquadSeconds = 1f, RespawnMs = 5000f;
        static float storyTimer, squadTimer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { storyTimer = squadTimer = 0f; HostSave = null; hostSlot = -1; }

        /// <summary>The last session this game was in was a co-op campaign (the menu reopens the Co-op campaign screen after it).</summary>
        public static bool LastSessionWasCoop { get; internal set; }

        /// <summary>The session is a co-op campaign.</summary>
        public static bool Active => NetGame.Active && NetState.Instance != null && NetState.Instance.IsSpawned && NetState.Instance.Coop;
        /// <summary>This game leads it (the host; a dedicated server never runs one).</summary>
        public static bool Leader => Active && NetGame.IsServer && !NetGame.Dedicated;
        public static int CrewSize
        {
            get
            {
                int n = 0;
                foreach (var p in NetPlayer.All) if (p != null && p.IsSpawned) n++;
                return Mathf.Max(1, n);
            }
        }

        // ---- the lobby: a new campaign waits for its crew -------------------------------------------------------

        /// <summary>The host starts a new co-op campaign: its session opens with the lobby (NetState.CoopStarted false).</summary>
        internal static bool LobbyWanted => NetGame.CoopSession && NetGame.CoopNewCampaign >= 0;

        /// <summary>This game's world waits for the host's Start (NetGame.EnterWorld).</summary>
        internal static bool WaitsInLobby => Active && !NetState.Instance.CoopStarted;

        /// <summary>The co-op campaign's world opens in flight: step 0, the prologue (every crew member a Phantom in the belt).</summary>
        internal static bool StartsInFlight => Active && !Session.FreePlay && Story.Index == 0;

        /// <summary>The lobby's crew (the host first).</summary>
        public static System.Collections.Generic.List<NetPlayer> Crew()
        {
            var list = new System.Collections.Generic.List<NetPlayer>();
            var l = LeaderPlayer;
            if (l != null) list.Add(l);
            foreach (var p in NetPlayer.All) if (p != null && p.IsSpawned && p != l) list.Add(p);
            return list;
        }

        /// <summary>The host's Start in the lobby: everyone into the world at once.</summary>
        public static void StartCampaign()
        {
            if (!Leader || !WaitsInLobby) return;
            NetState.Instance.SetCoopStarted();
            OnStarted();
        }

        /// <summary>The campaign began (NetState.CoopStarted): a game waiting in the lobby enters the world.</summary>
        internal static void OnStarted()
        {
            if (NetGame.InLobby) NetGame.EnterWorld();
        }

        /// <summary>The leader's player (the host's).</summary>
        public static NetPlayer LeaderPlayer => NetSquad.Find(NetworkManager.ServerClientId);

        // ---- starting -----------------------------------------------------------------------------------------

        /// <summary>The host's game as the profile its own sign-in gets (NetProfiles.SendProfile): the save slot it continued,
        /// null = the new game PrepareHost made.</summary>
        internal static string HostSave { get; private set; }
        static int hostSlot = -1;
        /// <summary>The save slot a co-op host plays (PrepareHost), null for a new campaign: its game rules are the session's.</summary>
        internal static SaveData HostSlotSave => hostSlot >= 0 ? SaveGame.Preview(hostSlot) : null;

        internal static bool StageCrew(out string staged)
        {
            staged = null;
            string folder = NetGame.CoopFolder;
            if (!Directory.Exists(folder)) return true;
            try
            {
                string path = folder + "." + Guid.NewGuid().ToString("N") + ".pending";
                Directory.Move(folder, path);
                staged = path;
                return true;
            }
            catch (Exception e)
            {
                NetGame.Status = Localization.Extra("coopArchiveFailed", "Could not archive the last crew's games.") + " " + e.Message;
                return false;
            }
        }

        internal static void FinishCrew(string staged, bool started)
        {
            if (staged == null) return;
            string target = NetGame.CoopFolder + (started ? ".old" : "");
            string displaced = staged + ".previous";
            try
            {
                if (Directory.Exists(target)) Directory.Move(target, displaced);
                try { Directory.Move(staged, target); }
                catch
                {
                    if (Directory.Exists(displaced) && !Directory.Exists(target)) Directory.Move(displaced, target);
                    throw;
                }
                if (started && Directory.Exists(displaced)) Directory.Delete(displaced, true);
            }
            catch (Exception e) { Debug.LogWarning($"NetCoop: could not finish crew rotation from {staged}: {e.Message}"); }
        }

        /// <summary>NetGame.StartHost: the co-op campaign's game. 'newCampaign' >= 0: a new game of that Campaign (the crew's
        /// old games in CoopFolder kept as .old); -1: the single-player save in 'slot' (LoadHostSave reads it once the
        /// session's mods are on). False (NetGame.Status says why): that slot can't be hosted.</summary>
        internal static bool PrepareHost(int newCampaign, int slot)
        {
            HostSave = null;
            hostSlot = newCampaign >= 0 ? -1 : slot;
            var save = hostSlot >= 0 ? SaveGame.Preview(hostSlot) : null;
            if (newCampaign < 0 && !CoopCampaign.CanHost(save))
            {
                NetGame.Status = Localization.Extra("coopSlotRefused", "That save can't be hosted as a co-op campaign.");
                return false;
            }
            // The session's economy: the slot's own, or the new game's pick (NetState carries it to the guests).
            var economy = CoopCampaign.HostEconomy(save, NetGame.CoopEconomy);
            Session.Economy = NetSession.Economy = economy;
            NetGame.ResetDb();
            Debug.Log($"NetCoop: the campaign plays the {economy} economy");
            // The campaign's start; the slot's game replaces it when the host's profile arrives (SaveGame.ApplyProfile).
            CoopCampaign.NewCampaign(NetGame.Db, (Campaign)Mathf.Clamp(save != null ? save.campaign : newCampaign, 0, 2));
            NetGame.ResetDb();   // the tables of the story's world (the finished world's Cronus price no more)
            CoopCampaign.SetSettings(NetGame.CoopStrength, NetGame.CoopSpawns, NetGame.CoopSplitRewards);   // the Host card's
            CoopCampaign.KaamoOwned = NetGame.CoopKaamo;
            CoopCampaign.GrantKaamo();   // a new game's; a continued save's in AfterProfile
            CoopCampaign.SetCrewLimit(NetGame.MaxPlayers);
            SaveGame.BeginHostSaves(save, economy);   // saved back under its own difficulty and economy
            return true;
        }

        /// <summary>NetGame.StartHost, the session's mods on: the slot's game as the host's profile, its modded items put right
        /// for them (ModSaves.Fix, as single player's Load) and checked like any profile. False (Status): it doesn't load.</summary>
        internal static bool LoadHostSave()
        {
            if (hostSlot < 0) return true;
            var save = SaveGame.Preview(hostSlot);
            if (save != null) Modding.ModSaves.Fix(save);
            CoopCampaign.ConvertHostSlot(save);
            string json = save != null ? JsonUtility.ToJson(save, false) : null;
            string problem = "?";
            if (json == null || !SaveGame.TryParse(json, NetGame.Db, out _, out problem))
            {
                NetGame.Status = string.Format(Localization.Extra("coopSlotBroken", "That save doesn't load: {0}."), problem);
                return false;
            }
            HostSave = json;
            Debug.Log($"NetCoop: hosting save slot {hostSlot} at step {save.campaignMission}");
            return true;
        }

        /// <summary>The session ends: the host's game no more saves into the slots.</summary>
        internal static void EndHost()
        {
            HostSave = null;
            hostSlot = -1;
            SaveGame.EndHostSaves();
        }

        const string CoopUsage = "/coop strength 0|25|50|100|150|200, /coop spawns 0|25|50|100|150|200, /coop rewards shared|full";

        /// <summary>The co-op settings as a line for the chat.</summary>
        static string SettingsText() => string.Format(
            Localization.Extra("coopSettingsNow", "Enemy strength: +{0}% per extra player. Enemy ships: +{1}% per extra player. Story credits: {2}."),
            CoopCampaign.Strength, CoopCampaign.Spawns,
            CoopCampaign.SplitRewards ? Localization.Extra("mpCoopRewardsShared", "Shared") : Localization.Extra("mpCoopRewardsFull", "Each in full"));

        /// <summary>/coop [strength 0 | 25 | 50 | 100 | 150 | 200] [spawns 0 | 25 | 50 | 100 | 150 | 200] [rewards shared | full]: the
        /// host's co-op settings while playing (kept for the next session too); no argument shows them. Everyone hears a
        /// change. A new spawns value counts from the next ship the level spawns.</summary>
        internal static string Command(string args, IPilot by)
        {
            if (!Active) return Localization.Extra("coopNotCoop", "This session isn't a co-op campaign.");
            var words = (args ?? "").Trim().ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return SettingsText() + " " + CoopUsage;
            if (words.Length % 2 != 0) return CoopUsage;
            int strength = CoopCampaign.Strength, spawns = CoopCampaign.Spawns;
            bool split = CoopCampaign.SplitRewards;
            for (int i = 0; i + 1 < words.Length; i += 2)
            {
                string value = words[i + 1].TrimStart('+').TrimEnd('%');
                if (value == "off") value = "0";
                if (words[i] == "strength" && int.TryParse(value, out int pct) && pct >= 0 && pct <= 200) strength = pct;
                else if ((words[i] == "spawns" || words[i] == "ships") && int.TryParse(value, out int more) && more >= 0 && more <= 200) spawns = more;
                else if (words[i] == "rewards" && (value == "shared" || value == "split")) split = true;
                else if (words[i] == "rewards" && value == "full") split = false;
                else return CoopUsage;
            }
            CoopCampaign.SetSettings(strength, spawns, split);
            NetGame.CoopStrength = strength;
            NetGame.CoopSpawns = spawns;
            NetGame.CoopSplitRewards = split;
            string text = SettingsText();
            NetState.Instance?.Announce(text);
            return text;
        }

        /// <summary>NetState reached a guest: the crew's story first (an empty profile keeps it), then its own profile.</summary>
        internal static void OnJoined(string story)
        {
            CoopCampaign.Reset();
            CoopCampaign.PrepareGuest(CoopCampaign.FromJson(story), NetGame.Db);
            NetGame.ResetDb();
            Debug.Log($"NetCoop: joined the co-op campaign at step {Story.Index}");
        }

        /// <summary>The leader's story changed (every game; the leader's own is ignored).</summary>
        internal static void OnStory(string story)
        {
            if (NetGame.IsServer) return;
            CoopCampaign.ApplyLeader(story, NetGame.Db);
        }

        // ---- every frame (NetState.Update) ------------------------------------------------------------------

        internal static void Tick(NetState state)
        {
            if (!Active) return;
            LastSessionWasCoop = true;
            if ((storyTimer -= Time.unscaledDeltaTime) <= 0f)   // ten times a second (the State is serialized to compare)
            {
                storyTimer = StorySeconds;
                if (Leader) CoopCampaign.LeaderTick(); else CoopCampaign.GuestTick(NetGame.Db);
            }
            if (!Leader) return;
            if ((squadTimer -= Time.unscaledDeltaTime) <= 0f) { squadTimer = SquadSeconds; KeepCrewSquad(state); }
        }

        /// <summary>Server: every player is in the crew's squad (squads form only in a hangar otherwise).</summary>
        static void KeepCrewSquad(NetState state)
        {
            var leader = LeaderPlayer;
            if (leader == null) return;
            foreach (var p in NetPlayer.All)
                if (p != null && p.IsSpawned && p != leader && !NetSquad.Same(p, leader)) state.RestoreSquad(leader, p);
        }

        // ---- the hooks (NetHooksInstaller) ---------------------------------------------------------------------

        internal static void ReportWon(int index)
        {
            var state = NetState.Instance;
            if (state == null || !state.IsSpawned) return;
            if (NetGame.IsServer) state.CoopWon(index);
            else state.CoopWonRpc(index);
        }

        internal static void ReportAdvanced(int from) { if (NetState.Instance != null && !NetGame.IsServer) NetState.Instance.CoopAdvancedRpc(from); }
        internal static void ReportProgress(string json) { if (NetState.Instance != null && !NetGame.IsServer) NetState.Instance.CoopProgressRpc(json); }
        internal static void ReportFreelance(long id) { if (NetState.Instance != null && !NetGame.IsServer) NetState.Instance.CoopFreelanceRpc(id); }
        internal static void Publish(string json) { if (NetGame.IsServer) NetState.Instance?.SetCoopStory(json); }

        internal static void Dialog(bool open)
        {
            var state = NetState.Instance;
            if (!Active || state == null) return;
            if (NetGame.IsServer) state.SetCoopDialog(NetGame.LocalId, open);
            else state.CoopDialogRpc(open);
        }

        internal static bool Hold(int station) => Leader && NetState.Instance.CoopHoldIn(station);

        internal static void LevelFailed(int station) { if (Leader) NetState.Instance.CoopLevelFailed(station); }
        internal static void LevelState(CoopLevelState s) { if (Leader) NetState.Instance.SendCoopLevel(s); }
        internal static void Route(int station, System.Collections.Generic.List<Vector3> points) { if (Leader) NetState.Instance.SendCoopRoute(station, points); }
        internal static void Radio(int station, int index, int line) { if (Leader) NetState.Instance.SendCoopRadio(station, index, line); }
        internal static void Camera(int station, Vector3 pos, Quaternion rot, float fov) { if (Leader) NetState.Instance.SendCoopCamera(station, pos, rot, fov); }
        internal static void Fx(int station, int kind, Vector3 position) { if (Leader) NetState.Instance.SendCoopFx(station, kind, position); }
        internal static void Travel(int from, int to, bool dock, bool streamOut) { if (Leader) NetState.Instance.SendCoopTravel(from, to, dock, streamOut); }

        /// <summary>The leader flies in 'station'.</summary>
        internal static bool LeaderHere(int station)
        {
            var l = LeaderPlayer;
            return Active && l != null && l.InSpace && l.Station == station;
        }

        internal static bool LeaderPose(int station, out Vector3 position, out Quaternion rotation)
        {
            var l = LeaderPlayer;
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!LeaderHere(station) || l.IsOwner) return false;
            position = l.transform.position;
            rotation = l.transform.rotation;
            return true;
        }

        // ---- the leader's word at a guest ----------------------------------------------------------------------

        /// <summary>The leader's story level in 'station' failed: a guest there starts again docked; anyone else hears it.</summary>
        internal static void OnLevelFailed(int station)
        {
            var c = CampaignLevel.Current;
            if (c != null && c.Follower && c.CoopStation == station && c.Level != null && c.Level.StorySpace != null) c.Level.StorySpace.CoopFailed();
            else NetChat.Notice(Localization.Extra("coopFailed", "The crew's mission failed: it starts again."));
        }

        /// <summary>The leader's story level moved it on from 'from': a guest following it there goes along (first at the
        /// leader's step, so the new orbit is built as the story's).</summary>
        internal static void OnLeaderTravel(int from, int to, bool dock, bool streamOut, int leaderIndex)
        {
            CoopCampaign.CatchUpTo(leaderIndex, NetGame.Db);
            CampaignLevel.Current?.OnLeaderTravel(from, to, dock, streamOut);
        }

        /// <summary>A guest flying a plain orbit where the leader's story level now runs (it was there when the step became a
        /// level here, or launched while its step lagged): caught up and built again as the follower of that level. Its plain
        /// level ignored the leader's state and moves (no cutscene, hold or ride along), and its own traffic fought inside
        /// the story level.</summary>
        internal static void LeaderStateWithoutLevel(int station, int index)
        {
            if (!Active || Leader) return;
            var level = UnityEngine.Object.FindAnyObjectByType<SpaceLevel>();
            if (level == null || level.Leaving || level.Campaign != null || level.Layout == null || level.Layout.stationIndex != station
                || !level.LaunchCameraOver || level.Health == null || level.Health.Dead) return;
            CoopCampaign.CatchUpTo(index, NetGame.Db);
            if (Story.Index != index || !Story.IsLevelMission(station)) return;
            Debug.Log($"NetCoop: the leader's step {index} level runs in this plain orbit {station}: built again as its follower");
            Session.LaunchedFromStation = Session.ArrivedByTravel = false;
            level.Reload();
        }

        // ---- a guest destroyed in the leader's story orbit -----------------------------------------------------------

        /// <summary>This guest's ship comes back beside the leader (the leader alive in this story orbit) instead of docking.</summary>
        public static bool RespawnsInSpace
        {
            get
            {
                if (!Active || Leader) return false;
                var c = CampaignLevel.Current;
                var l = LeaderPlayer;
                return c != null && c.Follower && l != null && l.InSpace && l.Station == c.CoopStation && l.Hull > 0f;
            }
        }

        internal static bool RespawnDue(float deathMs) => deathMs >= RespawnMs && RespawnsInSpace;

        internal static void Respawn()
        {
            var c = CampaignLevel.Current;
            var l = LeaderPlayer;
            if (c == null || l == null) return;
            var p = l.transform.position;
            var gamePos = new Vector3(p.x, p.y, -p.z) / OrbitLayout.MetersPerUnit;
            var behind = l.transform.forward * -1f;
            gamePos += new Vector3(behind.x, behind.y, -behind.z) * 3000f;   // a little behind the leader (game units)
            NetTeleport.Respawn(c.CoopStation, gamePos, 1500f);
        }
    }
}
