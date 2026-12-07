// ScreenRecorderTests.cs
// Feature: docs/notes/platforms.md "Screen recorder": in flight the recorder writes an MP4 of the screen (the encoder's
// file starts with an "ftyp" box), its thumbnail and its length go beside it, and the clips list shows it; a Movie mode
// take with "record takes" on is a clip of its own. Windows only (the Editor's encoder: gof2_recorder.dll).
// Expected values: the rules in UI.ScreenRecorder / ClipLibrary.

using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.UI;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class ScreenRecorderTests : PlayModeTest
    {
        static int QuietStation => Db.Stations.First(s => s.system == 19).index;

        IEnumerator Orbit()
        {
            FreePlayAt(QuietStation);
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver, 60f, "the orbit");
            ScreenRecorder.Install();
        }

        static void CaptureInBatch()
        {
            // Batch test runners do not dispatch WaitForEndOfFrame. Exercise the recorder's real GPU/readback/encoder
            // path at that boundary explicitly; an interactive player still uses its ordinary end-of-frame coroutine.
            if (!Application.isBatchMode || !ScreenRecorder.Recording) return;
            var recorder = Find<ScreenRecorder>();
            Invoke(recorder, "Frame", Get<int>(recorder, "session"));
        }

        static IEnumerator RecordFor(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) { CaptureInBatch(); yield return null; }
        }

        static void AssertMp4(string path)
        {
            Assert.IsTrue(File.Exists(path), path);
            string evidence = System.Environment.GetEnvironmentVariable("GOF2_AUDIT_CAPTURE");
            if (!string.IsNullOrEmpty(evidence))
            {
                string folder = Path.Combine(evidence, "recordings");
                Directory.CreateDirectory(folder);
                File.Copy(path, Path.Combine(folder, Path.GetFileName(path)), true);
            }
            var head = new byte[8];
            using (var f = File.OpenRead(path)) f.Read(head, 0, 8);
            Assert.AreEqual("ftyp", Encoding.ASCII.GetString(head, 4, 4), "an MP4");
            Assert.Greater(new FileInfo(path).Length, 20_000);
        }

        [UnityTest]
        public IEnumerator ARecordingIsAnMp4WithItsThumbnailAndLength()
        {
            if (!ScreenRecorder.Supported) Assert.Ignore("no encoder on this platform");
            yield return Orbit();
            Assert.IsTrue(ScreenRecorder.Begin("test"));
            Assert.IsTrue(ScreenRecorder.Recording);
            string path = ScreenRecorder.CurrentPath;
            yield return RecordFor(2.5f);
            ScreenRecorder.Stop();
            Assert.IsFalse(ScreenRecorder.Recording);
            AssertMp4(path);
            var clip = ClipLibrary.List().Single();
            Assert.AreEqual(Path.GetFileNameWithoutExtension(path), clip.name);
            Assert.That(clip.seconds, Is.InRange(2f, 3f));
            yield return WaitFor(() => ClipLibrary.List().Single().thumbnail != null, 5f, "the thumbnail");
        }

        /// <summary>Linux's encoder (FfmpegEncoder), which Windows takes with $GOF2_RECORDER=ffmpeg: the clip has its picture
        /// and its sound (two streams by the MP4's track boxes).</summary>
        [UnityTest]
        public IEnumerator AnFfmpegRecordingIsAnMp4WithSound()
        {
            if (!FfmpegEncoder.Found) Assert.Ignore("no ffmpeg on this machine");
            yield return Orbit();
            System.Environment.SetEnvironmentVariable("GOF2_RECORDER", "ffmpeg");
            try
            {
                Assert.IsTrue(ScreenRecorder.Begin("ffmpeg"));
                string path = ScreenRecorder.CurrentPath;
                yield return RecordFor(2.5f);
                ScreenRecorder.Stop();
                AssertMp4(path);
                string text = Encoding.ASCII.GetString(File.ReadAllBytes(path));
                Assert.AreEqual(2, System.Text.RegularExpressions.Regex.Matches(text, "trak").Count, "a picture and a sound track");
                Assert.That(ClipLibrary.List().Single().seconds, Is.InRange(2f, 3f));
            }
            finally { System.Environment.SetEnvironmentVariable("GOF2_RECORDER", null); }
        }

        [UnityTest]
        public IEnumerator AMovieTakeIsAClipOfItsOwn()
        {
            if (!ScreenRecorder.Supported) Assert.Ignore("no encoder on this platform");
            yield return Orbit();
            var movie = Get<MovieMode>(Find<FlightHud>(), "movie");
            movie.Enter(Find<SpaceLevel>());
            var timeline = new MovieTimeline { name = "ambush", length = 1.5f };
            timeline.cues.Add(new MovieCue { time = 0f, command = "letterbox @a on" });
            typeof(MovieMode).GetField("movie", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, timeline);
            typeof(MovieMode).GetField("recordTakes", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, true);
            try
            {
                Invoke(movie, "Play");
                Assert.IsTrue(ScreenRecorder.Recording, "the take records");
                yield return WaitFor(() => { CaptureInBatch(); return !movie.Playing; }, 10f, "the take's end");
                Assert.IsFalse(ScreenRecorder.Recording, "the take's end stops it");
                var clip = ClipLibrary.List().Single();
                StringAssert.StartsWith("ambush_", clip.name);
                AssertMp4(clip.path);
            }
            finally
            {
                typeof(MovieMode).GetField("recordTakes", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false);
                movie.Exit();
            }
        }
    }
}
