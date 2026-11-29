using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace GoF2Remake.Multiplayer
{
    // This identity is deliberately unrelated to server credentials, mods and character slots.
    internal sealed class GlobalFriends : MonoBehaviour
    {
        internal static GlobalFriends Instance { get; private set; }
        internal JObject Snapshot { get; private set; }
        internal string Status { get; private set; } = "Social service not configured.";
        internal string Id { get; private set; }
        internal int Revision { get; private set; }
        internal bool Busy { get; private set; }
        internal string Endpoint => PlayerPrefs.GetString("global_social_endpoint", Environment.GetEnvironmentVariable("GOF2_SOCIAL_ENDPOINT") ?? "");
        RSA key;
        float next;
        string lastServer;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            if (Application.isBatchMode || Instance != null) return;
            var obj = new GameObject("GlobalFriends");
            DontDestroyOnLoad(obj);
            Instance = obj.AddComponent<GlobalFriends>();
        }
        void Awake()
        {
            try
            {
                string file = Path.Combine(Application.persistentDataPath, "global-social-identity.xml");
                key = RSA.Create();
                if (File.Exists(file)) key.FromXmlString(File.ReadAllText(file));
                else
                {
                    key.KeySize = 2048;
                    // Never overwrite an existing identity, including after a corrupt key.
                    using (var stream = new FileStream(file, FileMode.CreateNew))
                    using (var writer = new StreamWriter(stream)) writer.Write(key.ToXmlString(true));
                }
                var pub = key.ExportParameters(false);
                using (var sha = SHA256.Create())
                    Id = BitConverter.ToString(sha.ComputeHash(pub.Modulus)).Replace("-", "").ToLowerInvariant();
            }
            catch (Exception) { key?.Dispose(); key = null; Status = "Global identity unavailable. Check the local identity file."; }
        }
        void OnDestroy()
        {
            key?.Dispose();
            if (Instance == this) Instance = null;
        }
        string Server => NetGame.Connected ? NetGame.JoinCode ?? "" : "";
        void Update()
        {
            if (Busy || key == null || string.IsNullOrEmpty(Endpoint)) return;
            if (Time.realtimeSinceStartup >= next || lastServer != Server) Send("sync");
        }
        internal void SetEndpoint(string value)
        {
            if (Busy) return;
            value = value.Trim().TrimEnd('/');
            if (value.Length > 0 && (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)))
            { Status = "An HTTPS social service URL is required."; Revision++; return; }
            PlayerPrefs.SetString("global_social_endpoint", value);
            PlayerPrefs.Save();
            Snapshot = null;
            Status = value.Length == 0 ? "Social service not configured." : "Connecting...";
            Revision++;
            next = 0;
        }
        internal void Send(string op, string target = "", bool invisible = false, bool share = false)
        {
            if (Busy || key == null || string.IsNullOrEmpty(Endpoint)) return;
            if (!Uri.TryCreate(Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != "https" || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            { next = Time.realtimeSinceStartup + 30f; Status = "An HTTPS social service URL is required."; Revision++; return; }
            StartCoroutine(Exchange(op, target, invisible, share));
        }
        IEnumerator Exchange(string op, string target, bool invisible, bool share)
        {
            Busy = true;
            next = Time.realtimeSinceStartup + 30f;
            lastServer = Server;
            string body;
            try
            {
                var name = NetGame.PlayerName ?? "Pilot";
                if (name.Length > 48) name = name.Substring(0, 48);
                var p = new JObject { ["op"] = op, ["target"] = target.Trim().ToLowerInvariant(), ["name"] = name,
                    ["time"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ["nonce"] = Guid.NewGuid().ToString("N"),
                    ["server"] = (op == "privacy" ? share && !invisible : (bool?)Snapshot?["share"] == true && (bool?)Snapshot?["invisible"] != true) ? lastServer : "", ["invisible"] = invisible, ["share"] = share };
                byte[] bytes = Encoding.UTF8.GetBytes(p.ToString(Newtonsoft.Json.Formatting.None));
                var pub = key.ExportParameters(false);
                body = new JObject { ["payload"] = Convert.ToBase64String(bytes), ["modulus"] = Convert.ToBase64String(pub.Modulus),
                    ["exponent"] = Convert.ToBase64String(pub.Exponent),
                    ["signature"] = Convert.ToBase64String(key.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) }.ToString(Newtonsoft.Json.Formatting.None);
            }
            catch (Exception) { body = null; }
            if (body == null) { Busy = false; Status = "Unable to sign social request."; Revision++; yield break; }
            using (var req = new UnityWebRequest(Endpoint.TrimEnd('/') + "/v1/social", "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 12;
                // Do not forward a signed envelope to a different origin.
                req.redirectLimit = 0;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    try
                    {
                        var snapshot = JObject.Parse(req.downloadHandler.text);
                        if ((string)snapshot["id"] != Id || !(snapshot["friends"] is JArray)) throw new FormatException();
                        if (!JToken.DeepEquals(Snapshot, snapshot)) { Snapshot = snapshot; Revision++; }
                        if (Status != "Connected") { Status = "Connected"; Revision++; }
                    }
                    catch (Exception) { Snapshot = null; Status = "Invalid social response."; Revision++; }
                }
                else
                {
                    Snapshot = null; Status = "Social service unavailable."; Revision++;
                }
            }
            Busy = false;
        }
    }
}
