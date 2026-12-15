using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.UI;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes03Tests : SandboxTest
    {
        [Test]
        public void ShipEditorContainsNoReplacementCharacters()
        {
            string path = Path.Combine(Application.dataPath, "Scripts/Runtime/App/UI/ModBuilderViewPages.cs");
            StringAssert.DoesNotContain("\uFFFD", File.ReadAllText(path));
        }

        [Test]
        public void LargeQuestNumbersStayFloatingPoint()
        {
            var number = ModBuilderView.Num("1e20");
            Assert.AreEqual(JTokenType.Float, number.Type);
            Assert.AreEqual(1e20, (double)number);
        }

        [Test]
        public void OversizedSheetsFailBeforeRendering()
        {
            var source = new GameObject();
            try
            {
                var options = new ModelViewer.Options { angles = Enumerable.Repeat("front", 13).ToArray() };
                Assert.IsNull(ModelViewer.Render(source, options, true, out _, out string error));
                StringAssert.Contains("limit", error);
                Assert.LessOrEqual(ModelViewer.DefaultAngles.Length, 12);
            }
            finally { Object.DestroyImmediate(source); }
        }

        [Test]
        public void ShakeFillsOnlyMissingLookValues()
        {
            var current = new MovieEffectKey();
            MovieEffects.Capture(current);
            var key = new MovieEffectKey { values = new[] { 0.5f } };
            MovieEffects.SetShake(key, 0.3f);
            Assert.AreEqual(0.5f, key.values[0]);
            for (int i = 1; i < MovieEffects.ShakeIndex; i++) Assert.AreEqual(current.values[i], key.values[i]);
            Assert.AreEqual(0.3f, MovieEffects.ShakeOf(key));
        }

        [Test]
        public void TimelineRejectsNonFiniteInput()
        {
            Assert.IsFalse(MovieMode.TryFinite("NaN", out _));
            Assert.IsFalse(MovieMode.TryFinite("Infinity", out _));
            Assert.IsTrue(MovieMode.TryFinite("0.25", out _));
        }

        [Test]
        public void OrdersBelongToTheActingShip()
        {
            var movie = new MovieTimeline();
            movie.tracks.Add(new MovieObjectTrack { target = "Ship2" });
            movie.tracks.Add(new MovieObjectTrack { target = "Ship1" });
            Assert.AreEqual(1, MovieMode.TrackNaming(movie, "npc @a Ship1 attack ship Ship2"));
        }

        static void Commit(OptionDef def, string text)
        {
            var row = new OptionControl(def);
            row.Refresh();
            row.BeginEdit(text);
            Assert.IsTrue(row.Editing);
            typeof(OptionControl).GetMethod("EndEdit", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(row, new object[] { true });
            Assert.IsTrue(OptionControl.ConsumingEditKeys);
        }

        [Test]
        public void OffAtMinimumStillAcceptsPercentages()
        {
            using var prefs = new DataUiTestKit.PrefsSnapshot();
            using var english = new DataUiTestKit.TextLanguage("en");
            var options = OptionsCatalog.All();
            foreach (string id in new[] { "haptics", "sharpening", "nisSharpness" })
                Assert.AreEqual(0.5f, options.Single(o => o.id == id).fromShown(50f));
            Settings.HapticsIntensity = 0f;
            Commit(options.Single(o => o.id == "haptics"), "50");
            Assert.AreEqual(0.5f, Settings.HapticsIntensity);
        }

        [Test]
        public void ShutterEditorKeepsLongExposureAndExplicitOff()
        {
            float before = PhotoSettings.Shutter;
            bool chosen = PhotoSettings.ShutterChosen;
            try
            {
                PhotoSettings.Shutter = 720f;
                var shutter = PhotoTools.ShutterOption(() => true);
                Commit(shutter, null);
                Assert.AreEqual(720f, PhotoSettings.Shutter);
                PhotoSettings.ShutterChosen = false;
                Commit(shutter, "0");
                Assert.AreEqual(0f, PhotoSettings.Shutter);
                Assert.IsTrue(PhotoSettings.ShutterChosen);
            }
            finally { PhotoSettings.Shutter = before; PhotoSettings.ShutterChosen = chosen; }
        }

        [Test]
        public void SquareScreensRespectTheCaptureBudget()
        {
            int size = PhotoSettings.Size;
            try { PhotoSettings.Size = 2; Assert.AreEqual(2, PhotoSettings.SuperSize(4096, 4096)); }
            finally { PhotoSettings.Size = size; }
        }

        [Test]
        public void SharedInputsVisitEachDependencyOnce()
        {
            var values = new JArray();
            var quest = new JObject { ["values"] = values };
            for (int i = 0; i < 30; i++)
            {
                var node = new JObject { ["id"] = i.ToString(), ["type"] = "math" };
                if (i > 0)
                    foreach (string key in new[] { "a", "b" }) node[key] = new JObject { ["$value"] = (i - 1).ToString() };
                values.Add(node);
            }
            var seen = new HashSet<JObject>();
            Assert.IsFalse(QuestGraphView.Feeds(quest, new JObject(), (JObject)values[29], 0, seen));
            Assert.AreEqual(29, seen.Count);
            Assert.IsTrue(QuestGraphView.Feeds(quest, (JObject)values[0], (JObject)values[29], 0, new HashSet<JObject>()));
        }
    }
}
