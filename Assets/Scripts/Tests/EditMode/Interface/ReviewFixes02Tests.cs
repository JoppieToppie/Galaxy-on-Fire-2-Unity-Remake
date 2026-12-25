using System;
using System.IO;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using GoF2Remake.UI;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes02Tests
    {
        const BindingFlags HiddenStatic = BindingFlags.NonPublic | BindingFlags.Static;

        [Test]
        public void MissingAuthorizationIsRejectedFromHeadersAlone()
        {
            var type = typeof(ModBuilderMcp).GetNestedType("Request", BindingFlags.NonPublic);
            var request = Activator.CreateInstance(type, true);
            type.GetField("path").SetValue(request, "/mcp");
            type.GetField("method").SetValue(request, "POST");
            var check = typeof(ModBuilderMcp).GetMethod("CheckHeaders", HiddenStatic);
            var result = (ValueTuple<int, string, string>)check.Invoke(null, new[] { request });
            Assert.AreEqual(401, result.Item1);
            Assert.IsNull(type.GetField("body").GetValue(request));
        }

        [Test]
        public void RaceColourUsesInclusiveUnitRange()
        {
            var check = typeof(ModBuilderMcp).GetMethod("CheckRace", HiddenStatic);
            var race = new JObject { ["id"] = "sample", ["name"] = "Sample", ["color"] = new JArray(-1, 2, 0) };
            Assert.IsNotNull(check.Invoke(null, new object[] { race, null }));
            race["color"] = new JArray(0, 1, 0.5);
            Assert.IsNull(check.Invoke(null, new object[] { race, null }));
        }

        [Test]
        public void ColourEditsKeepPreviouslyChangedChannels()
        {
            var edit = typeof(ModBuilderSpaceView).GetMethod("ChangedColour", HiddenStatic);
            var part = new JObject { ["color"] = new JArray(255, 0, 255) };
            part["color"] = (JArray)edit.Invoke(null, new object[] { part, 0, 0.25f });
            var rgb = (JArray)edit.Invoke(null, new object[] { part, 1, 0.5f });
            Assert.AreEqual(0.25f, (float)rgb[0]);
            Assert.AreEqual(0.5f, (float)rgb[1]);
            Assert.AreEqual(1f, (float)rgb[2]);
        }

        [Test]
        public void DisplayLabelsContainNoReplacementCharacters()
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(Application.dataPath, "Scripts"), "*.cs", SearchOption.AllDirectories))
            {
                // These readers intentionally detect or repair corrupt input.
                string name = Path.GetFileName(file);
                if (name == "ModdingReferenceBuilder.cs" || name == "Localization.cs" || name == "TextReveal.cs") continue;
                StringAssert.DoesNotContain("\uFFFD", File.ReadAllText(file), file);
            }
        }

        [Test]
        public void DockingAndEngineTagsAreIndependent()
        {
            var ship = new ProjectShip(new JObject());
            foreach (int type in new[] { 8, 3 })
                ship.Mounts.Add(new WeaponMount { slotType = type, position_engine = new int[3] });
            var list = typeof(ModBuilderView).GetMethod("MountList", HiddenStatic);
            var index = typeof(ModBuilderView).GetMethod("MountIndex", HiddenStatic);
            var tags = (JArray)list.Invoke(null, new object[] { ship });
            Assert.AreEqual("D1", (string)tags[0]["tag"]);
            Assert.AreEqual("E1", (string)tags[1]["tag"]);
            Assert.AreEqual(1, index.Invoke(null, new object[] { new JObject { ["tag"] = "E1" }, ship }));
        }
    }
}
