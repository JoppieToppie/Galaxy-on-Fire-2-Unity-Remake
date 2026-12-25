// ModelWarmup.cs
// Remake: models and pictures read ahead in the background, so that the frame that builds an object only places it. The
// flight through a wormhole (World.WormholeView, WormholeRide) swaps one orbit for the next in a single frame, with nothing
// to hide a stall behind (the user's play test, 2026-12-19: "there is a clear hitch in the crossing, it isn't smooth; it
// must be the preloading"): the arrival's station, jumpgate and asteroids, its sun's and planets' pictures and its
// reflection are asked for here while the hole is in sight, and each ship of its traffic before it is made
// (Traffic's spread arrival). What it does for a model:
//   read    Resources.LoadAsync of the assembled prefab (its meshes, materials and textures with it), on Unity's loading
//           thread; a later AssembledObject.LoadPrefab finds it read. Not in Resources (a build without the originals: the
//           player's converted copy; a mod's model, built in memory): made by LoadPrefab itself, one a frame.
//   cooked  its collision hull's meshes on worker threads (Flight.HullCollision.Warm).
// Nothing here changes what is built or when: a model not asked for, or not there yet, is read by whoever builds it, as
// before. What was read ahead isn't held on to; a plain scene change sweeps what nothing uses, so the marks go with it.

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GoF2Remake.Visuals
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ModelWarmup
    {
        sealed class Read
        {
            public AssemblyData entry;
            public ResourceRequest request;
            public GameObject prefab;
            public bool hull, loaded;
        }

        static readonly Dictionary<string, Read> reading = new Dictionary<string, Read>();
        static readonly HashSet<string> warm = new HashSet<string>();
        static readonly List<ResourceRequest> pictures = new List<ResourceRequest>();
        static readonly List<string> finished = new List<string>();
        static int pumped = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            reading.Clear();
            warm.Clear();
            pictures.Clear();
            finished.Clear();
            pumped = -1;
            SceneManager.sceneLoaded -= OnScene;
            SceneManager.sceneLoaded += OnScene;
        }

        static void OnScene(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) warm.Clear();   // (the sweep of what nothing uses: read again when asked)
        }

        /// <summary>Something asked for is still being read or cooked.</summary>
        public static bool Busy => reading.Count > 0 || pictures.Count > 0;

        static string Key(AssemblyData entry) => entry == null || !Application.isPlaying ? null : AssembledObject.PrefabPath(entry);

        /// <summary>A model built in memory at run time (a mod's ship or station, a game ship in a mod's skin): nothing to read.</summary>
        static bool Made(AssemblyData entry) =>
            entry.pack == Modding.ModShips.Pack || (entry.name != null && entry.name.IndexOf(Modding.ModShipKits.VariantSeparator) > 0);

        /// <summary>The entry's model from now on read in the background, and ('hull') its collision hull cooked. True once
        /// all of it is there; asking again costs nothing.</summary>
        public static bool Request(AssemblyData entry, bool hull = true)
        {
            string key = Key(entry);
            if (key == null || warm.Contains(key)) return true;
            if (!reading.TryGetValue(key, out var read))
                reading[key] = new Read { entry = entry, hull = hull, request = Made(entry) ? null : Resources.LoadAsync<GameObject>(key) };
            else if (hull) read.hull = true;
            Pump();
            return warm.Contains(key);
        }

        /// <summary>Nothing of the entry's model is being read or cooked (also true of one never asked for).</summary>
        public static bool Ready(AssemblyData entry)
        {
            string key = Key(entry);
            if (key == null || reading.Count == 0) return true;
            Pump();
            return !reading.ContainsKey(key);
        }

        /// <summary>Another asset under Resources read in the background (a backdrop's material with its texture, a cubemap).</summary>
        public static void RequestAsset<T>(string path) where T : Object
        {
            if (string.IsNullOrEmpty(path) || !Application.isPlaying || !warm.Add("asset:" + path)) return;
            pictures.Add(Resources.LoadAsync<T>(path));
        }

        /// <summary>What is being read moves on (once a frame; Request and Ready do it, and whoever only asked may).</summary>
        public static void Pump()
        {
            if (pumped == Time.frameCount) return;
            pumped = Time.frameCount;
            for (int i = pictures.Count - 1; i >= 0; i--) if (pictures[i].isDone) pictures.RemoveAt(i);
            if (reading.Count == 0) return;
            bool made = false;
            foreach (var pair in reading)
            {
                var read = pair.Value;
                if (!read.loaded)
                {
                    if (read.request != null && !read.request.isDone) continue;
                    read.prefab = read.request != null ? read.request.asset as GameObject : null;
                    if (read.prefab == null)
                    {
                        if (made) continue;   // (not in Resources: made here, one a frame)
                        made = true;
                        read.prefab = AssembledObject.LoadPrefab(read.entry);
                    }
                    read.request = null;
                    read.loaded = true;
                }
                if (read.hull && read.prefab != null && HullCollision.Warm(read.prefab)) continue;   // (still cooking)
                finished.Add(pair.Key);
            }
            foreach (string key in finished)
            {
                reading.Remove(key);
                warm.Add(key);
            }
            finished.Clear();
        }
    }
}
