// BaseContentSource.cs
// The remake's own additions to the game (ModManager.BaseContent), laid out like a mod in Resources/GoF2Base. Resources
// can't list a folder, so the files are named here; add a new file to All. An image is kept as "name.png.bytes".

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GoF2Remake.Modding
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // the folder's list, read once
    public sealed class BaseContentSource : ModSource
    {
        const string Root = "GoF2Base/";
        /// <summary>The remake's own bar missions (events/&lt;name&gt;.gof2mission, kept as ".gof2mission.bytes": docs/notes/
        /// multiplayer-progression.md "Squad missions"), for one pilot or a squad: every file in that folder (Resources lists a
        /// folder's assets, so a new mission needs no line here).</summary>
        public static IReadOnlyList<string> Missions
        {
            get
            {
                if (missions == null)
                {
                    var names = new List<string>();
                    foreach (var a in Resources.LoadAll<TextAsset>(Root + "events"))
                        if (a != null && a.name.EndsWith(".gof2mission", StringComparison.OrdinalIgnoreCase)) names.Add(a.name.Substring(0, a.name.Length - ".gof2mission".Length));
                    names.Sort(StringComparer.Ordinal);
                    missions = names;
                }
                return missions;
            }
        }
        static List<string> missions;

        static readonly string[] Core = { ModManifest.FileName, "items.json", "blueprints.json", "icons/khador_slipstream.png", "icons/karuuk.png" };

        static string[] all;
        internal static void Reset() { missions = null; all = null; }
        static string[] All => all ??= Core.Concat(Missions.Select(m => "events/" + m + ".gof2mission")).ToArray();

        public BaseContentSource() { Location = "GoF2Base"; }

        public override IReadOnlyList<string> Files => All;

        public override byte[] ReadBytes(string path)
        {
            string file = Resolve(path);
            if (file == null) return null;
            bool json = file.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
            var asset = Resources.Load<TextAsset>(Root + (json ? file.Substring(0, file.Length - 5) : file));
            return asset != null ? asset.bytes : null;
        }
    }
}
