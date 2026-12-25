using System;
using System.Reflection;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;

namespace GoF2Remake.Tests
{
    public class TransportSecurityTests
    {
        static readonly Type Queue = typeof(UnityTransport).Assembly.GetType("Unity.Netcode.Transports.UTP.BatchedReceiveQueue", true);

        [TestCase(-1)] [TestCase(0)] [TestCase(int.MaxValue)]
        public void InvalidTransportFrameLengthIsDroppedWithoutThrowingOrWaiting(int length)
        {
            using var bytes = new NativeArray<byte>(BitConverter.GetBytes(length), Allocator.Temp);
            var queue = Activator.CreateInstance(Queue, new object[] { new DataStreamReader(bytes) });
            object message = null;
            Assert.DoesNotThrow(() => message = Queue.GetMethod("PopMessage").Invoke(queue, null));
            Assert.AreEqual(default(ArraySegment<byte>), (ArraySegment<byte>)message);
            Assert.IsTrue((bool)Queue.GetProperty("IsEmpty").GetValue(queue), "invalid frames must not pin an incomplete queue");
        }

        // The embedded package's UNIFIED_NETCODE stays off (GOF2-SECURITY-PATCH.md): its bootstrap would replace
        // NoEntitiesBootstrap and run an Entities world from the start.
        [Test]
        public void UnifiedNetcodeStaysOff() =>
            Assert.IsNull(typeof(UnityTransport).Assembly.GetType("Unity.Netcode.UnifiedBootstrap"));

        [Test]
        public void ValidTransportFramesKeepTheirOriginalBytes()
        {
            using var bytes = new NativeArray<byte>(new byte[] { 3, 0, 0, 0, 65, 66, 67 }, Allocator.Temp);
            var queue = Activator.CreateInstance(Queue, new object[] { new DataStreamReader(bytes) });
            var message = (ArraySegment<byte>)Queue.GetMethod("PopMessage").Invoke(queue, null);
            CollectionAssert.AreEqual(new byte[] { 65, 66, 67 }, message);
            Assert.IsTrue((bool)Queue.GetProperty("IsEmpty").GetValue(queue));
        }
    }
}
