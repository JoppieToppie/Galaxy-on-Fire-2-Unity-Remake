// ModJumpFx.cs
// Modified (remake mods): a jump drive's own jump effect and rules. A mod item based on the Khador Drive (85) works as one
// (GalaxyMap.IsKhadorDrive) and may carry, in items.json:
//   "jumpFx": { "data": "fx/hyperdrive_3d.json", "texture": "fx/hyper_drive.png", "scale": 0.5, "glow": 2.5,
//               "meetMs": 2300, "meetDepth": 8200, "sound": "gof2:timeJump", "endHoldMs": 2000, "arrivalFx": true,
//               "startDelayMs": 2000, "chargeVoice": "RADIO_0_12", "cellsFactor": 2, "noVoid": true,
//               "failChance": 0.03, "failMax": 0.5, "failNoRoute": 0.25, "failTexture": "fx/hyper_drive_purple.png" }
// The rules are the drive's while no Khador Drive (85, or a ship's own) is aboard (ActiveDrive): with one, it is the one that
// jumps. "cellsFactor": x the Khador Drive's energy cells (after Extreme's x2); "freeJumps": true, none at all. "noVoid": no
// jump into the Void, and none out of it unless the Debug panel's free jumps are on. "startDelayMs": a jump asked for waits
// this long before it charges (not on top of the level's first 5 s; the Khador Drive's own is 2000). "chargeVoice": a story
// voice line (StoryAssets.Voice) as the charge starts. "endHoldMs": the scene holds this long after the effect, the camera
// drifting on, before the next area loads. "arrivalFx": true, the ship comes into the next orbit with the prologue's 2D
// hyper_drive effect in the drive's texture (hidden and held still until 2500 ms; the arrival camera waits for the effect).
// While the drive's effect hides the ship (on leaving, from the meeting point on; on arriving, until it shows) enemy shots
// fly through it and nothing targets it.
// Failures: "failChance" per gate jump of the route (0.03 = 3 % for a neighbour, 6 % two systems away...; x2 on Extreme, as the
// cells), at most "failMax"; "failNoRoute" from or to a system without jumpgate routes. A failed jump (SystemJump): when the
// charge ends, the prologue's hyperdrive failure (its explosion, rumble and broken engine, the camera rumbling from
// "failRumbleFromMs" and growing over 4 s up to "failRumble", 1 = the prologue's) for "failMs", the ship flying at
// "failHandling" of its speed and turning; then the jump with "failTexture" to a random station of a system on the map, the
// ship coming out anywhere within "failRadiusKm" (default 20, as the HUD counts) of the station, clear of the station, the
// gate and the asteroids. "failVoice": a story voice line "failVoiceMs" into the failure, at "failVoiceChance" (0..1,
// default 1) per failure (the prologue pilot's "Hey, what's happening?" is RADIO_0_15); with "failLine" (a text number,
// 1689 for that one) it comes in the radio box with "failSpeaker"'s face and name (a story speaker, 0 = Keith).
// "data": the effect's parts (made by the Blender tools of the hyper drive conversion): { "length_ms", "objects": [ { "name",
// "verts", "faces", "uvs" (per face corner), "keys" { "posX".."sclZ", "extra" (opacity 0..1): [[ms, value], ...] }, "base"
// { "parent_loc", "parent_scale", "parent_rotY" }, "billboard" } ] }, in Blender's frame (Z up, the viewer on +Y), game
// units. The ship flies into it along -Y; it reaches the point (0, -meetDepth, 0) at meetMs and vanishes there, and the
// level changes when the effect has played (SystemJump, World.ModJumpEffect). The camera is the Khador Drive's. "sound":
// "gof2:<name>", a sound of the game's story assets (StoryAssets: timeJump = 160 SpaceTimeJump, the prologue's time jump)
// in place of the Khador jump's (none = the Khador Drive's).

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Modding
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ModJumpFx
    {
        public sealed class Part
        {
            public string name;
            public Vector3[] verts;            // per face corner (Blender frame, game units)
            public Vector2[] uv;
            public int[] tris;
            public readonly Dictionary<string, (float[] t, float[] v)> keys = new Dictionary<string, (float[], float[])>();
            public Vector3 baseLoc;
            public float baseScale = 1f, baseRotY;
            public bool hasBase, billboard;

            /// <summary>A channel's value at 'ms' (linear between the keys, held past the ends), 'fallback' without keys.</summary>
            public float Eval(string channel, float ms, float fallback)
            {
                if (!keys.TryGetValue(channel, out var k) || k.t.Length == 0) return fallback;
                if (ms <= k.t[0]) return k.v[0];
                for (int i = 1; i < k.t.Length; i++)
                    if (ms <= k.t[i])
                    {
                        float span = k.t[i] - k.t[i - 1];
                        return span > 0f ? Mathf.Lerp(k.v[i - 1], k.v[i], (ms - k.t[i - 1]) / span) : k.v[i];
                    }
                return k.v[k.v.Length - 1];
            }
        }

        // Cinematic offsets are in Unity-oriented game units, drift in game units/ms.
        public sealed class Cinematic
        {
            public Vector3? offset, drift, lookOffset, rotation, shipRotation;
            public float? fov, shipSpeed, durationMs;
            public bool allowShipTurning = true;
            public string lookAt = "ship";
            public readonly List<CameraKey> keys = new List<CameraKey>();
            public bool HasCamera => offset.HasValue || drift.HasValue || lookOffset.HasValue || rotation.HasValue || fov.HasValue || lookAt != "ship" || keys.Count > 0;
            public float MinimumDuration => Mathf.Max(durationMs ?? 0f, keys.Count == 0 ? 0f : keys[keys.Count - 1].ms);
            public Vector3 Position(float ms, Vector3 fallback, Vector3 defaultDrift = default)
            {
                if (keys.Count == 0) return (offset ?? fallback) + (drift ?? defaultDrift) * ms;
                if (ms <= keys[0].ms) return keys[0].offset;
                for (int i = 1; i < keys.Count; i++)
                    if (ms <= keys[i].ms)
                        return Vector3.Lerp(keys[i - 1].offset, keys[i].offset,
                            Mathf.InverseLerp(keys[i - 1].ms, keys[i].ms, ms));
                return keys[keys.Count - 1].offset;
            }
        }

        public struct CameraKey { public float ms; public Vector3 offset; }

        static float? Number(JToken t, float min, float max)
        {
            if (t == null || (t.Type != JTokenType.Float && t.Type != JTokenType.Integer)) return null;
            float v = (float)t;
            return float.IsNaN(v) || float.IsInfinity(v) ? (float?)null : Mathf.Clamp(v, min, max);
        }

        static Vector3? Vector(JToken t)
        {
            if (!(t is JArray a) || a.Count != 3) return null;
            var x = Number(a[0], -1000000f, 1000000f);
            var y = Number(a[1], -1000000f, 1000000f);
            var z = Number(a[2], -1000000f, 1000000f);
            return x.HasValue && y.HasValue && z.HasValue ? new Vector3(x.Value, y.Value, z.Value) : (Vector3?)null;
        }

        public static Cinematic ReadCinematic(JObject o)
        {
            if (o == null) return null;
            var c = new Cinematic
            {
                offset = Vector(o["cameraOffset"]), drift = Vector(o["cameraDrift"]),
                lookOffset = Vector(o["cameraLookOffset"]), rotation = Vector(o["cameraRotation"]),
                shipRotation = Vector(o["shipRotation"]), fov = Number(o["cameraFov"], 10f, 150f),
                shipSpeed = Number(o["shipSpeed"], 0f, 100f),
                durationMs = Number(o["durationMs"], 0f, 120000f),
                allowShipTurning = o["allowShipTurning"]?.Type != JTokenType.Boolean || (bool)o["allowShipTurning"],
                lookAt = o["cameraLookAt"]?.Type == JTokenType.String ? (string)o["cameraLookAt"] : "ship"
            };
            if (o["cameraKeyframes"] is JArray frames)
                foreach (var entry in frames)
                {
                    if (!(entry is JObject k)) continue;
                    var time = Number(k["ms"], 0f, 120000f);
                    var offset = Vector(k["offset"]);
                    if (time.HasValue && offset.HasValue)
                    {
                        int existing = c.keys.FindIndex(k => k.ms == time.Value);
                        var frame = new CameraKey { ms = time.Value, offset = offset.Value };
                        if (existing >= 0) c.keys[existing] = frame;
                        else if (c.keys.Count < 512) c.keys.Add(frame);
                    }
                }
            if (c.lookAt != "effect" && c.lookAt != "custom") c.lookAt = "ship";
            c.keys.Sort((a, b) => a.ms.CompareTo(b.ms));
            return c;
        }

        public sealed class Spec
        {
            public ModInfo mod;
            public int item;   // the drive's item number
            public string data, texture, where, sound, chargeVoice;
            public float endHoldMs, startDelayMs;
            public bool freeJumps, noVoid, arrivalFx;
            public float cellsFactor = 1f;
            public float failChance, failMax = 1f, failNoRoute, failMs = 16500f, failRumbleFromMs = 5500f, failRumble = 1f;
            public float failHandling = 1f, failRadiusKm = 20f;
            // Optional jumpRules live separately from the legacy jumpFx failure settings.
            // Defaults preserve the original drive and existing mods.
            public bool hasJumpRules, fixedUnconnectedFailure, requireConnectedFailureDestination, showFailureChance;
            public float failHullDamage, failMinimumHull = 0.1f, failEquipmentLossChance;
            public bool failEquipmentIncludesDrive = true;
            public string failTexture;
            public string failVoice;                               // Modified: a story voice line as a failure starts
            public float failVoiceChance = 1f, failVoiceMs;
            public int failLine = -1, failSpeaker;                // Modified: the line's text in the radio box, and its face
            public float scale = 0.5f, glow = 2.5f, meetMs = 2300f, meetDepth = 8200f;
            public float lengthMs;
            public Cinematic departureCamera, arrivalCamera;
            public List<Part> parts;
        }

        /// <summary>Pure, nonlethal damage calculation. A hull already at/below its floor is unchanged.</summary>
        public static int HullAfterFailure(int current, int maximum, float damageFraction, float minimumFraction)
        {
            if (maximum <= 0) return current;
            int floor = Mathf.Max(1, Mathf.CeilToInt(maximum * Mathf.Clamp01(minimumFraction)));
            if (current <= floor) return current;
            int damage = Mathf.RoundToInt(maximum * Mathf.Clamp01(damageFraction));
            return Mathf.Max(floor, current - damage);
        }

        /// <summary>Route-aware risk for the opt-in framework and legacy jumpFx drives.</summary>
        public static float FailureProbability(Spec drive, int gateSegments, bool connected, bool extreme)
        {
            if (drive == null) return 0f;
            if (!connected) return drive.failNoRoute;
            return Mathf.Min(drive.failMax, drive.failChance * Mathf.Max(0, gateSegments) * (extreme ? 2 : 1));
        }

        static readonly Dictionary<int, Spec> cache = new Dictionary<int, Spec>();
        static int revision = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { cache.Clear(); revision = -1; }

        /// <summary>The jump effect of the first mounted jump drive that has one, null = the Khador Drive's own.</summary>
        public static Spec Mounted() => Mounted(Session.Equipment);

        static Spec Mounted(List<ItemStack> equipment)
        {
            foreach (var entry in equipment)
            {
                if (entry == null || entry.amount <= 0 || !ModContent.ItemAvailableFor(entry.item, "equipment")) continue;
                var spec = For(entry.item);
                if (spec != null) return spec;
            }
            return null;
        }

        /// <summary>The mod drive that jumps: the first mounted one with a "jumpFx", unless the Khador Drive itself (85) or a ship
        /// with the drive built in is aboard (then null: the Khador Drive's rules and effect).</summary>
        public static Spec ActiveDrive() => ActiveDrive(Session.ShipIndex, Session.Equipment);

        public static Spec ActiveDrive(int ship, List<ItemStack> equipment)
        {
            if (equipment == null || GalaxyMap.HasIntegratedDrive(ship) ||
                equipment.Exists(e => e != null && e.amount > 0 && e.item == GalaxyMap.KhadorDriveItem &&
                    ModContent.ItemAvailableFor(e.item, "equipment"))) return null;
            var drive = Mounted(equipment);
            return drive != null && !ShipClassRules.Fits(Database.Shared?.Item(drive.item), Database.Shared?.Ship(ship)) ? null : drive;
        }

        /// <summary>Do not fall through to the original drive when a mod drive is present but incompatible.
        /// Story jumps and a genuinely installed or integrated Khador Drive remain available.</summary>
        public static bool IncompatibleMountedDrive()
        {
            int ship = Session.ShipIndex;
            if (GalaxyMap.HasIntegratedDrive(ship) || Session.Equipment == null ||
                Session.Equipment.Exists(e => e != null && e.amount > 0 && e.item == GalaxyMap.KhadorDriveItem &&
                    ModContent.ItemAvailableFor(e.item, "equipment"))) return false;
            var drive = Mounted(Session.Equipment);
            return drive != null && !ShipClassRules.Fits(Database.Shared?.Item(drive.item), Database.Shared?.Ship(ship));
        }

        /// <summary>Modified: Ship::hasVolatileGoods's refusal (text 612) with the drive that would jump by its own name: 612
        /// names the Khador Drive, so a mod drive takes "driveVolatile" with its item name.</summary>
        public static string VolatileRefusal()
        {
            var drive = ActiveDrive();
            if (drive == null) return Localization.Get(612);
            return string.Format(Localization.Extra("driveVolatile", "You can't use the {0} when transporting volatile goods. The "
                + "charging of the drive generates too much heat and could lead to an explosion."), GameNames.Item(drive.item));
        }

        /// <summary>An item's "jumpFx", read and its data parsed once per mod revision (null = none or unreadable).</summary>
        public static Spec For(int item)
        {
            if (revision != ModManager.Revision) { cache.Clear(); revision = ModManager.Revision; }
            if (cache.TryGetValue(item, out var s)) return s;
            s = null;
            if (ModContent.ItemField(item, "jumpFx", out var mod, out string where) is JObject o)
            {
                try { s = Read(mod, o, ModContent.ItemField(item, "jumpRules", out _, out _) as JObject, where); s.item = item; }
                catch (Exception e) when (e is ModJsonException || e is InvalidCastException || e is ArgumentException ||
                    e is FormatException || e is OverflowException) { Warn(mod, e.Message); }
                catch (Exception e) when (ModFileException.IsFileError(e)) { Warn(mod, e.Message); }
            }
            cache[item] = s;
            return s;
        }

        static Spec Read(ModInfo mod, JObject o, JObject rules, string where)
        {
            var s = new Spec { mod = mod, where = where };
            s.departureCamera = ReadCinematic(o["departureCamera"] as JObject);
            s.arrivalCamera = ReadCinematic(o["arrivalCamera"] as JObject);
            s.data = (string)o["data"];
            s.texture = (string)o["texture"];
            s.sound = (string)o["sound"];
            s.freeJumps = (bool?)o["freeJumps"] ?? false;
            s.endHoldMs = Mathf.Max(0f, (float?)o["endHoldMs"] ?? 0f);
            s.cellsFactor = Mathf.Max(0f, (float?)o["cellsFactor"] ?? 1f);
            s.noVoid = (bool?)o["noVoid"] ?? false;
            s.failChance = Mathf.Clamp01((float?)o["failChance"] ?? 0f);
            s.failMax = Mathf.Clamp01((float?)o["failMax"] ?? 1f);
            s.failNoRoute = Mathf.Clamp01((float?)o["failNoRoute"] ?? s.failChance);
            if (rules != null)
            {
                s.hasJumpRules = true;
                s.cellsFactor = Mathf.Max(0f, (float?)rules["energyCellsMultiplier"] ?? s.cellsFactor);
                s.failChance = Mathf.Clamp01((float?)rules["connectedFailurePerSegment"] ?? s.failChance);
                s.failMax = Mathf.Clamp01((float?)rules["connectedFailureMaximum"] ?? s.failMax);
                s.failNoRoute = Mathf.Clamp01((float?)rules["unconnectedFailureChance"] ?? s.failNoRoute);
                s.fixedUnconnectedFailure = (bool?)rules["fixedUnconnectedFailure"] ?? false;
                s.requireConnectedFailureDestination = (bool?)rules["requireConnectedFailureDestination"] ?? false;
                s.showFailureChance = (bool?)rules["showFailureChance"] ?? false;
                s.failHullDamage = Mathf.Clamp01((float?)rules["catastrophicHullDamage"] ?? 0f);
                s.failMinimumHull = Mathf.Clamp01((float?)rules["minimumHullRemaining"] ?? 0.1f);
                s.failEquipmentLossChance = Mathf.Clamp01((float?)rules["equipmentLossChance"] ?? 0f);
                s.failEquipmentIncludesDrive = (bool?)rules["equipmentLossIncludesDrive"] ?? true;
            }
            s.failMs = Mathf.Max(0f, (float?)o["failMs"] ?? s.failMs);
            s.failRumbleFromMs = Mathf.Max(0f, (float?)o["failRumbleFromMs"] ?? s.failRumbleFromMs);
            s.failTexture = (string)o["failTexture"];
            s.chargeVoice = (string)o["chargeVoice"];
            s.failVoice = (string)o["failVoice"];
            s.failVoiceChance = Mathf.Clamp01((float?)o["failVoiceChance"] ?? 1f);
            s.failVoiceMs = Mathf.Max(0f, (float?)o["failVoiceMs"] ?? 0f);
            s.failLine = (int?)o["failLine"] ?? -1;
            s.failSpeaker = Mathf.Max(0, (int?)o["failSpeaker"] ?? 0);
            s.failHandling = Mathf.Clamp((float?)o["failHandling"] ?? 1f, 0.01f, 1f);
            s.startDelayMs = Mathf.Max(0f, (float?)o["startDelayMs"] ?? 0f);
            s.failRumble = Mathf.Clamp((float?)o["failRumble"] ?? 1f, 0f, 2f);
            s.arrivalFx = (bool?)o["arrivalFx"] ?? false;
            s.failRadiusKm = Mathf.Clamp((float?)o["failRadiusKm"] ?? 20f, 4f, 100f);
            if (string.IsNullOrEmpty(s.data)) throw new ModJsonException($"{where}: jumpFx needs \"data\"");
            s.scale = (float?)o["scale"] ?? s.scale;
            s.glow = (float?)o["glow"] ?? s.glow;
            s.meetMs = (float?)o["meetMs"] ?? s.meetMs;
            s.meetDepth = (float?)o["meetDepth"] ?? s.meetDepth;
            var data = ModJson.Read(mod.Source, s.data) as JObject;
            if (data == null) throw new ModJsonException($"{where}: jumpFx data {s.data} not found");
            string only = (string)o["collection"];
            s.parts = new List<Part>();
            float last = 0f;
            foreach (var t in data["objects"] as JArray ?? new JArray())
            {
                if (!(t is JObject p)) continue;
                if (!string.IsNullOrEmpty(only) && (string)p["collection"] != only) continue;
                var part = new Part { name = (string)p["name"] ?? "part", billboard = (bool?)p["billboard"] ?? false };
                if (!(p["verts"] is JArray vs) || !(p["faces"] is JArray fs) || !(p["uvs"] is JArray uvs) ||
                    fs.Count == 0 || fs.Count != uvs.Count) throw new ModJsonException($"{where}: invalid mesh data");
                bool Point(JToken token, int size)
                {
                    if (!(token is JArray coordinates) || coordinates.Count != size) return false;
                    foreach (var n in coordinates)
                        if ((n.Type != JTokenType.Float && n.Type != JTokenType.Integer) || !float.IsFinite((float)(double)n)) return false;
                    return true;
                }
                var verts = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
                for (int f = 0; f < fs.Count; f++)
                {
                    if (!(fs[f] is JArray face) || face.Count < 3 || !(uvs[f] is JArray fu) || fu.Count != face.Count)
                        throw new ModJsonException($"{where}: invalid mesh face or UV count");
                    int start = verts.Count;
                    for (int k = 0; k < face.Count; k++)
                    {
                        if (face[k].Type != JTokenType.Integer || !int.TryParse(face[k].ToString(), out int index) ||
                            index < 0 || index >= vs.Count || !Point(vs[index], 3) || !Point(fu[k], 2))
                            throw new ModJsonException($"{where}: invalid vertex or UV");
                        var v = (JArray)vs[index];
                        verts.Add(new Vector3((float)v[0], (float)v[1], (float)v[2]));
                        uv.Add(new Vector2((float)fu[k][0], (float)fu[k][1]));
                    }
                    for (int k = 1; k + 1 < face.Count; k++)   // both sides (the effect is seen from anywhere)
                    {
                        tris.Add(start); tris.Add(start + k); tris.Add(start + k + 1);
                        tris.Add(start); tris.Add(start + k + 1); tris.Add(start + k);
                    }
                }
                part.verts = verts.ToArray(); part.uv = uv.ToArray(); part.tris = tris.ToArray();
                if (p["keys"] is JObject keys)
                    foreach (var kv in keys)
                    {
                        if (!(kv.Value is JArray list)) throw new ModJsonException($"{where}: invalid keyframes for {kv.Key}");
                        var tt = new float[list.Count]; var vv = new float[list.Count];
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (!(list[i] is JArray pair) || pair.Count < 2)
                                throw new ModJsonException($"{where}: invalid keyframe {i} for {kv.Key}");
                            tt[i] = (float)pair[0]; vv[i] = (float)pair[1]; last = Mathf.Max(last, tt[i]);
                        }
                        part.keys[kv.Key] = (tt, vv);
                    }
                if (p["base"] is JObject b && b.HasValues)
                {
                    part.hasBase = true;
                    if (b["parent_loc"] is JArray l) part.baseLoc = new Vector3((float)l[0], (float)l[1], (float)l[2]);
                    part.baseScale = (float?)b["parent_scale"] ?? 1f;
                    part.baseRotY = (float?)b["parent_rotY"] ?? 0f;
                }
                s.parts.Add(part);
            }
            if (s.parts.Count == 0) throw new ModJsonException($"{where}: jumpFx data {s.data} has no parts");
            s.lengthMs = Mathf.Max(last, (float?)data["length_ms"] ?? 0f);
            return s;
        }

        /// <summary>The effect's sound: "gof2:<field>" of StoryAssets (null = none named or not found: the Khador Drive's).</summary>
        public static AudioClip Sound(Spec s)
        {
            if (s == null || string.IsNullOrEmpty(s.sound) || !s.sound.StartsWith("gof2:")) return null;
            var assets = StoryAssets.Load();
            var f = assets != null ? typeof(StoryAssets).GetField(s.sound.Substring(5)) : null;
            if (f == null || f.FieldType != typeof(AudioClip)) { Warn(s.mod, $"{s.where}: jumpFx sound {s.sound} isn't a game sound"); return null; }
            return f.GetValue(assets) as AudioClip;
        }

        static void Warn(ModInfo mod, string message)
        {
            Debug.LogWarning($"Mod {mod?.Id}: {message}");
            if (mod != null && !mod.Warnings.Contains(message)) mod.Warnings.Add(message);
        }
    }
}
