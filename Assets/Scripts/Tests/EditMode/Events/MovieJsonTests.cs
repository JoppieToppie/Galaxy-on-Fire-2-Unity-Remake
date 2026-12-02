// MovieJsonTests.cs
// Feature: docs/notes/mod-builder-mcp.md "Movie mode": a movie in the AI tools' JSON (UI.MovieJson) and the MCP server's
// movie tools. A movie goes there and back unchanged (positions as [x, y, z], rotations as [pitch, yaw, roll], an effect
// key's look by name); lookAt makes a key's rotation (yaw 0 looks along the game's -z; refused on an attached key); an
// effect key written with a few names takes the rest from the look now and its mode by name; a key the game doesn't
// know is named; the file's own JSON is read as it is. The server lists the movie tools only while Movie mode is open
// (the log, the screenshot, the guide and the search in both) and its instructions name them then.
// Expected values: worked by hand from Unity's Euler order and OrbitLayout's (x, y, -z) * 0.05.

using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GoF2Remake.Events;
using GoF2Remake.UI;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class MovieJsonTests : SandboxTest
    {
        static MovieTimeline Sample()
        {
            var m = new MovieTimeline { name = "test", station = 3 };
            m.keys.Add(new MovieCameraKey { time = 1f, position = new Vector3(100f, 200f, -300f), rotation = Quaternion.Euler(10f, 45f, -5f), fov = 40f, look = "Ship1" });
            m.cues.Add(new MovieCue { time = 2f, command = "fade @a out 1" });
            m.speeds.Add(new MovieSpeedKey { time = 3f, speed = 0.25f, ramp = 0.5f });
            var fx = new MovieEffectKey { time = 0f };
            MovieEffects.Capture(fx);
            fx.values[0] = 0.5f;
            fx.modes[0] = (int)PhotoSettings.LookMode.Noir;
            m.effects.Add(fx);
            var track = new MovieObjectTrack { target = "Ship1", spawn = "8 neutral" };
            track.keys.Add(new MovieCameraKey { time = 0f, position = new Vector3(1f, 2f, 3f) });
            track.turns.Add(new MovieTurnKey { time = 1f, turn = new Vector3(0f, 0f, 360f) });
            m.tracks.Add(track);
            return m;
        }

        [Test]
        public void AMovieGoesThereAndBack()
        {
            var o = MovieJson.Friendly(Sample());
            var key = (JObject)o["keys"][0];
            Assert.AreEqual(3, ((JArray)key["position"]).Count);
            Assert.AreEqual(-300.0, (double)key["position"][2], 1e-3);
            Assert.AreEqual(10.0, (double)key["rotation"][0], 1e-2);
            Assert.AreEqual(45.0, (double)key["rotation"][1], 1e-2);
            Assert.AreEqual(-5.0, (double)key["rotation"][2], 1e-2);
            var fx = (JObject)o["effects"][0];
            Assert.AreEqual("Noir", (string)fx["look"]);
            Assert.AreEqual(0.5, (double)fx["exposure"], 1e-4);
            Assert.IsNull(fx["values"]);
            Assert.AreEqual(360.0, (double)o["tracks"][0]["turns"][0]["turn"][2], 1e-3);

            var ignored = new List<string>();
            var back = MovieJson.Read(o, out string error, ignored);
            Assert.IsNull(error);
            Assert.IsEmpty(ignored);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(10f, 45f, -5f), back.keys[0].rotation), 0.01f);
            Assert.AreEqual(new Vector3(100f, 200f, -300f), back.keys[0].position);
            Assert.AreEqual("Ship1", back.keys[0].look);
            Assert.AreEqual((int)PhotoSettings.LookMode.Noir, back.effects[0].modes[0]);
            Assert.AreEqual(0.5f, back.effects[0].values[0], 1e-4f);
            Assert.AreEqual("8 neutral", back.tracks[0].spawn);
            Assert.AreEqual(3, back.station);
            // the file's own JSON is a movie too
            Assert.AreEqual(1, MovieJson.Read(JObject.Parse(Sample().ToJson()), out error).keys.Count);
            Assert.IsNull(error);
        }

        [Test]
        public void LookAtMakesTheRotation()
        {
            var o = JObject.Parse(@"{ ""keys"": [ { ""time"": 0, ""position"": [0, 0, 0], ""lookAt"": [0, 0, -1000] },
                                                  { ""time"": 2, ""position"": [0, 0, 0], ""lookAt"": [1000, 0, 0] },
                                                  { ""time"": 4, ""position"": [5, 6, 7] } ] }");
            var m = MovieJson.Read(o, out string error);
            Assert.IsNull(error);
            Assert.Less(Quaternion.Angle(Quaternion.identity, m.keys[0].rotation), 0.01f, "the game's -z is Unity's forward");
            Assert.Less(Quaternion.Angle(Quaternion.Euler(0f, 90f, 0f), m.keys[1].rotation), 0.01f);
            Assert.Less(Quaternion.Angle(Quaternion.identity, m.keys[2].rotation), 0.01f, "no rotation: level, not an all-zero quaternion");

            Assert.IsNull(MovieJson.Read(JObject.Parse(@"{ ""keys"": [ { ""time"": 0, ""attach"": ""Ship1"", ""position"": [0, 4, -14], ""lookAt"": [0, 0, 0] } ] }"), out error));
            StringAssert.Contains("look", error);
            Assert.IsNull(MovieJson.Read(JObject.Parse(@"{ ""keys"": [ { ""time"": 0, ""position"": ""here"" } ] }"), out error));
            StringAssert.Contains("[x, y, z]", error);
        }

        [Test]
        public void AnEffectKeyByNameAndAnUnknownKey()
        {
            float vignette = PhotoSettings.Vignette;
            try
            {
                PhotoSettings.Vignette = 0.2f;
                var ignored = new List<string>();
                var m = MovieJson.Read(JObject.Parse(@"{ ""effects"": [ { ""time"": 1, ""look"": ""sepia"", ""exposure"": -1, ""shake"": 0.5 } ],
                                                         ""cues"": [ { ""time"": 0, ""comand"": ""fade @a in 1"" } ] }"), out string error, ignored);
                Assert.IsNull(error);
                var key = m.effects[0];
                Assert.AreEqual((int)PhotoSettings.LookMode.Sepia, key.modes[0]);
                Assert.AreEqual(-1f, key.values[0]);
                Assert.AreEqual(0.2f, key.values[3], 1e-5f, "left out: the look now");
                Assert.AreEqual(0.5f, MovieEffects.ShakeOf(key));
                CollectionAssert.AreEqual(new[] { "cues/0/comand" }, ignored);

                Assert.IsNull(MovieJson.Read(JObject.Parse(@"{ ""effects"": [ { ""time"": 1, ""look"": ""Technicolor"" } ] }"), out error));
                StringAssert.Contains("Noir", error);
            }
            finally { PhotoSettings.Vignette = vignette; }
        }

        [Test]
        public void AChangeIsSaidInWords()
        {
            var o = MovieJson.Friendly(Sample());
            var ops = JArray.Parse(@"[ { ""op"": ""test"", ""path"": ""name"", ""value"": ""test"" },
                                       { ""op"": ""set"", ""path"": ""keys/0/fov"", ""value"": 55 },
                                       { ""op"": ""insert"", ""path"": ""cues/-"", ""value"": { ""time"": 5, ""command"": ""music @a battle"" } },
                                       { ""op"": ""remove"", ""path"": ""cues/0"" },
                                       { ""op"": ""set"", ""path"": ""tracks/0/keys/0/position"", ""value"": [9, 9, 9] },
                                       { ""op"": ""remove"", ""path"": ""cues/0"" } ]");
            var lines = ModBuilderMcp.PatchLines(o, ops).Split('\n');
            Assert.AreEqual(5, lines.Length, "the test op says nothing");
            Assert.AreEqual("camera key at 1 s: fov: 40.0 → 55", lines[0]);
            Assert.AreEqual("a new cue: at 5 s: \"music @a battle\"", lines[1]);
            Assert.AreEqual("remove cue at 2 s (\"fade @a out 1\")", lines[2]);
            Assert.AreEqual("ship track \"Ship1\", path key at 0 s: position: [1.0,2.0,3.0] → [9,9,9]", lines[3]);
            // (read against the movie as the ops before left it: the first cue is the new one by then)
            Assert.AreEqual("remove cue at 5 s (\"music @a battle\")", lines[4]);
        }

        static JObject Dispatch(string method)
        {
            var m = typeof(ModBuilderMcp).GetMethod("Dispatch", BindingFlags.NonPublic | BindingFlags.Static);
            var message = new JObject { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = new JObject(), ["id"] = 1 };
            return (JObject)m.Invoke(null, new object[] { message, null });
        }

        [Test]
        public void TheServerOffersTheMovieToolsInMovieMode()
        {
            try
            {
                ModBuilderMcp.MovieToolsForTests = true;
                var names = ((JArray)Dispatch("tools/list")["result"]["tools"]).Select(t => (string)t["name"]).ToList();
                foreach (var name in new[] { "movie_status", "movie_get", "movie_put", "movie_patch", "movie_view", "movie_play", "movie_stop", "movie_save",
                                             "movie_open", "movie_new", "movie_undo", "movie_settings", "screenshot", "get_log", "read_guide", "search_content" })
                    CollectionAssert.Contains(names, name);
                CollectionAssert.DoesNotContain(names, "put_entry");
                StringAssert.Contains("movie_view", (string)Dispatch("initialize")["result"]["instructions"]);

                ModBuilderMcp.MovieToolsForTests = false;
                names = ((JArray)Dispatch("tools/list")["result"]["tools"]).Select(t => (string)t["name"]).ToList();
                CollectionAssert.Contains(names, "put_entry");
                CollectionAssert.Contains(names, "screenshot");
                Assert.IsFalse(names.Any(n => n.StartsWith("movie_")), "the builder doesn't list the movie tools");
            }
            finally { ModBuilderMcp.MovieToolsForTests = false; }
        }
    }
}
