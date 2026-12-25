using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    // Preserve the remembered host setting without leaving it in general PlayerPrefs.
    // Like the dedicated server's operator config, this is a local secret, protected by the data folder's access controls.
    public static class NetHostPassword
    {
        const string LegacyKey = "mp_host_password";
        public static bool Unavailable { get; private set; }
        static string StoragePath => Path.Combine(GamePaths.Data, "MultiplayerIdentity", "host_password.txt");

        public static string ForMenu(string current)
        {
            if (NetGame.CommandLineValue("-password") != null) { Unavailable = false; return current; }
            Unavailable = !TryLoad(StoragePath, LegacyKey, out string stored);
            return stored ?? current;
        }

        public static bool Remember(string password)
        {
            // A newly typed value is usable in memory even if the disk is unavailable.
            Unavailable = false;
            bool saved = TrySave(StoragePath, password);
            if (saved) RemoveLegacy(LegacyKey);
            return saved;
        }

        internal static bool TryLoad(string path, string legacyKey, out string password)
        {
            password = null;
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (file.Length > NetGame.MaxPasswordLength * 4) return false;
                Private(Path.GetDirectoryName(path), true); Private(path, false);
                using var text = new StreamReader(file, new UTF8Encoding(false, true), false);
                string value = text.ReadToEnd();
                if (value != NetGame.CleanPassword(value)) return false;
                password = value;
                RemoveLegacy(legacyKey);
                return true;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception e) when (StorageError(e)) { return false; }
            if (!PlayerPrefs.HasKey(legacyKey)) return true;
            // A failed migration keeps both the old preference and its effective password.
            password = NetGame.CleanPassword(PlayerPrefs.GetString(legacyKey));
            if (TrySave(path, password)) RemoveLegacy(legacyKey);
            return true;
        }

        internal static bool TrySave(string path, string password)
        {
            string temporary = null;
            try
            {
                string folder = Path.GetDirectoryName(path);
                Directory.CreateDirectory(folder); Private(folder, true);
                temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temporary, NetGame.CleanPassword(password), new UTF8Encoding(false, true));
                Private(temporary, false);
                File.Move(temporary, path, true);
                return true;
            }
            catch (Exception e) when (StorageError(e)) { return false; }
            finally
            {
                if (temporary != null)
                    try { File.Delete(temporary); } catch (Exception e) when (StorageError(e)) { }
            }
        }

        static void RemoveLegacy(string key)
        {
            if (!PlayerPrefs.HasKey(key)) return;
            PlayerPrefs.DeleteKey(key); PlayerPrefs.Save();
        }
        static bool StorageError(Exception e) => e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException;
        static void Private(string path, bool folder)
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | (folder ? UnixFileMode.UserExecute : 0));
        }
    }
}
