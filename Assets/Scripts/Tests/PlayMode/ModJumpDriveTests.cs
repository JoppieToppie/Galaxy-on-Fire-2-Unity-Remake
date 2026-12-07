using System.Collections;
using System.IO;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Modding;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class ModJumpDriveTests : PlayModeTest
    {
        [UnityTest]
        public IEnumerator MountedCustomDriveUsesMeshesTimingCostAndFailureRules()
        {
            string folder = Path.Combine(ModManager.UserFolder, "audit_jump");
            Directory.CreateDirectory(folder);
            void Write(string file, string json) => File.WriteAllText(Path.Combine(folder, file), json.Replace('\'', '"'));
            Write("mod.json", "{ 'id':'audit_jump', 'name':'Jump regression fixture', 'version':'1.0', 'author':'Tests' }");
            Write("items.json", "[{ 'id':'drive', 'base':85, 'jumpFx': { 'data':'fx.json', 'texture':'fx.png', 'scale':2, 'glow':3, 'meetMs':1000, 'meetDepth':10, 'endHoldMs':750, 'cellsFactor':3, 'noVoid':true, 'arrivalFx':true, 'failChance':1, 'failMax':1, 'failNoRoute':1, 'failHandling':0.4 } }]");
            Write("fx.json", "{ 'length_ms':2000, 'objects':[ { 'name':'audit_part', 'verts':[[0,0,0],[100,0,0],[0,0,100]], 'faces':[[0,1,2]], 'uvs':[[[0,0],[1,0],[0,1]]], 'keys': { 'posX':[[0,0],[1000,20]], 'extra':[[0,1],[2000,1]] } } ] }");
            var image = new Texture2D(2, 2);
            try { image.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white }); image.Apply(); File.WriteAllBytes(Path.Combine(folder, "fx.png"), image.EncodeToPNG()); }
            finally { Object.DestroyImmediate(image); }
            ModManager.Scan();
            ModManager.SetEnabled("audit_jump", true);
            var db = Database.Load();
            int drive = ModContent.ItemIndexOf("audit_jump:drive");
            Assert.GreaterOrEqual(drive, GameNames.OriginalItems);
            FreePlayAt(0);
            Session.ShipIndex = db.Ships.First(s => s.index < GameNames.OriginalShips && !db.HasIntegratedDrive(s.index)).index;
            Session.Equipment.RemoveAll(e => GalaxyMap.IsKhadorDrive(e.item));
            Session.Equipment.Add(new ItemStack(drive, 1));
            var spec = ModJumpFx.ActiveDrive();
            Assert.IsNotNull(spec, "a base-85 mod item is distinct from the standard drive itself");
            Assert.AreEqual(drive, spec.item);
            Assert.AreEqual(1, spec.parts.Count);
            Assert.IsTrue(spec.noVoid && spec.arrivalFx);
            yield return Load("Space");
            var level = Find<SpaceLevel>();
            level.EndStartSequence();
            var jump = level.Player.GetComponent<SystemJump>();
            int from = level.Database.Stations.Find(s => s.index == Session.StationIndex).system;
            var destination = level.Database.Stations.First(s => s.system != from);
            Session.ProgrammedStation = destination.index;
            bool free = Cheats.FreeJumps;
            try
            {
                Cheats.FreeJumps = false;
                Session.Equipment.Add(new ItemStack(GalaxyMap.KhadorDriveItem, 1));
                Assert.IsNull(ModJumpFx.ActiveDrive(), "the documented standard-drive precedence");
                int ordinary = GalaxyMap.EnergyCells(level.Database, from, destination.system, out _);
                Session.Equipment.RemoveAll(e => e.item == GalaxyMap.KhadorDriveItem);
                Assert.Greater(ordinary, 0);
                Assert.AreEqual(ordinary * 3, GalaxyMap.EnergyCells(level.Database, from, destination.system, out _), "cellsFactor reaches the cost calculator");
                Assert.IsTrue((bool)Invoke(jump, "RollFailure"), "failChance=1 reaches the real jump failure rule");
                Invoke(jump, "StartFailure");
                Assert.AreEqual(0.4f, level.Player.impairment, 0.001f, "failHandling reaches the player controller");
                Invoke(jump, "StopFailure");
                Invoke(jump, "StartKhadorScene");
                var fx = Find<ModJumpEffect>();
                Assert.IsNotNull(fx, "the actual SystemJump path instantiates the parsed mesh effect");
                var mesh = fx.GetComponentsInChildren<MeshFilter>().Single();
                Assert.AreEqual(3, mesh.sharedMesh.vertexCount);
                Assert.AreEqual(6, mesh.sharedMesh.triangles.Length, "both sides of the parsed triangle");
                Assert.IsNotNull(mesh.GetComponent<Renderer>().sharedMaterial);
                Assert.AreEqual(1000f, Get<float>(jump, "khadorHideMs"));
                Assert.AreEqual(2750f, Get<float>(jump, "animLength"), "data length plus endHoldMs");
                yield return Run(0.2f);
                Assert.Greater(mesh.transform.localPosition.x, 0.1f, "the parsed position keys animate in the real scene");
                Assert.IsTrue(Get<bool>(jump, "khadorModFx"));
            }
            finally { Cheats.FreeJumps = free; }
        }
    }
}
