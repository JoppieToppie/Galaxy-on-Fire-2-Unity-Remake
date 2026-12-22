// Direct-IP sessions use a fresh in-memory certificate. The copied address pins its SHA-256; the small public
// certificate responder never returns secrets, amplifies a datagram, or opens outside an explicitly hosted session.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NetDirectSecurity
    {
        const int PacketSize = 1200, MaxCert = 1100, MaxAddresses = 256;
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("GOF2TLS2");
        static readonly byte[] receive = new byte[PacketSize + 1];
        static readonly Dictionary<IPAddress, (float at, int count)> requests = new();
        static Socket responder;
        static byte[] der, hash, expected, relayBinding;
        static string certificate, privateKey;
        static float window;
        static int total;

        internal static byte[] HostBinding => relayBinding ?? hash;
        internal static bool Hosting => responder != null;

        static void Certificate()
        {
            if (der != null) return;
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=gof2-session", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var now = DateTimeOffset.UtcNow;
            using var cert = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(1));
            byte[] raw = cert.RawData;
            byte[] key = rsa.ExportRSAPrivateKey();
            try
            {
                if (raw.Length > MaxCert) throw new CryptographicException("Session certificate too large.");
                certificate = Pem("CERTIFICATE", raw);
                privateKey = Pem("RSA PRIVATE KEY", key);
                hash = SHA256.HashData(raw);
                der = raw;
            }
            finally { CryptographicOperations.ZeroMemory(key); }
        }

        public static string Address(string address) { Certificate(); return address + "#" + Convert.ToHexString(hash); }

        internal static void Host(UnityTransport transport, ushort port)
        {
            if (port == ushort.MaxValue) throw new ArgumentException("Secure direct hosting needs the game port and the next UDP port.");
            Certificate(); relayBinding = null;
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false, ReceiveBufferSize = 65536 };
            try { socket.Bind(new IPEndPoint(IPAddress.Any, port + 1)); }
            catch { socket.Dispose(); throw; }
            responder?.Dispose(); responder = socket;
            requests.Clear(); total = 0; window = Time.realtimeSinceStartup;
            transport.UseEncryption = true;
            transport.SetServerSecrets(certificate, privateKey);
        }

        internal static void Poll()
        {
            if (responder == null) return;
            for (int i = 0; i < 16; i++)
            {
                EndPoint endpoint = new IPEndPoint(IPAddress.Any, 0);
                int n;
                try
                {
                    if (responder.Available <= 0) return;
                    n = responder.ReceiveFrom(receive, ref endpoint);
                }
                catch (SocketException) { return; }
                if (n != PacketSize || !MatchesMagic(receive)) continue;
                float now = Time.realtimeSinceStartup;
                if (now - window >= 10f) { window = now; total = 0; requests.Clear(); }
                var ip = ((IPEndPoint)endpoint).Address;
                if (!requests.TryGetValue(ip, out var bucket))
                {
                    if (requests.Count >= MaxAddresses) continue;
                    bucket = (now, 0);
                }
                requests[ip] = (bucket.at, bucket.count + 1);
                if (bucket.count >= 4 || ++total > 32) continue;
                var reply = new byte[Magic.Length + der.Length];
                Buffer.BlockCopy(Magic, 0, reply, 0, Magic.Length);
                Buffer.BlockCopy(der, 0, reply, Magic.Length, der.Length);
                try { responder.SendTo(reply, endpoint); } catch (SocketException) { }
            }
        }

        internal static bool Parse(string address, out string plain, out byte[] pin)
        {
            plain = ""; pin = null;
            if (address == null || address.Length > 512) return false;
            int split = address.LastIndexOf('#');
            if (split < 1 || address.Length - split != 65) return false;
            try { pin = Convert.FromHexString(address.Substring(split + 1)); }
            catch (FormatException) { return false; }
            plain = address.Substring(0, split);
            return pin.Length == 32;
        }

        internal static Task<string> Fetch(string ip, ushort port, byte[] pin) => Task.Run(() =>
        {
            if (port == ushort.MaxValue || pin == null || pin.Length != 32) throw new ArgumentException("Invalid secure address.");
            var address = IPAddress.Parse(ip);
            using var socket = new Socket(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp) { ReceiveTimeout = 1500 };
            socket.Connect(new IPEndPoint(address, port + 1));
            var request = new byte[PacketSize];
            Buffer.BlockCopy(Magic, 0, request, 0, Magic.Length);
            var reply = new byte[PacketSize + 1];
            for (int attempt = 0; attempt < 3; attempt++)
            {
                socket.Send(request);
                int n;
                try { n = socket.Receive(reply); } catch (SocketException) { continue; }
                if (n <= Magic.Length || n > Magic.Length + MaxCert || !MatchesMagic(reply)) continue;
                var raw = new byte[n - Magic.Length];
                Buffer.BlockCopy(reply, Magic.Length, raw, 0, raw.Length);
                if (!CryptographicOperations.FixedTimeEquals(pin, SHA256.HashData(raw)))
                    throw new CryptographicException("The host certificate does not match the copied secure address.");
                return Pem("CERTIFICATE", raw);
            }
            throw new TimeoutException("No secure host answered. Copy its secure address and open both UDP ports.");
        });

        internal static void Client(UnityTransport transport, string pem, byte[] pin)
        {
            expected = (byte[])pin.Clone();
            transport.UseEncryption = true;
            transport.SetClientSecrets("gof2-session", pem);
        }
        internal static bool AcceptBinding(byte[] binding) => expected == null ||
            (binding != null && CryptographicOperations.FixedTimeEquals(expected, binding));
        /// <summary>An online session's binding: its join code, the one thing about the allocation both sides hold alike. The
        /// host signs it into its challenge, so a session under another code can't pass this one's challenge on. (Until
        /// 2026-12-22 it was the allocation's connection data, but Relay gives the joiner another copy of it than the host's
        /// own, and every online join was refused: "The host identity does not match this secure session.")</summary>
        internal static void Relay(string joinCode, bool hosting)
        {
            joinCode = (joinCode ?? "").Trim().ToUpperInvariant();
            if (joinCode.Length == 0) throw new CryptographicException("Relay host binding is missing.");
            relayBinding = SHA256.HashData(Encoding.UTF8.GetBytes("GoF2Remake relay v3\n" + joinCode));
            expected = hosting ? null : (byte[])relayBinding.Clone();
        }

        internal static void Stop()
        {
            responder?.Dispose(); responder = null;
            der = hash = expected = relayBinding = null;
            certificate = privateKey = null;
            requests.Clear(); total = 0;
        }

        static bool MatchesMagic(byte[] packet)
        {
            for (int i = 0; i < Magic.Length; i++) if (packet[i] != Magic[i]) return false;
            return true;
        }
        static string Pem(string label, byte[] data) => "-----BEGIN " + label + "-----\n" +
            Convert.ToBase64String(data, Base64FormattingOptions.InsertLineBreaks) + "\n-----END " + label + "-----\n";
    }
}
