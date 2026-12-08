using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;

namespace GoF2Remake.Tests
{
    public class ReaderBoundaryTests
    {
        sealed class NoHandlers : INetworkMessageProvider
        {
            public System.Collections.Generic.List<NetworkMessageManager.MessageWithHandler> GetMessages() => new();
        }

        [TestCase("CreateObjectMessage", false, false)] [TestCase("ChangeOwnershipMessage", false, false)]
        [TestCase("DestroyObjectMessage", false, false)] [TestCase("TimeSyncMessage", false, false)]
        [TestCase("CreateObjectMessage", true, false)] [TestCase("ChangeOwnershipMessage", true, false)]
        [TestCase("DestroyObjectMessage", true, false)] [TestCase("TimeSyncMessage", true, false)]
        [TestCase("RpcMessage", false, false)] [TestCase("RpcMessage", true, true)]
        [TestCase("NamedMessage", false, true)]
        [TestCase("ConnectionApprovedMessage", false, false)] [TestCase("ConnectionApprovedMessage", true, false)]
        [TestCase("ConnectionRequestMessage", true, false)]
        public void HostChecksAdmissionAndMessageDirectionBeforeDeserialization(string messageName, bool admitted, bool expected)
        {
            // Exercise NGO's actual pre-deserialization hook with a host (IsClient AND IsServer).
            // No sockets, payload parsing, or network objects are required for this direction check.
            var hostObject = new UnityEngine.GameObject("AdmissionBoundaryFixture");
            var transport = hostObject.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            var host = hostObject.AddComponent<NetworkManager>();
            host.NetworkConfig.NetworkTransport = transport;
            var assembly = typeof(NetworkManager).Assembly;
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            var messageManagerField = typeof(NetworkManager).GetField("MessageManager", flags);
            var client = host.LocalClient;
            var gameManager = typeof(GoF2Remake.Multiplayer.NetGame).GetField("manager", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            object previousManager = gameManager.GetValue(null);
            NetworkMessageManager messages = null;
            var serverProperty = typeof(NetworkClient).GetProperty("IsServer", flags);
            var clientProperty = typeof(NetworkClient).GetProperty("IsClient", flags);
            try
            {
                serverProperty.SetValue(client, true); clientProperty.SetValue(client, true);
                messages = new NetworkMessageManager(null, host, new NoHandlers());
                messageManagerField.SetValue(host, messages);
                var gate = GoF2Remake.Multiplayer.NetAdmission.Attach(host);
                host.IsListening = true; gameManager.SetValue(null, host);
                host.ConnectionManager.ConnectedClients.Add(42UL, new NetworkClient());
                if (admitted) ((System.Collections.Generic.HashSet<ulong>)typeof(GoF2Remake.Multiplayer.NetAdmission).GetField("admitted", flags).GetValue(gate)).Add(42UL);
                var hookType = assembly.GetType("Unity.Netcode.NetworkManagerHooks", true);
                object hook = Activator.CreateInstance(hookType, flags, null, new object[] { host }, null);
                using var bytes = new NativeArray<byte>(new byte[16], Allocator.Temp);
                using var reader = new FastBufferReader(bytes, Allocator.None);
                bool filtered = false;
                var filter = host.MessageReceiveFilter;
                host.MessageReceiveFilter = (sender, type, length) => { filtered = true; return filter(sender, type, length); };
                var context = new NetworkContext { SystemOwner = host, SenderId = 42UL };
                Assert.AreEqual(expected, ((NetworkManagerHooks)hook).OnVerifyCanReceive(42UL,
                    assembly.GetType("Unity.Netcode." + messageName, true), reader, ref context));
                Assert.IsTrue(filtered, "The application filter must run before framework rejection diagnostics.");
                UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                host.IsListening = false; gameManager.SetValue(null, previousManager);
                host.ConnectionManager.ConnectedClients.Clear();
                serverProperty.SetValue(client, false); clientProperty.SetValue(client, false);
                messages?.Dispose();
                messageManagerField.SetValue(host, null);
                UnityEngine.Object.DestroyImmediate(hostObject);
            }
        }

        [TestCase(-1)] [TestCase(int.MaxValue)]
        public void ImpossibleReadLengthsCannotWrapPastThePacketBoundary(int length)
        {
            using var bytes = new NativeArray<byte>(new byte[4], Allocator.Temp);
            using var reader = new FastBufferReader(bytes, Allocator.None);
            reader.ReadValueSafe(out byte first);
            Assert.IsFalse(reader.TryBeginRead(length));
        }

        [Test]
        public void AdmissionMeasuresPayloadAfterTheNamedMessageHeader()
        {
            using var writer = new FastBufferWriter(243, Allocator.Temp);
            writer.WriteValueSafe(123UL); writer.WriteBytesSafe(new byte[235]);
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            reader.ReadValueSafe(out ulong hash);
            Assert.IsTrue(GoF2Remake.Multiplayer.NetAdmission.HasPayload(reader, 235));
            Assert.IsFalse(GoF2Remake.Multiplayer.NetAdmission.HasPayload(reader, 243));
        }

        [Test]
        public void TruncatedPrimitiveArrayIsRejectedBeforeAllocatingItsClaimedLength()
        {
            using var writer = new FastBufferWriter(4, Allocator.Temp);
            writer.WriteValueSafe(1000000u);
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            Assert.Throws<OverflowException>(() => reader.ReadValueSafe(out byte[] value));
            Assert.Less(System.GC.GetAllocatedBytesForCurrentThread() - before, 65536L);
        }

        [Test]
        public void MissingDestinationCannotBecomeANativeWrite()
        {
            using var source = new NativeArray<byte>(new byte[32], Allocator.Temp);
            using var reader = new FastBufferReader(source, Allocator.None);
            byte[] destination = null;
            Assert.Throws<OverflowException>(() => reader.ReadBytesSafe(ref destination, 32));
            destination = new byte[16];
            Assert.Throws<OverflowException>(() => reader.ReadBytesSafe(ref destination, 32));
            destination = new byte[32];
            Assert.DoesNotThrow(() => reader.ReadBytesSafe(ref destination, 32));
            CollectionAssert.AreEqual(new byte[32], destination);
        }

        [Test]
        public void OrdinaryReadLengthStillWorksAtThePacketBoundary()
        {
            using var bytes = new NativeArray<byte>(new byte[4], Allocator.Temp);
            using var reader = new FastBufferReader(bytes, Allocator.None);
            reader.ReadValueSafe(out byte first);
            Assert.IsTrue(reader.TryBeginRead(3));
            Assert.IsFalse(reader.TryBeginRead(4));
        }
    }
}
