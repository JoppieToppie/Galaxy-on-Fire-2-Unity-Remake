// ModWeaponsTests.cs
// Feature: Modding/README.md "Weapon effects" (ModWeapons.Defs, the items.json "fx" entries): a turret's own model ("turret":
// a file, or { "model", "muzzle", "shotStart", "scale" }), a part borrowed from another item ("item") and resized ("scale"), a sound
// taken from another item ("shot": a number), a Rite's looks ("rite": a JSON file of effects and sounds), and their refusals. Only the parsing: the models aren't loaded here.

using System.Linq;
using GoF2Remake.Modding;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class ModWeaponsTests : SavesModsTest
    {
        const string Mod = "t_fx";

        ModWeapons.Def DefOf(string fxJson, params (string path, string text)[] files)
        {
            var all = files.Append(("items.json", "[ { 'id': 'mat', 'base': 182, 'name': 'Missile turret', 'fx': " + fxJson + " } ]")).ToArray();
            WriteMod("fx", Mod, "1.0", "", all);
            ScanAndEnable(Mod);
            var defs = ModDefs();
            return defs.Count == 1 ? defs[0] : null;
        }

        // A mod's own "impact" on a rocket shows where it hits, in place of the game's burst (WeaponFx.modImpact).
        [Test]
        public void AModsImpactShowsWhereAMissileHits()
        {
            var fx = UnityEngine.ScriptableObject.CreateInstance<Flight.WeaponFx>();
            fx.impact = new UnityEngine.GameObject("impact");
            fx.modImpact = true;
            var root = new UnityEngine.GameObject("fx root").transform;
            try
            {
                var gun = new Flight.Gun(Data.Database.Shared.Items[31], UnityEngine.Vector3.zero, true);
                Assert.IsTrue(gun.IsMissile);
                var rig = new Flight.GunRig(gun, fx, root, null);
                Assert.IsFalse(root.Cast<UnityEngine.Transform>().Any(t => t.gameObject.activeSelf));
                rig.ShowImpact(new UnityEngine.Vector3(1f, 2f, 3f));
                var shown = root.Cast<UnityEngine.Transform>().Single(t => t.gameObject.activeSelf);
                Assert.AreEqual(new UnityEngine.Vector3(1f, 2f, 3f), shown.position);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root.gameObject);
                UnityEngine.Object.DestroyImmediate(fx.impact);
                UnityEngine.Object.DestroyImmediate(fx);
            }
        }

        [Test]
        public void ATurretModelWithItsMuzzleAndShotStart()
        {
            var d = DefOf("{ 'turret': { 'model': 'models/t.glb', 'muzzle': 28, 'shotStart': 32 } }", ("models/t.glb", "glb"));
            Assert.IsNotNull(d, AllMessages(Installed(Mod)));
            Assert.AreEqual("models/t.glb", d.turretModel);
            Assert.AreEqual(28f, d.turretMuzzle);
            Assert.AreEqual(32f, d.turretShot);
        }

        [Test]
        public void ATurretModelTakesMaterialsLikeAShip()
        {
            // (Chorus's turrets: their trim sheets through a ship's "materials" entries, "chorus" blocks included)
            var d = DefOf("{ 'turret': { 'model': 'models/t.glb', 'materials': [ { 'material': 'trim', 'chorus': { 'kind': 'trim', 'palette': 'p.png' } }, { 'material': 'lights', 'emissionColor': [1, 0, 0] } ] } }",
                ("models/t.glb", "glb"));
            Assert.IsNotNull(d, AllMessages(Installed(Mod)));
            Assert.AreEqual(2, d.turretMaterials.Count);
            Assert.AreEqual("trim", d.turretMaterials[0].material);
            Assert.IsTrue(d.turretMaterials[0].chorus.On);
            Assert.AreEqual(1f, d.turretMaterials[1].emissionColor[0]);
        }

        [Test]
        public void ATurretModelAsAFileKeepsTheBaseOffsets()
        {
            var d = DefOf("{ 'turret': 'models/t.glb' }", ("models/t.glb", "glb"));
            Assert.AreEqual("models/t.glb", d.turretModel);
            Assert.AreEqual(-1f, d.turretMuzzle);
            Assert.AreEqual(-1f, d.turretShot);
        }

        [Test]
        public void ATurretModelWithItsScale()
        {
            var d = DefOf("{ 'turret': { 'model': 'models/t.glb', 'scale': 2.5 } }", ("models/t.glb", "glb"));
            Assert.AreEqual(2.5f, d.turretScale);
            Assert.AreEqual(1f, DefOf("{ 'turret': 'models/t.glb' }", ("models/t.glb", "glb")).turretScale, "as made");
        }

        [Test]
        public void ATurretModelMovedOffItsMount()
        {
            var d = DefOf("{ 'turret': { 'model': 'models/t.glb', 'offset': [10, -20, 30] } }", ("models/t.glb", "glb"));
            Assert.AreEqual(new UnityEngine.Vector3(10f, -20f, 30f), d.turretOffset);
            Assert.IsTrue(d.TurretReshaped);
        }

        [Test]
        public void TheBaseTurretResizedWithoutAModel()
        {
            var d = DefOf("{ 'turret': { 'scale': 1.5, 'offset': [0, 40, 0] } }");
            Assert.IsNotNull(d, AllMessages(Installed(Mod)));
            Assert.IsNull(d.turretModel, "the base item's model");
            Assert.AreEqual(1.5f, d.turretScale);
            Assert.IsTrue(d.TurretReshaped);
        }

        [Test]
        public void AnEmptyTurretIsRefused()
        {
            Assert.IsNull(DefOf("{ 'turret': { } }"));
            StringAssert.Contains("needs \"model\"", AllMessages(Installed(Mod)));
            Assert.IsNull(DefOf("{ 'turret': { 'model': 'models/t.glb', 'offset': [1, 2] } }", ("models/t.glb", "glb")));
            StringAssert.Contains("\"offset\" is [x, y, z]", AllMessages(Installed(Mod)));
        }

        [Test]
        public void ATurretScaleOfZeroIsRefused()
        {
            Assert.IsNull(DefOf("{ 'turret': { 'model': 'models/t.glb', 'scale': 0 } }", ("models/t.glb", "glb")));
            StringAssert.Contains("\"scale\" must be above 0", AllMessages(Installed(Mod)));
        }

        [Test]
        public void ARitesLooksAreAFileOfEffectsAndSounds()
        {
            const string rite = "{ \"vanish\": { \"emitters\": [ { \"image\": \"fx/spark.png\", \"bursts\": [0, 20], \"life\": [0.2, 0.4] } ] }, " +
                                "\"appearSound\": [\"audio/appear.ogg\"], \"fury\": { \"emitters\": [ { \"rate\": 5 } ] }, " +
                                "\"healSound\": [\"audio/appear.ogg\"] }";
            var d = DefOf("{ 'rite': 'fx/rite.json' }", ("fx/rite.json", rite), ("audio/appear.ogg", "ogg"));
            Assert.AreEqual(1, d.rite.fury.emitters.Length, "an upgrade's part");
            CollectionAssert.AreEqual(new[] { "audio/appear.ogg" }, d.rite.healSound);
            Assert.IsNotNull(d, AllMessages(Installed(Mod)));
            Assert.AreEqual(1, d.rite.vanish.emitters.Length);
            Assert.AreEqual(20f, d.rite.vanish.emitters[0].bursts[1]);
            CollectionAssert.AreEqual(new[] { "audio/appear.ogg" }, d.rite.appearSound);
            Assert.IsNull(d.rite.hit?.emitters, "a part left out");
            Assert.IsNull(DefOf("{ 'rite': 'fx/none.json' }"));
            StringAssert.Contains("aren't in the mod", AllMessages(Installed(Mod)));
            Assert.IsNull(DefOf("{ 'rite': 'fx/rite.json' }", ("fx/rite.json", "{ \"hitSound\": [\"audio/none.ogg\"] }")));
            StringAssert.Contains("the sound audio/none.ogg isn't in the mod", AllMessages(Installed(Mod)));
        }

        [Test]
        public void AMissingTurretModelIsRefused()
        {
            Assert.IsNull(DefOf("{ 'turret': 'models/none.glb' }"));
            StringAssert.Contains("isn't in the mod", AllMessages(Installed(Mod)));
        }

        [Test]
        public void APartFromAnotherItemResized()
        {
            var d = DefOf("{ 'projectile': { 'item': 46, 'scale': 0.35 }, 'impact': { 'scale': 2 } }");
            Assert.IsTrue(d.projectile.copy);
            Assert.IsFalse(d.projectile.recolor);
            Assert.AreEqual(46, d.projectile.fromItem);
            Assert.AreEqual(0.35f, d.projectile.scale, 1e-6f);
            Assert.IsTrue(d.impact.copy, "the base item's own impact, twice the size");
            Assert.AreEqual(-1, d.impact.fromItem);
            Assert.AreEqual(2f, d.impact.scale);
            Assert.IsEmpty(Installed(Mod).Warnings, AllMessages(Installed(Mod)));
        }

        [Test]
        public void ARecolourIsStillACopy()
        {
            var d = DefOf("{ 'projectile': { 'color': '#ff0000' } }");
            Assert.IsTrue(d.projectile.copy);
            Assert.IsTrue(d.projectile.recolor);
            Assert.AreEqual(1f, d.projectile.scale);
        }

        [Test]
        public void AnUnknownItemIsRefused()
        {
            Assert.IsNull(DefOf("{ 'projectile': { 'item': 99999 } }"));
            StringAssert.Contains("there is no item 99999", AllMessages(Installed(Mod)));
        }

        [Test]
        public void ScaleOnASpriteIsIgnoredWithAWarning()
        {
            var d = DefOf("{ 'projectile': { 'sprite': 'fx/b.png', 'scale': 2 } }", ("fx/b.png", "png"));
            Assert.IsFalse(d.projectile.copy);
            StringAssert.Contains("only applies without a sprite or model", AllMessages(Installed(Mod)));
        }

        [Test]
        public void ASoundFromAnotherItem()
        {
            var d = DefOf("{ 'shot': 46, 'explosionSound': 7, 'shotLoops': false }");
            Assert.AreEqual(46, d.shotItem);
            Assert.IsNull(d.shots);
            Assert.AreEqual(7, d.explosionItem);
            Assert.AreEqual(false, d.shotLoops);
        }

        // ---- several looks per weapon (Discord suggestion 2026-11-14: random or cycled sprites, sprite sheets, turns in
        // steps of 90 degrees, colour over life, particle emitters) ----------------------------------------------------

        [Test]
        public void ASpriteListASheetARandomRollAndOverLifeCurves()
        {
            var d = DefOf(@"{ 'muzzle': { 'sprite': ['fx/a.png', 'fx/b.gif'], 'order': 'cycle', 'sheet': [4, 2], 'fps': 24, 'randomFrame': true,
                                'randomRoll': 90, 'colorOverLife': [1, 1, 1, 1, 0.5, 0], 'alphaOverLife': [1, 0], 'sizeOverLife': [1, 2, 3] } }",
                ("fx/a.png", "png"), ("fx/b.gif", "gif"));
            var m = d.muzzle;
            CollectionAssert.AreEqual(new[] { "fx/a.png", "fx/b.gif" }, m.sprites);
            Assert.AreEqual("fx/a.png", m.sprite, "the first is the sprite");
            Assert.IsTrue(m.cycle);
            Assert.AreEqual((4, 2), (m.columns, m.rows));
            Assert.AreEqual(24f, m.fps);
            Assert.IsTrue(m.randomFrame);
            Assert.AreEqual(90f, m.roll);
            Assert.AreEqual(6, m.colorOverLife.Length);
            Assert.AreEqual(3, m.sizeOverLife.Length);
            Assert.IsEmpty(Installed(Mod).Warnings, AllMessages(Installed(Mod)));
        }

        [Test]
        public void ABadSheetOrAMissingSpriteOfTheListIsRefused()
        {
            Assert.IsNull(DefOf("{ 'muzzle': { 'sprite': 'fx/a.png', 'sheet': [0, 2] } }", ("fx/a.png", "png")));
            StringAssert.Contains("[columns, rows]", AllMessages(Installed(Mod)));
            Assert.IsNull(DefOf("{ 'muzzle': { 'sprite': ['fx/a.png', 'fx/gone.png'] } }", ("fx/a.png", "png")));
            StringAssert.Contains("fx/gone.png isn't in the mod", AllMessages(Installed(Mod)));
        }

        [Test]
        public void EmittersAloneOrOnTheOriginalsPart()
        {
            var d = DefOf(@"{ 'impact': { 'emitters': [ { 'image': 'fx/spark.png', 'bursts': [0, 20], 'life': [0.2, 0.4] } ] },
                              'muzzle': { 'scale': 1.5, 'emitters': 'fx/flash.json' } }",
                ("fx/spark.png", "png"), ("fx/flash.json", "{ 'emitters': [ { 'bursts': [0, 5] }, { 'rate': 10 } ] }"));
            Assert.IsTrue(d.impact.EmittersOnly, "only particles");
            Assert.IsFalse(d.impact.copy);
            Assert.AreEqual(20f, d.impact.emitters.emitters[0].bursts[1]);
            Assert.IsTrue(d.muzzle.copy, "the base item's muzzle, larger, with the file's emitters");
            Assert.IsFalse(d.muzzle.EmittersOnly);
            Assert.AreEqual(2, d.muzzle.emitters.emitters.Length);
            Assert.IsEmpty(Installed(Mod).Warnings, AllMessages(Installed(Mod)));
        }

        [Test]
        public void APartTakesTurnsRollsInStepsAndPlaysItsSheet()
        {
            var go = new UnityEngine.GameObject("part");
            try
            {
                var a = go.AddComponent<UnityEngine.MeshRenderer>();
                var b = new UnityEngine.GameObject("b").AddComponent<UnityEngine.MeshRenderer>();
                b.transform.SetParent(go.transform, false);
                var part = go.AddComponent<ModFxPart>();
                part.variants = new UnityEngine.Renderer[] { a, b };
                part.cycle = true;
                part.cycleKey = "test part " + System.Guid.NewGuid();
                part.roll = 90f;
                var shown = new System.Collections.Generic.List<int>();
                for (int i = 0; i < 4; i++)
                {
                    part.Restart();
                    shown.Add(a.enabled ? 0 : 1);
                    Assert.AreNotEqual(a.enabled, b.enabled, "one at a time");
                    float z = go.transform.localEulerAngles.z;
                    Assert.AreEqual(0f, UnityEngine.Mathf.DeltaAngle(z, UnityEngine.Mathf.Round(z / 90f) * 90f), 1e-3f, "a multiple of 90");
                }
                CollectionAssert.AreEqual(new[] { 0, 1, 0, 1 }, shown, "in turn");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }

            Assert.AreEqual(0, ModFxPart.FrameAt(8, 0, 0f, 400f, 0f));
            Assert.AreEqual(4, ModFxPart.FrameAt(8, 0, 0f, 400f, 200f), "once over the lifetime: halfway, frame 4 of 8");
            Assert.AreEqual(7, ModFxPart.FrameAt(8, 0, 0f, 400f, 900f), "the last frame held");
            Assert.AreEqual(1, ModFxPart.FrameAt(8, 6, 10f, 400f, 300f), "at 10 a second from frame 6: 3 frames on, looping");
            Assert.AreEqual(5, ModFxPart.FrameAt(8, 5, 0f, 400f, 300f), "a random frame stays");
            Assert.AreEqual(0.5f, ModFxPart.Sample(new[] { 1f, 0f }, 0.5f), 1e-5f);
            Assert.AreEqual(3f, ModFxPart.Sample(new[] { 1f, 2f, 3f }, 1f), 1e-5f);
            var c = ModFxPart.SampleRgb(new[] { 1f, 1f, 1f, 1f, 0f, 0f }, 0.5f);
            Assert.AreEqual(0.5f, c.g, 1e-5f);
        }

        // ---- a beam laser's sprite (a modder's report: under the beam's length scale a camera-facing sprite smeared) -------

        [Test]
        public void ABeamsSpriteRunsAlongTheBeamFacingTheCamera()
        {
            Assert.IsTrue(GoF2Remake.Flight.Gun.IsBeamLook(9) && GoF2Remake.Flight.Gun.IsBeamLook(228));
            Assert.IsFalse(GoF2Remake.Flight.Gun.IsBeamLook(12), "a laser bolt is no beam");
            var cam = new UnityEngine.GameObject("test camera") { tag = "MainCamera" };
            cam.AddComponent<UnityEngine.Camera>();
            var root = new UnityEngine.GameObject("beam root").transform;
            try
            {
                const float M = 0.05f, Length = 800f, Size = 60f;
                // GunRig.UpdateBeam: at the mount, along the shot, scaled (1, 1, the beam's length in game units).
                root.SetPositionAndRotation(new UnityEngine.Vector3(10f, 2f, 5f), UnityEngine.Quaternion.Euler(10f, 35f, 0f));
                root.localScale = new UnityEngine.Vector3(1f, 1f, Length);
                cam.transform.position = root.position + root.right * 30f + UnityEngine.Vector3.up * 8f;
                var sprite = new UnityEngine.GameObject("sprite").transform;
                sprite.SetParent(root, false);
                ModWeapons.FitBeamSprite(sprite, Size);
                var part = sprite.gameObject.AddComponent<ModFxPart>();
                part.beam = true;
                part.Restart();
                var start = sprite.TransformPoint(new UnityEngine.Vector3(0f, -0.5f, 0f));
                var end = sprite.TransformPoint(new UnityEngine.Vector3(0f, 0.5f, 0f));
                float width = (sprite.TransformPoint(new UnityEngine.Vector3(0.5f, 0f, 0f)) - sprite.TransformPoint(new UnityEngine.Vector3(-0.5f, 0f, 0f))).magnitude;
                Assert.Less((start - root.position).magnitude, 1e-3f, "it starts at the mount");
                Assert.Less((end - (root.position + root.forward * Length * M)).magnitude, 1e-2f, "and ends at the beam's length");
                Assert.AreEqual(Size * M, width, 1e-3f, "'size' wide, not stretched by the beam's scale");
                var normal = sprite.TransformDirection(UnityEngine.Vector3.back).normalized;
                Assert.AreEqual(0f, UnityEngine.Vector3.Dot(normal, root.forward), 1e-3f, "its face turned about the beam");
                var toCam = UnityEngine.Camera.main.transform.position - sprite.position;   // the Editor's open scene may have its own
                Assert.Greater(UnityEngine.Vector3.Dot(normal, (toCam - root.forward * UnityEngine.Vector3.Dot(toCam, root.forward)).normalized), 0.999f, "toward the camera");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root.gameObject);
                UnityEngine.Object.DestroyImmediate(cam);
            }
        }
    }
}
