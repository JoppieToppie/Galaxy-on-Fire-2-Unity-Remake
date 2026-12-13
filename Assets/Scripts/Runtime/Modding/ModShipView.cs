// ModShipView.cs
// Remake mods: how a ship is seen, for new ships and overrides in ships.json (the GoF3 Ships mod writes them from Galaxy on
// Fire 3's own ship files):
//   "camera": { "distance", "height", "lookHeight", "lookAhead" }   the chase camera, game units (TargetFollowCamera's
//            offsets: the camera 'distance' behind the pivot and 'height' above it, aiming at a point 'lookHeight' above
//            the pivot and 'lookAhead' ahead of it; the original's 1338 / 600 / 600 / -650, each one left out keeps that).
//            A big hull's camera otherwise sits too close to see it.
//   "cockpit": [x, y, z]            the cockpit view's seat (ChaseCamera.FirstPersonSeat; default: on the bow from the hull).
//   "smoke": [[x, y, z], ...]       where a fighter below a third of its hull trails smoke and fire (ShipSmoke; default:
//            the middle of the ship), at most 4.
//   "explosionScale": n             the explosion's size when the ship dies (NPC fighters, the player, other players'
//            ships; the fighters' 1, 0.25..20). Freighters and capital ships keep their own.
// Points are game units in the mounts' axes (position_engine: +x the pilot's left, +y up, +z the nose).

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Modding
{
    // (its statics are constant tables: nothing to reset between plays)
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ModShipView
    {
        public const int MaxSmokePoints = 4;
        public const float MinExplosion = 0.25f, MaxExplosion = 20f;
        public const float DefaultOrbitDistance = 3800f, MinOrbitDistance = 1500f, MaxOrbitDistance = 70000f;
        public const float LargeShipMinOrbitDistance = 50000f;
        public const float MaxCrosshairOffset = 1000f;

        /// <summary>The original's chase camera (TargetFollowCamera): distance, height, look height, look ahead.</summary>
        public static readonly float[] DefaultCamera = { 1338f, 600f, 600f, -650f };

        static readonly string[] CameraFields = { "distance", "height", "lookHeight", "lookAhead" };

        /// <summary>ModContent.ParseShips: the fields are readable (errors with file and line).</summary>
        public static void CheckShip(JObject o, string where, ModInfo mod, string file)
        {
            foreach (var key in new[] { "crosshairOffsetX", "crosshairOffsetY" })
            {
                if (!(ModJson.Get(o, key) is JToken value)) continue;
                if (!IsNumber(value) || float.IsNaN((float)value) || float.IsInfinity((float)value))
                    throw new ModJsonException($"{ModJson.Where(value, file)}: {key} must be a finite number");
                if (Mathf.Abs((float)value) > MaxCrosshairOffset)
                    mod.Warnings.Add($"{ModJson.Where(value, file)}: {key} outside +/-{MaxCrosshairOffset} metres (clamped)");
            }
            if (ModJson.Get(o, "camera") is JToken c)
            {
                if (!(c is JObject co)) throw new ModJsonException($"{where}: \"camera\" must be an object {{ \"distance\": 2400, \"height\": 900 }}");
                foreach (var prop in co.Properties())
                {
                    if (Array.FindIndex(CameraFields, f => string.Equals(f, prop.Name, StringComparison.OrdinalIgnoreCase)) < 0
                        && !string.Equals(prop.Name, "orbitDistance", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(prop.Name, "minOrbitDistance", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(prop.Name, "crosshairDistance", StringComparison.OrdinalIgnoreCase))
                    {
                        string warning = $"{ModJson.Where(prop, file)}: unknown camera field \"{prop.Name}\" (ignored)";
                        if (!mod.Warnings.Contains(warning)) mod.Warnings.Add(warning);
                        continue;
                    }
                    if (!IsNumber(prop.Value)) throw new ModJsonException($"{ModJson.Where(prop, file)}: \"{prop.Name}\" must be a number");
                }
                if (ModJson.Get(co, "distance") is JToken d && IsNumber(d) && (float)d <= 0f)
                    throw new ModJsonException($"{ModJson.Where(d, file)}: \"distance\" must be above 0");
                if (ModJson.Get(co, "orbitDistance") is JToken od && IsNumber(od))
                {
                    if ((float)od <= 0f) throw new ModJsonException($"{ModJson.Where(od, file)}: \"orbitDistance\" must be above 0");
                    if ((float)od < MinOrbitDistance || (float)od > MaxOrbitDistance)
                        mod.Warnings.Add($"{ModJson.Where(od, file)}: \"orbitDistance\" {(float)od} is outside {MinOrbitDistance}..{MaxOrbitDistance} (clamped)");
                }
            }
            if (ModJson.Get(o, "cockpitModel") is JToken interior)
            {
                if (interior.Type != JTokenType.String) throw new ModJsonException($"{where}: cockpitModel must be a GLB path or an empty string");
                string path = (string)interior;
                if (!string.IsNullOrEmpty(path) && !mod.Source.Exists(path))
                    throw new ModJsonException($"{where}: cockpit model {path} is not in the mod");
            }
            if (ModJson.Get(o, "collisionBoxes") is JToken cb && !TryBoxes(cb, out _))
                throw new ModJsonException($"{ModJson.Where(cb, file)}: \"collisionBoxes\" must be a list of {{ \"center\": [x, y, z], \"size\": [x, y, z] }} (game units, sizes above 0)");
            if (ModJson.Get(o, "cockpit") is JToken k && !TryPoint(k, out _))
                throw new ModJsonException($"{ModJson.Where(k, file)}: \"cockpit\" must be a point [x, y, z]");
            if (ModJson.Get(o, "smoke") is JToken s)
            {
                if (!(s is JArray list)) throw new ModJsonException($"{ModJson.Where(s, file)}: \"smoke\" must be a list of points [[x, y, z], ...]");
                foreach (var p in list)
                    if (!TryPoint(p, out _)) throw new ModJsonException($"{ModJson.Where(p, file)}: each smoke point must be [x, y, z]");
                if (list.Count > MaxSmokePoints) mod.Warnings.Add($"{ModJson.Where(s, file)}: \"smoke\" has {list.Count} points, only the first {MaxSmokePoints} are used");
            }
            if (ModJson.Get(o, "explosionScale") is JToken e)
            {
                if (!IsNumber(e)) throw new ModJsonException($"{ModJson.Where(e, file)}: \"explosionScale\" must be a number");
                float v = (float)e;
                if (v < MinExplosion || v > MaxExplosion)
                    mod.Warnings.Add($"{ModJson.Where(e, file)}: \"explosionScale\" {v} is outside {MinExplosion}..{MaxExplosion} (clamped)");
            }
        }

        /// <summary>ModContent.ApplyShips: the fields onto the ship (a new ship or an override; an override without them keeps
        /// what an earlier mod gave).</summary>
        public static void ApplyShip(ShipData s, JObject o)
        {
            if (ModJson.Get(o, "crosshairOffsetX") is JToken x && IsNumber(x))
                s.crosshairOffset.x = Mathf.Clamp((float)x, -MaxCrosshairOffset, MaxCrosshairOffset);
            if (ModJson.Get(o, "crosshairOffsetY") is JToken y && IsNumber(y))
                s.crosshairOffset.y = Mathf.Clamp((float)y, -MaxCrosshairOffset, MaxCrosshairOffset);
            if (ModJson.Get(o, "camera") is JObject c)
            {
                var cam = (float[])(s.chaseCamera ?? DefaultCamera).Clone();
                for (int i = 0; i < CameraFields.Length; i++)
                    if (ModJson.Get(c, CameraFields[i]) is JToken v && IsNumber(v)) cam[i] = (float)v;
                if (cam[0] <= 0f) cam[0] = DefaultCamera[0];
                s.chaseCamera = cam;
                if (ModJson.Get(c, "orbitDistance") is JToken od && IsNumber(od))
                    s.orbitCameraDistance = Mathf.Clamp((float)od, MinOrbitDistance, MaxOrbitDistance);
                if (ModJson.Get(c, "minOrbitDistance") is JToken mo && IsNumber(mo))
                    s.orbitCameraMin = Mathf.Clamp((float)mo, 0f, MaxOrbitDistance);
                if (ModJson.Get(c, "crosshairDistance") is JToken cd && IsNumber(cd))
                    s.crosshairDistance = Mathf.Clamp((float)cd, 0f, MaxCrosshairDistance);
            }
            if (ModJson.Get(o, "collisionBoxes") is JToken boxes && TryBoxes(boxes, out var boxList))
            {
                s.collisionBoxes = boxList.Count > 0 ? boxList : null;
            }
            if (ModJson.Get(o, "cockpit") is JToken k && TryPoint(k, out var seat)) s.cockpit = seat;
            if (ModJson.Get(o, "smoke") is JArray list)
            {
                var points = new List<Vector3>();
                foreach (var p in list)
                    if (points.Count < MaxSmokePoints && TryPoint(p, out var v)) points.Add(v);
                s.smokePoints = points.Count > 0 ? points : null;
            }
            if (ModJson.Get(o, "explosionScale") is JToken e && IsNumber(e)) s.explosionScale = Mathf.Clamp((float)e, MinExplosion, MaxExplosion);
        }

        /// <summary>Ship-local targeting offset; cockpit retains its original gun-line reference.</summary>
        public static Vector2 CrosshairOffset(ShipData s, bool firstPerson = false) =>
            firstPerson || s == null ? Vector2.zero : s.crosshairOffset;

        /// <summary>Large class hulls default to at least 50,000; unclassified and small ships retain their configured radius.</summary>
        public static float OrbitDistance(ShipData s) => ShipClassRules.IsLargeShipClass(s)
            ? Mathf.Max(LargeShipMinOrbitDistance, s.orbitCameraDistance) : s?.orbitCameraDistance ?? DefaultOrbitDistance;

        /// <summary>Classified ships use camera-centered targeting only on large hulls. Vanilla behavior stays unchanged.</summary>
        public static bool FreeLookTargeting(ShipData s, bool vanillaSetting) => ShipClassRules.ClassOf(s) == null
            ? vanillaSetting : ShipClassRules.IsLargeShipClass(s);

        /// <summary>Remake mods: free look's nearest orbit for the ship (game units, 0 = the game's).</summary>
        public static float MinOrbit(ShipData s) => s?.orbitCameraMin ?? 0f;

        public const float DefaultCrosshairDistance = 22000f, MaxCrosshairDistance = 200000f;

        /// <summary>How far ahead of the flown ship the crosshair sits, in metres (Navigation, Mining, CombatRadar, the HUD):
        /// the ship's "crosshairDistance", else the original's 22000 units (0x46abe000).</summary>
        public static float CrosshairMeters
        {
            get
            {
                var s = Database.Shared.Ship(Session.ShipIndex);
                return (s != null && s.crosshairDistance > 0f ? s.crosshairDistance : DefaultCrosshairDistance) * 0.05f;
            }
        }

        /// <summary>The chase camera's offsets in the ship's frame (metres; game units x 'metersPerUnit'): the ship's own
        /// "camera", else the original's.</summary>
        public static void CameraOffsets(ShipData s, float metersPerUnit, out Vector3 offset, out Vector3 lookOffset)
        {
            var c = s?.chaseCamera ?? DefaultCamera;
            offset = new Vector3(0f, c[1], -c[0]) * metersPerUnit;
            lookOffset = new Vector3(0f, c[2], c[3]) * metersPerUnit;
        }

        /// <summary>A point in game units (position_engine's axes) in the ship model's frame in metres, like a mount.</summary>
        public static Vector3 ToLocal(Vector3 game, float metersPerUnit) => new Vector3(-game.x, game.y, game.z) * metersPerUnit;

        static bool IsNumber(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float);

        static bool TryBoxes(JToken t, out List<(Vector3 centre, Vector3 size)> boxes)
        {
            boxes = new List<(Vector3, Vector3)>();
            if (!(t is JArray a)) return false;
            foreach (var e in a)
            {
                if (!(e is JObject b) || !TryPoint(ModJson.Get(b, "center"), out var c) || !TryPoint(ModJson.Get(b, "size"), out var size)
                    || size.x <= 0f || size.y <= 0f || size.z <= 0f) return false;
                boxes.Add((c, size));
            }
            return true;
        }

        static bool TryPoint(JToken t, out Vector3 p)
        {
            p = default;
            if (!(t is JArray a) || a.Count != 3 || !IsNumber(a[0]) || !IsNumber(a[1]) || !IsNumber(a[2])) return false;
            p = new Vector3((float)a[0], (float)a[1], (float)a[2]);
            return true;
        }
    }
}
