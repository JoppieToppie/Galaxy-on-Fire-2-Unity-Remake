using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class ReviewFixes10Tests : SavesModsTest
    {
        const string Id = "review_ten";

        [Test]
        public void EmbeddedDecodesHaveSeparateFilesAndLosslessKeys()
        {
            Assert.AreNotEqual(ModMaterials.DecodeName("same"), ModMaterials.DecodeName("same"));
            const ModGlbImages.Role role = ModGlbImages.Role.MetallicRoughness;
            Assert.AreNotEqual(ModMaterials.RoleKey(role, .12341f, 1f), ModMaterials.RoleKey(role, .12342f, 1f));
            Assert.AreEqual(role.ToString(), ModMaterials.RoleKey(role, 1f, 1f));
        }

        [Test]
        public void MedalAliasesAndNegativeGradesSurviveBadTier()
        {
            WriteMod("m", Id, "1.0", "", ("medals.json", @"{
                'tiers':[{'id':'bad','rank':'high'}],
                'medals':[{'id':'ok','counter':'score','grades':{'elite':-5},'reward':{'elite':1234}}]}"));
            ScanAndEnable(Id);
            var previous = GameHooks.Number;
            var medals = Session.ModMedals;
            bool disabled = Session.NoMedals;
            try
            {
                Session.NoMedals = false;
                Session.ModMedals = new Dictionary<string, string>();
                GameHooks.Number = (string expression, out double value, out string error) =>
                { value = -3; error = null; return true; };
                var medal = ModMedals.Find(Id + ":ok");
                Assert.IsNotNull(medal);
                StringAssert.Contains("rank", AllMessages(Installed(Id)));
                ModMedals.Check(new Database());
                Assert.AreEqual(1234, ModMedals.Reward(medal));
            }
            finally { GameHooks.Number = previous; Session.ModMedals = medals; Session.NoMedals = disabled; }
        }

        [Test]
        public void FailedWarFileKeepsEarlierPairsAndSettings()
        {
            WriteMod("a", "first", "1.0", "", (ModNpcFactionWar.File, "{'enabled':true,'warPairs':[[0,2]],'pirateMoveMin':300}"));
            WriteMod("b", Id, "1.0", "", (ModNpcFactionWar.File,
                "{'enabled':true,'includeDefaultWars':false,'warPairs':[[1,3]],'pirateMoveMin':900,'rewards':false}"));
            ScanAndEnable("first", Id);
            ModNpcFactionWar.Apply(new Database());
            Assert.IsTrue(ModNpcFactionWar.AtWar(0, 2));
            Assert.IsFalse(ModNpcFactionWar.AtWar(1, 3));
            Assert.AreEqual(300, ModNpcFactionWar.PirateMoveMin);
        }

        [Test]
        public void DisabledInfrastructureDoesNotRaiseMinimumScale()
        {
            WriteMod("m", Id, "1.0", "", (ModPlayerInfrastructure.FileName, "{'enabled':false,'minimumStationScale':2}"));
            ScanAndEnable(Id);
            Assert.IsFalse(ModPlayerInfrastructure.Current.Enabled);
            Assert.AreEqual(1f, ModPlayerInfrastructure.ActiveMinimumScales.Station);
        }

        [TestCase("races.json", "[{'id':'x','name':'X','color':[0,{},0]}]", "color")]
        [TestCase("systems.json", "[{'override':'0','sunColor':[0,{},0]}]", "sunColor")]
        [TestCase("systems.json", "[{'id':'x','name':'X','position':[{},0,0]}]", "position")]
        [TestCase("stations.json", "[{'override':'0','volumes':[{'sphere':[{},0,0,1]}]}]", "volume")]
        public void InvalidComponentBecomesModError(string file, string json, string field)
        {
            var mod = OpenParsed(WriteMod("m", Id, "1.0", "", (file, json)));
            Assert.IsTrue(mod.Errors.Any(message => message.Contains(field)), AllMessages(mod));
        }

        [Test]
        public void BrokenRegistrySurvivesAssignment()
        {
            string path = Path.Combine(GamePaths.Data, "mod_registry.json");
            File.WriteAllText(path, "{bad");
            ReloadRegistry();
            int first = ModRegistry.Assign(ModRegistry.Kind.Item, "x:y", OriginalItems);
            Assert.AreEqual("{bad", File.ReadAllText(path));
            File.WriteAllText(path, "{}");
            Assert.IsTrue(ModRegistry.TryGet(ModRegistry.Kind.Item, "x:y", out int recovered));
            Assert.AreEqual(first, recovered);
            Assert.AreNotEqual(first, ModRegistry.Assign(ModRegistry.Kind.Item, "x:z", OriginalItems));
        }

        [Test]
        public void RetryFailedRegistryReplacement()
        {
            string path = Path.Combine(GamePaths.Data, "mod_registry.json");
            ModRegistry.Assign(ModRegistry.Kind.Item, "x:first", OriginalItems);
            string original = File.ReadAllText(path);
            Directory.CreateDirectory(path + ".tmp");
            int index = ModRegistry.Assign(ModRegistry.Kind.Item, "x:second", OriginalItems);
            Assert.AreEqual(original, File.ReadAllText(path));
            Directory.Delete(path + ".tmp");
            Assert.AreEqual(index, ModRegistry.Assign(ModRegistry.Kind.Item, "x:second", OriginalItems));
            ReloadRegistry();
            Assert.IsTrue(ModRegistry.TryGet(ModRegistry.Kind.Item, "x:second", out int found));
            Assert.AreEqual(index, found);
        }

        [Test]
        public void RejectSparseSaveIndex()
        {
            Assert.IsFalse(ModRegistry.Adopt(ModRegistry.Kind.Item, "x:y", 100000000, OriginalItems));
            Assert.IsFalse(ModRegistry.All(ModRegistry.Kind.Item).ContainsKey("x:y"));
        }

        [Test]
        public void ShipOverrideIsAtomicAndEscortsAreBounded()
        {
            WriteMod("m", Id, "1.0", "", (ModNpcShips.File, @"[
                {'override':'battleship','hull':200,'docking':{'pads':false}},
                {'override':'carrier','escorts':{'count':31}}]"));
            ScanAndEnable(Id);
            var field = typeof(Database).GetField("applying", BindingFlags.Static | BindingFlags.NonPublic);
            var before = field.GetValue(null);
            try
            {
                field.SetValue(null, new Database());
                var ship = ModNpcShips.Get("battleship");
                Assert.AreEqual(-1, ship.hull);
                Assert.IsFalse(ship.changed);
                StringAssert.Contains("docking.pads", AllMessages(Installed(Id)));
                var escorts = ModNpcShips.Get("carrier").escorts;
                Assert.AreEqual(30, escorts.min);
                Assert.AreEqual(30, escorts.max);
            }
            finally { field.SetValue(null, before); }
        }

        [Test]
        public void BadWantedAndWingmenEntriesStayLocal()
        {
            WriteMod("m", Id, "1.0", "",
                (ModWanted.File, "[{'id':'bad','ship':0,'route':[1,{}]},{'id':'ok','ship':0}]"),
                (ModWingmen.File, "{'extendContracts':true,'chance':{}}"));
            ScanAndEnable(Id);
            var db = new Database();
            for (int i = 0; i < OriginalShips; i++) db.Ships.Add(new ShipData { index = i });
            for (int i = 0; i < OriginalItems; i++) db.Items.Add(new ItemData { index = i });
            ModContent.NoteOriginalCounts(db);
            ModWanted.Apply(db);
            Assert.IsTrue(db.Wanted.Exists(w => w.key == Id + ":ok"));
            Assert.IsFalse(db.Wanted.Exists(w => w.key == Id + ":bad"));
            ModWingmen.Apply(db);
            Assert.IsFalse(ModWingmen.ExtendContracts);
            StringAssert.Contains("chance", AllMessages(Installed(Id)));
        }

        [Test]
        public void LaterPiracyDefaultsPreserveExplicitCargo()
        {
            WriteMod("a", "first", "1.0", "", (ModPvpPiracy.File, "{'cargoRecoverySeconds':42}"));
            WriteMod("b", Id, "1.0", "", (ModPvpPiracy.File, "{'shipRecoverySeconds':199}"));
            ScanAndEnable("first", Id);
            ModPvpPiracy.Apply();
            Assert.AreEqual(199, ModPvpPiracy.ShipRecoverySeconds);
            Assert.AreEqual(42, ModPvpPiracy.CargoRecoverySeconds);
        }

        [Test]
        public void AudioCountersForgetPreviousRevision()
        {
            ScanAndEnable();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            foreach (var type in new[] { typeof(ModMusic), typeof(ModSounds) })
            {
                type.GetField("loading", flags).SetValue(null, 2);
                type.GetField("revision", flags).SetValue(null, ModManager.Revision - 1);
            }
            ModMusic.Preload();
            ModSounds.Preload();
            Assert.AreEqual(0, ModMusic.Loading);
            Assert.AreEqual(0, ModSounds.Loading);
        }

        [Test]
        public void FolderSkipsLinkedFiles()
        {
            var link = typeof(File).GetMethod("CreateSymbolicLink", new[] { typeof(string), typeof(string) });
            if (link == null || Path.DirectorySeparatorChar != '/') Assert.Ignore("Requires Unix symbolic link support");
            string dir = WriteMod("m", Id);
            string target = Path.Combine(ModsFolder, "outside.txt");
            File.WriteAllText(target, "outside");
            link.Invoke(null, new object[] { Path.Combine(dir, "link.txt"), target });
            using var source = new FolderSource(dir);
            Assert.IsFalse(source.Exists("link.txt"));
        }

        [Test]
        public void RejectedWorldEntriesDoNotRestrictOrDock()
        {
            WriteMod("earlier", "first", "1.0", "", ("systems.json", "[{'override':'review_ten:later','available':'false'}]"));
            WriteMod("m", Id, "1.0", "",
                ("systems.json", "[{'id':'later','name':'Later','position':[1,2,3]}]"),
                ("stations.json", "[{'id':'lost','name':'Lost','system':'missing:system'}]"));
            ScanAndEnable("first", Id);
            var db = new Database();
            for (int i = 0; i < OriginalSystems; i++)
                db.Systems.Add(new SystemData { index = i, stations = new List<int>(), jumpRoutesTo = new List<int>(), jumpgateStation = -1 });
            for (int i = 0; i < OriginalStations; i++) db.Stations.Add(new StationData { index = i });
            ModWorld.Apply(db);
            int system = ModWorld.SystemIndexOf(Id + ":later");
            Assert.GreaterOrEqual(system, OriginalSystems);
            Assert.IsNull(ModUnlocks.SystemAvailable(system));
            StringAssert.Contains("no system", AllMessages(Installed("first")));
            int station = ModWorld.StationIndexOf(Id + ":lost");
            Assert.GreaterOrEqual(station, OriginalStations);
            var save = new SaveData { station = station, modKeys = new List<SaveModKey>
                { new SaveModKey { key = Id + ":lost", kind = "station", index = station } } };
            ModSaves.FixWorld(save);
            Assert.AreEqual(ModWorld.RefugeStation, save.station);
        }

        void WithScript(string code, Action check)
        {
            var saved = Session.ScriptData;
            var approvals = ModScripts.ApprovedOverride;
            ModScripts.StopAll();
            try
            {
                ModScripts.ClearLines();
                Session.ScriptData = new Dictionary<string, string> { [Id] = "{\"before\":1}" };
                ModScripts.ApprovedOverride = new HashSet<string>();
                WriteMod("script", Id, "1.0", "", ("scripts/main.lua", code));
                ScanAndEnable(Id);
                ModScripts.SetApproved(Installed(Id), true);
                ModScripts.Sync(true);
                check();
            }
            finally
            {
                ModScripts.StopAll();
                ModScripts.ClearLines();
                ModScripts.ApprovedOverride = approvals;
                Session.ScriptData = saved;
            }
        }

        [Test]
        public void SavedLoopPreservesPreviousEntry()
        {
            WithScript("game.saved.loop = game.saved", () =>
            {
                ModScripts.CaptureSaved();
                Assert.AreEqual("{\"before\":1}", Session.ScriptData[Id]);
                Assert.IsTrue(ModScripts.Lines.Any(l => l.error && l.text.Contains("loop")));
            });
        }

        [Test]
        public void SharedSubtreesCannotExpandIndefinitely()
        {
            WithScript("local t = {} for i = 1, 30 do t = {a=t,b=t} end game.saved.t = t", () =>
            {
                ModScripts.CaptureSaved();
                Assert.IsTrue(ModScripts.Lines.Any(l => l.error && l.text.Contains("table is too large")));
            });
        }

        [Test]
        public void StartupRevisionReconcilesOnNextSync()
        {
            WithScript("import('ModManager').SetEnabled('review_ten', false)", () =>
            {
                Assert.IsFalse(ModManager.IsEnabled(Id));
                ModScripts.Sync();
                CollectionAssert.DoesNotContain(ModScripts.RunningIds.ToArray(), Id);
            });
        }

        [Test]
        public void LoaderRejectsOtherManifest()
        {
            WriteMod("b", "other");
            WithScript("dofile('other:mod.json')", () =>
                Assert.IsTrue(ModScripts.Lines.Any(l => l.error && l.text.Contains("no script file"))));
        }

        [Test]
        public void FailingHookCallsOriginalOnce()
        {
            var previous = GameHooks.Notice;
            int calls = 0;
            try
            {
                GameHooks.Notice = text => { calls++; return true; };
                WithScript("game.hook('GameHooks','Notice',function(orig,text) orig(text) error('after') end)", () =>
                {
                    Assert.IsTrue(GameHooks.Notice("test"));
                    Assert.AreEqual(1, calls);
                    Assert.IsTrue(ModScripts.Lines.Any(l => l.error && l.text.Contains("after")));
                });
            }
            finally { GameHooks.Notice = previous; }
        }

        [Test]
        public void EventResultMustBeImmediate()
        {
            WithScript("return true", () =>
            {
                Assert.IsFalse(ModScripts.RunCode(Id, "game.wait(0.1) return 1", "test", null, null, out _, out _, false));
                Assert.IsTrue(ModScripts.RunCode(Id, "return 1", "test", null, null, out var answer, out var error, false), error);
                Assert.AreEqual(1d, answer);
            });
        }

        [TestCase("{'collisionBoxes':[{'center':[0,0,0],'size':[1e39,1,1]}]}")]
        [TestCase("{'camera':{'distance':1e39}}")]
        public void ShipRejectsFloatOverflow(string json)
        {
            Assert.Throws<ModJsonException>(() => ModShipView.CheckShip(JObject.Parse(json), "ship", null, "ships.json"));
        }

        [Test]
        public void ArchiveRejectsOversizeEntryBeforeAllocation()
        {
            string path = WriteZip(Path.Combine(ModsFolder, "test.zip"), true, ("entry", Bytes("abc")));
            byte[] data = File.ReadAllBytes(path);
            int central = Array.FindIndex(data, b => b == 0x50);
            while (central >= 0 && BitConverter.ToUInt32(data, central) != 0x02014b50)
                central = Array.IndexOf(data, (byte)0x50, central + 1);
            Assert.GreaterOrEqual(central, 0);
            BitConverter.GetBytes(1500000000).CopyTo(data, central + 24);
            File.WriteAllBytes(path, data);
            using var source = new ZipSource(path);
            Assert.Throws<ModFileException>(() => source.ReadBytes("entry"));
        }

        [Test]
        public void FolderManifestIgnoresCase()
        {
            string dir = Path.Combine(ModsFolder, "mixed");
            WriteFile(dir, "MOD.JSON", Bytes(Manifest(Id)));
            using var source = ModSource.Open(dir);
            Assert.IsNotNull(source);
        }

        [Test]
        public void BadSkyboxAndCloudComponentsAreHandled()
        {
            var mod = Open(WriteMod("m", Id));
            Assert.Throws<ModJsonException>(() => ModWorld.ParseSkyboxOf(mod, JObject.Parse("{'rotation':[{},0,0]}"), "sky"));
            var orbit = ModWorld.ParseOrbit(mod, JObject.Parse("{'gasClouds':{'clouds':[[{},0,0],[1,2,3]]}}"), "orbit", null);
            Assert.AreEqual(1, orbit.gasClouds.clouds.Count);
            StringAssert.Contains("gas cloud", AllMessages(mod));
        }
    }
}
