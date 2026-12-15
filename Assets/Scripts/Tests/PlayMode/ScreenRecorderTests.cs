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

        // ISO BMFF box sizes include the header. A zero length extends to the end of the parent.
        static System.Collections.Generic.IEnumerable<(int start, int end)> Boxes(byte[] bytes, int start, int end, string type)
        {
            uint U32(int p) => (uint)bytes[p] << 24 | (uint)bytes[p + 1] << 16 | (uint)bytes[p + 2] << 8 | bytes[p + 3];
            while (start < end)
            {
                Assert.GreaterOrEqual(end - start, 8, "box header");
                ulong size = U32(start);
                int header = 8;
                if (size == 1)
                {
                    Assert.GreaterOrEqual(end - start, 16, "extended size");
                    size = ((ulong)U32(start + 8) << 32) | U32(start + 12);
                    header = 16;
                }
                else if (size == 0) size = (ulong)(end - start);
                Assert.IsTrue(size >= (ulong)header && size <= (ulong)(end - start), "box fits its parent");
                int next = start + (int)size;
                if (Encoding.ASCII.GetString(bytes, start + 4, 4) == type) yield return (start + header, next);
                start = next;
            }
        }

        static string Handler(byte[] bytes, (int start, int end) track)
        {
            var media = Boxes(bytes, track.start, track.end, "mdia").Single();
            var handler = Boxes(bytes, media.start, media.end, "hdlr").Single();
            Assert.GreaterOrEqual(handler.end - handler.start, 12);
            return Encoding.ASCII.GetString(bytes, handler.start + 8, 4);
        }

        /// <summary>Linux's encoder (FfmpegEncoder), which Windows takes with $GOF2_RECORDER=ffmpeg: the clip has its picture
        /// and its sound (two streams by the MP4's track boxes).</summary>
        [UnityTest]
        public IEnumerator AnFfmpegRecordingIsAnMp4WithSound()
        {
            if (!FfmpegEncoder.Found) Assert.Ignore("no ffmpeg on this machine");
            yield return Orbit();
            string previous = System.Environment.GetEnvironmentVariable("GOF2_RECORDER");
            System.Environment.SetEnvironmentVariable("GOF2_RECORDER", "ffmpeg");
            try
            {
                Assert.IsTrue(ScreenRecorder.Begin("ffmpeg"));
                string path = ScreenRecorder.CurrentPath;
                yield return RecordFor(2.5f);
                ScreenRecorder.Stop();
                AssertMp4(path);
                var bytes = File.ReadAllBytes(path);
                var movie = Boxes(bytes, 0, bytes.Length, "moov").Single();
                var handlers = Boxes(bytes, movie.start, movie.end, "trak").Select(t => Handler(bytes, t)).ToArray();
                CollectionAssert.AreEquivalent(new[] { "vide", "soun" }, handlers);
                Assert.That(ClipLibrary.List().Single().seconds, Is.InRange(2f, 3f));
            }
            finally { System.Environment.SetEnvironmentVariable("GOF2_RECORDER", previous); }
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
