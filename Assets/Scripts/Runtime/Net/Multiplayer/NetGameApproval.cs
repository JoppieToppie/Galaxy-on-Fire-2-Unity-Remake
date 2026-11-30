// NetGameApproval.cs
// NetGame: Session passwords (PBKDF2 proofs) and the connection approval: version, password, mods, a full session (part of the partial NetGame; its fields are in NetGame.cs).

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using GoF2Remake.Data;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetGame
    {
        /// <summary>The connection data: the fingerprint, the password's proof (PasswordProof), the shown version (for the
        /// refusal's text). Builds from before the fingerprint send their version first and their password: refused, their
        /// version is the first line.</summary>
        static byte[] Payload() => System.Text.Encoding.UTF8.GetBytes(Protocol + "\n" + PasswordProof(JoinPassword) + "\n" + Version + "\n" + NetMods.InstalledList);
        /// <summary>What the connection data carries for a password (empty = none): a salted PBKDF2-SHA256 digest of it, never
        /// the password itself. Remake security (Spectre's review, 2026-11-16): a direct-IP session has no DTLS (only the
        /// Relay's is encrypted), so the typed password crossed the network readable, and players reuse passwords. The digest
        /// still lets whoever captures it join that session (replay; use Relay or a trusted LAN / VPN against that), but
        /// the password itself isn't exposed, and the iterations slow guessing it from a capture.</summary>
        public static string PasswordProof(string password)
        {
            string clean = CleanPassword(password);
            if (clean.Length == 0) return "";
            using var kdf = new System.Security.Cryptography.Rfc2898DeriveBytes(System.Text.Encoding.UTF8.GetBytes(clean),
                System.Text.Encoding.UTF8.GetBytes("GoF2Remake session password v1"), ProofIterations,
                System.Security.Cryptography.HashAlgorithmName.SHA256);
            return "p1:" + Convert.ToBase64String(kdf.GetBytes(32));
        }
        /// <summary>The host's password's proof, worked out once per password (a flood of joins costs the server no PBKDF2).</summary>
        static string ExpectedProof()
        {
            string clean = CleanPassword(HostPassword);
            if (clean != provenPassword) { provenPassword = clean; provenProof = PasswordProof(clean); }
            return provenProof;
        }
        /// <summary>Two proofs alike, in a time that doesn't tell how much of a guess was right.</summary>
        internal static bool SameProof(string a, string b)
        {
            a ??= ""; b ??= "";
            int diff = a.Length ^ b.Length;
            for (int i = 0; i < a.Length && i < b.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
        public static string CleanPassword(string text)
        {
            text = (text ?? "").Trim();
            return text.Length > MaxPasswordLength ? text.Substring(0, MaxPasswordLength) : text;
        }
        /// <summary>Server: a game connecting gets in only with this game's exact version (testing: the Editor takes any, and
        /// every build takes the Editor) and the session's password, if it has one. Turned away = the reason is
        /// their popup. The host's own client always gets in.</summary>
        static void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            string payload = request.Payload != null && request.Payload.Length > 0 && request.Payload.Length <= 512 + NetMods.MaxListLength
                ? System.Text.Encoding.UTF8.GetString(request.Payload) : "";
            var lines = payload.Split('\n');
            string theirs = lines[0];
            string password = lines.Length > 1 ? lines[1] : "";
            string theirVersion = lines.Length > 2 && lines[2].Length > 0 ? lines[2] : theirs;
            response.CreatePlayerObject = false;   // NetGame spawns the NetPlayer itself
            response.Pending = false;
            response.Approved = true;
            if (request.ClientNetworkId == NetworkManager.ServerClientId) return;   // a host's own client
            if (closing)
            {
                response.Approved = false;
                response.Reason = Localization.Extra("mpHostLeft", "The host ended the session.");
                return;
            }
            bool same = theirs == Protocol || Application.isEditor || theirs == "editor";   // the Editor always joins (testing)
            if (!same)
            {
                response.Approved = false;
                response.Reason = theirVersion == Version
                    ? string.Format(Localization.Extra("mpWrongBuild",
                        "This game runs another build of {0}: both need the same game files."), Version)
                    : string.Format(Localization.Extra("mpWrongVersion",
                        "This game runs version {0}, yours is {1}: both need the same version."),
                        Version, theirVersion.Length > 0 ? theirVersion : Localization.Extra("mpOlderVersion", "an older one"));
                Debug.Log($"NetGame: turned away client {request.ClientNetworkId}, version '{theirVersion}' / '{theirs}' (this one {Version} / {Protocol})");
                return;
            }
            string expected = ExpectedProof();
            if (expected.Length > 0 && !SameProof(password, expected))
            {
                response.Approved = false;
                response.Reason = password.Length == 0
                    ? Localization.Extra("mpNeedsPassword", "This game has a password: enter it under Join, then join again.")
                    : Localization.Extra("mpWrongPassword", "Wrong password.");
                Debug.Log($"NetGame: turned away client {request.ClientNetworkId}: {(password.Length == 0 ? "no password" : "wrong password")}");
                return;
            }
            // Mods (NetMods): the session's mods, the same files; the 4th line lists what the joining game has.
            if (NetMods.Refusal(lines.Length > 3 ? lines[3] : "") is string modsMissing)
            {
                response.Approved = false;
                response.Reason = modsMissing;
                Debug.Log($"NetGame: turned away client {request.ClientNetworkId}: missing mods");
                return;
            }
            // Full: the players in the session (a host's own included) at MaxPlayers.
            if (manager != null && manager.ConnectedClientsIds.Count >= MaxPlayers)
            {
                response.Approved = false;
                response.Reason = string.Format(Localization.Extra("mpServerFull", "The game is full ({0} players)."), MaxPlayers);
                Debug.Log($"NetGame: turned away client {request.ClientNetworkId}: full ({MaxPlayers})");
            }
        }
    }
}
