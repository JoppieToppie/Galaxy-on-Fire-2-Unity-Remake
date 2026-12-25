using System;
using System.Reflection;
using GoF2Remake.Multiplayer;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ClientBoundaryTests
    {
        [TestCase(2)] [TestCase(4)]
        public void SpawnObserverCountsAreRejectedBeforeAllocatingTheClaimedArray(byte flag)
        {
            var obj = new GameObject("ClientReaderFixture"); var client = obj.AddComponent<NetworkManager>(); client.LocalClient.IsClient = true;
            try
            {
                using var writer = new FastBufferWriter(32, Allocator.Temp); writer.WriteByteSafe(flag); BytePacker.WriteValuePacked(writer, 1000000);
                using var reader = new FastBufferReader(writer, Allocator.Temp);
                var message = new CreateObjectMessage(); var context = new NetworkContext { SystemOwner = client };
                long before = GC.GetAllocatedBytesForCurrentThread(); bool rejected = false;
                try { message.Deserialize(reader, ref context, 0); }
                catch (OverflowException) { rejected = true; }
                Assert.IsTrue(rejected); Assert.Less(GC.GetAllocatedBytesForCurrentThread() - before, 65536L);
            }
            finally { client.LocalClient.IsClient = false; UnityEngine.Object.DestroyImmediate(obj); }
        }

        [TestCase(false)] [TestCase(true)]
        public void VersionTableCountsAreBoundedBeforeAllocationOrIteration(bool approval)
        {
            var obj = new GameObject("VersionTableFixture"); var client = obj.AddComponent<NetworkManager>();
            client.LocalClient.IsClient = approval; client.LocalClient.IsServer = !approval;
            try
            {
                using var writer = new FastBufferWriter(16, Allocator.Temp); BytePacker.WriteValueBitPacked(writer, 1000000);
                using var reader = new FastBufferReader(writer, Allocator.Temp);
                var context = new NetworkContext { SystemOwner = client }; string error = null;
                try
                {
                    if (approval) { var message = new ConnectionApprovedMessage(); message.Deserialize(reader, ref context, 0); }
                    else { var message = new ConnectionRequestMessage(); message.Deserialize(reader, ref context, 0); }
                }
                catch (OverflowException e) { error = e.Message; }
                Assert.AreEqual("Invalid network collection length.", error);
            }
            finally { client.LocalClient.IsClient = client.LocalClient.IsServer = false; UnityEngine.Object.DestroyImmediate(obj); }
        }

        [Test]
        public void WelcomeRequiresHostProofAndDuplicateStatusesCannotExtendTheDeadline()
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
            var hostId = typeof(NetAdmission).GetField("<HostIdentity>k__BackingField", statics);
            var verified = typeof(NetAdmission).GetField("<ClientVerified>k__BackingField", statics);
            object oldHost = hostId.GetValue(null), oldVerified = verified.GetValue(null);
            var obj = new GameObject("ClientAdmissionFixture"); var client = obj.AddComponent<NetworkManager>(); client.LocalClient.IsClient = true; client.LocalClient.IsConnected = true;
            try
            {
                var gate = NetAdmission.Attach(client); var status = typeof(NetAdmission).GetMethod("OnStatus", instance);
                var deadline = typeof(NetAdmission).GetField("clientDeadline", instance);
                using var writer = new FastBufferWriter(1, Allocator.Temp); writer.WriteValueSafe((byte)1);
                using var reader = new FastBufferReader(writer, Allocator.Temp);
                status.Invoke(gate, new object[] { 0UL, reader });
                Assert.IsFalse(NetAdmission.ClientVerified, "An early welcome cannot substitute for the host signature.");
                Assert.IsFalse(client.MessageReceiveFilter(0, typeof(CreateObjectMessage), 32));
                Assert.IsTrue(client.MessageReceiveFilter(0, typeof(NamedMessage), 243), "The bounded host challenge must still arrive.");
                typeof(NetAdmission).GetField("binding", instance).SetValue(gate, new byte[32]); hostId.SetValue(null, new string('A', 64));
                reader.Seek(0); status.Invoke(gate, new object[] { 0UL, reader });
                Assert.IsTrue(NetAdmission.ClientVerified); Assert.IsTrue(client.MessageReceiveFilter(0, typeof(CreateObjectMessage), 32));
                deadline.SetValue(gate, 123f); reader.Seek(0); status.Invoke(gate, new object[] { 0UL, reader });
                Assert.AreEqual(123f, deadline.GetValue(gate), "A repeated welcome cannot indefinitely postpone the world-snapshot timeout.");
            }
            finally
            {
                client.LocalClient.IsConnected = false; client.LocalClient.IsClient = false; UnityEngine.Object.DestroyImmediate(obj);
                hostId.SetValue(null, oldHost); verified.SetValue(null, oldVerified);
            }
        }
    }
}
