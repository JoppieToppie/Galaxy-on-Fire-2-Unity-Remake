// SaveGame.cs
// Save games (the original's RecordHandler / GameRecord): one JSON file per slot in Application.persistentDataPath/Saves.
// Slot 0 is the auto-save (texts 486 / 489), written when docking like ModStation::autosave 0xe9eb4 (which skips a game
// with no playing time); slots 1..11 are manual saves (MenuTouchWindow::saveGame 0x14bcf8). The file format is the
// remake's own (the original writes Status field by field in RecordHandler::recordStoreWrite 0xdf760); the preview
// holds what RecordHandler::recordStoreWritePreview 0xe13e0 stores: playing time, credits, station, system, campaign
// mission, rank, difficulty and ship. Saves are only made while docked, so loading one opens the Station scene.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Data
{
    [Serializable]
    public class SaveData
    {
        public const int CurrentVersion = 18;

        public int version = CurrentVersion;
        public string savedAtUtc;
        public float playSeconds;
        public int campaign;
        public float difficulty;
        public int savedGameRules;   // 0 = a save from before the rules were kept; otherwise one plus an older save's rule mask (1 since the names)
        /// <summary>The game's rules by name ("capitalShips,crew", RuleSet), since 2026-12-01; empty in an older save, whose
        /// savedGameRules has them as a number.</summary>
        public string gameRules;
        public bool stackKaamoUpgrades;
        public int kaamoUpgradeLimit;
        public int kaamoVipRule;   // 0 = legacy save, 1 = purchasable, 2 = off
        public int campaignMission;
        public int station, previousStation, ship;
        public long credits;   // remake: 64-bit (Session.Credits); older saves' ints read the same
        /// <summary>Remake: the station the player last docked at (Session.LastDockedStation), -1 = unknown (older saves).</summary>
        public int lastDockedStation = -1;
        /// <summary>#122: Session.KhadorCronusGift, 1 / 0; -1 = a save from before it (then given at step 77 to a player not in
        /// the Cronus: the row was added before the flag existed).</summary>
        public int khadorCronusGift = -1;
        public List<ItemStack> equipment, cargo;
        public bool deathLoaner;
        // Creation-only intent: consumed before the server completes a new pilot identity.
        public bool originStartAsPirate;
        public List<DeathRecovery> deathRecoveries;
        public string lastDeathPenaltyId;
        public string reputationRevision;
        public List<string> factionWarRewardReceipts;
        public List<StationStock> recentStations;
        public List<int> seenItems, visitedStations, attackedStations;
        /// <summary>Remake: stations and systems renamed during play (PlaceNames, /rename).</summary>
        public List<PlaceNames.Entry> placeNames;
        public List<KnownPrice> lowestPrices, highestPrices;
        public bool[] systemVisible;
        /// <summary>Session.SystemShown: "system|1" shown / "system|0" hidden; a mod's system by its key ("mod_id:id"), so it
        /// stays the same system wherever its number lands.</summary>
        public List<string> systemShown;
        public int jumpgatesUsed, kills, pirateKills;
        /// <summary>Session.XpBonus: the XP the Debug pages' level buttons added or took off (0 in older saves).</summary>
        public int xpBonus;
        public int[] standing;
        /// <summary>Session.ModRaceStanding: "mod_id:race|value" (remake mods' races; no save version of its own).</summary>
        public List<string> modRaceStanding;
        /// <summary>modRaceStanding's name before mod races were called so (read when a save has no modRaceStanding).</summary>
        public List<string> factionStanding;
        // version 2: the story
        public bool freePlay;
        public StoryMission storyMission;
        public float storyStepStart;
        public bool storyRadioPending;
        public int freelanceCompleted, storyCounter, voidInvasionSystem = -1, voidInvasionStation = -1, invasionDepartures;
        public List<RacialMissionCount> racialFreelanceCompleted;
        public List<int> unsaleable;
        // version 3: the bar (agents live in recentStations)
        public FreelanceMission freelanceMission;
        public int passengers;
        public bool[] usedMissionTypes;
        public bool informerKilled, informerFailed;
        public List<string> wingmen;
        public List<int> wingmanShips;   // remake mods: a mod crew's ships (Session.WingmanShips)
        public List<int> wingmanRaces;
        public int wingmanRace;
        public float wingmanContractMs;
        public List<int> wingmanContractPrices;
        public int[] wingmanPortrait;
        public string playerIdentityRace, playerIdentityPortrait;
        public int wingmenHired;
        public List<CrewMember> crew;   // remake (SavedGameRules.Crew): Session.CrewMembers
        public int crewLost;
        public List<int> unlockedBlueprints, shipMods;
        public List<BlueprintState> blueprints;
        public List<PendingProduct> pendingProducts;
        public int goodsProduced;
        public int[] medals;
        public int asteroidsDestroyed, oreMined, coresMined, cratesSalvaged, junkDestroyed, battleshipsDestroyed, lastArrivalHullPercent = 100;
        public long highestCredits;
        public List<int> oreTypesMined, coreTypesMined;
        public float capitalLootReadyAt;   // remake: World.CapitalShips' loot cooldown (playing time)
        public int boozeBought, alienRemainsCollected;   // v8
        public List<int> boozeTypes;
        public int agentsTalkedTo, offersDeclined, offersRepeated, acceptedBlindRisk, acceptedBlindMap, containersDelivered, passengersDelivered;
        // version 4: the Kaamo Club
        public int kaamoState;
        public List<ItemStack> kaamoItems;
        public List<StoredShip> kaamoShips;
        // version 5: combat
        public int selectedSecondary = -1, bombsDetonated;
        public bool[] pirateBaseDestroyed;
        public int graveRiserKills;
        public long cloakMs;
        public List<int> hints;
        // version 6: the Valkyrie story (the parked own ship, step 59's target stations)
        public bool hasParkedShip;
        public ParkedShip parkedShip;
        public List<int> storyTargets;
        // version 7: the Supernova story (the Most Wanted boards)
        public List<WantedState> wanted;
        public int[] collectedBounties;
        public int wantedHints;
        public int hiddenBlueprintsFound;
        // remake mods: the mods' Most Wanted criminals by key (Modding.ModWanted) and their bounties per board
        public List<ModWantedSave> modWanted;
        public int[] modBounties;
        // remake option (Settings.WantedRework): the boards' made-up criminals, the kills on them per board, the next number
        public List<HuntedCriminal> huntedCriminals;
        public int[] huntKills;
        public int huntNext;
        // version 9: the elite medals' flags and streaks (Status+0x120 .. +0x148)
        public List<int> eliteFlags;
        public int oreStreak, blindKills;
        public bool lomaTollPaid, lomaTollRefused;
        // version 10: the economy (Session.Economy; older saves played the Android tables)
        public int economy;
        // version 11: the story agents whose offer was taken (Agent+0x74)
        public List<int> storyAgentsAccepted;
        // version 12: the mods that were on and the numbers of their content (Modding.ModSaves)
        public List<Modding.SaveMod> mods;
        public List<Modding.SaveModKey> modKeys;
        // version 13: the event graph quests and bar missions under way, the quests finished (Session.GraphQuests)
        public List<GraphQuestState> graphQuests;
        public List<string> graphQuestsDone;
        public List<string> fixedLootTaken;
        // (remake, no version of its own: older saves have none) the script mods' game.saved tables (Session.ScriptData)
        public List<Modding.SaveScriptData> scriptData;
        public string npcFactionWar;
        // (remake, no version of its own: older saves have none) the repeatable quests finished, "name|playing seconds"
        public List<string> graphQuestRepeats;
        // (remake, no version of its own: older saves have none) the Kaamo Club VIP Card bought (KaamoClub.VipDiscount)
        public bool kaamoVip;
        // version 14: a mod's campaign (Session.ModCampaign, Modding.ModCampaigns)
        public string modCampaign;
        // version 15: a hardcore (permadeath) game and the run it belongs to (Session.Hardcore / RunId)
        public bool hardcore;
        public string runId;
        // version 16: the mods' new-game options on in this game (Session.ModGameOptions, Modding.ModGameOptions)
        public List<string> modGameOptions;
        // version 17 (with the pirate board): the player's builds of the mods' customizable ships (Session.ShipBuilds, Modding.ModShipKits): "key|build"
        public List<string> shipBuilds;
        /// <summary>v17: the Pirate activity board (PirateReports).</summary>
        public List<PirateSighting> pirateSightings;
        public int nextPirateSightingId;
        /// <summary>(remake) the systems with a fleet battle going on (ConflictZones) and the next roll's playing time.</summary>
        public List<ConflictZone> conflicts;
        public float conflictRollAt;
        // version 18: a game without medals (Session.NoMedals; older saves have medals, and a build that knew no version 18
        // would have awarded them)
        public bool noMedals;
        // (remake, no version of its own: older saves have none) the Space Waste tons sorted and the bad-luck counters
        // (Session.WasteTons / WasteDry / WasteSinceRare)
        public int wasteTons, wasteDry, wasteSinceRare;
        // (remake, no version of its own: older saves have none) the station facilities (Session.Facilities, Data.Facilities)
        public List<Facility> facilities;
        public int facilitySlots;   // (remake) the facility slots bought (Session.FacilitySlots; 0 = the starting ones)
        // (remake) the Valkyrie rebuild (Session.ValkyrieStage / ValkyrieReadyAt / ValkyrieDelivered, Data.Valkyrie)
        public int valkyrieStage;
        public float valkyrieReadyAt;
        public int[] valkyrieDelivered;
        public List<ItemStack> valkyrieItems;     // (remake) its own storage (Session.ValkyrieItems / ValkyrieShips)
        public List<StoredShip> valkyrieShips;
        public int lastHome = -1;                 // (remake) Session.LastHome
        public bool valkyrieVip;                  // (remake) the Valkyrie's VIP Card (Session.ValkyrieVip)
        // (remake, no version of its own) the ships bought or built, by reference (Session.ShipsBought: "12", "mod:id")
        public List<string> shipsBought;
        // (remake, no version of its own) the mods' medals earned (Session.ModMedals: "mod_id:id|tier") and the kills by
        // weapon / ship type (Session.KillTally: "with:12|3", "ship:mod:id|1")
        public List<string> modMedals, killTally;
        // (remake, no version of its own) where each item was last for sale (Session.StockSeen: "12|34", "mod:id|7")
        public List<string> stockSeen;
        // (remake, no version of its own) the multiplayer career (Career, docs/notes/multiplayer-progression.md)
        public CareerSave career;
        // (remake, no version of its own) reputation with the bar missions' contacts (Data.Contacts: "id|points")
        public List<string> contactRep;

        [Serializable]
        public class KnownPrice { public int item, price, system; }
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class SaveGame
    {
        public const int SlotCount = 12;
        public const int AutoSaveSlot = 0;

        // Remake (co-op campaign, NetCoop.PrepareHost): the hosting player's session game is its single-player game.
        static bool hostSaves;
        static float hostDifficulty;
        static int hostEconomy;
        static RuleSet hostRules = RuleSet.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => hostSaves = false;

        /// <summary>Remake: the co-op campaign's host (NetCoop) plays a save slot it continued, or a new game, and saves into
        /// the slots like single player while its session runs (the auto-save on docking, the station's Save game), each
        /// save under the game's own difficulty and economy: the session plays Normal, on the game's economy
        /// (NetSession.Economy, CoopCampaign.HostEconomy).</summary>
        public static bool HostSaves => hostSaves && NetSession.Active;

        /// <summary>The co-op host's game from 'from' (null = a new game: Normal, the economy the host picked) saves into the slots.</summary>
        public static void BeginHostSaves(SaveData from, Economy newGame = Economy.Android)
        {
            hostSaves = true;
            hostDifficulty = from != null ? from.difficulty : Session.DifficultyNormal;
            hostEconomy = (int)CoopCampaign.HostEconomy(from, newGame);
            hostRules = from != null ? ReadCampaignRules(from).Rules : RuleSet.Empty;
        }

        public static void EndHostSaves() => hostSaves = false;

        static string Dir => Path.Combine(GoF2Remake.GamePaths.Data, "Saves");
        static string PathOf(int slot) => Path.Combine(Dir, $"slot_{slot:00}.json");
        /// <summary>The folder of the slot files (SaveTransfer).</summary>
        public static string Folder => Dir;
        /// <summary>A slot's file (SaveTransfer).</summary>
        public static string SlotPath(int slot) => PathOf(slot);

        public static bool Exists(int slot) => File.Exists(PathOf(slot));

        /// <summary>The slot's contents without loading it (null = empty or unreadable).</summary>
        public static SaveData Preview(int slot)
        {
            try { return Exists(slot) ? JsonUtility.FromJson<SaveData>(File.ReadAllText(PathOf(slot))) : null; }
            catch (Exception e) { Debug.LogWarning($"SaveGame: slot {slot} unreadable: {e.Message}"); return null; }
        }

        public struct CampaignRules
        {
            public float Difficulty;
            public RuleSet Rules;
            public int UpgradeLimit;
            public bool StackUpgrades;
            public bool VipAvailable;
        }

        /// <summary>The game rules a save keeps (an older save: the player's old options); a co-op host's session rules.</summary>
        public static CampaignRules ReadCampaignRules(SaveData save)
        {
            bool legacyKaamo = save.kaamoVipRule == 0 && save.kaamoUpgradeLimit == 0;
            bool stackUpgrades = legacyKaamo ? Settings.LegacyKaamoStacking : save.stackKaamoUpgrades;
            return new CampaignRules
            {
                Difficulty = save.difficulty,
                Rules = RulesOf(save),
                StackUpgrades = stackUpgrades,
                UpgradeLimit = legacyKaamo ? (stackUpgrades ? Settings.LegacyKaamoLimit : 1)
                    : Mathf.Clamp(save.kaamoUpgradeLimit, 0, SessionRules.MaxKaamoLevel),
                VipAvailable = legacyKaamo ? save.kaamoVip || Settings.LegacyKaamoCardAvailable : save.kaamoVipRule == 1,
            };
        }

        /// <summary>A save's rules: by name, else an older save's number (savedGameRules - 1), else (savedGameRules 0, from before
        /// saves kept them) the player's old options.</summary>
        static RuleSet RulesOf(SaveData save)
        {
            // Before campaign rules were stored in a save, blueprint autocomplete was part of the
            // old game experience and could not be disabled per save. Do not let the current
            // profile's newer toggle rewrite that history when an old slot is opened.
            var rules = save.savedGameRules == 0 ? Settings.LegacySaveRules() | SavedGameRules.BlueprintAutocomplete
                : !string.IsNullOrEmpty(save.gameRules) ? SavedGameRules.Renamed(RuleSet.Parse(save.gameRules))
                : SavedGameRules.FromLegacyMask(save.savedGameRules - 1);
            return Settings.CaptureCampaignOptions(rules);
        }

        public static bool TryReadCampaignRules(int slot, out string snapshot, out CampaignRules rules)
        {
            snapshot = null;
            rules = default;
            if (slot < 0 || slot >= SlotCount || NetSession.SessionGame) return false;
            try
            {
                snapshot = File.ReadAllText(PathOf(slot));
                if (!TryParse(snapshot, Database.Load(), out var save, out _)) return false;
                rules = ReadCampaignRules(save);
                return true;
            }
            catch (Exception e) { Debug.LogWarning($"SaveGame: cannot read slot {slot}: {e.Message}"); return false; }
        }

        /// <summary>Patch the local slot while retaining purchase history and unrecognized save fields.</summary>
        public static bool TryWriteCampaignRules(int slot, string snapshot, CampaignRules rules)
        {
            if (snapshot == null || !TryReadCampaignRules(slot, out var current, out var before) || current != snapshot
                || (rules.Difficulty != Session.DifficultyEasy && rules.Difficulty != Session.DifficultyNormal
                    && rules.Difficulty != Session.DifficultyHard && rules.Difficulty != Session.DifficultyExtreme)
                || rules.UpgradeLimit < 0 || rules.UpgradeLimit > SessionRules.MaxKaamoLevel) return false;

            var editable = SavedGameRules.RemakeContent | SavedGameRules.NoPirateOutposts | SavedGameRules.NoPirateActivityBoard
                         | SavedGameRules.NoLargeEvents | SavedGameRules.BlueprintAutocomplete | SavedGameRules.CloakBay | Settings.CampaignOptionTags;
            string path = PathOf(slot);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using var reader = new JsonTextReader(new StringReader(snapshot)) { DateParseHandling = DateParseHandling.None };
                var json = JObject.Load(reader);
                json["savedAtUtc"] = DateTime.UtcNow.ToString("o");
                json["difficulty"] = rules.Difficulty;
                json["savedGameRules"] = 1;
                var edited = Settings.CaptureCampaignOptions(rules.Rules, before.Rules);
                json["gameRules"] = ((before.Rules - editable) | (edited & editable)).ToString();
                json["kaamoUpgradeLimit"] = rules.UpgradeLimit;
                json["stackKaamoUpgrades"] = rules.UpgradeLimit == before.UpgradeLimit ? before.StackUpgrades : rules.UpgradeLimit > 1;
                json["kaamoVipRule"] = rules.UpgradeLimit > 0 && rules.VipAvailable ? 1 : 2;
                File.WriteAllText(temporary, json.ToString());
                if (File.ReadAllText(path) != snapshot) return false;
                File.Replace(temporary, path, path + ".rules.bak");
            }
            catch (Exception e) { Debug.LogWarning($"SaveGame: cannot update slot {slot}: {e.Message}"); return false; }
            finally
            {
                try { File.Delete(temporary); }
                catch (IOException e) { Debug.LogWarning($"SaveGame: cannot remove temporary file for slot {slot}: {e.Message}"); }
                catch (UnauthorizedAccessException e) { Debug.LogWarning($"SaveGame: cannot remove temporary file for slot {slot}: {e.Message}"); }
            }
            SaveFolder.AfterLocalChange();
            return true;
        }

        /// <summary>The most recently written slot (the main menu's Resume), -1 = none.</summary>
        public static int MostRecentSlot()
        {
            int best = -1; DateTime newest = DateTime.MinValue;
            for (int i = 0; i < SlotCount; i++)
            {
                if (!Exists(i)) continue;
                var t = File.GetLastWriteTimeUtc(PathOf(i));
                if (t > newest) { newest = t; best = i; }
            }
            return best;
        }

        public static bool Save(int slot) => Save(slot, null);

        /// <summary>Save the current live progress at a valid respawn station without changing the dying orbit or its scene.</summary>
        public static bool SaveProtectedDeath(int station) => Save(AutoSaveSlot, station);

        static bool Save(int slot, int? protectedRespawn)
        {
            // Multiplayer: a session is a separate free-play game; it never overwrites the single-player saves (also not
            // after its connection went, while its game is still loaded); the co-op campaign's host saves its own (HostSaves).
            if (NetSession.SessionGame && !HostSaves) return false;
            if (Modding.ModManager.BuilderOpen) return false;   // the Mod Builder's throwaway game
            if (SupernovaChallenge.Active) return false;   // the Supernova Challenge's throwaway game (it never docks)
            if (Benchmark.Active) return false;   // the benchmark's throwaway game
            if (Session.MissionSelectGame) return false;   // #308: the Debug mission select's test game
            // Hardcore: only the auto-save (no slot to go back to after a death).
            if (Session.Hardcore && slot != AutoSaveSlot) return false;
            var s = Capture();
            if (protectedRespawn.HasValue)
            {
                s.previousStation = s.station;
                s.station = s.lastDockedStation = protectedRespawn.Value;
                s.lastArrivalHullPercent = 100;
            }
            if (HostSaves) { s.difficulty = hostDifficulty; s.economy = hostEconomy; s.savedGameRules = 1; s.gameRules = hostRules.ToString(); }   // the game's own, not the session's
            Modding.ModSaves.Record(s, Database.Shared);   // Record only reads prices
            try
            {
                Directory.CreateDirectory(Dir);
                if (slot == AutoSaveSlot) { KeepReplacedAutoSave(s); KeepAutoSaveHistory(); }
                string tmp = PathOf(slot) + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(s, true));
                // Replace in one filesystem operation: deleting first left the slot absent if the game stopped
                // between the delete and rename. The temporary file is in the same directory/volume.
                File.Move(tmp, PathOf(slot), true);
                SaveFolder.AfterLocalChange();   // remake: the chosen save folder catches up (a no-op without one)
                return true;
            }
            catch (Exception e) { Debug.LogError($"SaveGame: saving slot {slot} failed: {e.Message}"); return false; }
        }

        /// <summary>Remake (#240): the auto-save about to be written over by another game (a new game, another run) or by an
        /// earlier point of the same one (an older manual save loaded, then docked or a story step) is copied to
        /// Saves/Deleted first, like a deleted slot, so hours of play lost that way can still be put back by hand.</summary>
        static void KeepReplacedAutoSave(SaveData next)
        {
            var prev = Preview(AutoSaveSlot);
            if (prev == null) return;
            bool otherRun = !string.IsNullOrEmpty(prev.runId) && prev.runId != (next.runId ?? "");
            if (!otherRun && prev.playSeconds <= next.playSeconds + 1f) return;   // the same game, carried on: nothing lost
            try
            {
                string to = BinPath(AutoSaveSlot);
                File.Copy(PathOf(AutoSaveSlot), to, true);
                File.SetLastWriteTimeUtc(to, DateTime.UtcNow);
                PruneBin();
                Debug.Log($"SaveGame: the auto-save it replaces ({prev.playSeconds / 3600f:0.0} h played) kept as {to}");
            }
            catch (Exception e) { Debug.LogWarning($"SaveGame: couldn't keep the replaced auto-save: {e.Message}"); }
        }

        /// <summary>Remake (players' request, 2026-12-01: saves lost to a crash while writing): Saves/Autosaves keeps the last
        /// AutoSaveHistoryCount auto-saves before slot 0 is written over; the Load list shows them under the slots. Not for a
        /// Hardcore game (no going back after a death).</summary>
        public const int AutoSaveHistoryCount = 5;
        static string HistoryDir => Path.Combine(Dir, "Autosaves");

        static void KeepAutoSaveHistory()
        {
            int count = Modding.ModContent.RemakeFeatureValue("autosaveHistoryCount", AutoSaveHistoryCount);
            if (count == 0) return;
            var prev = Preview(AutoSaveSlot);
            if (prev == null || prev.hardcore) return;
            try
            {
                Directory.CreateDirectory(HistoryDir);
                var stamp = DateTime.Now;
                stamp = stamp.AddTicks(-(stamp.Ticks % TimeSpan.TicksPerMillisecond));   // filename precision
                var history = AutoSaveHistory();
                // Several saves can land in one millisecond (or the wall clock can go backwards). Keep both the
                // existing filename format and strictly increasing order, without overwriting an older backup.
                if (history.Length > 0 && DateTime.TryParseExact(Path.GetFileNameWithoutExtension(history[0]).Substring("autosave_".Length),
                    "yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var latest) && latest >= stamp)
                    stamp = latest.AddMilliseconds(1);
                string to = Path.Combine(HistoryDir, "autosave_" + stamp.ToString("yyyyMMdd-HHmmss-fff",
                    System.Globalization.CultureInfo.InvariantCulture) + ".json");
                File.Copy(PathOf(AutoSaveSlot), to, false);
                File.SetLastWriteTime(to, DateTime.Now);   // the Load list's time
                var all = AutoSaveHistory();
                for (int i = count; i < all.Length; i++) File.Delete(all[i]);
            }
            catch (Exception e) { Debug.LogWarning($"SaveGame: couldn't keep the auto-save history: {e.Message}"); }
        }

        /// <summary>The kept older auto-saves' files, newest first.</summary>
        public static string[] AutoSaveHistory()
        {
            if (!Directory.Exists(HistoryDir)) return Array.Empty<string>();
            var files = Directory.GetFiles(HistoryDir, "autosave_*.json");
            Array.Sort(files, (a, b) => string.CompareOrdinal(b, a));   // the names' time stamps, newest first
            return files;
        }

        /// <summary>A save file's contents (an older auto-save), null = unreadable.</summary>
        public static SaveData PreviewFile(string path)
        {
            try { return JsonUtility.FromJson<SaveData>(File.ReadAllText(path)); }
            catch (Exception e) { Debug.LogWarning($"SaveGame: {path} unreadable: {e.Message}"); return null; }
        }

        static string BinPath(int slot)
        {
            string bin = Path.Combine(Dir, "Deleted");
            Directory.CreateDirectory(bin);
            return Path.Combine(bin, $"slot_{slot:00}_{DateTime.Now:yyyyMMdd-HHmmss}.json");
        }

        /// <summary>Saves/Deleted keeps its newest 20 files.</summary>
        static void PruneBin()
        {
            var old = new DirectoryInfo(Path.Combine(Dir, "Deleted")).GetFiles("slot_*.json");
            Array.Sort(old, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
            for (int i = 20; i < old.Length; i++) old[i].Delete();
        }

        /// <summary>Remake (hardcore): deletes every slot of the run 'runId' (the death of a hardcore game); the slots deleted.</summary>
        public static int DeleteRun(string runId)
        {
            if (string.IsNullOrEmpty(runId)) return 0;
            SaveFolder.MarkDead(runId);
            int deleted = 0;
            for (int i = 0; i < SlotCount; i++)
            {
                var s = Preview(i);
                if (s == null || s.runId != runId) continue;
                try { File.Delete(PathOf(i)); deleted++; }
                catch (Exception e) { Debug.LogWarning($"SaveGame: couldn't delete slot {i}: {e.Message}"); }
            }
            Debug.Log($"SaveGame: hardcore death, {deleted} save(s) of the run deleted");
            SaveFolder.AfterLocalChange();   // gone from the save folder too
            return deleted;
        }

        /// <summary>Remake (players' suggestion): the menus' hold-to-delete (SaveSlotRow). The file is moved to Saves/Deleted
        /// (a time-stamped copy, the newest 20 kept) rather than destroyed, so a slip can still be undone by hand.</summary>
        public static bool Delete(int slot)
        {
            if (!Exists(slot)) return false;
            try
            {
                string to = BinPath(slot);
                if (File.Exists(to)) File.Delete(to);
                File.Move(PathOf(slot), to);
                // The slot is gone even if the archive cannot be maintained.
                try
                {
                    File.SetLastWriteTimeUtc(to, DateTime.UtcNow);
                    PruneBin();
                }
                catch (Exception e) { Debug.LogWarning($"SaveGame: slot {slot} archived, cleanup failed: {e.Message}"); }
                Debug.Log($"SaveGame: slot {slot} deleted (moved to {to})");
                SaveFolder.AfterLocalChange();
                return true;
            }
            catch (Exception e) { Debug.LogWarning($"SaveGame: couldn't delete slot {slot}: {e.Message}"); return false; }
        }

        /// <summary>ModStation::autosave: slot 0, not for a game without playing time.</summary>
        public static void AutoSave()
        {
            // Multiplayer: a server that keeps profiles gets the docked game instead (NetProfileClient; a no-op without);
            // the co-op campaign's host saves slot 0 as in single player.
            if (NetSession.SessionGame && !HostSaves) { GameHooks.ProfileUpload?.Invoke(); return; }
            if (Session.PlaySeconds <= 0f || Modding.ModManager.BuilderOpen || SupernovaChallenge.Active || Benchmark.Active) return;
            Save(AutoSaveSlot);
        }

        public static bool Load(int slot) => Load(Preview(slot));

        /// <summary>An older auto-save (AutoSaveHistory); it is played on from slot 0 at the next docking.</summary>
        public static bool LoadFile(string path) => Load(PreviewFile(path));

        static bool Load(SaveData s)
        {
            if (NetSession.Active) return false;   // multiplayer: no single-player save into the session
            if (s == null) return false;
            var db = Database.Shared;   // Apply the current mod revision before remapping saved stations.
            Modding.ModSaves.Fix(s);   // modded items moved to their numbers now, or removed and refunded (mods turned off)
            DropUnknownItems(s, db);
            Apply(s);
            Modding.ModScripts.RestoreSaved(true);   // the script mods' game.saved is this save's; "gameLoaded"
            Session.ArrivedByLoad = true;   // ModStation::setGameLoaded: the station asks no docking fine
            return true;
        }

        /// <summary>Remake: what is left of item numbers the item table doesn't have (after ModSaves.Fix: no mod accounts
        /// for them) goes, with a warning each: the hold, the equipment, the shop memory, the Kaamo Club, the parked ship,
        /// blueprints and the production queue. Crash reports (2026-10-10 / 12, Android and Windows) had the hangar throw on
        /// such an item at every trade; its source isn't known yet (Shop.AddToCargo now refuses one and logs the caller).</summary>
        static void DropUnknownItems(SaveData s, Database db)
        {
            bool Known(int item) => db.Item(item) != null;
            int Drop(List<ItemStack> list, string where)
            {
                if (list == null) return 0;
                int n = list.RemoveAll(st => st == null || !Known(st.item) && Warn(st.item, st.amount, where));
                return n;
            }
            bool Warn(int item, int amount, string where)
            {
                Debug.LogWarning($"SaveGame: {amount} of item {item} in the {where} isn't in the item table of {db.Items.Count}: dropped");
                return true;
            }
            if (Drop(s.equipment, "equipment") > 0) s.selectedSecondary = -1;
            Drop(s.cargo, "hold");
            Drop(s.kaamoItems, "Kaamo Club storage");
            if (s.kaamoShips != null) foreach (var k in s.kaamoShips) if (k != null) Drop(k.equipment, "Kaamo Club ship's equipment");
            Drop(s.valkyrieItems, "Valkyrie storage");
            if (s.valkyrieShips != null) foreach (var k in s.valkyrieShips) if (k != null) Drop(k.equipment, "Valkyrie ship's equipment");
            if (s.crew != null) foreach (var c in s.crew) if (c != null) { Drop(c.equipment, "crew ship's equipment"); Drop(c.cargo, "crew ship's hold"); }
            if (s.parkedShip != null) { Drop(s.parkedShip.equipment, "parked ship's equipment"); Drop(s.parkedShip.cargo, "parked ship's hold"); }
            if (s.recentStations != null)
                foreach (var rs in s.recentStations)
                {
                    if (rs == null) continue;
                    Drop(rs.items, $"shop memory of station {rs.station}");
                    rs.agents?.RemoveAll(ag => ag != null && ag.sellItem != -1 && !Known(ag.sellItem) && Warn(ag.sellItem, 0, "bar's offers"));
                }
            s.blueprints?.RemoveAll(bp => bp == null || !Known(bp.item) && Warn(bp.item, 0, "blueprints"));
            s.pendingProducts?.RemoveAll(pp => pp == null || !Known(pp.item) && Warn(pp.item, pp.quantity, "production queue"));
        }

        /// <summary>Remake (UI.IssueReport): the running game as a save file's text, written nowhere: an issue report carries it,
        /// so the reported game can be loaded (as a slot_NN.json in the Saves folder).</summary>
        public static string SnapshotJson()
        {
            var s = Capture();
            Modding.ModSaves.Record(s, Database.Shared);
            return JsonUtility.ToJson(s, true);
        }

        /// <summary>Multiplayer (NetProfileClient): the game as a server profile: a save without the shop memory (the session's
        /// stock is the host's, NetStock; the bar visitors come again), compact.</summary>
        public static string ProfileJson()
        {
            var s = Capture();
            s.recentStations = null;
            return JsonUtility.ToJson(s, false);
        }

        /// <summary>Multiplayer: a server profile into the session's game (already checked by TryParse), under the session's
        /// rules (NetGame.PrepareSession: free play on Normal, the session's economy: NetSession.Economy, Android but in a
        /// co-op campaign; a profile saved under the other economy keeps its items, credits and blueprints). A squad mission,
        /// its Courier containers and passengers don't outlive the session they belonged to; the game starts docked where the profile was (an orbit
        /// that isn't a station: Var Hastra).</summary>
        public static void ApplyProfile(SaveData s)
        {
            Apply(s);
            Modding.ModScripts.RestoreSaved(true);
            Session.Difficulty = Session.DifficultyNormal;
            Session.GameRules = SavedGameRules.None;
            Session.Economy = NetSession.Economy;
            // The session's world, whatever index the profile was saved with; a co-op campaign's is the story's own (its
            // guests follow the leader's step, CoopCampaign).
            if (CoopCampaign.Active) CoopCampaign.AfterProfile(NetSession.Db);
            else Session.UseCompletedWorld();
            Session.FreelanceMission = new FreelanceMission();
            Session.Passengers = 0;
            Session.Cargo.RemoveAll(c => c.item == Freelance.SecureContainer);   // a Courier's containers (unsaleable)
            // The game starts docked where the pilot last docked: a profile uploaded in flight names the orbit they were in,
            // and signing out there and in again would dock them on the spot (out of a fight, without the trip back).
            int stations = NetSession.Db.Stations.Count;
            if (Session.LastDockedStation >= 0 && Session.LastDockedStation < stations) Session.StationIndex = Session.LastDockedStation;
            if (Session.StationIndex < 0 || Session.StationIndex >= stations)
                Session.StationIndex = NetSession.StartStation;
            Session.ProgrammedStation = -1;
            Session.LaunchedFromStation = false;
            Session.DockedFromSpace = false;
        }

        /// <summary>The game now; with a crew ship being edited in the hangar (Crew.Editing) the player's own ship is saved.</summary>
        static SaveData Capture()
        {
            SaveData d = null;
            Crew.WithPlayerShip(() => d = CaptureNow());
            return d;
        }

        static SaveData CaptureNow()
        {
            GameHooks.BeforeSave?.Invoke();
            Modding.ModScripts.CaptureSaved();   // the script mods' game.saved tables into Session.ScriptData
            static List<SaveData.KnownPrice> Prices(Dictionary<int, (int price, int system)> d)
            {
                var l = new List<SaveData.KnownPrice>();
                foreach (var kv in d) l.Add(new SaveData.KnownPrice { item = kv.Key, price = kv.Value.price, system = kv.Value.system });
                return l;
            }
            return new SaveData
            {
                savedAtUtc = DateTime.UtcNow.ToString("o"),
                playSeconds = Session.PlaySeconds,
                campaign = (int)Session.Campaign,
                difficulty = Session.Difficulty,
                savedGameRules = 1,
                gameRules = Settings.CaptureCampaignOptions(Session.GameRules).ToString(),
                stackKaamoUpgrades = Session.StackKaamoUpgrades,
                kaamoUpgradeLimit = Session.KaamoUpgradeLimit,
                kaamoVipRule = Settings.KaamoVipMode == Settings.KaamoVipCard ? 1 : 2,
                economy = (int)Session.Economy,
                storyAgentsAccepted = new List<int>(Session.StoryAgentsAccepted),
                graphQuests = new List<GraphQuestState>(Session.GraphQuests),
                graphQuestsDone = new List<string>(Session.GraphQuestsDone),
                fixedLootTaken = new List<string>(Session.FixedLootTaken),
                npcFactionWar = Session.NpcFactionWarJson,
                scriptData = Session.ScriptData.Select(kv => new Modding.SaveScriptData { id = kv.Key, json = kv.Value }).ToList(),
                graphQuestRepeats = Session.GraphQuestRepeats.Select(kv => kv.Key + "|" + kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList(),
                modCampaign = Session.ModCampaign ?? "",
                hardcore = Session.Hardcore,
                noMedals = Session.NoMedals,
                runId = Session.RunId ?? "",
                modGameOptions = new List<string>(Session.ModGameOptions),
                shipBuilds = Session.ShipBuilds.Select(kv => kv.Key + "|" + kv.Value).ToList(),
                pirateSightings = new List<PirateSighting>(Session.PirateSightings), nextPirateSightingId = Session.NextPirateSightingId,
                conflicts = new List<ConflictZone>(Session.Conflicts), conflictRollAt = Session.ConflictRollAt,
                wasteTons = Session.WasteTons, wasteDry = Session.WasteDry, wasteSinceRare = Session.WasteSinceRare,
                facilities = new List<Facility>(Session.Facilities), facilitySlots = Session.FacilitySlots,
                valkyrieStage = Session.ValkyrieStage, valkyrieReadyAt = Session.ValkyrieReadyAt, valkyrieDelivered = (int[])Session.ValkyrieDelivered.Clone(),
                valkyrieItems = Session.ValkyrieItems, valkyrieShips = Session.ValkyrieShips, lastHome = Session.LastHome, valkyrieVip = Session.ValkyrieVip,
                shipsBought = new List<string>(Session.ShipsBought),
                modMedals = Session.ModMedals.Select(kv => kv.Key + "|" + kv.Value).ToList(),
                stockSeen = Session.StockSeen.Select(kv => kv.Key + "|" + kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList(),
                killTally = Session.KillTally.Select(kv => kv.Key + "|" + kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList(),
                campaignMission = Session.CampaignMission,
                station = Session.StationIndex,
                previousStation = Session.PreviousStationIndex,
                lastDockedStation = Session.LastDockedStation,
                khadorCronusGift = Session.KhadorCronusGift ? 1 : 0,
                ship = Session.ShipIndex,
                deathLoaner = Session.DeathLoaner,
                lastDeathPenaltyId = Session.LastDeathPenaltyId,
                reputationRevision = Session.ReputationRevision,
                factionWarRewardReceipts = new List<string>(Session.FactionWarRewardReceipts),
                deathRecoveries = new List<DeathRecovery>(Session.DeathRecoveries),
                credits = Session.Credits,
                equipment = Session.Equipment.ConvertAll(e => e.Clone()),
                cargo = Session.Cargo.ConvertAll(e => e.Clone()),
                recentStations = Session.RecentStations,
                seenItems = new List<int>(Session.SeenItems),
                visitedStations = new List<int>(Session.VisitedStations),
                placeNames = PlaceNames.Save(),
                attackedStations = new List<int>(Session.AttackedStations),
                lowestPrices = Prices(Session.LowestKnownPrice),
                highestPrices = Prices(Session.HighestKnownPrice),
                systemVisible = Session.SystemVisible,
                systemShown = Session.SystemShown.Select(kv => (Modding.ModWorld.SystemKey(kv.Key) ?? kv.Key.ToString(System.Globalization.CultureInfo.InvariantCulture))
                                                                + "|" + (kv.Value ? "1" : "0")).ToList(),
                jumpgatesUsed = Session.JumpgatesUsed,
                kills = Session.Kills,
                xpBonus = Session.XpBonus,
                pirateKills = Session.PirateKills,
                standing = (int[])Session.Standing.Clone(),
                modRaceStanding = Session.ModRaceStanding.Select(kv => kv.Key + "|" + kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList(),
                freePlay = Session.FreePlay,
                storyMission = Session.StoryMission,
                storyStepStart = Session.StoryStepStart,
                storyRadioPending = Session.StoryRadioPending,
                freelanceCompleted = Session.FreelanceCompleted,
                racialFreelanceCompleted = new List<RacialMissionCount>(Session.RacialFreelanceCompleted),
                storyCounter = Session.StoryCounter,
                voidInvasionSystem = Session.VoidInvasionSystem,
                voidInvasionStation = Session.VoidInvasionStation,
                invasionDepartures = Session.InvasionDepartures,
                unsaleable = new List<int>(Session.Unsaleable),
                freelanceMission = Session.FreelanceMission,
                passengers = Session.Passengers,
                usedMissionTypes = Session.UsedMissionTypes,
                informerKilled = Session.InformerKilled,
                wingmen = Session.Wingmen, wingmanShips = Session.WingmanShips, wingmanRaces = Session.WingmanRaces, wingmanRace = Session.WingmanRace, wingmanContractMs = Session.WingmanContractMs, wingmanContractPrices = Session.WingmanContractPrices,
                wingmanPortrait = Session.WingmanPortrait, wingmenHired = Session.WingmenHired,
                playerIdentityRace = Session.PlayerIdentityRace, playerIdentityPortrait = Session.PlayerIdentityPortrait,
                crew = Session.CrewMembers, crewLost = Session.CrewLost, career = Career.State, contactRep = Contacts.Save(),
                unlockedBlueprints = new List<int>(Session.UnlockedBlueprints), shipMods = Session.ShipMods,
                blueprints = Session.Blueprints, pendingProducts = Session.PendingProducts, goodsProduced = Session.GoodsProduced,
                medals = Session.Medals, asteroidsDestroyed = Session.AsteroidsDestroyed, oreMined = Session.OreMined, coresMined = Session.CoresMined,
                cratesSalvaged = Session.CratesSalvaged, junkDestroyed = Session.JunkDestroyed, battleshipsDestroyed = Session.BattleshipsDestroyed,
                highestCredits = Session.HighestCredits, lastArrivalHullPercent = Session.LastArrivalHullPercent, capitalLootReadyAt = Session.CapitalLootReadyAt,
                oreTypesMined = new List<int>(Session.OreTypesMined), coreTypesMined = new List<int>(Session.CoreTypesMined),
                boozeBought = Session.BoozeBought, alienRemainsCollected = Session.AlienRemainsCollected, boozeTypes = new List<int>(Session.BoozeTypes),
                informerFailed = Session.InformerFailed,
                agentsTalkedTo = Session.AgentsTalkedTo, offersDeclined = Session.OffersDeclined, offersRepeated = Session.OffersRepeated,
                acceptedBlindRisk = Session.AcceptedBlindRisk, acceptedBlindMap = Session.AcceptedBlindMap,
                containersDelivered = Session.ContainersDelivered, passengersDelivered = Session.PassengersDelivered,
                kaamoState = Session.KaamoState, kaamoItems = Session.KaamoItems, kaamoShips = Session.KaamoShips, kaamoVip = Session.KaamoVip,
                selectedSecondary = Session.SelectedSecondary, bombsDetonated = Session.BombsDetonated,
                pirateBaseDestroyed = Session.PirateBaseDestroyed, hints = new List<int>(Session.Hints),
                graveRiserKills = Session.GraveRiserKills, cloakMs = Session.CloakMs,
                hasParkedShip = Session.ParkedShip != null, parkedShip = Session.ParkedShip, storyTargets = new List<int>(Session.StoryTargets),
                wanted = new List<WantedState>(Session.Wanted), collectedBounties = (int[])Session.CollectedBounties.Clone(),
                wantedHints = Session.WantedHints, hiddenBlueprintsFound = Session.HiddenBlueprintsFound,
                modWanted = ModWantedSave.From(Session.ModWanted), modBounties = (int[])Session.ModBounties.Clone(),
                huntedCriminals = new List<HuntedCriminal>(Session.HuntedCriminals), huntKills = (int[])Session.HuntKills.Clone(), huntNext = Session.HuntNext,
                eliteFlags = new List<int>(Session.EliteFlags), oreStreak = Session.OreStreak, blindKills = Session.BlindKills,
                lomaTollPaid = Session.LomaTollPaid, lomaTollRefused = Session.LomaTollRefused,
            };
        }

        /// <summary>A save file's text from outside (SaveTransfer's import): parsed and checked so loading it can't break the
        /// game: a version this build knows, and every station, ship, item and system it names in the game's tables
        /// (an index out of range would throw wherever the game looks it up). 'problem' says what is wrong (English).</summary>
        public static bool TryParse(string json, Database db, out SaveData save, out string problem)
        {
            save = null;
            if (string.IsNullOrWhiteSpace(json) || json.TrimStart()[0] != '{') { problem = "not a save"; return false; }
            // JsonUtility keeps the field defaults (version = CurrentVersion) for what the text lacks: "{}" isn't a save.
            if (!json.Contains("\"version\"") || !json.Contains("\"ship\"") || !json.Contains("\"station\""))
            {
                problem = "not a save (fields missing)"; return false;
            }
            try { save = JsonUtility.FromJson<SaveData>(json); }
            catch (Exception e) { problem = "unreadable (" + e.Message + ")"; return false; }
            if (save == null) { problem = "unreadable"; return false; }
            try { problem = Check(save, db); }
            catch (Exception e) { problem = "unreadable (" + e.Message + ")"; }
            if (problem != null) { save = null; return false; }
            return true;
        }

        static string Check(SaveData s, Database db)
        {
            int stations = db.Stations.Count, ships = db.Ships.Count, items = db.Items.Count, systems = db.Systems.Count;
            bool Station(int i) => i >= 0 && i < stations || Modding.ModSaves.NamesStation(s, i);   // a mod's station: put right on loading
            bool StationOrNone(int i) => i == -1 || Station(i);
            bool Ship(int i) => i >= 0 && i < ships || Modding.ModSaves.NamesShip(s, i);   // a mod's ship: put right on loading
            bool Item(int i) => i >= 0 && i < items || Modding.ModSaves.Names(s, i);   // a modded item: put right on loading
            bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
            string Stacks(List<ItemStack> l, string what)
            {
                if (l == null) return null;
                foreach (var st in l)
                    if (st == null || !Item(st.item) || st.amount < 0) return $"an unknown item or a negative amount in the {what}";
                return null;
            }

            if (s.version < 1) return "not a save (no version)";
            if (s.version > SaveData.CurrentVersion) return "saved by a newer version of the game; update it first";
            if (s.campaign < 0 || s.campaign > (int)Campaign.Supernova) return "an unknown campaign";
            if (s.version >= 10 && s.economy != (int)Economy.Android && s.economy != (int)Economy.Default) return "an unknown economy";
            if (!Finite(s.playSeconds) || s.playSeconds < 0f) return "a broken playing time";
            if (!Finite(s.difficulty) || s.difficulty < 0f || s.difficulty > 2f) return "an unknown difficulty";
            if (!Finite(s.storyStepStart) || !Finite(s.wingmanContractMs)) return "a broken timer";
            if (s.campaignMission < 0 || s.campaignMission > Story.LastIndex) return "an unknown story mission";
            if (!Station(s.station) && s.station != Session.VoidOrbit) return "an unknown station";
            if (!StationOrNone(s.previousStation)) return "an unknown previous station";   // -1: none (also Session.VoidOrbit)
            if (s.lastDockedStation != -1 && !Station(s.lastDockedStation)) return "an unknown last docked station";
            if (!Ship(s.ship)) return "an unknown ship";
            if (s.credits < 0) return "negative credits";
            if (Stacks(s.equipment, "equipment") is string e1) return e1;
            if (Stacks(s.cargo, "cargo") is string e2) return e2;
            if (Stacks(s.kaamoItems, "Kaamo Club storage") is string e3) return e3;
            if (Stacks(s.valkyrieItems, "Valkyrie storage") is string ev) return ev;
            if (s.valkyrieShips != null && s.valkyrieShips.Exists(k => k == null || !Ship(k.ship) || Stacks(k.equipment, "Valkyrie ships' equipment") != null))
                return "an unknown ship in the Valkyrie";
            if (s.lastHome != -1 && s.lastHome != KaamoClub.Station && s.lastHome != Valkyrie.Station) return "an unknown home station";
            if (s.recentStations != null)
                foreach (var rs in s.recentStations)
                {
                    if (rs == null || !Station(rs.station)) return "an unknown station in the shop memory";
                    if (Stacks(rs.items, "shop memory") is string e4) return e4;
                    if (rs.ships != null && rs.ships.Exists(x => !Ship(x))) return "an unknown ship in the shop memory";
                    if (rs.shipMods != null && rs.shipMods.Exists(m => m == null || !Ship(m.ship))) return "an unknown modded ship in the shop memory";
                    if (rs.agents != null)
                        foreach (var a in rs.agents)
                            if (a == null || !StationOrNone(a.station) || a.sellItem != -1 && !Item(a.sellItem) || a.sellShip != -1 && !Ship(a.sellShip)
                                || a.sellSystem < -1 || a.sellSystem >= systems)
                                return "a broken bar visitor";
                }
            if (s.kaamoShips != null && s.kaamoShips.Exists(k => k == null || !Ship(k.ship))) return "an unknown ship in the Kaamo Club";
            if (s.crew != null && s.crew.Count > 48) return "too many crew pilots";
            if (s.crew != null)
                foreach (var c in s.crew)
                {
                    if (c == null) continue;
                    if (c.ship >= 0 && !Ship(c.ship)) return "an unknown crew ship";
                    if (!Finite(c.xp) || !Finite(c.paidMs) || !Finite(c.graceMs) || !Finite(c.flownMs)) return "a broken crew timer";
                    if (Stacks(c.equipment, "crew ship") is string ec) return ec;
                    if (Stacks(c.cargo, "crew ship's hold") is string eh) return eh;
                }
            if (s.kaamoShips != null)
                foreach (var k in s.kaamoShips)
                    if (Stacks(k.equipment, "Kaamo Club ships' equipment") is string e5) return e5;
            if (s.version >= 6 && s.hasParkedShip)
            {
                if (s.parkedShip == null || !Ship(s.parkedShip.ship)) return "an unknown parked ship";
                if (Stacks(s.parkedShip.equipment, "parked ship") is string e5) return e5;
                if (Stacks(s.parkedShip.cargo, "parked ship") is string e6) return e6;
            }
            if (s.storyMission != null && !StationOrNone(s.storyMission.station)) return "an unknown station in the story mission";
            if (s.freelanceMission != null && !StationOrNone(s.freelanceMission.clientStation)) return "an unknown station in the bar mission";
            if (s.wanted != null && s.wanted.Exists(w => w == null || !StationOrNone(w.current) || !StationOrNone(w.travelsTo) || !StationOrNone(w.lastSeen)))
                return "an unknown station on the Most Wanted board";
            // -1 none yet, -10 the game won (Story.OnDepart: nothing is attacked any more; #117 refused every finished game).
            if (s.voidInvasionStation != -10 && !StationOrNone(s.voidInvasionStation)) return "an unknown invaded station";
            if (s.voidInvasionSystem != -10 && (s.voidInvasionSystem < -1 || s.voidInvasionSystem >= systems)) return "an unknown invaded system";
            if (s.blueprints != null && s.blueprints.Exists(b => b == null || !Item(b.item))) return "an unknown blueprint";
            if (s.pendingProducts != null && s.pendingProducts.Exists(p => p == null || !Item(p.item) || !StationOrNone(p.station) || p.quantity < 0))
                return "an unknown item or station in the production queue";
            // Station facilities (Data.Facilities): a multiplayer profile's upload comes through here too, so nothing the rules
            // can't take (Facilities.Stored caps what is stored at the storage, whatever the file says).
            if (s.facilitySlots < 0 || s.facilitySlots > Facilities.MaxSlots) return "an unknown number of facility slots";
            if (s.facilities != null)
            {
                // (the Valkyrie's own needs no slot)
                if (s.facilities.Count(f => f != null && f.station != Valkyrie.Station) > Facilities.MaxSlots) return "more station facilities than slots";
                var seen = new HashSet<int>();
                foreach (var f in s.facilities)
                {
                    if (f == null) continue;
                    if (!Station(f.station) || f.bay < 0 || f.bay >= (f.station == Valkyrie.Station ? Valkyrie.HomeBays : 1)
                        || !seen.Add(f.station * 8 + f.bay)) return "an unknown or doubled station facility";
                    if (f.item != Facilities.CreditsItem && !Item(f.item)) return "an unknown item in a station facility";
                    if (f.tier < 1 || f.tier > Facilities.MaxTier) return "an unknown station facility tier";
                    if (!Finite(f.readyAt) || !Finite(f.since) || !Finite(f.stored) || !Finite(f.wornSince) || !Finite(f.breaksAt)
                        || f.stored < 0f || f.invested < 0) return "a broken station facility";
                }
            }
            if (s.valkyrieStage < 0 || s.valkyrieStage > Valkyrie.Stages || !Finite(s.valkyrieReadyAt)) return "a broken Valkyrie rebuild";
            if (s.valkyrieDelivered != null && (s.valkyrieDelivered.Length > 3 || System.Array.Exists(s.valkyrieDelivered, n => n < 0 || n > 1000)))
                return "a broken Valkyrie delivery";
            return null;
        }

        /// <summary>The save's economy: before version 10 every game used the Android tables.</summary>
        public static Economy SaveEconomy(SaveData s) => s.version >= 10 ? (Economy)s.economy : Economy.Android;

        static void Apply(SaveData s)
        {
            Session.CompletedWorld = false;   // a save is its own world (ApplyProfile sets the session's again)
            Session.KhadorCronusGift = false;   // set below from the save (not for the free play of a version-1 save)
            static Dictionary<int, (int, int)> Prices(List<SaveData.KnownPrice> l)
            {
                var d = new Dictionary<int, (int, int)>();
                if (l != null) foreach (var p in l) d[p.item] = (p.price, p.system);
                return d;
            }
            Session.ResetNewGame();
            Session.PlayerIdentityRace = s.playerIdentityRace;
            Session.PlayerIdentityPortrait = s.playerIdentityPortrait;
            Session.Hardcore = s.hardcore;
            Session.NoMedals = s.noMedals;
            Session.NpcFactionWarJson = s.npcFactionWar;
            if (!string.IsNullOrEmpty(s.runId)) Session.RunId = s.runId;
            else
            {
                // Pre-v15 saves need the same sorting seed on every load.
                using var sha = System.Security.Cryptography.SHA256.Create();
                var digest = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(s)));
                Session.RunId = BitConverter.ToString(digest, 0, 16).Replace("-", "").ToLowerInvariant();
            }
            Session.PlaySeconds = s.playSeconds;
            Session.Campaign = (Campaign)s.campaign;
            Session.Difficulty = s.difficulty;
            var campaignRules = ReadCampaignRules(s);
            Session.GameRules = campaignRules.Rules & SavedGameRules.All;
            Session.StackKaamoUpgrades = campaignRules.StackUpgrades;
            Session.KaamoUpgradeLimit = campaignRules.UpgradeLimit;
            Settings.KaamoVipMode = campaignRules.VipAvailable && campaignRules.UpgradeLimit != 0 ? Settings.KaamoVipCard : Settings.KaamoVipOff;
            Session.Economy = SaveEconomy(s);
            Session.CampaignMission = s.campaignMission;
            Session.SkipRespawnDockingFine = false;
            Session.StationIndex = s.station;
            Session.PreviousStationIndex = s.previousStation;
            Session.LastDockedStation = s.lastDockedStation;
            Session.ShipIndex = s.ship;
            Session.DeathLoaner = s.deathLoaner;
            Session.LastDeathPenaltyId = s.lastDeathPenaltyId;
            Session.ReputationRevision = s.reputationRevision;
            Session.FactionWarRewardReceipts = s.factionWarRewardReceipts ?? new List<string>();
            Session.DeathRecoveries = s.deathRecoveries ?? new List<DeathRecovery>();
            Session.Credits = s.credits;
            Session.Equipment = s.equipment ?? new List<ItemStack>();
            Session.Cargo = s.cargo ?? new List<ItemStack>();
            Session.RecentStations = s.recentStations ?? new List<StationStock>();
            // Saves from before the multiplayer event missions took offer 11: a lounge ship seller was 11 then (event
            // mission agents are never saved and never sell a ship).
            foreach (var rs in Session.RecentStations)
                if (rs?.agents != null)
                    foreach (var a in rs.agents)
                        if (a != null && a.offer == 11 && a.sellShip >= 0) a.offer = AgentOffer.SellShip;
            Session.SeenItems = new HashSet<int>(s.seenItems ?? new List<int>());
            // JsonUtility reads a missing list as an empty one, not null: an old save without it counts its own station.
            Session.VisitedStations = new HashSet<int>(s.visitedStations != null && s.visitedStations.Count > 0 ? s.visitedStations : new List<int> { s.station });
            Session.AttackedStations = new HashSet<int>(s.attackedStations ?? new List<int>());
            PlaceNames.Load(s.placeNames);
            Session.LowestKnownPrice = Prices(s.lowestPrices);
            Session.HighestKnownPrice = Prices(s.highestPrices);
            Session.SystemVisible = s.systemVisible != null && s.systemVisible.Length > 0 ? s.systemVisible : null;
            Session.SystemShown = new Dictionary<int, bool>();
            foreach (var e in s.systemShown ?? new List<string>())
            {
                int bar = e?.LastIndexOf('|') ?? -1;
                if (bar <= 0) continue;
                string key = e.Substring(0, bar);
                if (Modding.ModWorld.TryResolveSystem(key, out int system)) Session.SystemShown[system] = e.Substring(bar + 1) == "1";
            }
            // GameRecord::load: Loma (the Valkyrie add-on owned) and Shima always visible after loading.
            if (Session.SystemVisible != null && Session.SystemVisible.Length > GalaxyMap.ShimaSystem)
                Session.SystemVisible[GalaxyMap.LomaSystem] = Session.SystemVisible[GalaxyMap.ShimaSystem] = true;
            Session.JumpgatesUsed = s.jumpgatesUsed;
            Session.Kills = s.kills;
            Session.XpBonus = s.xpBonus;
            Session.LevelSeen = -1;   // no level-up notice for the loaded level
            Session.PirateKills = s.pirateKills;
            if (s.standing != null && s.standing.Length == 2) Session.Standing = new[] { Mathf.Clamp(s.standing[0], -100, 100), Mathf.Clamp(s.standing[1], -100, 100) };
            Session.ModRaceStanding = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var e in (s.modRaceStanding != null && s.modRaceStanding.Count > 0 ? s.modRaceStanding : s.factionStanding) ?? new List<string>())
            {
                int bar = e.LastIndexOf('|');
                if (bar > 0 && int.TryParse(e.Substring(bar + 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int v))
                    Session.ModRaceStanding[e.Substring(0, bar)] = Mathf.Clamp(v, -100, 100);
            }
            if (s.version < 2)
            {
                // Saved before the story existed: free play at index 20.
                Session.FreePlay = true;
                Session.CampaignMission = Session.FreePlayMission;
                return;
            }
            Session.FreePlay = s.freePlay;
            Session.KhadorCronusGift = s.khadorCronusGift >= 0 ? s.khadorCronusGift == 1
                : !s.freePlay && s.campaignMission == 77 && s.ship != 37;
            Session.ModCampaign = s.modCampaign ?? "";
            Session.ModGameOptions = new HashSet<string>(s.modGameOptions ?? new List<string>());
            Session.ShipBuilds = new Dictionary<string, string>();
            foreach (var e in s.shipBuilds ?? new List<string>())
            {
                int bar = e?.IndexOf('|') ?? -1;
                if (bar > 0) Session.ShipBuilds[e.Substring(0, bar)] = e.Substring(bar + 1);
            }
            // A session (a server profile) reads the session's board instead (NetState, PirateReports.ApplyShared).
            if (NetSession.Active) PirateReports.ApplyShared(GameHooks.SharedPirateBoard?.Invoke());
            else Session.PirateSightings = s.pirateSightings != null ? s.pirateSightings.FindAll(p => p != null) : new List<PirateSighting>();
            Session.NextPirateSightingId = s.nextPirateSightingId;
            Session.Conflicts = s.conflicts != null ? s.conflicts.FindAll(z => z != null) : new List<ConflictZone>();
            Session.ConflictRollAt = s.conflictRollAt;
            Session.WasteTons = s.wasteTons;
            Session.WasteDry = s.wasteDry;
            Session.WasteSinceRare = s.wasteSinceRare;
            Session.Facilities = s.facilities != null ? s.facilities.FindAll(f => f != null && f.tier >= 1) : new List<Facility>();
            Session.FacilitySlots = s.facilitySlots;
            Session.ValkyrieStage = s.valkyrieStage;
            Session.ValkyrieReadyAt = s.valkyrieReadyAt;
            Session.ValkyrieDelivered = s.valkyrieDelivered ?? new int[0];
            Session.ValkyrieItems = s.valkyrieItems ?? new List<ItemStack>();
            Session.ValkyrieShips = s.valkyrieShips ?? new List<StoredShip>();
            Session.LastHome = s.lastHome;
            Session.ValkyrieVip = s.valkyrieVip;
            Session.ShipsBought = new HashSet<string>(s.shipsBought ?? new List<string>());
            Session.ModMedals = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var e in s.modMedals ?? new List<string>())
            {
                int bar = e?.LastIndexOf('|') ?? -1;
                if (bar > 0 && bar < e.Length - 1) Session.ModMedals[e.Substring(0, bar)] = e.Substring(bar + 1);
            }
            Session.StockSeen = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var e in s.stockSeen ?? new List<string>())
            {
                int bar = e?.LastIndexOf('|') ?? -1;
                if (bar > 0 && int.TryParse(e.Substring(bar + 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int station))
                    Session.StockSeen[e.Substring(0, bar)] = station;
            }
            Session.KillTally = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var e in s.killTally ?? new List<string>())
            {
                int bar = e?.LastIndexOf('|') ?? -1;
                if (bar > 0 && int.TryParse(e.Substring(bar + 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n))
                    Session.KillTally[e.Substring(0, bar)] = n;
            }
            Session.StoryMission = s.storyMission ?? new StoryMission();
            Session.StoryStepStart = s.storyStepStart;
            Session.StoryRadioPending = s.storyRadioPending;
            Session.FreelanceCompleted = s.freelanceCompleted;
            Session.RacialFreelanceCompleted = s.racialFreelanceCompleted ?? new List<RacialMissionCount>();
            Session.StoryCounter = s.storyCounter;
            Session.VoidInvasionSystem = s.voidInvasionSystem;
            Session.VoidInvasionStation = s.voidInvasionStation;
            Session.InvasionDepartures = s.invasionDepartures;
            Session.Unsaleable = new HashSet<int>(s.unsaleable ?? new List<int>());
            // Remake fix (#218): only step 77 locks the jump drive (Story.SetJumpDriveSaleable). A save from before
            // 2026-10-10 kept that lock past the Valkyrie campaign, as the item number, on every Khador Drive bought or built
            // later; StoryMissionSelect drops it the same way.
            if (Session.CampaignMission != 77) Session.Unsaleable.Remove(GalaxyMap.KhadorDriveItem);
            // Remake fix (Discord bug report 2026-11-28): the Alien Remains are locked from step 25 to the hand-over at 27 only;
            // saves stuck with the lock past it get it off (GameRecord::load does the same once the game is won).
            if (Session.CampaignMission < 24 || Session.CampaignMission > 27) Session.Unsaleable.Remove(131);
            if (s.version >= 3)
            {
                Session.FreelanceMission = s.freelanceMission ?? new FreelanceMission();
                Session.Passengers = s.passengers;
                if (s.usedMissionTypes != null && s.usedMissionTypes.Length == 15) Session.UsedMissionTypes = s.usedMissionTypes;
                Session.InformerKilled = s.informerKilled;
                Session.Wingmen = s.wingmen ?? new List<string>();
                Session.WingmanShips = s.wingmanShips ?? new List<int>();   // (a ship no longer there: the game's way, Traffic.SpawnWingmen)
                Session.WingmanRace = s.wingmanRace;
                Session.WingmanRaces = s.wingmanRaces ?? new List<int>();
                Session.WingmanContractMs = s.wingmanContractMs;
                Session.WingmanContractPrices = s.wingmanContractPrices ?? new List<int>();
                if (s.wingmanPortrait != null && s.wingmanPortrait.Length == 5) Session.WingmanPortrait = s.wingmanPortrait;
                Session.WingmenHired = s.wingmenHired;
                Session.CrewMembers = s.crew != null ? s.crew.FindAll(c => c != null) : new List<CrewMember>();
                foreach (var c in Session.CrewMembers) { c.equipment ??= new List<ItemStack>(); c.cargo ??= new List<ItemStack>(); c.mods ??= new List<int>(); if (c.portrait == null || c.portrait.Length != 5) c.portrait = new int[5]; }
                Session.CrewLost = s.crewLost;
                Crew.Reset();
                Career.Load(s.career);
                Contacts.Load(s.contactRep);
                Session.UnlockedBlueprints = new HashSet<int>(s.unlockedBlueprints ?? new List<int>());
                // Saves made while step 59 locked the Liberator blueprint again (the original's lock is a no-op): back,
                // for every game past 58 (a Supernova campaign advances through 58 too: startSupernova's 0x54 steps).
                if (Session.CampaignMission > 58) Session.UnlockedBlueprints.Add(179);
                Session.StoryAgentsAccepted = new HashSet<int>(s.storyAgentsAccepted ?? new List<int>());
                Session.GraphQuests = s.graphQuests ?? new List<GraphQuestState>();
                Session.GraphQuestsDone = new HashSet<string>(s.graphQuestsDone ?? new List<string>());
                Session.FixedLootTaken = new HashSet<string>(s.fixedLootTaken ?? new List<string>());
                Session.ScriptData = new Dictionary<string, string>();
                foreach (var d in s.scriptData ?? new List<Modding.SaveScriptData>())
                    if (!string.IsNullOrEmpty(d.id)) Session.ScriptData[d.id] = d.json ?? "";
                Session.GraphQuestRepeats = new Dictionary<string, float>();
                foreach (var r in s.graphQuestRepeats ?? new List<string>())
                {
                    int bar = r.LastIndexOf('|');
                    if (bar > 0 && float.TryParse(r.Substring(bar + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float at))
                        Session.GraphQuestRepeats[r.Substring(0, bar)] = at;
                }
                GraphQuestState.RestorePending = Session.GraphQuests.Count > 0;   // they run again from their checkpoints
                if (s.version < 11)   // older saves: a blueprint seller whose blueprint is owned was bought from
                    foreach (var sa in AgentData.StoryAgents)
                        if (sa.sellBlueprint >= 0 && Session.UnlockedBlueprints.Contains(sa.sellBlueprint)) Session.StoryAgentsAccepted.Add(sa.index);
                // Coordinates bought while the map was overridden were lost (GalaxyMap.Reveal) and the seller had nothing
                // left: every paid coordinates seller's system is revealed.
                foreach (var sa in AgentData.StoryAgents)
                    if (sa.sellItemSystem >= 0 && Session.StoryAgentsAccepted.Contains(sa.index) && Session.SystemVisible != null
                        && sa.sellItemSystem < Session.SystemVisible.Length)
                        Session.SystemVisible[sa.sellItemSystem] = true;
                Session.ShipMods = s.shipMods ?? new List<int>();
                Session.Blueprints = s.blueprints ?? new List<BlueprintState>();
                Session.PendingProducts = s.pendingProducts ?? new List<PendingProduct>();
                Session.GoodsProduced = s.goodsProduced;
                if (s.medals != null && s.medals.Length == 45) Session.Medals = s.medals;
                Session.AsteroidsDestroyed = s.asteroidsDestroyed; Session.OreMined = s.oreMined; Session.CoresMined = s.coresMined;
                Session.CratesSalvaged = s.cratesSalvaged; Session.JunkDestroyed = s.junkDestroyed; Session.BattleshipsDestroyed = s.battleshipsDestroyed;
                Session.HighestCredits = s.highestCredits; Session.LastArrivalHullPercent = s.lastArrivalHullPercent;
                Session.CapitalLootReadyAt = s.capitalLootReadyAt;
                Session.OreTypesMined = new HashSet<int>(s.oreTypesMined ?? new List<int>());
                Session.BoozeBought = s.boozeBought; Session.AlienRemainsCollected = s.alienRemainsCollected;
                Session.BoozeTypes = new HashSet<int>(s.boozeTypes ?? new List<int>());
                Session.CoreTypesMined = new HashSet<int>(s.coreTypesMined ?? new List<int>());
                Session.InformerFailed = s.informerFailed;
                Session.AgentsTalkedTo = s.agentsTalkedTo; Session.OffersDeclined = s.offersDeclined; Session.OffersRepeated = s.offersRepeated;
                Session.AcceptedBlindRisk = s.acceptedBlindRisk; Session.AcceptedBlindMap = s.acceptedBlindMap;
                Session.ContainersDelivered = s.containersDelivered; Session.PassengersDelivered = s.passengersDelivered;
            }
            if (s.version >= 4)
            {
                Session.KaamoState = s.kaamoState;
                Session.KaamoItems = s.kaamoItems ?? new List<ItemStack>();
                Session.KaamoShips = s.kaamoShips ?? new List<StoredShip>();
                Session.KaamoVip = s.kaamoVip;
            }
            if (s.version >= 5)
            {
                Session.SelectedSecondary = s.selectedSecondary;
                Session.BombsDetonated = s.bombsDetonated;
                if (s.pirateBaseDestroyed != null && s.pirateBaseDestroyed.Length == 4) Session.PirateBaseDestroyed = s.pirateBaseDestroyed;
                Session.Hints = new HashSet<int>(s.hints ?? new List<int>());
                Session.GraveRiserKills = s.graveRiserKills;
                Session.CloakMs = s.cloakMs;
            }
            if (s.version >= 6)
            {
                Session.ParkedShip = s.hasParkedShip ? s.parkedShip : null;   // JsonUtility writes an empty object for null
                Session.StoryTargets = s.storyTargets ?? new List<int>();
                Story.CheckEventLoaner();   // remake mods: an event's loaner without its run under way goes back
            }
            if (s.version >= 7)
            {
                Session.Wanted = s.wanted ?? new List<WantedState>();
                Session.CollectedBounties = s.collectedBounties != null && s.collectedBounties.Length == 4 ? s.collectedBounties : new int[4];
                Session.WantedHints = s.wantedHints;
                Session.HiddenBlueprintsFound = s.hiddenBlueprintsFound;
            }
            else { Session.Wanted = new List<WantedState>(); Session.CollectedBounties = new int[4]; Session.WantedHints = 0; Session.HiddenBlueprintsFound = 0; }
            Session.ModWanted = ModWantedSave.To(s.modWanted);
            Session.ModBounties = s.modBounties != null && s.modBounties.Length == 4 ? s.modBounties : new int[4];
            Session.HuntedCriminals = s.huntedCriminals ?? new List<HuntedCriminal>();
            Session.HuntKills = s.huntKills != null && s.huntKills.Length == 4 ? s.huntKills : new int[4];
            Session.HuntNext = s.huntNext;
            Session.EliteFlags = new HashSet<int>(s.eliteFlags ?? new List<int>());
            Session.OreStreak = s.oreStreak;
            Session.BlindKills = s.blindKills;
            Session.LomaTollPaid = s.lomaTollPaid;
            Session.LomaTollRefused = s.lomaTollRefused;
            Story.RepairCheckpoint();
        }
    }
}
