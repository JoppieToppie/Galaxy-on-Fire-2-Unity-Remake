// Session admission runs inside DTLS. NGO approval checks compatibility; until the fresh challenge is answered,
// the connection owns no objects, observes no game state and cannot invoke gameplay RPCs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Netcode.Transports.UTP;
using System.Security.Cryptography;
using System.Text;
using GoF2Remake.Data;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public sealed class NetAdmission : MonoBehaviour
    {
        const string Challenge = "gof2.security.challenge.v2", Answer = "gof2.security.answer.v2";
        const int Iterations = 100000, MaxPending = 8;
        const float Timeout = 10f;
        public sealed class Request { public ulong client; public string id, name; }
        sealed class Pending { public byte[] nonce; public float until; public Request request; }
        sealed class Attempts { public float until; public int count; }
        const string StatusMessage = "gof2.security.status.v2";
        public static bool PublicJoins { get; set; }
        public static string ClientStatus { get; private set; } = "";
        public static string HostIdentity { get; private set; } = "";
        public static bool ClientVerified { get; private set; }
        public static event Action RequestsChanged;
        public static int Revision { get; private set; }
        public static IReadOnlyList<Request> Requests => current == null ? Array.Empty<Request>() : current.pending.Values.Where(p => p.request != null).Select(p => p.request).ToArray();
        public static IReadOnlyList<NetKnownPlayers.Player> Known => current?.known?.Players ?? Array.Empty<NetKnownPlayers.Player>();
        public static int Waiting => current == null ? 0 : current.pending.Values.Count(p => p.request != null);
        readonly Dictionary<string, Attempts> attempts = new();
        readonly Dictionary<string, float> denied = new();
        readonly Dictionary<ulong, string> identities = new();
        NetKnownPlayers known;
        int joinAttempts;
        float attemptWindow, clientDeadline;
        static NetAdmission current;
        readonly Dictionary<ulong, Pending> pending = new();
        readonly HashSet<ulong> admitted = new();
        readonly List<ulong> expired = new();
        NetworkManager manager;
        byte[] salt, key, binding;
        string password;
        bool registered;

        internal static NetAdmission Attach(NetworkManager manager)
        {
            var gate = manager.gameObject.AddComponent<NetAdmission>();
            gate.manager = manager;
            manager.MessageReceiveFilter = gate.PermitMessage;
            current = gate;
            ClientVerified = false; ClientStatus = ""; HostIdentity = "";
            return gate;
        }

        internal static bool InitializeHost()
        {
            try
            {
                current.known = new NetKnownPlayers(Path.Combine(GamePaths.Data, "MultiplayerIdentity", "known_players.json"));
                HostIdentity = Convert.ToHexString(SHA256.HashData(NetPeerIdentity.PublicKey));
                current.RefreshKey(); return true;
            }
            catch (Exception)
            {
                Debug.LogError("NetGame: could not initialize the host identity or remembered-player list; hosting refused.");
                return false;
            }
        }

        public static bool Allowed(ulong client) => current != null && current.manager != null &&
            current.manager.IsServer && !current.manager.ShutdownInProgress && NetGame.Active && (client == NetworkManager.ServerClientId || current.admitted.Contains(client));

        internal static string VerifiedIdentity(ulong client) =>
            Allowed(client) && current.identities.TryGetValue(client, out string id) ? id : null;

        internal static bool Visible(ulong client) => Allowed(client);

        bool PermitMessage(ulong sender, Type messageType, int bytes)
        {
            if (manager == null) return false;
            if (!manager.IsServer)
            {
                if (sender != NetworkManager.ServerClientId) return false;
                string incoming = messageType.FullName;
                if (incoming == "Unity.Netcode.NamedMessage") return bytes >= 8 && bytes <= 276;
                if (incoming == "Unity.Netcode.DisconnectReasonMessage") return bytes <= 1024;
                if (incoming == "Unity.Netcode.ConnectionApprovedMessage") return !manager.IsConnectedClient && bytes <= 65536;
                if (incoming == "Unity.Netcode.ClientConnectedMessage" || incoming == "Unity.Netcode.ClientDisconnectedMessage" ||
                    incoming == "Unity.Netcode.TimeSyncMessage" || incoming == "Unity.Netcode.AnticipationCounterSyncPongMessage") return bytes <= 1024;
                return manager.IsConnectedClient && ClientVerified && HostIdentity.Length == 64;
            }
            if (sender == NetworkManager.ServerClientId) return true;
            // NGO hosts are also clients: its IsClient checks alone do not protect the host's
            // spawn/ownership/clock handlers from messages sent by a remote client.
            string type = messageType.FullName;
            if (type == "Unity.Netcode.ConnectionRequestMessage") return !manager.ConnectedClients.ContainsKey(sender);
            if (!manager.ConnectedClients.ContainsKey(sender)) return false;
            // Named messages are used only by the bounded admission protocol in this game.
            if (type == "Unity.Netcode.NamedMessage") return bytes >= 8 && bytes <= 276;
            if (!Allowed(sender)) return false;
            return type == "Unity.Netcode.RpcMessage" || type == "Unity.Netcode.ServerRpcMessage" ||
                type == "Unity.Netcode.NetworkVariableDeltaMessage" || type == "Unity.Netcode.AnticipationCounterSyncPingMessage";
        }

        internal static void Begin(ulong client)
        {
            var gate = current;
            if (gate == null || gate.manager == null || !gate.manager.IsServer || client == NetworkManager.ServerClientId) return;
            gate.Register();
            if (!gate.AllowAttempt(client)) { gate.manager.DisconnectClient(client, "Too many join attempts. Try again later."); return; }
            if (gate.admitted.Contains(client) || gate.pending.ContainsKey(client)) return;
            if (gate.pending.Count >= MaxPending) { gate.manager.DisconnectClient(client, "Too many pending joins. Try again shortly."); return; }
            try
            {
                gate.known ??= new NetKnownPlayers(Path.Combine(GamePaths.Data, "MultiplayerIdentity", "known_players.json"));
                gate.RefreshKey();
            }
            catch (Exception) { gate.manager.DisconnectClient(client, "The host could not load its player approval list."); return; }
            var p = new Pending { nonce = Random(32), until = Time.realtimeSinceStartup + Timeout };
            gate.pending.Add(client, p);
            using var writer = new FastBufferWriter(235, Allocator.Temp);
            writer.WriteBytesSafe(gate.salt);
            writer.WriteBytesSafe(p.nonce);
            writer.WriteBytesSafe(gate.binding);
            writer.WriteBytesSafe(NetPeerIdentity.PublicKey);
            writer.WriteBytesSafe(NetPeerIdentity.Sign(NetPeerIdentity.HostData(gate.salt, p.nonce, gate.binding)));
            gate.manager.CustomMessagingManager.SendNamedMessage(Challenge, client, writer);
        }

        internal static void ClientConnected() { if (current != null) { current.clientDeadline = Time.realtimeSinceStartup + 15f; current.Register(); } }

        internal static void Forget(ulong client)
        {
            if (current == null) return;
            current.pending.Remove(client);
            current.admitted.Remove(client);
            current.identities.Remove(client);
            Changed();
        }

        void RefreshKey()
        {
            string clean = NetGame.CleanPassword(NetGame.HostPassword);
            if (key != null && password == clean) return;
            if (key != null) CryptographicOperations.ZeroMemory(key);
            password = clean;
            salt = Random(16);
            key = Derive(clean, salt);
            binding ??= NetDirectSecurity.HostBinding ?? Random(32);
            // A live password change invalidates all outstanding challenges.
            foreach (ulong client in new List<ulong>(pending.Keys)) manager.DisconnectClient(client, "The session password changed. Join again.");
            pending.Clear();
        }

        void Register()
        {
            if (registered || manager.CustomMessagingManager == null) return;
            manager.CustomMessagingManager.RegisterNamedMessageHandler(Challenge, OnChallenge);
            manager.CustomMessagingManager.RegisterNamedMessageHandler(Answer, OnAnswer);
            manager.CustomMessagingManager.RegisterNamedMessageHandler(StatusMessage, OnStatus);
            registered = true;
        }

        void Update()
        {
            if (manager == null || !manager.IsListening) return;
            Register();
            if (!manager.IsServer)
            {
                if (clientDeadline > 0f && Time.realtimeSinceStartup >= clientDeadline &&
                    (!ClientVerified || NetState.Instance == null || !NetState.Instance.IsSpawned))
                    NetGame.RefuseJoin("The host did not finish the join process.");
                return;
            }
            NetDirectSecurity.Poll();
            if (PublicJoins)
                foreach (var pair in pending.Where(p => p.Value.request != null).ToArray()) Complete(pair.Key, pair.Value);
            if (pending.Count == 0) return;
            expired.Clear();
            foreach (var pair in pending) if (Time.realtimeSinceStartup >= pair.Value.until) expired.Add(pair.Key);
            foreach (ulong client in expired)
            {
                if (pending[client].request != null) DenyIdentity(pending[client].request.id);
                pending.Remove(client); Changed();
                manager.DisconnectClient(client, "Session verification timed out.");
            }
        }

        void OnChallenge(ulong sender, FastBufferReader reader)
        {
            if (manager == null || manager.IsServer || sender != NetworkManager.ServerClientId || !HasPayload(reader, 235) || binding != null) return;
            salt = new byte[16];
            reader.ReadBytesSafe(ref salt, 16);
            byte[] nonce = new byte[32];
            reader.ReadBytesSafe(ref nonce, 32);
            binding = new byte[32];
            reader.ReadBytesSafe(ref binding, 32);
            byte[] hostPublic = new byte[91], hostSignature = new byte[64];
            reader.ReadBytesSafe(ref hostPublic, 91); reader.ReadBytesSafe(ref hostSignature, 64);
            if (!NetDirectSecurity.AcceptBinding(binding) || !NetPeerIdentity.Verify(hostPublic, hostSignature,
                NetPeerIdentity.HostData(salt, nonce, binding), out string hostId))
            { NetGame.RefuseJoin("The host identity does not match this secure session."); return; }
            HostIdentity = hostId;
            // One derivation per connection. The host cannot choose a work factor or input length.
            byte[] derived = Derive(NetGame.JoinPassword, salt);
            byte[] proof = Proof(derived, nonce, binding);
            CryptographicOperations.ZeroMemory(derived);
            try
            {
                byte[] name = Encoding.UTF8.GetBytes(NetGame.Clean(NetGame.PlayerName));
                byte[] publicKey = NetPeerIdentity.PublicKey;
                byte[] signature = NetPeerIdentity.Sign(NetPeerIdentity.SignedData(nonce, binding, proof, name));
                using var writer = new FastBufferWriter(268, Allocator.Temp);
                writer.WriteBytesSafe(proof); writer.WriteBytesSafe(publicKey); writer.WriteBytesSafe(signature);
                writer.WriteValueSafe((byte)name.Length); writer.WriteBytesSafe(name);
                manager.CustomMessagingManager.SendNamedMessage(Answer, NetworkManager.ServerClientId, writer);
            }
            catch (Exception) { NetGame.RefuseJoin("Could not load or sign the local multiplayer identity."); }
        }

        void OnStatus(ulong sender, FastBufferReader reader)
        {
            if (manager == null || manager.IsServer || !manager.IsConnectedClient || sender != NetworkManager.ServerClientId ||
                !HasPayload(reader, 1) || binding == null || HostIdentity.Length != 64 || ClientVerified) return;
            reader.ReadValueSafe(out byte status);
            if (status == 0 && ClientStatus.Length == 0) { ClientStatus = "Waiting for the host to approve your player identity..."; clientDeadline = Time.realtimeSinceStartup + 65f; }
            if (status == 1) { ClientVerified = true; ClientStatus = ""; clientDeadline = Time.realtimeSinceStartup + 20f; }
        }

        void Status(ulong client, byte status)
        {
            using var writer = new FastBufferWriter(1, Allocator.Temp); writer.WriteValueSafe(status);
            manager.CustomMessagingManager.SendNamedMessage(StatusMessage, client, writer);
        }

        void OnAnswer(ulong sender, FastBufferReader reader)
        {
            if (manager == null || !manager.IsServer || !pending.TryGetValue(sender, out var p) || p.request != null) return;
            pending.Remove(sender); // consume the challenge on the first attempt, valid or otherwise
            byte[] proof = new byte[32], publicKey = new byte[91], signature = new byte[64], nameBytes = null;
            int payloadBytes = reader.Length - reader.Position;
            bool proofValid = false;
            bool ok = payloadBytes >= 188 && payloadBytes <= 268 && Time.realtimeSinceStartup < p.until && password == NetGame.CleanPassword(NetGame.HostPassword);
            string name = "", id = null;
            if (ok)
            {
                reader.ReadBytesSafe(ref proof, 32); reader.ReadBytesSafe(ref publicKey, 91); reader.ReadBytesSafe(ref signature, 64);
                reader.ReadValueSafe(out byte count);
                ok = count <= 80 && payloadBytes == 188 + count;
                if (ok)
                {
                    nameBytes = new byte[count];
                    reader.ReadBytesSafe(ref nameBytes, count);
                    try { name = new UTF8Encoding(false, true).GetString(nameBytes); }
                    catch (DecoderFallbackException) { ok = false; }
                    ok = ok && name.Length <= NetGame.MaxNameLength && name == NetGame.Clean(name) &&
                        (proofValid = CryptographicOperations.FixedTimeEquals(proof, Proof(key, p.nonce, binding))) &&
                        NetPeerIdentity.Verify(publicKey, signature, NetPeerIdentity.SignedData(p.nonce, binding, proof, nameBytes), out id);
                }
            }
            if (!ok || identities.ContainsValue(id))
            {
                string reason = !proofValid && payloadBytes >= 188 && password.Length > 0
                    ? Localization.Extra("mpWrongPassword", "Wrong password.") + " " +
                        Localization.Extra("mpNeedsPassword", "This game has a password: enter it under Join, then join again.")
                    : "Session verification failed. Check the password and player identity.";
                manager.DisconnectClient(sender, reason); return;
            }
            var remembered = known.Find(id);
            if (remembered?.blocked == true || (denied.TryGetValue(id, out float until) && Time.realtimeSinceStartup < until))
            { manager.DisconnectClient(sender, "The host refused this join."); return; }
            p.request = new Request { client = sender, id = id, name = name.Length > 0 ? name : "Player" };
            identities[sender] = id;
            if (PublicJoins || remembered != null) { Complete(sender, p); return; }
            if (Waiting >= 3 || denied.Count >= 256)
            { identities.Remove(sender); manager.DisconnectClient(sender, "The host has too many pending requests. Try again later."); return; }
            p.until = Time.realtimeSinceStartup + 60f; pending.Add(sender, p);
            Status(sender, 0); Changed();
            NetChat.Notice("A new player wants to join. Review Join requests in Multiplayer > Pilots.");
            Debug.Log($"NetGame: awaiting host approval for {p.request.name}, identity {id.Substring(0, 16)}. Console: joins / allow {id.Substring(0, 16)} / deny {id.Substring(0, 16)}.");
        }

        void Complete(ulong sender, Pending p)
        {
            if (!manager.ConnectedClients.ContainsKey(sender) || manager.ShutdownInProgress || !NetGame.Active) return;
            pending.Remove(sender); admitted.Add(sender);
            Status(sender, 1);
            foreach (var obj in manager.SpawnManager.SpawnedObjectsList)
                if (!obj.IsNetworkVisibleTo(sender) && (obj.CheckObjectVisibility == null || obj.CheckObjectVisibility(sender))) obj.NetworkShow(sender);
            NetGame.AdmissionComplete(sender); Changed();
        }

        static void Changed() { Revision++; RequestsChanged?.Invoke(); }

        public static bool Decide(string id, bool allow, bool block = false)
        {
            var gate = current;
            if (gate == null || gate.manager == null || !gate.manager.IsServer || id == null) return false;
            var pair = gate.pending.FirstOrDefault(p => p.Value.request?.id == id);
            var request = pair.Value?.request;
            if (request == null || Time.realtimeSinceStartup >= pair.Value.until) return false;
            if ((allow || block) && !gate.known.Remember(id, request.name, block)) return false; // don't pretend an unsaved decision was remembered
            if (allow && !block) gate.Complete(pair.Key, pair.Value);
            else
            {
                gate.DenyIdentity(id); gate.pending.Remove(pair.Key); gate.identities.Remove(pair.Key);
                gate.manager.DisconnectClient(pair.Key, "The host refused this join."); Changed();
            }
            return true;
        }

        void DenyIdentity(string id)
        {
            foreach (string stale in denied.Where(p => p.Value <= Time.realtimeSinceStartup).Select(p => p.Key).ToArray()) denied.Remove(stale);
            if (denied.Count < 256) denied[id] = Time.realtimeSinceStartup + 60f;
        }

        public static bool ForgetKnown(string id)
        {
            bool ok = current != null && current.manager != null && current.manager.IsServer && current.known != null && current.known.Forget(id);
            if (ok) Changed(); return ok;
        }

        public static bool BlockKnown(string id)
        {
            var gate = current;
            if (gate == null || gate.manager == null || !gate.manager.IsServer || gate.manager.ShutdownInProgress || gate.known == null) return false;
            var player = gate.known.Find(id);
            if (player == null || !gate.known.Remember(id, player.name, true)) return false;
            gate.DenyIdentity(id);
            foreach (ulong client in gate.identities.Where(p => p.Value == id).Select(p => p.Key).ToArray())
            {
                // Revoke capability before asking the transport to disconnect it.
                gate.pending.Remove(client); gate.admitted.Remove(client); gate.identities.Remove(client);
                gate.manager.DisconnectClient(client, "The host blocked this player identity.");
            }
            Changed(); return true;
        }

        public static string ConsoleCommand(string verb, string prefix)
        {
            if (current == null || !current.manager.IsServer) return "No hosted session.";
            if (verb == "joins") return string.Join("\n", Requests.Select(r => r.name + " | " + r.id)) +
                "\nKnown players:\n" + string.Join("\n", Known.Select(p => p.name + " | " + p.id + (p.blocked ? " | blocked" : "")));
            prefix = (prefix ?? "").Trim().ToUpperInvariant();
            if (prefix.Length < 8) return "Use at least eight characters of the player identity shown by joins.";
            var identities = verb == "forgetplayer" ? Known.Select(p => p.id) : Requests.Select(p => p.id);
            if (verb == "blockjoin") identities = identities.Concat(Known.Select(p => p.id));
            var candidates = identities.Distinct().Where(id => id.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            if (candidates.Length != 1) return "No unique matching player identity.";
            bool ok = verb == "forgetplayer" ? ForgetKnown(candidates[0]) :
                verb == "blockjoin" && current.known.Find(candidates[0]) != null ? BlockKnown(candidates[0]) :
                Decide(candidates[0], verb == "allow", verb == "blockjoin");
            return ok ? "Player approval updated." : "Could not update the approval (expired request or storage failure).";
        }

        bool AllowAttempt(ulong client)
        {
            float now = Time.realtimeSinceStartup;
            if (now - attemptWindow >= 60f) { attemptWindow = now; joinAttempts = 0; }
            foreach (string old in denied.Where(p => p.Value <= now).Select(p => p.Key).ToArray()) denied.Remove(old);
            if (++joinAttempts > 40 + NetGame.MaxPlayers) return false;
            if (!NetDirectSecurity.Hosting) return true; // Relay endpoints do not identify a client's address
            string address = ((UnityTransport)manager.NetworkConfig.NetworkTransport).GetEndpoint(client).Address.ToString();
            if (string.IsNullOrEmpty(address)) return false;
            if (!attempts.TryGetValue(address, out var bucket) || bucket.until <= now)
            {
                if (attempts.Count >= 256)
                    foreach (string old in attempts.Where(p => p.Value.until <= now).Select(p => p.Key).ToArray()) attempts.Remove(old);
                if (attempts.Count >= 256 && !attempts.ContainsKey(address)) return false;
                attempts[address] = bucket = new Attempts { until = now + 60f };
            }
            return ++bucket.count <= 6;
        }

        internal static bool HasPayload(FastBufferReader reader, int bytes) => reader.Length - reader.Position == bytes;

        internal static byte[] Random(int length) => RandomNumberGenerator.GetBytes(length);
        internal static byte[] Derive(string password, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(NetGame.CleanPassword(password)), salt, Iterations, HashAlgorithmName.SHA256, 32);
        internal static byte[] Proof(byte[] key, byte[] nonce, byte[] binding)
        {
            using var hmac = new HMACSHA256(key);
            var context = Encoding.UTF8.GetBytes("GoF2Remake admission v2\n" + NetGame.Protocol + "\n");
            var data = new byte[context.Length + 64];
            Buffer.BlockCopy(context, 0, data, 0, context.Length);
            Buffer.BlockCopy(binding, 0, data, context.Length, 32);
            Buffer.BlockCopy(nonce, 0, data, context.Length + 32, 32);
            return hmac.ComputeHash(data);
        }

        void OnDestroy()
        {
            if (key != null) CryptographicOperations.ZeroMemory(key);
            pending.Clear(); admitted.Clear(); identities.Clear(); attempts.Clear(); denied.Clear();
            if (current == this) current = null;
        }
    }
}
