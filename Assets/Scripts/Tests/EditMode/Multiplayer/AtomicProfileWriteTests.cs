using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GoF2Remake.Multiplayer;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class AtomicProfileWriteTests : SandboxTest
    {
        [Test, Timeout(30000)]
        public void ActiveProfileStaysReadableWhileNewVersionsReplaceIt()
        {
            string path = Path.Combine(Sandbox, "profile.json");
            string tail = "\n" + new string('x', 2048) + "\n保存 é";
            string Payload(int version) => "generation:" + version + tail;
            Assert.IsTrue(NetProfiles.Write(path, Payload(0)));
            int stop = 0, missing = 0, partial = 0, reads = 0;
            using var ready = new ManualResetEventSlim();
            var reader = Task.Run(() =>
            {
                ready.Set();
                while (Volatile.Read(ref stop) == 0)
                {
                    try
                    {
                        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        using var text = new StreamReader(stream);
                        string value = text.ReadToEnd();
                        if (!value.StartsWith("generation:", StringComparison.Ordinal) || !value.EndsWith(tail, StringComparison.Ordinal))
                            Interlocked.Increment(ref partial);
                        Interlocked.Increment(ref reads);
                    }
                    catch (FileNotFoundException) { Interlocked.Increment(ref missing); }
                }
            });
            try
            {
                Assert.IsTrue(ready.Wait(5000), "the concurrent reader started");
                for (int i = 1; i <= 512; i++)
                {
                    Assert.IsTrue(NetProfiles.Write(path, Payload(i)), "replacement " + i);
                    if ((i & 7) == 0) Thread.Yield();
                }
            }
            finally
            {
                Volatile.Write(ref stop, 1);
                Assert.IsTrue(reader.Wait(5000), "the reader stopped before sandbox cleanup");
            }
            Assert.Greater(reads, 0, "the concurrent reader made progress");
            Assert.AreEqual(0, missing, "the active profile must remain visible to concurrent readers");
            Assert.AreEqual(0, partial, "readers see complete old or new profiles");
            Assert.AreEqual(Payload(512), File.ReadAllText(path));
            Assert.AreEqual(Payload(511), File.ReadAllText(path + ".bak"), "the previous complete profile remains the backup");
        }
    }
}
