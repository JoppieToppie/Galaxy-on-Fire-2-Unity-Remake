using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    // Public keys are recognized by SHA-256, never by a claimed name or network address.
    public sealed class NetKnownPlayers
    {
        [Serializable] public sealed class Player { public string id, name; public bool blocked; }
        [Serializable] sealed class Store { public List<Player> players = new(); }
        readonly string path;
        Store store = new();
        public const int MaxPlayers = 1024;
        public IReadOnlyList<Player> Players => store.players;
        public NetKnownPlayers(string path)
        {
            this.path = path;
            if (!File.Exists(path)) return;
            if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("Known-player list is too large.");
            var loaded = JsonUtility.FromJson<Store>(File.ReadAllText(path));
            if (loaded?.players == null || loaded.players.Count > MaxPlayers) throw new InvalidDataException("Known-player list is invalid.");
            var seen = new HashSet<string>();
            foreach (var player in loaded.players)
                if (player == null || !ValidId(player.id) || !seen.Add(player.id)) throw new InvalidDataException("Known-player identity is invalid.");
            store = loaded;
        }
        public Player Find(string id) => store.players.Find(p => p.id == id);
        public bool Remember(string id, string name, bool blocked)
        {
            if (!ValidId(id)) return false;
            var player = Find(id);
            bool inserted = player == null;
            if (inserted)
            {
                if (store.players.Count >= MaxPlayers) return false;
                store.players.Add(player = new Player { id = id });
            }
            string oldName = player.name; bool oldBlocked = player.blocked;
            player.name = NetGame.Clean(name); player.blocked = blocked;
            if (Save()) return true;
            player.name = oldName; player.blocked = oldBlocked;
            if (inserted) store.players.Remove(player);
            return false;
        }
        public bool Forget(string id)
        {
            var player = Find(id);
            if (player == null) return false;
            store.players.Remove(player);
            if (Save()) return true;
            store.players.Add(player); return false;
        }
        bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(store));
                File.Move(temp, path, true);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        static bool ValidId(string id)
        {
            if (id == null || id.Length != 64) return false;
            foreach (char c in id) if (!(c >= '0' && c <= '9') && !(c >= 'A' && c <= 'F')) return false;
            return true;
        }
    }
}
