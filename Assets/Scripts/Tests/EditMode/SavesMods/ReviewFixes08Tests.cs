using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using GoF2Remake.Data;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes08Tests : SandboxTest
    {
        const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;

        string Pack(string name)
        {
            string path = Path.Combine(Sandbox, "source.zip");
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            using (var w = new StreamWriter(zip.CreateEntry(OriginalPacks.ManifestName).Open()))
                w.Write(JsonUtility.ToJson(new OriginalPacks.Info { name = name, version = 1 }));
            using (var w = new StreamWriter(zip.CreateEntry("Textures/../_packs.tsv").Open())) w.Write("bad\t9");
            using (var w = new StreamWriter(zip.CreateEntry("texture.png").Open())) w.Write("new");
            return path;
        }

        [Test]
        public void ModNamedHuntKeepsCriminalState()
        {
            var saved = ModWantedSave.From(new Dictionary<string, WantedState> { ["hunt:boss"] = new WantedState { terminated = true } });
            Assert.IsTrue(ModWantedSave.To(saved)["hunt:boss"].terminated);
        }

        [Test]
        public void InterruptedMergeProtectsBothLayersFromReplay()
        {
            string root = Directory.CreateDirectory(Path.Combine(Sandbox, "base")).FullName;
            string hd = Directory.CreateDirectory(Path.Combine(Sandbox, "hd")).FullName;
            File.WriteAllText(Path.Combine(root, "_hd-files.txt"), "old.png");
            File.WriteAllText(Path.Combine(root, "old.png"), "old");
            File.WriteAllText(Path.Combine(hd, "texture.png"), "hd");
            Assert.Throws<IOException>(() => OriginalPacks.MergeHd(root, hd, (_, _, _) => throw new IOException()));
            OriginalPacks.Apply(OriginalPacks.Read(Pack("common")), root, null);
            Assert.AreEqual("hd", File.ReadAllText(Path.Combine(root, "texture.png")));
            CollectionAssert.AreEquivalent(new[] { "texture.png", "old.png" }, File.ReadAllLines(Path.Combine(root, "_hd-files.txt")));
        }

        [Test]
        public void MissingReplacementKeepsPreviousPack()
        {
            string folder = Path.Combine(Sandbox, "packs");
            string path = OriginalPacks.Keep(OriginalPacks.Read(Pack("common")), folder, false);
            var missing = new OriginalPacks.Info { name = "common", version = 2, file = Path.Combine(Sandbox, "missing") };
            Assert.Throws<FileNotFoundException>(() => OriginalPacks.Keep(missing, folder, false));
            Assert.AreEqual(1, OriginalPacks.Read(path).version);
        }

        [Test]
        public void RejectsParentInManifestName() => Assert.IsNull(OriginalPacks.Read(Pack("../evil")));

        [Test]
        public void NormalizedMetadataCannotReplaceJournal()
        {
            string root = Directory.CreateDirectory(Path.Combine(Sandbox, "base")).FullName;
            File.WriteAllText(Path.Combine(root, "_packs.tsv"), "old\t2");
            OriginalPacks.Apply(OriginalPacks.Read(Pack("common")), root, null);
            var records = OriginalPacks.Applied(root);
            Assert.AreEqual(2, records.Count);
            Assert.AreEqual(2, records["old"]);
            Assert.AreEqual(1, records["common"]);
        }

        [Test]
        public void InterruptedExtractionLeavesLiveFilesAlone()
        {
            string root = Directory.CreateDirectory(Path.Combine(Sandbox, "base")).FullName;
            string file = Path.Combine(root, "texture.png");
            File.WriteAllText(file, "old");
            var pack = OriginalPacks.Read(Pack("common"));
            Assert.Throws<IOException>(() => OriginalPacks.Apply(pack, root, (i, n, e) => throw new IOException()));
            Assert.AreEqual("old", File.ReadAllText(file));
            Assert.IsEmpty(OriginalPacks.Applied(root));
        }

        [Test]
        public void RejectsRecursiveMissions()
        {
            var record = new OriginalRecord();
            var mission = record.storyMission;
            for (int i = 0; i < 12; i++)
            {
                mission.type = 3;
                mission.agent = new OriginalAgent { mission = new OriginalMission() };
                mission = mission.agent.mission;
            }
            var bytes = OriginalSave.Write(record, Array.Empty<int>());
            Assert.Throws<InvalidDataException>(() => OriginalSave.Read(bytes, Array.Empty<int>()));
        }

        [Test]
        public void ConversionKeepsGiftQuantitiesAndWantedIndices()
        {
            var db = new Database();
            db.Stations.Add(new StationData { index = 0 });
            for (int i = 0; i <= 60; i++) db.Items.Add(new ItemData { index = i });
            db.Wanted.Add(new WantedData { index = 0 });
            db.Wanted.Add(new WantedData { index = 1 });
            var record = new OriginalRecord();
            record.stations[3] = new OriginalStation { index = 0 };
            record.stations[3].items.Add(new OriginalItem { item = 60, amount = 5 });
            record.stations[3].items.Add(new OriginalItem { item = 1, amount = 3, price = 100 });
            record.wanted.Add(new OriginalWanted { index = 0 });
            record.wanted.Add(new OriginalWanted { index = 0 });
            record.wanted.Add(new OriginalWanted { index = 1, terminated = true });
            var save = OriginalSaveConvert.ToSave(record, db, Economy.Android, new List<string>());
            Assert.AreEqual(5, save.recentStations[0].FreeOf(60));
            Assert.AreEqual(0, save.recentStations[0].FreeOf(1));
            Assert.IsTrue(save.wanted[1].terminated);
        }

        [Test]
        public void StolenGoodsRetainsClientStation()
        {
            var db = new Database();
            for (int i = 0; i <= 12; i++) db.Stations.Add(new StationData { index = i });
            db.Stations[12].name = "Client station";
            var m = new FreelanceMission { type = MissionType.StolenGoods, clientStation = 12 };
            var convert = typeof(OriginalSaveConvert).GetMethod("FreelanceRecord", Hidden);
            var record = new OriginalRecord { freelanceMission = (OriginalMission)convert.Invoke(null, new object[] { m, db, new List<string>() }) };
            var bytes = OriginalSave.Write(record, Array.Empty<int>());
            var read = OriginalSave.Read(bytes, Array.Empty<int>());
            Assert.AreEqual(-1, read.freelanceMission.agent.index);
            Assert.AreEqual("Client station", read.freelanceMission.agent.stationName);
            Assert.AreEqual(12, OriginalSaveConvert.ToSave(read, db, Economy.Android, new List<string>()).freelanceMission.clientStation);
        }

        [Test]
        public void NewGameDropsLocalSightingsAndLiberations()
        {
            PirateHold.Freed(5);
            RandomEvents.Seen(5, 1, 1);
            Session.ResetNewGame();
            Assert.IsNull(RandomEvents.KnownAt(5));
            Assert.IsEmpty((Dictionary<int, float>)typeof(PirateHold).GetField("freedAt", Hidden).GetValue(null));
        }

        [Test]
        public void RelocatedSightingCanWarnAgain()
        {
            using var setting = new SettingsScope<bool>(() => Settings.RandomEvents, v => Settings.RandomEvents = v);
            Settings.RandomEvents = true;
            var sighting = new PirateSighting { id = 1, system = 3, established = true };
            Session.PirateSightings.Add(sighting);
            Assert.IsNotNull(PirateReports.TakeWarning(null, 3));
            sighting.system = 4;
            sighting.warned = false;
            Assert.IsNotNull(PirateReports.TakeWarning(null, 4));
        }

        [Test]
        public void SystemRenameRefreshesStation()
        {
            var db = new Database();
            db.Systems.Add(new SystemData { index = 9001, name = "Old" });
            db.Stations.Add(new StationData { index = 9002, system = 9001 });
            PlaceNames.Apply(db);
            PlaceNames.Rename(true, 9001, "Test Reach");
            Assert.AreEqual("Test Reach", db.Stations[0].systemName);
            PlaceNames.Rename(true, 9001, null);
            Assert.AreEqual("Old", db.Stations[0].systemName);
        }

        [Test]
        public void UnreachableChoiceKeepsLocalSlot()
        {
            Directory.CreateDirectory(SaveGame.Folder);
            File.WriteAllText(SaveGame.SlotPath(0), "old");
            string previous = SaveFolder.Target;
            var result = SaveFolder.Choose(Path.Combine(Sandbox, "gone"), "gone", SaveFolder.Start.FolderOnly);
            Assert.AreEqual(SaveFolder.Outcome.Unreachable, result.outcome);
            Assert.AreEqual(previous, SaveFolder.Target);
            Assert.AreEqual("old", File.ReadAllText(SaveGame.SlotPath(0)));
        }

        [Test]
        public void NewerRemoteSaveCannotRestoreDeadRun()
        {
            string remote = Directory.CreateDirectory(Path.Combine(Sandbox, "mirror")).FullName;
            string old = SaveFolder.TestTarget;
            try
            {
                SaveFolder.TestTarget = remote;
                Directory.CreateDirectory(SaveGame.Folder);
                string path = SaveGame.SlotPath(0);
                var save = new SaveData { runId = "dead", savedAtUtc = "2026-04-01T00:00:00Z" };
                File.WriteAllText(path, JsonUtility.ToJson(save));
                Assert.AreEqual(1, SaveFolder.Sync().pushed);
                save.savedAtUtc = "2026-04-02T00:00:00Z";
                string mirror = Path.Combine(remote, Path.GetFileName(path));
                File.WriteAllText(mirror, JsonUtility.ToJson(save, true));
                SaveGame.DeleteRun("dead");
                Assert.IsFalse(File.Exists(path));
                Assert.IsFalse(File.Exists(mirror));
            }
            finally { SaveFolder.TestTarget = old; }
        }

        [Test]
        public void ShortDeliveryArrayRetainsCounts()
        {
            Session.GameRules |= SavedGameRules.Facilities;
            Session.FreePlay = false;
            Session.CampaignMission = Story.LastIndex;
            Session.ValkyrieDelivered = new[] { 50 };
            Shop.AddToCargo(125, 10);
            Valkyrie.Deliver();
            CollectionAssert.AreEqual(new[] { 50, 10, 0 }, Session.ValkyrieDelivered);
        }

        [Test]
        public void FailedStagingLeavesUninstalledSlotAlone()
        {
            Directory.CreateDirectory(SaveGame.Folder);
            string path = SaveGame.SlotPath(0);
            File.WriteAllText(path, "old");
            Directory.CreateDirectory(path + ".import");
            Assert.Catch<Exception>(() => File.WriteAllText(path + ".import", "new"));
            var restore = typeof(SaveTransfer).GetMethod("Restore", Hidden);
            restore.Invoke(null, new object[] { Path.Combine(Sandbox, "backup"), new HashSet<int>() });
            Assert.AreEqual("old", File.ReadAllText(path));
        }

        [Test]
        public void NegativeCreditAdjustmentsStopAtZero()
        {
            Session.Credits = 0;
            Session.AddCredits(-1);
            Assert.AreEqual(0L, Session.Credits);
            Session.AddCredits(long.MinValue);
            Assert.AreEqual(0L, Session.Credits);
        }

        [Test]
        public void CameraShakeMarksStagedCosmeticsCustom()
        {
            float shake = Settings.CameraShake;
            bool custom = Settings.CustomCosmeticExperience;
            try
            {
                Settings.SetRaw("cosmeticExperienceCustom", 0f);
                Settings.BeginStaging();
                using (Settings.ViewStaged()) Settings.CameraShake = shake > .5f ? .25f : .75f;
                Settings.ApplyStaged();
                Assert.IsTrue(Settings.CustomCosmeticExperience);
            }
            finally
            {
                Settings.EndStaging();
                Settings.SetRaw("cameraShake", shake);
                Settings.SetRaw("cosmeticExperienceCustom", custom ? 1f : 0f);
            }
        }

        [Test]
        public void VoiceDefaultIgnoresLanguageOverride()
        {
            using var setting = new SettingsScope<string>(() => Settings.VoiceLanguage, v => Settings.VoiceLanguage = v);
            Settings.VoiceLanguage = "de";
            Assert.IsTrue(Settings.TryDefault(() => Settings.VoiceLanguage, out var value));
            Assert.AreEqual("auto", value);
        }

        [Test]
        public void LockedHistorySurvivesRecording()
        {
            var route = SpeedrunRoute.For(Campaign.GalaxyOnFire2, false, false, Session.DifficultyNormal);
            var run = LiveSplitRun.NewFor(route);
            for (int i = 0; i < 3; i++) run.AddAttempt(new SplitTime[route.segments.Count], 0, DateTime.UtcNow, DateTime.UtcNow, false);
            Directory.CreateDirectory(Speedrun.Folder);
            string file = Path.Combine(Speedrun.Folder, route.FileName);
            File.WriteAllText(file, run.Write());
            var property = typeof(Speedrun).GetProperty("Route");
            var previous = Speedrun.Route;
            property.SetValue(null, route);
            try
            {
                using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    typeof(Speedrun).GetMethod("Record", Hidden).Invoke(null, new object[] { false });
                Assert.AreEqual(3, Speedrun.Load(route).attempts.Count);
            }
            finally { property.SetValue(null, previous); }
        }

        [Test]
        public void LoadedStandingIsBounded()
        {
            var save = new SaveData { standing = new[] { 200, -300 } };
            typeof(SaveGame).GetMethod("Apply", Hidden).Invoke(null, new object[] { save });
            CollectionAssert.AreEqual(new[] { 100, -100 }, Session.Standing);
        }

        [Test]
        public void TutorialOnlyDiscountsItsOwnStock()
        {
            Session.CampaignMission = 5;
            Assert.AreEqual(0, Story.AdjustPrice(78, 22, 500));
            Assert.AreEqual(500, Story.AdjustPrice(78, 1, 500));
        }

        [Test]
        public void OriginalImportWritesRunIdentity()
        {
            var imported = new OriginalSaveTransfer.Imported { save = new SaveData() };
            Assert.IsNull(OriginalSaveTransfer.Import(imported, 1));
            Assert.IsNotEmpty(SaveGame.Preview(1).runId);
            Assert.AreEqual(imported.save.runId, SaveGame.Preview(1).runId);
        }

        [Test]
        public void DuplicateNamesRemoveMatchingRosterEntries()
        {
            Session.Wingmen.AddRange(new[] { "Ace", "Other", "Ace" });
            Session.WingmanShips.AddRange(new[] { 1, 2, 3 });
            Session.WingmanRaces.AddRange(new[] { 2, 3, 4 });
            var died = Wingmen.TrackRoster();
            died(0);
            CollectionAssert.AreEqual(new[] { "Other", "Ace" }, Session.Wingmen);
            CollectionAssert.AreEqual(new[] { 2, 3 }, Session.WingmanShips);
            CollectionAssert.AreEqual(new[] { 3, 4 }, Session.WingmanRaces);
            died(2);
            CollectionAssert.AreEqual(new[] { "Other" }, Session.Wingmen);
            CollectionAssert.AreEqual(new[] { 2 }, Session.WingmanShips);
        }
    }
}
