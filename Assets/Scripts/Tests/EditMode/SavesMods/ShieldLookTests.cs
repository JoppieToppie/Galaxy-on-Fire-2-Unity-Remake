// ShieldLookTests.cs
// Feature: CLAUDE.md "Shield look" (docs/notes/mods-models.md; Modding/README.md "Shield look").
// Expected behaviour (the remake defines it, Discord suggestion 2026-10-28): a ship's or a shield item's "shieldLook" shows
// a bubble while the ship has shield (Flight.ShieldLook); the shield's share dropping flares it, reaching 0 breaks it (a
// flare in the break colour, popping out), coming back fades it in; its colour runs from "emptyColor" to "color" with the
// charge. The mounted shield item's look comes before the ship's; a block without "color" or "texture" is off.

using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Modding;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ShieldLookTests : SavesModsTest
    {
        static CustomShieldLook Spec() => new CustomShieldLook { color = new[] { 0f, 0f, 1f }, emptyColor = new[] { 1f, 0f, 0f }, flareColor = new[] { 1f, 1f, 1f } };

        [Test]
        public void AHitFlaresTheBubbleAndItFadesOverFlareMs()
        {
            var spec = Spec();
            var s = ShieldLook.State.Fresh;
            Assert.AreEqual(ShieldLook.Event.None, ShieldLook.Step(ref s, spec, 1f, 16f), "the first frame only reads the share");
            var rest = ShieldLook.ColorAt(s, spec, 1f, out _);
            Assert.AreEqual(0.15f, rest.w, 1e-4f, "the opacity at rest");
            Assert.AreEqual(1f, rest.z, 1e-4f, "full: 'color'");

            Assert.AreEqual(ShieldLook.Event.Hit, ShieldLook.Step(ref s, spec, 0.8f, 16f));
            var hit = ShieldLook.ColorAt(s, spec, 0.8f, out _);
            Assert.AreEqual(0.15f + 1f, hit.w, 1e-4f, "the flare on top");
            Assert.AreEqual(1f, hit.x, 1e-4f, "in the flare colour");

            ShieldLook.Step(ref s, spec, 0.8f, 200f);
            Assert.AreEqual(0.15f + 0.5f, ShieldLook.ColorAt(s, spec, 0.8f, out _).w, 1e-3f, "half faded after half of 400 ms");
            ShieldLook.Step(ref s, spec, 0.85f, 300f);
            var after = ShieldLook.ColorAt(s, spec, 0.85f, out _);
            Assert.AreEqual(0.15f, after.w, 1e-4f, "recharging is no hit; the flare gone");

            var half = ShieldLook.ColorAt(s, spec, 0.5f, out _);
            Assert.AreEqual(0.5f, half.x, 1e-4f, "half drained: halfway to 'emptyColor'");
            Assert.AreEqual(0.5f, half.z, 1e-4f);
        }

        [Test]
        public void RunningOutBreaksItAndComingBackFadesItIn()
        {
            var spec = Spec();
            var s = ShieldLook.State.Fresh;
            ShieldLook.Step(ref s, spec, 0.3f, 16f);
            Assert.AreEqual(ShieldLook.Event.Broke, ShieldLook.Step(ref s, spec, 0f, 16f));
            var pop = ShieldLook.ColorAt(s, spec, 0f, out float scale);
            Assert.Greater(pop.w, 0.9f, "the break flares");
            Assert.AreEqual(1f, scale, 1e-3f, "and grows from its size");
            ShieldLook.Step(ref s, spec, 0f, 250f);
            ShieldLook.ColorAt(s, spec, 0f, out scale);
            Assert.AreEqual(1.1f, scale, 1e-3f, "halfway through the 500 ms pop");
            ShieldLook.Step(ref s, spec, 0f, 300f);
            Assert.AreEqual(0f, ShieldLook.ColorAt(s, spec, 0f, out _).w, "gone while the shield is down");

            Assert.AreEqual(ShieldLook.Event.Restored, ShieldLook.Step(ref s, spec, 0.05f, 16f));
            Assert.AreEqual(0f, ShieldLook.ColorAt(s, spec, 0.05f, out _).w, 1e-4f, "fading in from nothing");
            ShieldLook.Step(ref s, spec, 0.06f, 300f);
            Assert.AreEqual(0.075f, ShieldLook.ColorAt(s, spec, 0.06f, out _).w, 1e-3f, "half in after half of 600 ms");

            Assert.AreEqual(ShieldLook.Event.None, ShieldLook.Step(ref s, spec, -1f, 16f), "no shield at all");
            Assert.AreEqual(0f, ShieldLook.ColorAt(s, spec, -1f, out _).w);
        }

        [Test]
        public void TheBubbleFacesOutward()
        {
            var mesh = ShieldLook.MakeSphere(8, 4);
            try
            {
                var v = mesh.vertices;
                var t = mesh.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    var a = v[t[i]]; var b = v[t[i + 1]]; var c = v[t[i + 2]];
                    var n = Vector3.Cross(b - a, c - a);
                    if (n.sqrMagnitude < 1e-10f) continue;   // the poles' slivers
                    Assert.Greater(Vector3.Dot(n, (a + b + c) / 3f), 0f, $"triangle {i / 3}");
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void AShieldItemsLookComesBeforeTheShipsAndABlockNeedsAColourOrATexture()
        {
            Assert.IsFalse(JsonUtility.FromJson<CustomShieldLook>("{ \"opacity\": 0.5 }").On, "no colour, no texture: off");

            WriteMod("shields", "t_shields", "1.0", "",
                ("items.json", @"[ { 'override': 50, 'shieldLook': { 'color': [1, 0, 0], 'flareMs': 250 } },
                                   { 'override': 51, 'shieldLook': { 'opacity': 0.5 } } ]"),
                ("ships.json", @"[ { 'override': 3, 'shieldLook': { 'color': [0, 1, 0], 'size': 1.5 } } ]"));
            ScanAndEnable("t_shields");
            Assert.IsFalse(Installed("t_shields").Broken, AllMessages(Installed("t_shields")));
            Database.Load();

            var item = ModShieldLook.For(3, 50);
            Assert.IsNotNull(item);
            Assert.AreEqual(250f, item.spec.flareMs, "the shield item's own");
            var ship = ModShieldLook.For(3, -1);
            Assert.IsNotNull(ship, "no shield item: the ship's");
            Assert.AreEqual(1.5f, ship.spec.size);
            Assert.AreEqual(1.5f, ModShieldLook.For(3, 51).spec.size, "an item block that is off: the ship's");
            Assert.IsNull(ModShieldLook.For(4, -1), "a ship without one: no bubble");
        }
    }
}
