using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes11Tests : SavesModsTest
    {
        static byte[] Mesh(int parts = 1, int depth = 0, bool invalid = false)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(Encoding.ASCII.GetBytes(invalid ? "V4AEMesh" : "V3AEMesh"));
            writer.Write((ushort)0);
            writer.Write((ushort)parts);
            for (int i = 0; i <= depth; i++)
            {
                writer.Write(new byte[12]);
                writer.Write((ushort)3);
                if (invalid) writer.Write(float.NaN); else writer.Write(0);
                foreach (int n in new[] { 0, 0, 10, 0, 0, 0, 0, 10 }) writer.Write(n);
                writer.Write(new byte[16]);
                for (int k = 0; k < 3; k++) writer.Write((short)-1);
                if (invalid) writer.Write((ushort)0);
                writer.Write((ushort)(i < depth ? 1 : 0));
            }
            return stream.ToArray();
        }

        [Test]
        public void TruncatedHullRetainsGeometryWithWarning()
        {
            var mesh = AemImport.Read(Mesh(2), out string error);
            Assert.NotNull(mesh, error);
            Assert.IsTrue(mesh.truncated);
            Assert.AreEqual(1, mesh.Triangles);
        }

        [Test]
        public void InvalidPositionsAndDeepNestingFail()
        {
            Assert.IsNull(AemImport.Read(Mesh(invalid: true), out string error));
            StringAssert.Contains("finite", error);
            Assert.IsNull(AemImport.Read(Mesh(depth: 10000), out error));
            StringAssert.Contains("nesting limit", error);
        }

        [Test]
        public void RootPatchNeedsExplicitPath()
        {
            var op = new JObject { ["op"] = "set", ["value"] = new JObject { ["a"] = 1 } };
            var ops = new JArray(op);
            Assert.IsNull(EntryPatch.Apply(new JObject(), ops, out string error));
            StringAssert.Contains("path", error);
            op["path"] = "";
            Assert.AreEqual(1, (int)EntryPatch.Apply(new JObject(), ops, out _)["a"]);
        }

        static AemImport.Model Grid(int size)
        {
            var m = new AemImport.Model { hasUvs = false, hasNormals = false };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = m.positions.Count;
                    m.positions.Add(new Vector3(x, y, 0));
                    if (x > 0 && y > 0) m.indices.AddRange(new[] { i - size - 1, i - size, i, i - size - 1, i, i - 1 });
                }
            return m;
        }

        [Test]
        public void CollinearFaceDoesNotChangeReduction()
        {
            var m = Grid(4);
            var pos = m.positions.ToArray();
            var expected = MeshSimplifier.Simplify(pos, m.indices.ToArray(), 0.5f);
            m.indices.AddRange(new[] { 0, 1, 2 });
            CollectionAssert.AreEqual(expected, MeshSimplifier.Simplify(pos, m.indices.ToArray(), 0.5f));
        }

        static JObject RootOf(byte[] glb) => JObject.Parse(Encoding.UTF8.GetString(glb, 20, BitConverter.ToInt32(glb, 12)));

        static JObject Optimize(byte[] glb)
        {
            string path = Path.Combine(GamePaths.Data, "grid.glb");
            File.WriteAllBytes(path, glb);
            var job = new ModOptimizer(GamePaths.Data, new[] { "grid.glb" }, new ModOptimizer.Options { triangles = 0.5f });
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!job.Finished && timer.Elapsed.TotalSeconds < 30) { job.Step(); System.Threading.Thread.Sleep(1); }
            Assert.IsTrue(job.Finished);
            Assert.IsNull(job.Results.Single().error);
            Assert.AreEqual(ModOptimizer.CountTriangles(path), job.Results.Single().trianglesAfter);
            return RootOf(File.ReadAllBytes(path));
        }

        [Test]
        public void DegenerateReductionCannotEmptyThePrimitive()
        {
            var mesh = Grid(10);
            for (int i = 0; i < mesh.positions.Count; i++) mesh.positions[i] = Vector3.zero;
            var root = Optimize(AemImport.ToGlb(mesh, "flat"));
            int idx = (int)root["meshes"][0]["primitives"][0]["indices"];
            Assert.Greater((int)root["accessors"][idx]["count"], 0);
        }

        [Test]
        public void SharedIndicesStayIndependentAndColoursAligned()
        {
            var grid = Grid(30);
            byte[] glb = AemImport.ToGlb(grid, "grid");
            var root = RootOf(glb);
            int offset = 28 + BitConverter.ToInt32(glb, 12);
            var bin = glb.Skip(offset).ToList();
            var primitives = (JArray)root["meshes"][0]["primitives"];
            var first = (JObject)primitives[0];
            var other = (JObject)first.DeepClone();
            primitives.Add(other);
            var accessors = (JArray)root["accessors"];
            var views = (JArray)root["bufferViews"];
            var pos = (JObject)accessors[(int)first["attributes"]["POSITION"]].DeepClone();
            other["attributes"]["POSITION"] = accessors.Count;
            accessors.Add(pos);
            // Share indices only. Keeping the original position view alive as well as two
            // compacted copies would make the output larger, so the optimizer would discard it.
            var source = (JObject)views[(int)pos["bufferView"]];
            var copy = (JObject)source.DeepClone();
            copy["byteOffset"] = bin.Count;
            bin.AddRange(bin.GetRange((int?)source["byteOffset"] ?? 0, (int)source["byteLength"]));
            pos["bufferView"] = views.Count;
            views.Add(copy);
            var small = (JObject)pos.DeepClone();
            small["bufferView"] = views.Count;
            views.Add(new JObject { ["buffer"] = 0, ["byteOffset"] = bin.Count, ["byteLength"] = 30 * 12 });
            bin.AddRange(new byte[30 * 12]);
            small["count"] = 30;
            primitives.Add(new JObject { ["attributes"] = new JObject { ["POSITION"] = accessors.Count } });
            accessors.Add(small);
            first["attributes"]["COLOR_0"] = accessors.Count;
            accessors.Add(new JObject { ["bufferView"] = views.Count, ["componentType"] = 5121, ["normalized"] = true,
                ["count"] = grid.positions.Count, ["type"] = "VEC3" });
            views.Add(new JObject { ["buffer"] = 0, ["byteOffset"] = bin.Count, ["byteStride"] = 4,
                ["byteLength"] = grid.positions.Count * 4, ["target"] = 34962 });
            bin.AddRange(new byte[grid.positions.Count * 4]);
            root["buffers"][0]["byteLength"] = bin.Count;
            var json = Encoding.UTF8.GetBytes(root.ToString(Newtonsoft.Json.Formatting.None)).ToList();
            while (json.Count % 4 != 0) json.Add(32);
            using var output = new MemoryStream();
            using var w = new BinaryWriter(output);
            w.Write(0x46546c67); w.Write(2); w.Write(28 + json.Count + bin.Count);
            w.Write(json.Count); w.Write(0x4e4f534a); w.Write(json.ToArray());
            w.Write(bin.Count); w.Write(0x004e4942); w.Write(bin.ToArray());
            root = Optimize(output.ToArray());
            primitives = (JArray)root["meshes"][0]["primitives"];
            Assert.AreNotEqual((int)primitives[0]["indices"], (int)primitives[1]["indices"]);
            int colour = (int)primitives[0]["attributes"]["COLOR_0"];
            int view = (int)root["accessors"][colour]["bufferView"];
            Assert.AreEqual(4, (int)root["bufferViews"][view]["byteStride"]);
        }

        [Test]
        public void OddEdgesContributeToAlpha()
        {
            int w = 3, h = 2;
            var pixels = Enumerable.Repeat(new Color32(255, 255, 255, 255), 6).ToArray();
            pixels[2].a = 0;
            Assert.IsTrue(ModOptimizer.UsesAlpha(ModOptimizer.Halve(pixels, ref w, ref h)));
        }

        [Test]
        public void OmittedMountsAndNonDefaultMaterialSurvive()
        {
            var s = new ProjectShip(JObject.Parse(Q("{'id':'x','model':'gof2:ship_000_midorian','materials':[{'diffuse':'a.png','smoothness':0.2}]}")));
            s.SetHullTexture("diffuse", null);
            Assert.IsNull(s.ToJson()["mounts"]);
            Assert.AreEqual(0.2, (double)s.ToJson()["materials"][0]["smoothness"]);
            s.ClearMounts();
            Assert.NotNull(s.ToJson()["mounts"]);
        }

        [Test]
        public void QualifiedOverridesAndNoOpRenameKeepLoadouts()
        {
            var p = ModProject.Create("Ships", "tests");
            var first = new ProjectShip(new JObject { ["override"] = "a:first" });
            var second = new ProjectShip(new JObject { ["override"] = "a:second" });
            Assert.AreNotEqual(first.Ref, second.Ref);
            p.SetLoadout(first, Stacks((1, 2)));
            p.RenameRef(first.Ref, first.Ref);
            Assert.AreEqual(1, p.Loadout(first).Count);
            Assert.IsNull(p.Loadout(second));
        }

        [Test]
        public void OnlyUniqueOverrideInheritsLegacySettings()
        {
            var p = ModProject.Create("Legacy", "tests");
            p.Ships.Clear();
            p.Ships.Add(new ProjectShip(new JObject { ["override"] = "a:first" }));
            p.Save();
            File.WriteAllText(Path.Combine(p.Folder, ModProject.BuilderFile),
                Q("{'lastShip':'override:-1','iconTurns':{'override:-1':90}}"));
            var single = ModProject.Load(p.Folder);
            Assert.AreEqual("override:a:first", single.LastShip);
            Assert.AreEqual(90, single.IconTurn(single.Ships[0]));
            File.WriteAllText(Path.Combine(p.Folder, ModContent.ShipsFile), Q("[{'override':'a:first'},{'override':'a:second'}]"));
            var shared = ModProject.Load(p.Folder);
            Assert.AreEqual(0, shared.IconTurn(shared.Ships[0]));
            Assert.AreEqual(0, shared.IconTurn(shared.Ships[1]));
        }

        [Test]
        public void FailedBackupDoesNotRecordHistory()
        {
            var p = ModProject.Create("History", "tests");
            using var history = new ModProjectHistory(p);
            string store = Directory.GetDirectories(ModProjectHistory.StoreRoot).Single();
            Directory.Delete(store, true);
            WriteFile(p.Folder, "icons/test.png", Dummy);
            Assert.Catch<IOException>(() => history.Commit());
            Assert.AreEqual(0, history.UndoCount);
            Assert.IsTrue(File.Exists(Path.Combine(p.Folder, "icons/test.png")));
        }

        [Test]
        public void LockedAssetKeepsUndoStep()
        {
            if (Path.DirectorySeparatorChar != '\\') Assert.Ignore("Windows delete sharing");
            var p = ModProject.Create("Locked", "tests");
            using var history = new ModProjectHistory(p);
            WriteFile(p.Folder, "icons/test.png", Dummy);
            history.Commit();
            using var locked = File.Open(Path.Combine(p.Folder, "icons/test.png"), FileMode.Open, FileAccess.Read, FileShare.None);
            Assert.Catch<IOException>(() => history.Undo());
            Assert.AreEqual(1, history.UndoCount);
        }

        sealed class Source : ModSource
        {
            public override IReadOnlyList<string> Files => new[] { "../.X.import/a.txt", "mod.json" };
            public override byte[] ReadBytes(string path) => Encoding.UTF8.GetBytes("{}");
        }

        [Test]
        public void CopyStaysInsideStaging()
        {
            string folder = ModProject.CopyMod(new Source(), ModProject.Root, "x", null, out string error);
            Assert.NotNull(folder, error);
            Assert.IsFalse(File.Exists(Path.Combine(ModProject.Root, ".X.import/a.txt")));
        }

        [Test]
        public void InvalidConfigReturnsAnExportError()
        {
            var p = ModProject.Create("Config", "tests");
            File.WriteAllText(Path.Combine(p.Folder, ModFlight.File), "{");
            Assert.IsNull(p.Export(out string error));
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void ReplacingExportKeepsTextureCache()
        {
            var p = ModProject.Create("Cache", "tests");
            WriteMod("old", p.Id);
            ModManager.Scan();
            string cache = Path.Combine(ModTextureCache.Root, p.Id);
            Directory.CreateDirectory(cache);
            Assert.NotNull(p.Export(out string error), error);
            Assert.IsTrue(Directory.Exists(cache));
        }

        [Test]
        public void ProjectIdSurvivesFolderRename()
        {
            var p = ModProject.Create("Alpha", "tests");
            Directory.Move(p.Folder, Path.Combine(ModProject.Root, "zeta"));
            Assert.AreNotEqual(p.Id, ModProject.Create("Alpha", "tests").Id);
        }

        [Test]
        public void InvalidListsBlockSave()
        {
            var p = ModProject.Create("Lists", "tests");
            string file = Path.Combine(p.Folder, "items.json");
            File.WriteAllText(file, "{}");
            p = ModProject.Load(p.Folder);
            Assert.IsNotNull(p.LoadError);
            Assert.Throws<IOException>(() => p.Save());
            Assert.AreEqual("{}", File.ReadAllText(file));
        }

        [Test]
        public void CaseCollidingQuestsBlockSave()
        {
            var p = ModProject.Create("Quests", "tests");
            WriteFile(p.Folder, "events/a.gof2mission", Bytes("{}"));
            if (File.Exists(Path.Combine(p.Folder, "events/A.gof2mission"))) Assert.Ignore("Case insensitive volume");
            WriteFile(p.Folder, "events/A.gof2mission", Bytes("{}"));
            Assert.NotNull(ModProject.Load(p.Folder).LoadError);
        }

        [Test]
        public void LegacyGraphReservesName()
        {
            var p = ModProject.Create("Names", "tests");
            WriteFile(p.Folder, "events/intro.gof2netevent", Bytes("{}"));
            Assert.AreNotEqual("intro", p.QuestNameFor("Intro"));
        }

        [Test]
        public void FailedCopiesLeaveAudioAndSkin()
        {
            var p = ModProject.Create("Copies", "tests");
            WriteFile(p.Folder, "music/song.ogg", Dummy);
            WriteFile(p.Folder, "textures/skin.png", Dummy);
            string missing = Path.Combine(p.Folder, "missing.png");
            Assert.Catch<IOException>(() => p.SetAudio("music", "song", missing));
            Assert.Catch<IOException>(() => p.SetSkinTexture("skin", missing));
            CollectionAssert.AreEqual(Dummy, File.ReadAllBytes(Path.Combine(p.Folder, "music/song.ogg")));
            CollectionAssert.AreEqual(Dummy, File.ReadAllBytes(Path.Combine(p.Folder, "textures/skin.png")));
        }

        [Test]
        public void RemovedRaceClearsNpcReference()
        {
            var p = ModProject.Create("Races", "tests");
            var race = p.AddRace("Test");
            var npc = p.AddNpcShipOverride("battleship");
            npc.Race = p.Key(race.Id);
            Assert.AreEqual(1, p.RaceUses(race));
            p.RemoveRace(race);
            Assert.IsNull(npc.Race);
        }

        [Test]
        public void RenamePublishesLuaWithManifest()
        {
            var p = ModProject.Create("Previous", "tests");
            WriteFile(p.Folder, "scripts/main.lua", Bytes("require('previous:lib.util')\n-- 'previous:comment'\nreturn previous:run()"));
            var next = p.ChangeId("changed", out string error);
            Assert.NotNull(next, error);
            string lua = File.ReadAllText(Path.Combine(next.Folder, "scripts/main.lua"));
            StringAssert.Contains("changed:lib.util", lua);
            StringAssert.Contains("previous:run()", lua);
            StringAssert.Contains("previous:comment", lua);
        }

        [Test]
        public void FailedRenameKeepsOldIdentity()
        {
            var p = ModProject.Create("Previous", "tests");
            WriteFile(p.Folder, "other.json", Bytes("{'ship':'previous:x'}"));
            using var locked = File.Open(Path.Combine(p.Folder, "other.json"), FileMode.Open, FileAccess.Read, FileShare.None);
            Assert.IsNull(p.ChangeId("changed", out _));
            Assert.AreEqual("previous", JObject.Parse(File.ReadAllText(Path.Combine(p.Folder, "mod.json")))["id"].ToString());
            Assert.IsEmpty(p.PreviousIds);
        }

        [Test]
        public void OnlyOneQuestWithTheSameNameIsOffered()
        {
            var p = ModProject.Create("Own", "tests");
            p.AddQuest("intro", new JObject());
            WriteMod("other", "other", files: new[] { ("events/intro.gof2mission", "{}") });
            ModManager.Scan();
            Assert.AreEqual(1, ModRefs.List(RefKind.Quest, p).Count(x => x.value == "intro"));
        }

        [Test]
        public void GuideCountCannotOverflow()
        {
            string folder = ModProject.Create("Guide", "tests").Folder;
            File.WriteAllText(Path.Combine(folder, "guide.md"), "one\ntwo\nthree");
            var before = ModdingGuide.FolderOverride;
            try
            {
                ModdingGuide.FolderOverride = folder;
                ModdingGuide.Forget();
                StringAssert.Contains("three", ModdingGuide.Range("guide.md", 2, int.MaxValue));
            }
            finally { ModdingGuide.FolderOverride = before; ModdingGuide.Forget(); }
        }

        [Test]
        public void OversizedEntryIsRejected()
        {
            string file = Path.Combine(GamePaths.Data, "big.zip");
            using (var zip = new ZipArchive(File.Create(file), ZipArchiveMode.Create))
            using (var output = zip.CreateEntry("big.aei").Open())
            {
                var block = new byte[1024 * 1024];
                for (int i = 0; i < 257; i++) output.Write(block, 0, block.Length);
            }
            var result = OriginalModImport.Import(file, null, null, null);
            StringAssert.Contains("limit", result.error);
        }

        [Test]
        public void DuplicateHullsAndBadMapsAreReported()
        {
            string path = WriteZip(Path.Combine(GamePaths.Data, "ships.zip"), false,
                ("ship_000_midorian.aem", Mesh()), ("ship_00.aem", Mesh()), ("ship_000_midorian_normal_specular.aei", new byte[10]));
            var p = ModProject.Create("Hulls", "tests");
            var result = OriginalModImport.Import(path, p, new Database(), new Dictionary<string, int> { ["ship_000_midorian"] = 0 });
            Assert.IsNull(result.error);
            Assert.AreEqual(1, p.Ships.Count);
            Assert.IsTrue(result.unused.Contains("ship_00.aem"));
            Assert.IsTrue(result.unused.Any(x => x.Contains("normal_specular")));
        }

        [Test]
        public void ShortAtlasNameDoesNotBreakImport()
        {
            string path = WriteZip(Path.Combine(GamePaths.Data, "atlas.zip"), false,
                ("ship_00.aem", Mesh()), ("tex_ships.aei", new byte[10]));
            var result = OriginalModImport.Import(path, ModProject.Create("Atlas", "tests"), new Database(),
                new Dictionary<string, int> { ["ship_000_midorian"] = 0 });
            Assert.IsNull(result.error);
            Assert.NotNull(result.project);
        }

        [Test]
        public void IntegersAndExplicitOverrideFlagsRoundTrip()
        {
            Assert.AreEqual(16777217, new ProjectCampaign(new JObject { ["credits"] = 16777217 }).Credits);
            var npc = new ProjectNpcShip(new JObject { ["override"] = "battleship" }) { Missiles = true, Retreat = false };
            Assert.IsTrue((bool)npc.Json["missiles"]);
            Assert.IsFalse((bool)npc.Json["retreat"]);
            var system = new ProjectSystem(new JObject { ["override"] = 1 }) { Visible = true };
            Assert.IsTrue((bool)system.Json["visible"]);
        }
    }
}
