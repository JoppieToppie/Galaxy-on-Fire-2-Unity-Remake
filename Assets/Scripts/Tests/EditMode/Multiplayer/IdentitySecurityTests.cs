using System;
using System.IO;
using System.Security.Cryptography;
using GoF2Remake.Multiplayer;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class IdentitySecurityTests
    {
        [Test]
        public void SignedIdentityCannotBeCopiedAlteredOrMovedToAnotherSession()
        {
            using var owner = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var attacker = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            byte[] nonce = NetAdmission.Random(32), binding = NetAdmission.Random(32), proof = NetAdmission.Random(32);
            byte[] data = NetPeerIdentity.SignedData(nonce, binding, proof, System.Text.Encoding.UTF8.GetBytes("Pilot"));
            byte[] signature = owner.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            byte[] publicKey = owner.ExportSubjectPublicKeyInfo();
            Assert.IsTrue(NetPeerIdentity.Verify(publicKey, signature, data, out string id));
            Assert.AreEqual(Convert.ToHexString(SHA256.HashData(publicKey)), id);
            Assert.IsFalse(NetPeerIdentity.Verify(attacker.ExportSubjectPublicKeyInfo(), signature, data, out _));
            data[data.Length - 1] ^= 1;
            Assert.IsFalse(NetPeerIdentity.Verify(publicKey, signature, data, out _));
            data = NetPeerIdentity.SignedData(NetAdmission.Random(32), binding, proof, System.Text.Encoding.UTF8.GetBytes("Pilot"));
            Assert.IsFalse(NetPeerIdentity.Verify(publicKey, signature, data, out _));
            Assert.IsFalse(NetPeerIdentity.Verify(new byte[1024 * 1024], signature, data, out _));
        }

        [Test]
        public void AnOnlineSessionIsBoundToItsJoinCode()
        {
            try
            {
                NetDirectSecurity.Relay("ABC123", true);
                byte[] host = NetDirectSecurity.HostBinding;
                NetDirectSecurity.Relay(" abc123 ", false);   // the joiner, the code as typed
                Assert.IsTrue(NetDirectSecurity.AcceptBinding(host));
                NetDirectSecurity.Relay("XYZ789", false);     // a session under another code passing it on
                Assert.IsFalse(NetDirectSecurity.AcceptBinding(host));
                Assert.IsFalse(NetDirectSecurity.AcceptBinding(null));
                Assert.Throws<CryptographicException>(() => NetDirectSecurity.Relay(null, true));
            }
            finally { NetDirectSecurity.Stop(); }
        }

        [Test]
        public void HostSignatureIsBoundToTransportSessionAndHasADifferentPurpose()
        {
            using var host = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            byte[] salt = NetAdmission.Random(16), nonce = NetAdmission.Random(32), binding = NetAdmission.Random(32);
            byte[] data = NetPeerIdentity.HostData(salt, nonce, binding);
            byte[] signature = host.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            byte[] publicKey = host.ExportSubjectPublicKeyInfo();
            Assert.IsTrue(NetPeerIdentity.Verify(publicKey, signature, data, out _));
            Assert.IsFalse(NetPeerIdentity.Verify(publicKey, signature, NetPeerIdentity.HostData(salt, nonce, NetAdmission.Random(32)), out _));
            Assert.IsFalse(NetPeerIdentity.Verify(publicKey, signature, NetPeerIdentity.SignedData(nonce, binding, new byte[32], new byte[0]), out _));
        }

        [Test]
        public void ASecondHostCannotReadAFirstHostsRememberedProfileToken()
        {
            var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            var server = typeof(NetProfileClient).GetField("serverId", flags);
            var host = typeof(NetAdmission).GetField("<HostIdentity>k__BackingField", flags);
            var key = typeof(NetProfileClient).GetProperty("TokenKey", flags);
            object savedServer = server.GetValue(null), savedHost = host.GetValue(null);
            string firstKey = null;
            try
            {
                server.SetValue(null, "same-public-world-id"); host.SetValue(null, new string('A', 64));
                firstKey = (string)key.GetValue(null); UnityEngine.PlayerPrefs.SetString(firstKey, "fixture-token");
                host.SetValue(null, new string('B', 64));
                Assert.AreEqual("", UnityEngine.PlayerPrefs.GetString((string)key.GetValue(null), ""));
                host.SetValue(null, new string('A', 64));
                Assert.AreEqual("fixture-token", UnityEngine.PlayerPrefs.GetString((string)key.GetValue(null), ""));
            }
            finally
            {
                if (firstKey != null) UnityEngine.PlayerPrefs.DeleteKey(firstKey);
                server.SetValue(null, savedServer); host.SetValue(null, savedHost);
            }
        }

        [Test]
        public void AllowBlockAndForgetSurviveAHostRestartWithoutNetworkAddresses()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gof2-known-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = Path.Combine(folder, "known.json");
                string id = new string('A', 64);
                var known = new NetKnownPlayers(path);
                Assert.IsTrue(known.Remember(id, "Pilot", false));
                known = new NetKnownPlayers(path); Assert.IsFalse(known.Find(id).blocked);
                Assert.IsTrue(known.Remember(id, "Pilot", true));
                known = new NetKnownPlayers(path); Assert.IsTrue(known.Find(id).blocked);
                StringAssert.DoesNotContain("address", File.ReadAllText(path));
                Assert.IsFalse(known.Remember("not-a-key", "Pilot", false));
                Assert.IsTrue(known.Forget(id));
                Assert.AreEqual(0, new NetKnownPlayers(path).Players.Count);
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }
        [Test]
        public void ARememberedPlayerCanBeBlockedWithoutANewPendingJoin()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gof2-block-known-" + Guid.NewGuid().ToString("N"));
            string id = new string('A', 64), file = Path.Combine(folder, "known.json");
            var hostObject = new UnityEngine.GameObject("BlockKnownFixture");
            var host = hostObject.AddComponent<Unity.Netcode.NetworkManager>();
            var server = typeof(Unity.Netcode.NetworkClient).GetProperty("IsServer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            try
            {
                server.SetValue(host.LocalClient, true);
                var gate = NetAdmission.Attach(host); var known = new NetKnownPlayers(file);
                Assert.IsTrue(known.Remember(id, "Fixture", false));
                typeof(NetAdmission).GetField("known", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(gate, known);
                Assert.IsTrue(NetAdmission.BlockKnown(id));
                Assert.IsTrue(new NetKnownPlayers(file).Find(id).blocked);
                Assert.IsFalse(NetAdmission.BlockKnown(new string('B', 64)));
            }
            finally
            {
                server.SetValue(host.LocalClient, false); UnityEngine.Object.DestroyImmediate(hostObject);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

    }
}
