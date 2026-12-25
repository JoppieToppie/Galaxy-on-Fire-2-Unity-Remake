using System;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class MultiplayerSecurityTests
    {
        [TestCase(-1, -1)] [TestCase(0, -2)] [TestCase(3, 0)] [TestCase(1, int.MaxValue)]
        public void InvalidWireSlicesFailWithoutThrowing(int offset, int count)
        {
            var reader = new WireReader(new byte[2], offset, count);
            Assert.IsFalse(reader.Ok);
            Assert.DoesNotThrow(() => reader.Text());
        }

        [Test]
        public void OverflowAndOverlongVarintsAreRejected()
        {
            var overflow = new byte[10]; Array.Fill(overflow, (byte)0xff); overflow[9] = 2;
            var reader = new WireReader(overflow); reader.VarULong(); Assert.IsFalse(reader.Ok);
            reader = new WireReader(new byte[] { 0x80, 0 }); reader.VarULong(); Assert.IsFalse(reader.Ok);
            var writer = new WireWriter(); writer.VarULong(1UL << 32);
            reader = new WireReader(writer.ToArray()); reader.VarInt(); Assert.IsFalse(reader.Ok);
            reader = new WireReader(new byte[] { 2 }); reader.Bool(); Assert.IsFalse(reader.Ok);
        }

        [Test]
        public void MalformedUtf8DoesNotAcquireAnAlternativeIdentity()
        {
            var reader = new WireReader(new byte[] { 2, 0xc0, 0xaf });
            Assert.AreEqual("", reader.Text()); Assert.IsFalse(reader.Ok);
        }

        [Test]
        public void PoseDecoderRejectsReservedFlagsOversizeAndNonFiniteValues()
        {
            var entries = new List<PoseEntry>();
            Assert.IsFalse(PoseBatch.Decode(new byte[PoseBatch.MaxBytes + 1], out _, out _, entries));
            Assert.IsFalse(PoseBatch.Decode(new byte[] { 0, 0, 0, 0, 1, 0x80 }, out _, out _, entries));
            var writer = new WireWriter(); writer.UShort(1); writer.UShort(1); writer.VarULong(1); writer.Byte(2);
            writer.Float(float.NaN); writer.Float(0); writer.Float(0); writer.UInt(0);
            Assert.IsFalse(PoseBatch.Decode(writer.ToArray(), out _, out _, entries));
        }

        [Test]
        public void BoundedParserFuzzNeverThrows()
        {
            var random = new System.Random(711337);
            var entries = new List<PoseEntry>();
            for (int i = 0; i < 10000; i++)
            {
                byte[] bytes = new byte[random.Next(0, 128)]; random.NextBytes(bytes);
                Assert.DoesNotThrow(() => { var reader = new WireReader(bytes); reader.VarInt(); reader.Text(); });
                entries.Clear();
                Assert.DoesNotThrow(() => PoseBatch.Decode(bytes, out _, out _, entries));
            }
        }

        [Test]
        public void JoinPayloadContainsNoReusablePasswordDigest()
        {
            string saved = NetGame.JoinPassword;
            try
            {
                NetGame.JoinPassword = "join-secret";
                string payload = System.Text.Encoding.UTF8.GetString(NetGame.Payload());
                StringAssert.DoesNotContain("join-secret", payload);
                StringAssert.DoesNotContain(NetGame.PasswordProof("join-secret"), payload);
                StringAssert.Contains("challenge-v2", payload);
            }
            finally { NetGame.JoinPassword = saved; }
        }

        [Test]
        public void PasswordProofIsBoundToFreshChallengeAndHostSession()
        {
            byte[] salt = NetAdmission.Random(16), nonce = NetAdmission.Random(32), binding = NetAdmission.Random(32);
            byte[] key = NetAdmission.Derive("secret", salt);
            byte[] proof = NetAdmission.Proof(key, nonce, binding);
            Assert.IsTrue(CryptographicOperations.FixedTimeEquals(proof, NetAdmission.Proof(NetAdmission.Derive(" secret ", salt), nonce, binding)));
            Assert.IsFalse(CryptographicOperations.FixedTimeEquals(proof, NetAdmission.Proof(NetAdmission.Derive("wrong", salt), nonce, binding)));
            Assert.IsFalse(CryptographicOperations.FixedTimeEquals(proof, NetAdmission.Proof(key, NetAdmission.Random(32), binding)));
            Assert.IsFalse(CryptographicOperations.FixedTimeEquals(proof, NetAdmission.Proof(key, nonce, NetAdmission.Random(32))));
        }

        [Test]
        public void OldDigestAndEditorClaimCannotDowngradeAdmission()
        {
            foreach (string payload in new[] { "editor\n\neditor\n", "editor\np1:old-proof\neditor\n", "s2:editor\nchallenge-v2\neditor\n\nextra" })
            {
                var response = new NetworkManager.ConnectionApprovalResponse();
                NetGame.Approve(new NetworkManager.ConnectionApprovalRequest { ClientNetworkId = 12345, Payload = System.Text.Encoding.UTF8.GetBytes(payload) }, response);
                Assert.IsFalse(response.Approved, payload);
            }
        }

        [Test]
        public void SecureAddressPinIsRequiredAndBounded()
        {
            Assert.IsFalse(NetDirectSecurity.Parse("127.0.0.1", out _, out _));
            Assert.IsFalse(NetDirectSecurity.Parse("127.0.0.1#" + new string('x', 64), out _, out _));
            Assert.IsTrue(NetDirectSecurity.Parse("127.0.0.1:7777#" + new string('a', 64), out string plain, out byte[] pin));
            Assert.AreEqual("127.0.0.1:7777", plain); Assert.AreEqual(32, pin.Length);
        }

        [Test]
        public void HostControlledProfileCountsCannotAllocateUnboundedMemory()
        {
            var field = typeof(NetProfileClient).GetField("inParts", BindingFlags.Static | BindingFlags.NonPublic);
            var before = field.GetValue(null);
            foreach (int count in new[] { -1, 65, int.MaxValue })
            {
                Assert.DoesNotThrow(() => NetProfileClient.OnProfileHeader(int.MaxValue, count, "", false, false, -1, false, null, null));
                Assert.AreSame(before, field.GetValue(null));
            }
            Assert.IsNull(NetProfiles.Unpack(new byte[65][]));
            Assert.IsNull(NetProfiles.Unpack(new[] { new byte[NetProfiles.ChunkBytes + 1] }));
        }

        [Test]
        public void EveryInboundRpcRequiresAdmissionEvenWhenTheObjectIsHidden()
        {
            Assert.IsFalse(NetAdmission.Allowed(123456));
            // Inspect source in the editor: NGO rewrites RPC method bodies, so reflection on compiled IL would test generated wrappers.
            string folder = System.IO.Path.Combine(Application.dataPath, "Scripts/Runtime/Net/Multiplayer");
            int checkedCount = 0, declarationCount = 0;
            foreach (string file in System.IO.Directory.GetFiles(folder, "*.cs"))
            {
                string source = System.IO.File.ReadAllText(file);
                declarationCount += System.Text.RegularExpressions.Regex.Matches(source, @"\[Rpc\(SendTo\.Server[^\)]*\)\]").Count;
                foreach (System.Text.RegularExpressions.Match rpc in System.Text.RegularExpressions.Regex.Matches(source,
                    @"\[Rpc\(SendTo\.Server[^\)]*\)\]\s*(?:(?:public|private|internal|protected)\s+)?void\s+\w+\s*\([^\)]*\)\s*\{(?<body>[^}]*)",
                    System.Text.RegularExpressions.RegexOptions.Singleline))
                {
                    StringAssert.StartsWith("if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;", rpc.Groups["body"].Value.TrimStart(), file);
                    checkedCount++;
                }
            }
            Assert.AreEqual(declarationCount, checkedCount);
        }
        [TestCase("expired")] [TestCase("abandoned")] [TestCase("old-session")] [TestCase("current")]
        public void QueuedWebActionCannotExecuteAfterItsDeadlineCancellationOrServerRestart(string scenario)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var web = typeof(WebAdmin);
            var jobType = web.GetNestedType("Job", BindingFlags.NonPublic);
            var requestType = web.GetNestedType("Request", BindingFlags.NonPublic);
            var sessionType = web.GetNestedType("Session", BindingFlags.NonPublic);
            object queue = web.GetField("jobs", flags).GetValue(null);
            Assert.AreEqual(0, (int)queue.GetType().GetProperty("Count").GetValue(queue));
            var queued = web.GetField("queuedJobs", flags);
            int savedQueued = (int)queued.GetValue(null);
            int epoch = (int)web.GetField("serverEpoch", flags).GetValue(null);
            var sessions = (System.Collections.IDictionary)web.GetField("sessions", flags).GetValue(null);
            string id = "gof2-action-fixture-" + Guid.NewGuid().ToString("N");
            object session = Activator.CreateInstance(sessionType, true);
            sessionType.GetField("id").SetValue(session, id);
            sessionType.GetField("created").SetValue(session, Time.realtimeSinceStartup);
            sessionType.GetField("seen").SetValue(session, Time.realtimeSinceStartup);
            object request = Activator.CreateInstance(requestType, true);
            requestType.GetField("method").SetValue(request, "POST");
            requestType.GetField("path").SetValue(request, "/api/logout");
            var headers = (Dictionary<string, string>)requestType.GetField("headers").GetValue(request);
            headers["x-gof2-admin"] = "1"; headers["cookie"] = "gof2admin=" + id;
            object job = Activator.CreateInstance(jobType, true);
            jobType.GetField("request").SetValue(job, request);
            jobType.GetField("epoch").SetValue(job, scenario == "old-session" ? epoch - 1 : epoch);
            jobType.GetField("deadline").SetValue(job, Environment.TickCount64 + (scenario == "expired" ? -1 : 10000));
            jobType.GetField("state").SetValue(job, scenario == "abandoned" ? 2 : 0);
            var done = (System.Threading.ManualResetEventSlim)jobType.GetField("done").GetValue(job);
            try
            {
                sessions.Add(id, session); queued.SetValue(null, savedQueued + 1);
                queue.GetType().GetMethod("Enqueue").Invoke(queue, new[] { job });
                WebAdmin.Pump();
                Assert.IsTrue(done.IsSet);
                object response = jobType.GetField("response").GetValue(job);
                Assert.AreEqual(scenario == "current" ? 200 : 503, response.GetType().GetField("status").GetValue(response));
                Assert.AreEqual(scenario != "current", sessions.Contains(id), "Expired work must not perform even a logout; the live control must execute it.");
                Assert.AreEqual(savedQueued, queued.GetValue(null));
            }
            finally { sessions.Remove(id); queued.SetValue(null, savedQueued); done.Dispose(); }
        }

    }
}
