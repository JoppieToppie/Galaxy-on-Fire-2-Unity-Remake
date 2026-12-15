using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace GoF2Remake.Multiplayer
{
    // A local install key, not a hardware id, account id or IP address. Only its public half ever leaves this machine.
    public static class NetPeerIdentity
    {
        static ECDsa identity;
        static string loadedPath;
        internal const int PublicBytes = 91, SignatureBytes = 64;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { identity?.Dispose(); identity = null; loadedPath = null; }

        static ECDsa Load()
        {
            string suffix = string.IsNullOrEmpty(NetGame.NameOverride) ? "" : "-" + NetProfiles.Hash(NetGame.NameOverride).Substring(0, 16);
            string folder = Path.Combine(GamePaths.Data, "MultiplayerIdentity");
            string path = Path.Combine(folder, "identity" + suffix + ".key");
            if (identity != null && loadedPath == path) return identity;
            identity?.Dispose(); identity = null;
            Directory.CreateDirectory(folder);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            try
            {
                if (File.Exists(path))
                {
                    if (new FileInfo(path).Length > 512) throw new CryptographicException("The multiplayer identity key is invalid.");
                    byte[] bytes = File.ReadAllBytes(path);
                    try { key.ImportPkcs8PrivateKey(bytes, out int read); if (read != bytes.Length) throw new CryptographicException("Invalid identity key."); }
                    finally { CryptographicOperations.ZeroMemory(bytes); }
                }
                else
                {
                    byte[] bytes = key.ExportPkcs8PrivateKey();
                    string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.WriteAllBytes(temp, bytes);
                        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                        File.Move(temp, path, false);
                    }
                    finally { CryptographicOperations.ZeroMemory(bytes); if (File.Exists(temp)) File.Delete(temp); }
                }
                if (key.KeySize != 256 || key.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7") throw new CryptographicException("Unsupported identity key.");
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                loadedPath = path; identity = key; return key;
            }
            catch { key.Dispose(); throw; }
        }

        internal static byte[] HostData(byte[] salt, byte[] nonce, byte[] binding)
        {
            byte[] context = Encoding.UTF8.GetBytes("GoF2Remake host v2\n" + NetGame.Protocol + "\n");
            byte[] data = new byte[context.Length + 80];
            Buffer.BlockCopy(context, 0, data, 0, context.Length);
            Buffer.BlockCopy(salt, 0, data, context.Length, 16);
            Buffer.BlockCopy(nonce, 0, data, context.Length + 16, 32);
            Buffer.BlockCopy(binding, 0, data, context.Length + 48, 32);
            return data;
        }

        internal static byte[] PublicKey => Load().ExportSubjectPublicKeyInfo();
        internal static byte[] Sign(byte[] data) => Load().SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        internal static bool Verify(byte[] publicKey, byte[] signature, byte[] data, out string id)
        {
            id = null;
            if (publicKey?.Length != PublicBytes || signature?.Length != SignatureBytes || data == null || data.Length > 512) return false;
            try
            {
                using var key = ECDsa.Create();
                key.ImportSubjectPublicKeyInfo(publicKey, out int read);
                if (read != publicKey.Length || key.KeySize != 256 || key.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7" ||
                    !key.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return false;
                id = Convert.ToHexString(SHA256.HashData(publicKey));
                return true;
            }
            catch (CryptographicException) { return false; }
            catch (ArgumentException) { return false; }
        }

        internal static byte[] SignedData(byte[] nonce, byte[] binding, byte[] proof, byte[] name)
        {
            byte[] context = Encoding.UTF8.GetBytes("GoF2Remake identity v2\n" + NetGame.Protocol + "\n");
            byte[] data = new byte[context.Length + 96 + name.Length];
            Buffer.BlockCopy(context, 0, data, 0, context.Length);
            Buffer.BlockCopy(nonce, 0, data, context.Length, 32);
            Buffer.BlockCopy(binding, 0, data, context.Length + 32, 32);
            Buffer.BlockCopy(proof, 0, data, context.Length + 64, 32);
            Buffer.BlockCopy(name, 0, data, context.Length + 96, name.Length);
            return data;
        }
    }
}
