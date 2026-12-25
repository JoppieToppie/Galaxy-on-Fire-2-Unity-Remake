// ModMusic.cs
// Remake mods: music. A mod that is on ships tracks in its music folder (music/<name>.ogg | .wav | .mp3):
//   - a track named like one of the game's (the file names in Assets/Audio/MUSIC, DLC_MUSIC, DLC2_MUSIC: Space_Terraner,
//     Station_Vossk, Space_Battle_Low, Space_NoCombat_Void (the main menu), IntroAtmo_02, OutroSong_02b...) replaces it
//     wherever the game plays it (Replace, at every place that starts music);
//   - any other name is a new track: the event graphs' Play Music / "/music <name>" play it, and a mod's systems.json /
//     stations.json name it as a system's space or station music ("spaceMusic", "stationMusic") or a station's ("music").
// Several tracks for one name (a Discord request, 2026-12-01): music/<name>/<anything>.* are that name's pool, beside or
// instead of music/<name>.*; each start of the track picks one of them at random (Track).
// A later mod in the load order wins. Every track loads in the background when the mods change (Preload, only the files
// that changed: ModAudio keeps the rest; the main menu
// waits for it before a game starts, MainMenu.Leave); Changed fires as tracks arrive (the menu swaps its theme then).

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GoF2Remake.Modding
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ModMusic
    {
        static readonly Dictionary<string, List<AudioClip>> tracks = new Dictionary<string, List<AudioClip>>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static int revision = -1, loading;

        /// <summary>A track finished loading.</summary>
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { tracks.Clear(); names.Clear(); revision = -1; loading = 0; Changed = null; }

        /// <summary>The tracks to load and those still loading (the main menu's loading screen).</summary>
        public static int Count => names.Count;
        public static int Loading => loading;

        /// <summary>Every track of the mods that are on is loaded (or failed).</summary>
        public static bool Ready { get { Preload(); return loading == 0; } }

        /// <summary>Loads the mods' tracks again when the mods changed (no-op otherwise).</summary>
        public static void Preload()
        {
            if (revision == ModManager.Revision) return;
            revision = ModManager.Revision;
            loading = 0;
            ModAudio.Sweep();   // the old revision's clips of changed files go
            tracks.Clear();
            names.Clear();
            // The last mod in the load order with a name wins (its whole pool).
            var files = new Dictionary<string, (ModInfo mod, List<string> files)>(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in ModManager.Active)
            {
                var own = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (string f in mod.Source.Files)
                    if (PoolName(f) is string n && Array.Exists(ModAudio.Extensions, e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
                        (own.TryGetValue(n, out var l) ? l : own[n] = new List<string>()).Add(f);
                foreach (var kv in own) files[kv.Key] = (mod, kv.Value);
            }
            int started = revision;
            foreach (var kv in files)
            {
                string name = kv.Key;
                names.Add(name);
                foreach (string file in kv.Value.files)
                {
                    loading++;
                    ModAudio.Load(kv.Value.mod, file, clip =>
                    {
                        if (started != revision) return;   // the mods changed meanwhile (that load counts afresh)
                        loading--;
                        if (clip == null) return;
                        (tracks.TryGetValue(name, out var l) ? l : tracks[name] = new List<AudioClip>()).Add(clip);
                        Debug.Log($"Mods: {kv.Value.mod.Id}: music \"{name}\" ({file})");
                        Changed?.Invoke();
                    });
                }
            }
        }

        /// <summary>The track a mod file belongs to: music/name.ogg and music/name/any.ogg are "name"; null: not music.</summary>
        public static string PoolName(string file)
        {
            file = ModSource.Normalise(file);
            if (!file.StartsWith("music/", StringComparison.OrdinalIgnoreCase)) return null;
            string[] parts = file.Substring(6).Split('/');
            return parts.Length == 1 ? Path.GetFileNameWithoutExtension(parts[0]) : parts.Length == 2 && parts[0].Length > 0 ? parts[0] : null;
        }

        /// <summary>A mod's track by name, one of its pool at random (null: none, or still loading).</summary>
        public static AudioClip Track(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Preload();
            return tracks.TryGetValue(name, out var c) && c.Count > 0 ? c[UnityEngine.Random.Range(0, c.Count)] : null;
        }

        /// <summary>A mod ships a track of that name (loaded or not).</summary>
        public static bool Has(string name) { Preload(); return !string.IsNullOrEmpty(name) && names.Contains(name); }

        /// <summary>The mods' track names (the graphs' and /music's list).</summary>
        public static IEnumerable<string> Names { get { Preload(); return names; } }

        /// <summary>The game's track, or a mod's replacement of the same name.</summary>
        public static AudioClip Replace(AudioClip clip) => clip == null ? null : Track(clip.name) ?? clip;
    }
}
