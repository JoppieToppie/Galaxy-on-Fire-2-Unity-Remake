// ModShieldLook.cs
// Remake mods (Discord suggestion 2026-10-28, shton13275's "Custom Shield Textures and Impact Effects in Mod Builder", with
// Camera-Guy's flare colour, fade time and full / empty colours): which shield look (CustomShieldLook) a ship shows, and
// its texture and sounds from the mod. A mounted shield item's items.json "shieldLook" first, else the ship's ships.json
// one; none of either: no bubble, as in the original (only the HUD's hit feedback). Flight.ShieldLook draws it.

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Modding
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ModShieldLook
    {
        /// <summary>A look ready to draw: its numbers, the mod's texture (null: none) and sounds.</summary>
        public sealed class Look
        {
            public CustomShieldLook spec;
            public Texture2D texture;
            public string breakSound, restoreSound;
        }

        static readonly Dictionary<long, Look> cache = new Dictionary<long, Look>();
        static int revision = -1;

        /// <summary>The look of ship 'ship' with shield item 'shieldItem' mounted (-1: none or unknown); null = no bubble.</summary>
        public static Look For(int ship, int shieldItem)
        {
            if (revision != ModManager.Revision) { cache.Clear(); revision = ModManager.Revision; }
            long key = ((long)ship << 32) | (uint)shieldItem;
            if (cache.TryGetValue(key, out var look)) return look;
            look = null;
            var spec = ItemSpec(shieldItem, out var mod);
            if (spec == null) spec = Parse(ModContent.ShipField(ship, "shieldLook", out mod, out string where), mod, where);
            if (spec != null) look = Resolve(spec, mod);
            cache[key] = look;
            return look;
        }

        /// <summary>A shield item's own "shieldLook" (null: none or off).</summary>
        public static CustomShieldLook ItemSpec(int item, out ModInfo mod)
        {
            mod = null;
            if (item < 0) return null;
            return Parse(ModContent.ItemField(item, "shieldLook", out mod, out string where), mod, where);
        }

        /// <summary>A "shieldLook" block read (null: none, unreadable or off, with a warning for the last two).</summary>
        static CustomShieldLook Parse(JToken token, ModInfo mod, string where)
        {
            if (!(token is JObject o)) return null;
            CustomShieldLook s = null;
            try { s = JsonUtility.FromJson<CustomShieldLook>(o.ToString()); }
            catch (Exception e) { Warn(mod, $"{where}: shieldLook: {e.Message}"); }
            if (s != null && !s.On) { Warn(mod, $"{where}: shieldLook needs \"color\" or \"texture\""); s = null; }
            return s;
        }

        static Look Resolve(CustomShieldLook spec, ModInfo mod)
        {
            var look = new Look { spec = spec, breakSound = spec.breakSound, restoreSound = spec.restoreSound };
            if (!string.IsNullOrEmpty(spec.texture))
            {
                look.texture = mod != null ? ModMaterials.Texture(mod, spec.texture, false) : null;
                if (look.texture != null) look.texture.wrapMode = TextureWrapMode.Repeat;
                else Warn(mod, $"shieldLook texture {spec.texture} not found");
            }
            return look;
        }

        static void Warn(ModInfo mod, string message)
        {
            Debug.LogWarning($"Mod {mod?.Id}: {message}");
            if (mod != null && !mod.Warnings.Contains(message)) mod.Warnings.Add(message);
        }
    }
}
