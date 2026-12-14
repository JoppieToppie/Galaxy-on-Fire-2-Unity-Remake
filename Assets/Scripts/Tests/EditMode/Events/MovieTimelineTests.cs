// MovieTimelineTests.cs
// Feature: docs/notes/event-graphs.md "Movie mode": the timeline's cues become one event script (sorted, a wait before
// each, a wait to the end) that the runner accepts; the camera keys make a path (Catmull-Rom between keys, held before /
// after them, a cut holds the key before it); the lanes by command word; saving and opening a movie.
// Expected values: worked by hand from the rules in Events.MovieTimeline.

using GoF2Remake.Events;
using NUnit.Framework;
using Fx = GoF2Remake.UI.MovieEffects;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class MovieTimelineTests : SandboxTest
    {
        static MovieTimeline Sample()
        {
            var m = new MovieTimeline { name = "test", length = 10f };
            m.cues.Add(new MovieCue { time = 4f, command = "fade @a out 1" });
            m.cues.Add(new MovieCue { time = 1.5f, command = "/spawn @a 3 enemy named Ship1 at 0 0 1000" });
            m.cues.Add(new MovieCue { time = 4f, command = "radio @a player : Go!" });
            m.cues.Add(new MovieCue { time = 6f, command = "   " });
            return m;
        }

        [Test]
        public void TheCuesBecomeOneScriptInTimeOrder()
        {
            string script = Sample().Script();
            Assert.AreEqual("set autostop = 0\nwait 1.5\nspawn @a 3 enemy named Ship1 at 0 0 1000\nwait 2.5\nfade @a out 1\n" +
                            "radio @a player : Go!\nwait 6\n", script);
            Assert.IsNull(EventRunner.Check(script), "the runner reads the take's script");
        }

        [Test]
        public void ACueAtZeroNeedsNoWait()
        {
            var m = new MovieTimeline { length = 2f };
            m.cues.Add(new MovieCue { time = 0f, command = "letterbox @a on" });
            Assert.AreEqual("set autostop = 0\nletterbox @a on\nwait 2\n", m.Script());
        }

        [Test]
        public void TheCameraFollowsItsKeys()
        {
            var m = new MovieTimeline { length = 10f };
            Assert.IsFalse(m.CameraAt(1f, out _, out _, out _), "no keys: no camera path");
            // Evenly spaced keys on a line: between two inner keys the spline is the line; from an end key it eases out
            // (the end key stands in for its missing neighbour: 0.5 (p2 - p0) u + (2 p0 - 5 p1 + 4 p2 - p3) u^2 / 2 + ...).
            m.keys.Add(new MovieCameraKey { time = 2f, position = new Vector3(0, 0, 0), fov = 40f });
            m.keys.Add(new MovieCameraKey { time = 4f, position = new Vector3(100, 0, 0), fov = 60f });
            m.keys.Add(new MovieCameraKey { time = 6f, position = new Vector3(200, 0, 0), fov = 60f });
            m.keys.Add(new MovieCameraKey { time = 8f, position = new Vector3(300, 0, 0), fov = 60f });
            m.CameraAt(0f, out var p, out _, out float fov);
            Assert.AreEqual(Vector3.zero, p, "held at the first key before it");
            Assert.AreEqual(40f, fov);
            m.CameraAt(3f, out p, out _, out fov);
            Assert.AreEqual(43.75f, p.x, 1e-3f, "eased out of the first key");
            Assert.AreEqual(50f, fov, 1e-3f);
            m.CameraAt(5f, out p, out _, out _);
            Assert.AreEqual(150f, p.x, 1e-3f, "straight between inner keys");
            m.CameraAt(9f, out p, out _, out _);
            Assert.AreEqual(300f, p.x, 1e-3f, "held at the last key after it");
        }

        [Test]
        public void ACutHoldsTheKeyBeforeIt()
        {
            var m = new MovieTimeline { length = 10f };
            m.keys.Add(new MovieCameraKey { time = 1f, position = new Vector3(0, 0, 0) });
            m.keys.Add(new MovieCameraKey { time = 3f, position = new Vector3(500, 0, 0), cut = true });
            m.CameraAt(2.9f, out var p, out _, out _);
            Assert.AreEqual(Vector3.zero, p);
            m.CameraAt(3f, out p, out _, out _);
            Assert.AreEqual(500f, p.x, 1e-3f);
        }

        // Keys on a line at 0 / 1 / 5 s, 100 apart: the camera's speed through the middle key is the same on both sides
        // ((p2 - p0) / (t2 - t0) = 40 a second), where a uniform spline's jumped from 100 to 25.
        [Test]
        public void UnevenlyTimedKeysKeepTheirSpeedThroughAKey()
        {
            var m = new MovieTimeline { length = 10f };
            m.keys.Add(new MovieCameraKey { time = 0f, position = new Vector3(0, 0, 0) });
            m.keys.Add(new MovieCameraKey { time = 1f, position = new Vector3(100, 0, 0) });
            m.keys.Add(new MovieCameraKey { time = 5f, position = new Vector3(200, 0, 0) });
            const float d = 0.002f;
            m.CameraAt(1f - d, out var before, out _, out _);
            m.CameraAt(1f + d, out var after, out _, out _);
            Assert.AreEqual(40f, (100f - before.x) / d, 1f, "into the key");
            Assert.AreEqual(40f, (after.x - 100f) / d, 1f, "out of the key");
            for (float t = 0f; t <= 5f; t += 0.05f)
            {
                m.CameraAt(t, out var p, out _, out _);
                Assert.That(p.x, Is.InRange(-0.01f, 200.01f), "no overshoot at " + t);
            }
        }

        // An "ease" key is a stop: between two of them the path is smoothstep (3u^2 - 2u^3: a quarter of the way in,
        // 15.625 % of the distance), and the camera stands at the key.
        [Test]
        public void AnEaseKeyIsAStop()
        {
            var m = new MovieTimeline { length = 10f };
            m.keys.Add(new MovieCameraKey { time = 0f, position = new Vector3(0, 0, 0), ease = true });
            m.keys.Add(new MovieCameraKey { time = 4f, position = new Vector3(100, 0, 0), ease = true });
            m.keys.Add(new MovieCameraKey { time = 8f, position = new Vector3(200, 0, 0) });
            m.CameraAt(1f, out var p, out _, out _);
            Assert.AreEqual(15.625f, p.x, 1e-3f);
            m.CameraAt(3.99f, out p, out _, out _);
            Assert.AreEqual(100f, p.x, 0.01f, "slowed into the stop");
        }

        // The rotation runs on the same curve: through the middle key of yaw 0 / 80 / 90 the turn's speed is the same on
        // both sides (a slerp per pair turned 40 degrees a second into it and 5 out of it), and halfway between two keys
        // of yaw 0 and 90 it is yaw 45.
        [Test]
        public void TheRotationFollowsTheKeysSmoothly()
        {
            var m = new MovieTimeline { length = 10f };
            m.keys.Add(new MovieCameraKey { time = 0f, rotation = Quaternion.Euler(0, 0, 0) });
            m.keys.Add(new MovieCameraKey { time = 2f, rotation = Quaternion.Euler(0, 80, 0) });
            m.keys.Add(new MovieCameraKey { time = 4f, rotation = Quaternion.Euler(0, 90, 0) });
            const float d = 0.02f;
            m.CameraAt(2f - d, out _, out var before, out _);
            m.CameraAt(2f, out _, out var at, out _);
            m.CameraAt(2f + d, out _, out var after, out _);
            Assert.AreEqual(80f, at.eulerAngles.y, 0.01f, "through the key itself");
            Assert.AreEqual(Quaternion.Angle(before, at), Quaternion.Angle(at, after), 0.05f, "no kink in the turn");
            var two = new MovieTimeline { length = 10f };
            two.keys.Add(new MovieCameraKey { time = 0f, rotation = Quaternion.Euler(0, 0, 0) });
            two.keys.Add(new MovieCameraKey { time = 2f, rotation = Quaternion.Euler(0, 90, 0) });
            two.CameraAt(1f, out _, out var half, out _);
            Assert.AreEqual(45f, half.eulerAngles.y, 0.01f);
        }

        // A key with a look target looks at it from the path, whatever the key's own rotation; a target that isn't there
        // leaves the keys' rotation. (No orbit scale in a test: Unity = game (x, y, -z) * 0.05.)
        [Test]
        public void ALookKeyKeepsItsShipInThePicture()
        {
            var m = new MovieTimeline { length = 10f };
            m.keys.Add(new MovieCameraKey { time = 0f, position = Vector3.zero, look = "Ship1" });
            m.keys.Add(new MovieCameraKey { time = 4f, position = new Vector3(0, 0, -2000), look = "Ship1" });
            var ship = new Vector3(500f, 0f, 50f);   // Unity space; at t = 2 the camera is at Unity (0, 0, 50)
            m.CameraAt(2f, out _, out var r, out _, n => n == "Ship1" ? new Pose(ship, Quaternion.identity) : (Pose?)null);
            Assert.Less(Vector3.Angle(r * Vector3.forward, Vector3.right), 0.1f, "looking at the ship beside it");
            m.CameraAt(2f, out _, out r, out _, n => null);
            Assert.Less(Quaternion.Angle(r, Quaternion.identity), 0.1f, "no such ship: the keys' own rotation");
        }

        [Test]
        public void TwoFocusKeysPullTheFocus()
        {
            var m = new MovieTimeline { length = 10f };
            m.keys.Add(new MovieCameraKey { time = 0f, hasFocus = true, focus = 0.2f });
            m.keys.Add(new MovieCameraKey { time = 4f, position = new Vector3(10, 0, 0), hasFocus = true, focus = 0.6f });
            m.keys.Add(new MovieCameraKey { time = 8f, position = new Vector3(20, 0, 0) });
            m.CameraAt(2f, out _, out _, out _, out float focus);
            Assert.AreEqual(0.4f, focus, 1e-4f, "halfway (smoothstep's middle)");
            m.CameraAt(6f, out _, out _, out _, out focus);
            Assert.AreEqual(0.6f, focus, 1e-4f, "held to a key without one");
            m.CameraAt(9f, out _, out _, out _, out focus);
            Assert.Less(focus, 0f, "the last key sets none: the Camera settings' own");
        }

        // Effect keys: the first key's look before it, the last's after it; between two the numbers blend and the modes are
        // the earlier key's; a key with blend off switches at its time. What a key doesn't hold stays as it is.
        [Test]
        public void EffectKeysBlendNumbersAndSwitchModes()
        {
            var m = new MovieTimeline { length = 20f };
            var values = new[] { 9f, 9f, 9f };
            var modes = new[] { 7, 7 };
            Assert.IsFalse(m.EffectAt(5f, values, modes), "no keys: the look stays the panel's");
            Assert.AreEqual(9f, values[0]);
            m.effects.Add(new MovieEffectKey { time = 8f, values = new[] { 1f, 10f }, modes = new[] { 2 } });
            m.effects.Add(new MovieEffectKey { time = 4f, values = new[] { 0f, 0f }, modes = new[] { 1 } });
            m.effects.Add(new MovieEffectKey { time = 12f, blend = false, values = new[] { 5f, 5f }, modes = new[] { 3 } });
            m.Sort();
            Assert.AreEqual(12f, m.LastTime());
            Assert.IsTrue(m.EffectAt(1f, values, modes));
            Assert.AreEqual(0f, values[0], "before the first key: its look");
            Assert.AreEqual(1, modes[0]);
            Assert.AreEqual(9f, values[2], "a number the keys don't hold stays");
            Assert.AreEqual(7, modes[1]);
            m.EffectAt(6f, values, modes);
            Assert.AreEqual(0.5f, values[0], 1e-4f, "halfway between two keys");
            Assert.AreEqual(5f, values[1], 1e-4f);
            Assert.AreEqual(1, modes[0], "the mode switches at the later key");
            m.EffectAt(8f, values, modes);
            Assert.AreEqual(2, modes[0]);
            m.EffectAt(11.9f, values, modes);
            Assert.AreEqual(1f, values[0], 1e-4f, "the next key doesn't blend: this one holds");
            m.EffectAt(12f, values, modes);
            Assert.AreEqual(5f, values[0], "and switches at its time");
            m.EffectAt(19f, values, modes);
            Assert.AreEqual(3, modes[0], "after the last key: its look");

            var back = MovieTimeline.FromJson(m.ToJson());
            Assert.AreEqual(3, back.effects.Count, "saved with the movie");
            Assert.IsFalse(back.effects[2].blend);
            Assert.AreEqual(10f, back.effects[1].values[1]);
        }

        // The camera shake is an effect key's last number (UI.MovieEffects): none without keys or in a key made before
        // it, blended like the look's numbers, kept when the key takes the look again; its turn is the same for the same
        // clip time (every take shakes alike) and none at 0.
        [Test]
        public void TheCameraShakeIsAnEffectKeysNumber()
        {
            var m = new MovieTimeline { length = 10f };
            Fx.Shake = 0.7f;
            Assert.IsFalse(Fx.Apply(m, 1f));
            Assert.AreEqual(0f, Fx.Shake, "no keys: no shake");
            var a = new MovieEffectKey { time = 2f };
            var b = new MovieEffectKey { time = 4f };
            Fx.Capture(a);
            Fx.Capture(b);
            Assert.AreEqual(0f, Fx.ShakeOf(a));
            Fx.SetShake(b, 3f);
            Assert.AreEqual(1f, Fx.ShakeOf(b), "0 to 1");
            m.effects.Add(a);
            m.effects.Add(b);
            Assert.IsTrue(Fx.Apply(m, 3f));
            Assert.AreEqual(0.5f, Fx.Shake, 1e-4f, "blends between the keys");
            Fx.Capture(b);
            Assert.AreEqual(1f, Fx.ShakeOf(b), "taking the look again keeps the key's shake");
            var old = new MovieEffectKey { time = 6f, values = new float[Fx.ShakeIndex] };
            Assert.AreEqual(0f, Fx.ShakeOf(old), "a key from before the shake");
            Fx.SetShake(old, 0.4f);
            Assert.AreEqual(0.4f, Fx.ShakeOf(old), 1e-6f);
            Fx.Apply(m, 0f);

            Assert.AreEqual(Quaternion.identity, Fx.ShakeTurn(0f, 3.21f));
            Assert.AreEqual(Fx.ShakeTurn(1f, 3.21f), Fx.ShakeTurn(1f, 3.21f));
            Assert.AreNotEqual(Fx.ShakeTurn(1f, 3.21f), Fx.ShakeTurn(1f, 3.5f), "moves with the clip's time");
            Assert.Less(Quaternion.Angle(Quaternion.identity, Fx.ShakeTurn(1f, 3.21f)), 6f, "a few degrees at the most");
        }

        // Speed keys: 1 until the first; each key's speed is reached over its ramp from what the one before had reached.
        [Test]
        public void SpeedKeysRampTheWorldsSpeed()
        {
            var m = new MovieTimeline { length = 20f };
            Assert.AreEqual(1f, m.SpeedAt(5f), "no keys: normal speed");
            m.speeds.Add(new MovieSpeedKey { time = 2f, speed = 0.2f, ramp = 1f });
            m.speeds.Add(new MovieSpeedKey { time = 6f, speed = 1f, ramp = 0f });
            m.speeds.Add(new MovieSpeedKey { time = 10f, speed = 0.5f, ramp = 4f });
            m.speeds.Add(new MovieSpeedKey { time = 12f, speed = 2f, ramp = 1f });
            Assert.AreEqual(1f, m.SpeedAt(1.9f));
            Assert.AreEqual(0.6f, m.SpeedAt(2.5f), 1e-4f, "halfway down the ramp");
            Assert.AreEqual(0.2f, m.SpeedAt(5f), 1e-4f);
            Assert.AreEqual(1f, m.SpeedAt(6f), "no ramp: at once");
            Assert.AreEqual(0.75f, m.SpeedAt(12f), 1e-4f, "half of a 4 s ramp done when the next key takes over");
            Assert.AreEqual(1.375f, m.SpeedAt(12.5f), 1e-4f, "from 0.75, not from 0.5");
            Assert.AreEqual(2f, m.SpeedAt(19f), 1e-4f);
        }

        // A movie saved before the speed keys, ease, look and focus: its JSON has none of them.
        [Test]
        public void AnOlderMovieStillOpens()
        {
            var m = MovieTimeline.FromJson("{\"version\":1,\"name\":\"old\",\"length\":5,\"cues\":[{\"time\":1,\"command\":\"fade @a out 1\"}]," +
                                           "\"keys\":[{\"time\":0,\"position\":{\"x\":1,\"y\":2,\"z\":3},\"rotation\":{\"x\":0,\"y\":0,\"z\":0,\"w\":1},\"fov\":40,\"cut\":false}]}");
            Assert.IsNotNull(m);
            Assert.AreEqual(0, m.speeds.Count);
            Assert.AreEqual("", m.keys[0].look);
            Assert.IsFalse(m.keys[0].ease || m.keys[0].hasFocus);
            Assert.IsTrue(m.CameraAt(1f, out var p, out _, out float fov));
            Assert.AreEqual(new Vector3(1, 2, 3), p);
            Assert.AreEqual(40f, fov);
            Assert.IsTrue(m.endSet, "its length was typed: it stays");
            m.FitLength();
            Assert.AreEqual(5f, m.length);
        }

        // A key attached to a ship keeps its place and view in the ship's frame: the ship moved and turned, the key with it.
        [Test]
        public void AnAttachedKeyMovesWithItsShip()
        {
            var ship = new Pose(new Vector3(100f, 0f, 0f), Quaternion.identity);
            System.Func<string, Pose?> where = n => n == "player" ? ship : (Pose?)null;
            var key = new MovieCameraKey { position = new Vector3(2000f, 0f, -200f), rotation = Quaternion.Euler(0f, 90f, 0f) };   // Unity (100, 0, 10)
            MovieTimeline.Attach(key, "player", ship, where);
            Assert.AreEqual("player", key.attach);
            Assert.IsTrue(MovieTimeline.KeyPose(key, where, out var p, out var r));
            Assert.Less((p - new Vector3(2000f, 0f, -200f)).magnitude, 0.01f, "attaching keeps the view");
            ship = new Pose(new Vector3(0f, 50f, 0f), Quaternion.Euler(0f, 90f, 0f));
            MovieTimeline.KeyPose(key, where, out p, out r);
            // 10 m ahead of the ship, which now faces Unity +x: Unity (10, 50, 0).
            Assert.Less((World.OrbitScale.ToUnity(p) - new Vector3(10f, 50f, 0f)).magnitude, 0.01f);
            Assert.Less(Quaternion.Angle(r, Quaternion.Euler(0f, 180f, 0f)), 0.1f);
            var m = new MovieTimeline();
            m.keys.Add(key);
            Assert.IsFalse(m.CameraAt(0f, out _, out _, out _, n => null), "its ship isn't there: no pose, not the ship frame's numbers");
            MovieTimeline.Attach(key, "", null, where);
            Assert.AreEqual("", key.attach);
            Assert.Less((World.OrbitScale.ToUnity(key.position) - new Vector3(10f, 50f, 0f)).magnitude, 0.01f, "freed where it is");
        }

        // An object track has its object from its first key to its last, on the camera's kind of path; a spawning track's
        // ship is in the scene from the first key and, leaving, until the last.
        [Test]
        public void AnObjectTrackHasItsObjectBetweenItsKeys()
        {
            var track = new MovieObjectTrack { target = "Ship1", spawn = "12 neutral" };
            track.keys.Add(new MovieCameraKey { time = 2f, position = Vector3.zero });
            track.keys.Add(new MovieCameraKey { time = 6f, position = new Vector3(400f, 0f, 0f) });
            Assert.IsFalse(MovieTimeline.ObjectAt(track, 1f, out _, out _));
            Assert.IsTrue(MovieTimeline.ObjectAt(track, 4f, out var p, out _));
            Assert.AreEqual(200f, p.x, 0.01f);
            Assert.IsFalse(MovieTimeline.ObjectAt(track, 7f, out _, out _), "after its last key it flies itself");
            Assert.IsFalse(MovieTimeline.Wanted(track, 1f));
            Assert.IsTrue(MovieTimeline.Wanted(track, 2f) && MovieTimeline.Wanted(track, 6f));
            Assert.IsFalse(MovieTimeline.Wanted(track, 7f), "it leaves");
            track.leaves = false;
            Assert.IsTrue(MovieTimeline.Wanted(track, 7f), "it stays");
            track.keys.RemoveAt(1);
            track.leaves = true;
            Assert.IsTrue(MovieTimeline.Wanted(track, 9f) && MovieTimeline.ObjectAt(track, 9f, out _, out _), "one key: it stays there");

            var m = new MovieTimeline();
            m.tracks.Add(track);
            track.keys.Add(new MovieCameraKey { time = 1f });
            var back = MovieTimeline.FromJson(m.ToJson());
            Assert.AreEqual("12 neutral", back.tracks[0].spawn);
            Assert.AreEqual(1f, back.tracks[0].keys[0].time, "sorted");
        }

        // The end follows the last marker until it is put by hand; then a marker beyond it still pushes it on.
        [Test]
        public void TheEndFollowsTheLastMarker()
        {
            var m = new MovieTimeline();
            m.cues.Add(new MovieCue { time = 12f, command = "fade @a out 1" });
            m.FitLength();
            Assert.AreEqual(12f + MovieTimeline.Tail, m.length);
            m.cues[0].time = 3f;
            m.FitLength();
            Assert.AreEqual(3f + MovieTimeline.Tail, m.length);
            m.endSet = true;
            m.length = 20f;
            m.FitLength();
            Assert.AreEqual(20f, m.length);
            m.tracks.Add(new MovieObjectTrack());
            m.tracks[0].keys.Add(new MovieCameraKey { time = 25f });
            m.FitLength();
            Assert.AreEqual(25f, m.length);
        }

        [Test]
        public void TheLanesGoByTheCommandWord()
        {
            Assert.AreEqual(MovieTrack.Scene, MovieTimeline.TrackOf("camera @a player"));
            Assert.AreEqual(MovieTrack.Ships, MovieTimeline.TrackOf("/npc @a Ship1 goto 0 0 0"));
            Assert.AreEqual(MovieTrack.Text, MovieTimeline.TrackOf("TITLE @a Hello"));
            Assert.AreEqual(MovieTrack.Sound, MovieTimeline.TrackOf("music @a battle"));
            Assert.AreEqual(MovieTrack.Other, MovieTimeline.TrackOf("credits @a 5"));
        }

        [Test]
        public void AMovieIsSavedAndOpened()
        {
            var m = Sample();
            m.name = "my film!";
            m.keys.Add(new MovieCameraKey { time = 2f, position = new Vector3(1, 2, 3), rotation = Quaternion.Euler(0, 90, 0), fov = 35f, cut = true,
                                            ease = true, look = "Ship1", hasFocus = true, focus = 0.3f });
            m.speeds.Add(new MovieSpeedKey { time = 3f, speed = 0.1f, ramp = 2f });
            m.Save();
            Assert.AreEqual("my_film", m.name, "a file-safe name");
            CollectionAssert.Contains(MovieTimeline.List(), "my_film");
            var back = MovieTimeline.Load("my_film");
            Assert.IsNotNull(back);
            Assert.AreEqual(4, back.cues.Count);
            Assert.AreEqual(1.5f, back.cues[0].time, "sorted on saving");
            Assert.AreEqual(35f, back.keys[0].fov);
            Assert.IsTrue(back.keys[0].cut);
            Assert.IsTrue(back.keys[0].ease && back.keys[0].hasFocus);
            Assert.AreEqual("Ship1", back.keys[0].look);
            Assert.AreEqual(0.3f, back.keys[0].focus);
            Assert.AreEqual(0.1f, back.speeds[0].speed);
            Assert.AreEqual(2f, back.speeds[0].ramp);
            Assert.AreEqual(m.Script(), back.Script());
            Assert.IsNull(MovieTimeline.Load("nothing_here"));
        }

        // Tweens: a key's number is reached smoothly by itself, or linearly, easing in or out.
        [Test]
        public void TweensShapeHowAKeysNumberIsReached()
        {
            Assert.AreEqual(0.15625f, MovieTimeline.Ease(MovieTimeline.Smooth, 0.25f), 1e-5f);
            Assert.AreEqual(0.25f, MovieTimeline.Ease(MovieTimeline.Linear, 0.25f), 1e-5f);
            Assert.AreEqual(0.0625f, MovieTimeline.Ease(MovieTimeline.EaseIn, 0.25f), 1e-5f);
            Assert.AreEqual(0.4375f, MovieTimeline.Ease(MovieTimeline.EaseOut, 0.25f), 1e-5f);
            for (int t = 0; t < MovieTimeline.TweenCount; t++)
            {
                Assert.AreEqual(0f, MovieTimeline.Ease(t, -1f));
                Assert.AreEqual(1f, MovieTimeline.Ease(t, 2f), 1e-6f, "never past the key's number");
            }

            var m = new MovieTimeline { length = 20f };
            m.speeds.Add(new MovieSpeedKey { time = 2f, speed = 0.2f, ramp = 4f });
            Assert.AreEqual(1f - 0.8f * 0.15625f, m.SpeedAt(3f), 1e-4f, "smooth by itself: a slow start");
            m.speeds[0].tween = MovieTimeline.Linear;
            Assert.AreEqual(0.8f, m.SpeedAt(3f), 1e-4f);
            m.speeds[0].tween = MovieTimeline.EaseOut;
            Assert.AreEqual(1f - 0.8f * 0.4375f, m.SpeedAt(3f), 1e-4f);

            m.effects.Add(new MovieEffectKey { time = 0f, values = new[] { 0f } });
            m.effects.Add(new MovieEffectKey { time = 4f, values = new[] { 8f }, tween = MovieTimeline.EaseIn });
            var values = new float[1];
            m.EffectAt(1f, values, new int[0]);
            Assert.AreEqual(0.5f, values[0], 1e-4f, "the later key's tween: 8 x 0.25 squared");
            var back = MovieTimeline.FromJson(m.ToJson());
            Assert.AreEqual(MovieTimeline.EaseIn, back.effects[1].tween);
            Assert.AreEqual(MovieTimeline.EaseOut, back.speeds[0].tween);
        }

        // An object track's sub-tracks: its own speed keys are its pace along its path, its rotation keys a turn on top
        // of the path's rotation.
        [Test]
        public void AnObjectsSubTracksSetItsPaceAndTurnIt()
        {
            var track = new MovieObjectTrack { target = "Ship1", spawn = "12 neutral" };
            track.keys.Add(new MovieCameraKey { time = 2f, position = Vector3.zero });
            track.keys.Add(new MovieCameraKey { time = 6f, position = new Vector3(400f, 0f, 0f) });
            Assert.AreEqual(5f, MovieTimeline.PathTime(track, 5f), "no speed keys: as keyed");
            track.speeds.Add(new MovieSpeedKey { time = 2f, speed = 0.5f, ramp = 0f });
            Assert.AreEqual(3f, MovieTimeline.PathTime(track, 4f), 1e-3f, "at half pace two seconds are one");
            Assert.IsTrue(MovieTimeline.ObjectAt(track, 4f, out var p, out _));
            MovieTimeline.PathAt(track.keys, 3f, out var keyed, out _, out _, out _);
            Assert.AreEqual(keyed.x, p.x, 0.5f, "where the path is at 3 s");
            Assert.Greater(p.x, 10f);
            Assert.IsTrue(MovieTimeline.ObjectAt(track, 9f, out p, out _), "slower: still on its path after its last key's time");
            Assert.IsTrue(MovieTimeline.Wanted(track, 9f));
            Assert.IsFalse(MovieTimeline.Wanted(track, 10.5f), "it leaves once it has been at its last key");
            track.speeds.Add(new MovieSpeedKey { time = 4f, speed = 0f, ramp = 0f });
            Assert.AreEqual(3f, MovieTimeline.PathTime(track, 30f), 1e-3f, "a pace of 0: it stands");
            track.speeds.Clear();

            track.turns.Add(new MovieTurnKey { time = 2f });
            track.turns.Add(new MovieTurnKey { time = 4f, turn = new Vector3(0f, 0f, 360f), tween = MovieTimeline.Linear });
            Assert.AreEqual(new Vector3(0f, 0f, 90f), MovieTimeline.TurnAt(track, 2.5f), "the numbers blend: a full roll, not the short way");
            Assert.AreEqual(Vector3.zero, MovieTimeline.TurnAt(track, 1f));
            Assert.AreEqual(360f, MovieTimeline.TurnAt(track, 9f).z);
            MovieTimeline.ObjectAt(track, 2.5f, out _, out var r);
            Assert.Less(Vector3.Distance(Vector3.right, r * Vector3.up), 1e-3f, "a quarter roll to the right: its top points right");
            Assert.Less(Vector3.Distance(Vector3.forward, r * Vector3.forward), 1e-3f);

            var m = new MovieTimeline();
            m.tracks.Add(track);
            track.speeds.Add(new MovieSpeedKey { time = 30f });
            track.turns.Insert(0, new MovieTurnKey { time = 12f });
            m.Sort();
            Assert.AreEqual(12f, track.turns[2].time, "the sub-tracks are sorted too");
            Assert.AreEqual(30f, m.LastTime());
            var back = MovieTimeline.FromJson(m.ToJson());
            Assert.AreEqual(360f, back.tracks[0].turns[1].turn.z);
            Assert.AreEqual(1, back.tracks[0].speeds.Count);
        }

        // The pick lists change one part of a cue's line and leave the rest (Events.MovieCueWords).
        [Test]
        public void ACuesLineIsChangedOnePartAtATime()
        {
            const string fire = "npc @a Ship1 fire for 3";
            Assert.AreEqual("Ship1", MovieCueWords.NpcShip(fire));
            Assert.AreEqual("Ship1", MovieCueWords.NpcShip("npc @a[orbit= 78] Ship1 fire"));
            Assert.AreEqual("npc @a[orbit= 78] Ship2 fire", MovieCueWords.WithNpcShip("npc @a[orbit= 78] Ship1 fire", "Ship2"));
            Assert.AreEqual("fire", MovieCueWords.NpcOrder(fire));
            Assert.AreEqual("", MovieCueWords.NpcTarget(fire));
            Assert.AreEqual("npc @a Ship2 fire for 3", MovieCueWords.WithNpcShip(fire, "Ship2"));
            string at = MovieCueWords.WithNpcTarget(fire, "Ship2");
            Assert.AreEqual("npc @a Ship1 fire for 3 at ship Ship2", at);
            Assert.AreEqual("Ship2", MovieCueWords.NpcTarget(at));
            Assert.AreEqual("npc @a Ship1 fire for 3 at player", MovieCueWords.WithNpcTarget(at, "player"));
            Assert.AreEqual(fire, MovieCueWords.WithNpcTarget(at, ""), "no target: the \"at\" goes too");
            Assert.IsTrue(EventShipOrders.TryParse("Ship1 fire for 3 at ship Ship2", out var parsed, out _) && parsed.at, "and the order still reads");
            // The cue's gun or missile: the number after the order's word.
            Assert.AreEqual(-1, MovieCueWords.NpcItem(at), "its own");
            string gun = MovieCueWords.WithNpcItem(at, 7);
            Assert.AreEqual("npc @a Ship1 fire 7 for 3 at ship Ship2", gun);
            Assert.AreEqual(7, MovieCueWords.NpcItem(gun));
            Assert.AreEqual("Ship2", MovieCueWords.NpcTarget(gun));
            Assert.AreEqual("npc @a Ship1 fire 9 for 3 at ship Ship2", MovieCueWords.WithNpcItem(gun, 9));
            Assert.AreEqual(at, MovieCueWords.WithNpcItem(gun, -1), "its own again");
            Assert.AreEqual(-1, MovieCueWords.NpcItem("npc Ship1 speed 2"), "another order's number isn't an item");
            Assert.IsTrue(EventShipOrders.TryParse("Ship1 fire 7 for 3 at ship Ship2", out parsed, out _) && parsed.item == 7 && parsed.seconds == 3f);

            const string attack = "npc @a Red Leader attack player";
            Assert.AreEqual("Red Leader", MovieCueWords.NpcShip(attack));
            Assert.AreEqual("player", MovieCueWords.NpcTarget(attack));
            Assert.AreEqual("npc @a Red Leader attack ship Ship2", MovieCueWords.WithNpcTarget(attack, "Ship2"));
            Assert.AreEqual(attack, MovieCueWords.WithNpcTarget(attack, ""), "an attack needs its target");
            Assert.AreEqual("npc @a Red Leader cloak on", MovieCueWords.WithNpcOrder(attack, "cloak", "on"));
            Assert.AreEqual("npc @a Red Leader cloak off", MovieCueWords.WithCloak("npc @a Red Leader cloak on", false));
            Assert.IsFalse(MovieCueWords.CloakOn("npc Ship1 cloak off"));
            Assert.IsTrue(MovieCueWords.CloakOn("npc Ship1 cloak"));
            Assert.IsFalse(MovieCueWords.Npc("fade @a out 1", out _, out _, out _));
            Assert.IsFalse(MovieCueWords.Npc("npc @a \"Red Leader\" attack player", out _, out _, out _), "a quoted name: the line is edited as it is");
            foreach (string order in EventShipOrders.Orders) Assert.IsTrue(EventShipOrders.IsOrder(order));

            const string spawn = "spawn @a 12 enemy named Ship1 at 0 0 1000";
            Assert.AreEqual(12, MovieCueWords.SpawnShip(spawn));
            Assert.AreEqual(0, MovieCueWords.SpawnSide(spawn));
            Assert.AreEqual("spawn @a 30 enemy named Ship1 at 0 0 1000", MovieCueWords.WithSpawnShip(spawn, 30));
            Assert.AreEqual("spawn @a 12 neutral named Ship1 at 0 0 1000", MovieCueWords.WithSpawnSide(spawn, 2));
            // (an object track's spawn words)
            Assert.AreEqual(2, MovieCueWords.SpawnSide("12 neutral hull 0.1"));
            Assert.AreEqual("12 friendly hull 0.1", MovieCueWords.WithSpawnSide("12 neutral hull 0.1", 1));
            Assert.AreEqual("12 friendly hull 0.1", MovieCueWords.WithSpawnSide("12 hull 0.1", 1), "no side yet: after the ship");
            Assert.AreEqual(-1, MovieCueWords.SpawnShip("wreck vossk"));
            Assert.AreEqual("wreck vossk", MovieCueWords.WithSpawnShip("wreck vossk", 3));
        }

        // The editor's markers are on the frames of the clips' frame rate; another rate puts them on its frames.
        [Test]
        public void AnotherFrameRatePutsTheMarkersOnItsFrames()
        {
            var m = Sample();
            m.keys.Add(new MovieCameraKey { time = 1.03f });
            var track = new MovieObjectTrack();
            track.turns.Add(new MovieTurnKey { time = 2.51f });
            track.speeds.Add(new MovieSpeedKey { time = 0.01f });
            m.tracks.Add(track);
            m.SnapTimes(1f / 24f);
            Assert.AreEqual(25f / 24f, m.keys[0].time, 1e-5f, "the nearest frame");
            Assert.AreEqual(60f / 24f, track.turns[0].time, 1e-5f);
            Assert.AreEqual(0f, track.speeds[0].time, 1e-5f);
            Assert.AreEqual(1.5f, m.cues[0].time, 1e-5f, "sorted; 1.5 s is frame 36 already");
            m.SnapTimes(0f);
            Assert.AreEqual(25f / 24f, m.keys[0].time, 1e-5f, "no step: left alone");
            Assert.IsTrue(MovieTimeline.FromJson("{}").cameraOpen, "an older movie's camera track is unfolded");
        }
    }
}
