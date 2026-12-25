using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace GoF2Remake.Tests
{
    public class ReviewFixes04Tests : SandboxTest
    {
        [Test]
        public void NearestRowDoesNotDependOnEnumerationOrder()
        {
            var from = new VisualElement();
            var near = new VisualElement();
            var best = new VisualElement();
            var far = new VisualElement();
            var bounds = new Dictionary<VisualElement, Rect>
            {
                [from] = new Rect(0, 0, 10, 10), [near] = new Rect(50, 20, 10, 10),
                [best] = new Rect(30, 25, 10, 10), [far] = new Rect(0, 31, 10, 10)
            };
            var items = new List<VisualElement> { near, best, far };
            Assert.AreSame(best, SpatialNav.Next(items, from, 0, 1, null, v => bounds[v]));
            items.Reverse();
            Assert.AreSame(best, SpatialNav.Next(items, from, 0, 1, null, v => bounds[v]));
        }

        [Test]
        public void MedalRewardsArriveBeforeAnyToasts()
        {
            var medals = Session.Medals;
            var difficulty = Session.Difficulty;
            long credits = Session.Credits;
            try
            {
                Session.Medals = new[] { 0, 1, 2 };
                Session.Difficulty = Session.DifficultyNormal;
                Session.Credits = 100;
                var queue = new Queue<(int medal, int grade, int reward)>();
                StationMenu.PayMedals(new[] { 1, 2 }, queue);
                Assert.AreEqual(7600L, Session.Credits);
                Assert.AreEqual(5000, queue.Dequeue().reward);
                Assert.AreEqual(2500, queue.Dequeue().reward);
            }
            finally { Session.Medals = medals; Session.Difficulty = difficulty; Session.Credits = credits; }
        }

        [Test]
        public void DialogueKeepsComparisonSignsAndSurrogatePairs()
        {
            using var prefs = new DataUiTestKit.PrefsSnapshot();
            Settings.AnimatedDialogue = true;
            Settings.DialogueHighlights = false;
            var label = new Label();
            var reveal = new TextReveal(label);
            reveal.Begin("<потерял сознание>", false, instant: true);
            StringAssert.Contains("<i>", label.text);
            StringAssert.DoesNotContain("<noparse><</noparse>", label.text);
            reveal.Begin("a < b > c", false, instant: true);
            StringAssert.Contains("<noparse><</noparse>", label.text);
            StringAssert.Contains(">", label.text.Replace("<noparse><</noparse>", ""));
            reveal.Begin("\U0001F680x", false);
            StringAssert.Contains("\U0001F680", label.text);
            Assert.AreEqual(0.5f, reveal.Progress);
        }

        [Test]
        public void ReplacingAPinchContactStartsANewGesture()
        {
            var pinch = new TwoFingerTouch();
            var b = new Vector2(100, 0);
            pinch.Sample(1, Vector2.zero, 2, b, out _, out _);
            pinch.Sample(1, Vector2.zero, 2, b, out _, out _);
            pinch.Sample(2, b, 3, new Vector2(300, 0), out float zoom, out var pan);
            Assert.AreEqual(1f, zoom);
            Assert.AreEqual(Vector2.zero, pan);
        }

        [Test]
        public void IconLayoutIncludesGlyphPositions()
        {
            var a = ScriptableObject.CreateInstance<SpriteAsset>();
            var b = ScriptableObject.CreateInstance<SpriteAsset>();
            try
            {
                void Add(SpriteAsset asset, int index, int x)
                {
                    var glyph = new SpriteGlyph((uint)index, new GlyphMetrics(8, 8, 0, 8, 8), new GlyphRect(x, 0, 8, 8), 1f, 0);
                    asset.spriteGlyphTable.Add(glyph);
                    asset.spriteCharacterTable.Add(new SpriteCharacter((uint)(0xE000 + index), asset, glyph) { name = "item_" + index });
                }
                Add(a, 0, 0); Add(a, 1, 8);
                Add(b, 0, 8); Add(b, 1, 0);
                Assert.AreNotEqual(UiImageSlots.SpriteLayout(a), UiImageSlots.SpriteLayout(b));
            }
            finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
        }

        [Test]
        public void TruncatedImagesCannotBeReused()
        {
            Assert.IsFalse(UiImageSlots.HasPngEnvelope(new byte[0]));
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            try
            {
                var png = t.EncodeToPNG();
                Assert.IsTrue(UiImageSlots.HasPngEnvelope(png));
                System.Array.Resize(ref png, png.Length - 4);
                Assert.IsFalse(UiImageSlots.HasPngEnvelope(png));
            }
            finally { Object.DestroyImmediate(t); }
        }
    }
}
