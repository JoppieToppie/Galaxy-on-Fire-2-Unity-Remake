using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes09Tests : SavesModsTest
    {
        const BindingFlags Private = BindingFlags.Static | BindingFlags.NonPublic;

        [Test]
        public void LimitsRolesAndModels()
        {
            Assert.Throws<ModJsonException>(() => ExternalDockingRules.CheckShip(JObject.Parse("{'canHack':{}}"), "w", null, "ships.json"));
            var ship = new ShipData { dockingRole = "external" };
            ExternalDockingRules.ApplyShip(ship, new JObject());
            Assert.AreEqual("external", ship.dockingRole);
            ExternalDockingRules.ApplyShip(ship, JObject.Parse("{'DockingRole':null}"));
            Assert.IsNull(ship.dockingRole);
            Assert.IsFalse(GameModels.Is("gof2: ", out _));
            Assert.IsTrue(GameModels.Is("GOF2: ship_005_terran", out var name));
            Assert.AreEqual("ship_005_terran", name);
        }

        static byte[] Gif() => new byte[] {
            71,73,70,56,57,97, 2,0,1,0,128,0,0, 255,0,0,0,255,0,
            44,0,0,0,0,2,0,1,0,0, 2,2,76,1,0,59 };

        [Test]
        public void GifBoundsAndShortFrame()
        {
            var data = Gif();
            var frames = GifDecoder.Decode(data, out _, out _, out var error);
            Assert.IsNotNull(frames, error);
            Assert.AreEqual(255, frames[0].pixels[0].g);
            Assert.AreEqual(0, frames[0].pixels[1].a);
            data[6] = 0;
            data[7] = data[9] = 32;
            data[8] = 0;
            Assert.IsNull(GifDecoder.Decode(data, out _, out _, out error));
            StringAssert.Contains("large", error);
        }

        [Test]
        public void ImageDimensionsAndOrientation()
        {
            byte[] data = new byte[40];
            Bytes("AEimage").CopyTo(data, 0);
            data[8] = 1;
            data[9] = data[11] = 64;
            data[10] = data[12] = 156;
            Assert.IsFalse(ImageImport.DecodePixels(data, "a.aei", out _, out _, out _, out _));
            data = new byte[24];
            data[2] = data[12] = 2;
            data[14] = 1;
            data[16] = 24;
            data[17] = 0x30;
            data[20] = data[21] = 255;
            Assert.IsTrue(ImageImport.DecodePixels(data, "a.tga", out _, out _, out var pixels, out var error), error);
            Assert.AreEqual(255, pixels[0].b);
            Assert.AreEqual(255, pixels[1].r);
        }

        [Test]
        public void StatNamesAndRoaming()
        {
            Assert.AreEqual(60, ItemStats.IdOf("raceSpecific_guess"));
            Assert.AreEqual(61, ItemStats.IdOf("iconIndex_guess"));
            var m = new ModWorld.MobileSpec { roam = true, stayMinutes = 1, systemMinutes = 1 };
            m.route.Add(1);
            m.roamSystems.Add((1, new List<int> { 1 }));
            Assert.IsTrue(double.IsPositiveInfinity(MobileStations.LeavesSystemIn(m, 59)));
            m.roamSystems.Add((2, new List<int> { 2 }));
            for (int n = -10; n < 500; n++)
                Assert.AreNotEqual(MobileStations.HostAt(m, 7, n * 60), MobileStations.HostAt(m, 7, (n + 1) * 60));
        }

        [Test]
        public void DisabledEconomyStillValidatesFreighters()
        {
            Assert.Throws<ModJsonException>(() => ModAdvancedEconomy.ValidateConfiguration(null, null,
                JObject.Parse("{'enabled':false,'economyOnlyFreighters':'yes'}")));
        }

        [Test]
        public void GifVariantsAndVideoPlaceholder()
        {
            string dir = WriteMod("gif", "gif");
            WriteFile(dir, "f.gif", Gif());
            var mod = Open(dir);
            var anims = (IDictionary)typeof(ModAnimatedTextures).GetField("anims", Private).GetValue(null);
            try
            {
                var a = ModAnimatedTextures.Get(mod, "f.gif", true);
                var b = ModAnimatedTextures.Get(mod, "f.gif", false);
                Assert.IsNotNull(a);
                Assert.IsNotNull(b);
                Assert.AreNotSame(a, b);
                var type = typeof(ModAnimatedTextures).GetNestedType("Anim", BindingFlags.NonPublic);
                var placeholder = Activator.CreateInstance(type, true);
                type.GetField("target").SetValue(placeholder, a);
                anims["placeholder"] = placeholder;
                Assert.DoesNotThrow(() => ModAnimatedTextures.Tick(0));
            }
            finally { anims.Remove("placeholder"); ModAnimatedTextures.Release(); }
        }

        [Test]
        public void BadBackdropCannotChangeEarlierSettings()
        {
            WriteMod("a", "a", "1", "", ("backdrop.json", "{'planets':'star','planetGlow':3,'planetFlare':0.25}"));
            WriteMod("b", "b", "1", "", ("backdrop.json", "{'planetGlow':5,'planetFlare':'NaN'}"));
            ScanAndEnable("a", "b");
            Assert.IsTrue(ModBackdrop.StarPlanets(out float glow, out float flare));
            Assert.AreEqual(3f, glow);
            Assert.AreEqual(.25f, flare);
        }

        [Test]
        public void BlueprintPriceIsBounded()
        {
            var mod = OpenParsed(WriteMod("bp", "bp", "1", "", ("blueprints.json",
                "[{'id':'sample','item':1,'ingredients':[{'item':2}],'autocomplete':2147483648}]")));
            Assert.AreEqual(int.MaxValue, ModContent.Parse(mod).blueprints.Single().autocompletePrice);
        }

        [Test]
        public void CampaignAndDlcDiscoveryContinues()
        {
            WriteMod("a", "a", "1", "", ("campaign.json", "{'startStation':1,'startShip':1,'cargo':[{'item':1,'amount':{}}]}"),
                ("dlc.json", "{'quest':'broken','equipment':[{'item':1,'amount':{}}]}"));
            WriteMod("b", "b", "1", "", ("campaign.json", "{'startStation':1,'startShip':1}"), ("dlc.json", "{'quest':'story'}"));
            WriteMod("c", "c", "1", "", ("dlc.json", "{'quest':'story'}"));
            ScanAndEnable("a", "b", "c");
            Assert.AreEqual("b", ModCampaigns.All().Single().Id);
            Assert.AreEqual("b", ModDlcs.All().Single().Id);
            StringAssert.Contains("duplicate DLC", AllMessages(Installed("c")));
        }

        [Test]
        public void CatalogChecksEveryVersion()
        {
            Assert.IsNull(ModCatalog.Parse("{\"format\":{}}", out var error, out _));
            Assert.IsNotNull(error);
            WriteMod("b", "b", "1");
            ModManager.Scan();
            var a = new ModCatalog.Entry { id = "a", dependencies = { "b", "c" } };
            var b = new ModCatalog.Entry { id = "b", version = "2", dependencies = { "new" } };
            var c = new ModCatalog.Entry { id = "c", dependencies = { "b" } };
            var property = typeof(ModCatalog).GetProperty("Mods");
            var old = ModCatalog.Mods;
            try
            {
                property.SetValue(null, new[] { a, b, c });
                CollectionAssert.AreEqual(new[] { c }, ModCatalog.Needed(a, out var missing));
                Assert.IsEmpty(missing);
                c.dependencyVersions["b"] = "2";
                CollectionAssert.AreEqual(new[] { b, c }, ModCatalog.Needed(a, out missing));
                CollectionAssert.Contains(missing, "new");
                c.dependencyVersions["b"] = "3";
                CollectionAssert.DoesNotContain(ModCatalog.Needed(a, out missing), b);
                CollectionAssert.Contains(missing, "b");

                // Only the replaced version of b needs d version 2.
                WriteMod("d", "d", "1");
                ModManager.Scan();
                Installed("b").Manifest.dependencies.Add("d");
                Installed("b").Manifest.dependencyVersions["d"] = "2";
                var d = new ModCatalog.Entry { id = "d", version = "2" };
                property.SetValue(null, new[] { a, b, c, d });
                a.dependencies.Add("d");
                b.dependencies.Clear();
                c.dependencyVersions["b"] = "2";
                CollectionAssert.AreEqual(new[] { b, c }, ModCatalog.Needed(a, out missing));
                Assert.IsEmpty(missing);

                a.dependencies.Clear();
                a.dependencies.Add("b");
                Installed("b").Manifest.dependencies.Clear();
                Installed("b").Manifest.dependencies.Add("c");
                Installed("b").Manifest.dependencyVersions["c"] = "2";
                c.version = "2";
                CollectionAssert.AreEqual(new[] { b }, ModCatalog.Needed(a, out missing));
                Assert.IsEmpty(missing);
            }
            finally { property.SetValue(null, old); }
        }

        [Test]
        public void EmptyCharacterNamesAndLargeChannels()
        {
            var d = new ModCharacters.Def { id = "ada", name = new Dictionary<string, string> { ["en"] = "", ["de"] = "Ada" } };
            Assert.AreEqual("Ada", d.Name);
            Assert.AreEqual(-1, ModContent.TractorColorValue(JArray.Parse("[2147483648,0,0]")));
        }

        [Test]
        public void ItemAndShipFieldValidation()
        {
            var mod = OpenParsed(WriteMod("stock", "stock", "1", "", ("items.json", "[{'override':1,'stock':[1,2147483648]}]"),
                ("ships.json", "[{'override':1,'empResistance':1}]")));
            Assert.IsFalse(mod.Broken, AllMessages(mod));
            StringAssert.Contains("clamped", AllMessages(mod));
            StringAssert.DoesNotContain("unknown field \"empResistance\"", AllMessages(mod));
            int i = 0;
            foreach (string field in new[] { "'vosskOnly':'0'", "'availability':{'blueprints':{}}", "'price':[100,{}]" })
            {
                string id = "bad" + i++;
                var bad = OpenParsed(WriteMod(id, id, "1", "", ("items.json", "[{'override':1," + field + "}]")));
                Assert.IsTrue(bad.Broken, field);
            }
            var parts = ModContent.ReadSubsystems(null, mod, JArray.Parse("[{'position':[{},0,0]},{'position':[1,2,3]}]"), "ships.json", "object", false);
            Assert.AreEqual(1, parts.Count);
        }

        [Test]
        public void ClonePreservesRestrictionsAndSeparatesPrecision()
        {
            var item = new ItemData { allowedClasses = new[] { "fighter" }, exactAttrs = new Dictionary<int, float> { [9] = 1.5f } };
            var clone = (ItemData)typeof(ModContent).GetMethod("Clone", Private).Invoke(null, new object[] { item });
            CollectionAssert.AreEqual(item.allowedClasses, clone.allowedClasses);
            Assert.AreNotSame(item.allowedClasses, clone.allowedClasses);
            typeof(ModContent).GetMethod("ApplyFields", Private).Invoke(null, new object[] { clone, JObject.Parse("{'attributes':{'9':20}}"), false });
            Assert.AreEqual(20f, clone.AttrF(9));
            Assert.AreEqual(1.5f, item.exactAttrs[9]);
        }

        [Test]
        public void EncounterValidation()
        {
            int i = 0;
            foreach (string field in new[] { "'security':[2147483648]", "'bosses':[{'ship':1,'raiders':{}}]" })
            {
                string id = "bad" + i++;
                var mod = OpenParsed(WriteMod(id, id, "1", "", ("encounters.json", "[{'override':'pirates'," + field + "}]")));
                Assert.IsTrue(mod.Broken, field);
            }
        }

        [Test]
        public void RandomFrameZeroAndVariantCycle()
        {
            Assert.AreEqual(0, ModFxPart.FrameAt(8, 0, 0, 400, 300, true));
            Assert.AreEqual(6, ModFxPart.FrameAt(8, 0, 0, 400, 300));
            var root = new GameObject();
            try
            {
                var part = root.AddComponent<ModFxPart>();
                part.cycle = true;
                part.cycleKey = Guid.NewGuid().ToString();
                part.variants = new Renderer[3];
                for (int i = 0; i < 3; i++)
                {
                    var child = new GameObject();
                    child.transform.SetParent(root.transform);
                    part.variants[i] = child.AddComponent<MeshRenderer>();
                }
                part.Restart();
                part.Restart();
                part.variants = part.variants.Take(2).ToArray();
                part.Restart();
                Assert.AreEqual(1, part.variants.Count(r => r.enabled));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void MaterialExtrasWithoutImages()
        {
            string json = Q("{'asset':{'version':'2.0'},'materials':[{'name':'Hull','extras':{'unlit':{}}},{'name':'Hull','extras':{'additive':true}}]}");
            byte[] bytes = Bytes(json.PadRight((json.Length + 3) & ~3));
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(0x46546c67);
            writer.Write(2);
            writer.Write(20 + bytes.Length);
            writer.Write(bytes.Length);
            writer.Write(0x4e4f534a);
            writer.Write(bytes);
            var result = ModGlbImages.Strip(stream.ToArray());
            Assert.IsTrue(result.unlit.ContainsKey(result.materialKeys[0]));
            Assert.IsFalse(result.glow.ContainsKey(result.materialKeys[0]));
            Assert.IsTrue(result.glow.ContainsKey(result.materialKeys[1]));
        }

        [Test]
        public void LocalPathsAndManifestSignatures()
        {
            var mod = Open(WriteMod("test", "test", "1", "", ("A/B.png", "data")));
            Assert.IsTrue(File.Exists(mod.LocalFile("a/b.png")));
            string added = Path.Combine(mod.Source.Location, "added.wav");
            File.WriteAllText(added, "new");
            Assert.AreEqual(added, mod.LocalFile("added.wav"));
            Assert.IsNull(mod.LocalFile("../added.wav"));
            var other = new ModInfo(new ModManifest { id = "test", version = "1", disableStationFacilities = true }, mod.Source);
            Assert.AreNotEqual(mod.NetHash, other.NetHash);
            string zip = WriteZip(Path.Combine(ModsFolder, "mod.zip"), false,
                ("mod.json", Bytes(Manifest("zip"))), ("../escape.png", Dummy));
            Assert.IsNull(Open(zip).LocalFile("../escape.png"));
        }

        [Test]
        public void JsonAndSheetValidation()
        {
            Assert.IsFalse(ModManifest.ValidId("raid\n"));
            Assert.IsTrue(ModManifest.ValidId("raid"));
            var mod = Open(WriteMod("sample", "sample", "1",
                ",'animatedTextures':{'a':{'sheet':[2147483648,1]},'b':{'sheet':[2,1],'fps':1e-45}}",
                ("bad.json", "{} {}"), ("good.json", "{} // note")));
            Assert.IsNull(mod.Manifest.Sheet("a"));
            Assert.IsNull(mod.Manifest.Sheet("b"));
            Assert.Throws<ModJsonException>(() => ModJson.Read(mod.Source, "bad.json"));
            Assert.DoesNotThrow(() => ModJson.Read(mod.Source, "good.json"));
            Assert.AreEqual(int.MaxValue, ModJson.Int(JObject.Parse("{'n':2147483648.0}"), "n", 0, "f"));
            Assert.Throws<ModJsonException>(() => ModJson.Strings(JObject.Parse("{'d':{}}"), "d"));
            CollectionAssert.AreEqual(new[] { "a" }, ModJson.Strings(JObject.Parse("{'d':'a'}"), "d"));
            Assert.AreEqual(1, ModJumpFx.HullAfterFailure(100, 100, 1, 0));
        }

        [Test]
        public void ReplacingCanonicalArchiveKeepsDiscoveryPriority()
        {
            string target = Path.Combine(ModsFolder, "test.zip");
            WriteZip(target, false, ("mod.json", Bytes(Manifest("test", "1"))));
            WriteZip(Path.Combine(ModsFolder, "test0.zip"), false, ("mod.json", Bytes(Manifest("test", "2"))));
            ModManager.Scan();
            string picked = WriteZip(Path.Combine(Sandbox, "incoming.zip"), false, ("mod.json", Bytes(Manifest("test", "3"))));
            var manifest = new ModManifest { id = "test", version = "3" };
            Assert.AreEqual(target, ModImport.Install(picked, "incoming.zip", manifest, out var error), error);
            Assert.AreEqual("3", ModManager.Find("test").Version);
        }

        [Test]
        public void RefreshKeepsArchivesReadable()
        {
            WriteZip(Path.Combine(ModsFolder, "good.zip"), false, ("mod.json", Bytes(Manifest("good"))), ("sample.txt", Bytes("ok")));
            ScanAndEnable("good");
            WriteMod("bad", "bad", "1", ",'dependencies':{}");
            ModManager.Scan();
            Assert.IsTrue(Installed("bad").Broken);
            Assert.AreEqual("ok", ModManager.UserMods.Single().Source.ReadText("sample.txt"));
        }

        [Test]
        public void CyclesAndBuilderDependencies()
        {
            WriteMod("a", "a", "1", ",'dependencies':['b']");
            WriteMod("b", "b", "1", ",'dependencies':['a']");
            WriteMod("c", "c");
            WriteMod("d", "d", "1", ",'dependencies':['c']");
            string project = WriteMod("project", "project", "1", ",'dependencies':['d']");
            ModManager.Scan();
            var resolved = (List<ModInfo>)typeof(ModManager).GetMethod("Resolve", Private).Invoke(null,
                new object[] { new List<string> { "a", "b" } });
            Assert.IsEmpty(resolved);
            try
            {
                ModManager.SetBuilderProject(project);
                CollectionAssert.AreEqual(new[] { "c", "d", "project" }, ModManager.UserMods.Select(m => m.Id));
            }
            finally { ModManager.SetBuilderProject(null); }
        }
    }
}
