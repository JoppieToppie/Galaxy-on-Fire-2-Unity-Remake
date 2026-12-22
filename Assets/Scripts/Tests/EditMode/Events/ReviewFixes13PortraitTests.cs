using System.Collections.Generic;
using GoF2Remake.Events;
using GoF2Remake.Modding;
using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class ReviewFixes13PortraitTests
    {
        const char US = '\u001f';

        static IEnumerable<string> Speakers(JToken token)
        {
            if (token is JObject obj)
            {
                foreach (var property in obj.Properties())
                {
                    if (property.Name == "speaker" && property.Value.Type == JTokenType.String)
                        yield return (string)property.Value;
                    foreach (string nested in Speakers(property.Value)) yield return nested;
                }
            }
            else if (token is JArray array)
            {
                foreach (var item in array)
                    foreach (string nested in Speakers(item)) yield return nested;
            }
        }

        static void AssertPortrait(string speaker)
        {
            string spec = NetAdmin.ResolveSpeaker(speaker, new Dictionary<string, string>());
            Assert.IsNotNull(spec, speaker);
            Assert.IsTrue(SpeakerSpec.TryParse(spec, US, out var parsed), speaker);
            parsed = parsed.ResolveReader("Test Pilot", "0", "");
            if (parsed.id == SpeakerSpec.Generated)
            {
                Assert.IsNotNull(parsed.face, speaker);
                Assert.AreEqual(5, parsed.face.Length, speaker);
                // The race sets 0 - 3, or Career.MakeFace's female Terran set 10.
                Assert.That(parsed.face[0], Is.InRange(0, 3).Or.EqualTo(10), speaker + ": valid portrait body");
            }
            else if (parsed.id >= 0)
                Assert.Greater(StoryTable.PortraitLayers(parsed.id).Count, 0, speaker + ": story portrait");
        }

        [Test]
        public void PirateSpeakersUseAFallbackFace()
        {
            AssertPortrait("pirate Gravedigger");
            AssertPortrait("pirate Lady Ashe");
            AssertPortrait("pirate Silver Fox");
        }

        [Test]
        public void EveryBaseEventMissionSpeakerResolvesToAPortrait()
        {
            var source = new BaseContentSource();
            foreach (string name in BaseContentSource.Missions)
            {
                string text = source.ReadText("events/" + name + ".gof2mission");
                foreach (string speaker in Speakers(JObject.Parse(text))) AssertPortrait(speaker);
            }
        }
    }
}
