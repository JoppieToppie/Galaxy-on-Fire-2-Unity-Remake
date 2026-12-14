// PlaceNames.cs
// Remake (a Discord request, 2026-12-01: "stations and systems use variables for names, set by quests"): a station's or a
// system's name changed during play (the /rename command, which an event graph runs through its Command node). Kept here,
// saved with the game (SaveGame.placeNames), and written into every database loaded (Database.Load ends with Apply; the
// loaded ones are tracked weakly, so a rename reaches the scene's and Database.Shared at once). Each Apply notes the name
// the tables give (the game's or a mod's), which a rename without a name puts back.

using System;
using System.Collections.Generic;

namespace GoF2Remake.Data
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class PlaceNames
    {
        [Serializable] public class Entry { public bool system; public int index; public string name; }

        static readonly Dictionary<(bool system, int index), string> names = new Dictionary<(bool, int), string>();
        static readonly Dictionary<(bool system, int index), string> originals = new Dictionary<(bool, int), string>();
        static readonly List<WeakReference<Database>> loaded = new List<WeakReference<Database>>();

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { names.Clear(); originals.Clear(); loaded.Clear(); }

        /// <summary>The name given to a station / system during play, null: its own.</summary>
        public static string Of(bool system, int index) => names.TryGetValue((system, index), out var n) ? n : null;

        /// <summary>Renames a station / system ('name' null or blank: back to its own) in every loaded database.</summary>
        public static void Rename(bool system, int index, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) names.Remove((system, index));
            else names[(system, index)] = name.Trim();
            ApplyLoaded();
        }

        /// <summary>A new game: every place its own name again.</summary>
        public static void Clear() { names.Clear(); ApplyLoaded(); }

        /// <summary>Database.Load: the renames into a freshly loaded database, which is tracked from now on.</summary>
        public static void Apply(Database db)
        {
            if (db == null) return;
            loaded.RemoveAll(w => !w.TryGetTarget(out var d) || d == db);
            loaded.Add(new WeakReference<Database>(db));
            foreach (var s in db.Systems) originals[(true, s.index)] = s.name;
            foreach (var s in db.Stations) originals[(false, s.index)] = s.name;
            Write(db);
        }

        static void ApplyLoaded()
        {
            loaded.RemoveAll(w => !w.TryGetTarget(out _));
            foreach (var w in loaded) if (w.TryGetTarget(out var db)) Write(db);
        }

        static void Write(Database db)
        {
            foreach (var s in db.Systems) s.name = Of(true, s.index) ?? (originals.TryGetValue((true, s.index), out var o) ? o : s.name);
            foreach (var s in db.Stations)
            {
                s.name = Of(false, s.index) ?? (originals.TryGetValue((false, s.index), out var o) ? o : s.name);
                var system = db.Systems.Find(x => x.index == s.system);
                if (system != null) s.systemName = system.name;
            }
        }

        /// <summary>SaveGame: the renames as a list.</summary>
        public static List<Entry> Save()
        {
            var l = new List<Entry>();
            foreach (var kv in names) l.Add(new Entry { system = kv.Key.system, index = kv.Key.index, name = kv.Value });
            return l;
        }

        /// <summary>SaveGame: a save's renames (none: every place its own name).</summary>
        public static void Load(List<Entry> entries)
        {
            names.Clear();
            if (entries != null)
                foreach (var e in entries)
                    if (e != null && !string.IsNullOrWhiteSpace(e.name)) names[(e.system, e.index)] = e.name;
            ApplyLoaded();
        }
    }
}
