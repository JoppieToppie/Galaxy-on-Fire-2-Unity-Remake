// MovieJson.cs
// Remake-only: a movie (Events.MovieTimeline) in the form the AI tools read and write (ModBuilderMcpMovie.cs, asked for
// 2026-12-02: "add full mcp support ... so llms can make full movies"; docs/notes/mod-builder-mcp.md "Movie mode"). The
// file's own JSON is Unity's: rotations as quaternions and an effect key's look as two lists of numbers by place,
// neither of which an assistant can write by hand. Here:
//   position / startPosition / turn   [x, y, z]
//   rotation / startRotation          [pitch, yaw, roll] in degrees (Unity's: yaw 0 looks along the game's -z, 90 along +x)
//   lookAt (written only, on a key)   [x, y, z] in orbit game coordinates: the key's rotation is made from it
//   an effect key's look              by name (MovieEffects.ValueNames / ModeNames: "exposure": 0.5, "look": "Noir");
//                                     a number left out is the look as it is now
// Friendly makes it, Read takes it back (also the file's own form, so a saved .gof2movie can be put as it is) and names
// the keys the game doesn't know (a misspelt one would be dropped without a word otherwise). Plain C#.

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Events;
using GoF2Remake.World;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.UI
{
    public static class MovieJson
    {
        static readonly string[] Vectors = { "position", "startPosition", "turn" }, Rotations = { "rotation", "startRotation" };

        public static JArray Vec(Vector3 v) => new JArray(Round(v.x, 2), Round(v.y, 2), Round(v.z, 2));

        /// <summary>[pitch, yaw, roll] in degrees, each -180..180.</summary>
        public static JArray Euler(Quaternion q)
        {
            var e = q.eulerAngles;
            return new JArray(Round(Mathf.DeltaAngle(0f, e.x), 3), Round(Mathf.DeltaAngle(0f, e.y), 3), Round(Mathf.DeltaAngle(0f, e.z), 3));
        }

        static double Round(float v, int digits) => Math.Round(v, digits) + 0.0;   // (+ 0.0: no "-0.0")

        /// <summary>The rotation that looks from one orbit game position at another; false: the same place.</summary>
        public static bool LookRotation(Vector3 gameFrom, Vector3 gameAt, out Quaternion rotation)
        {
            var dir = OrbitScale.ToUnity(gameAt) - OrbitScale.ToUnity(gameFrom);
            rotation = dir.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(dir, Vector3.up) : Quaternion.identity;
            return dir.sqrMagnitude > 1e-6f;
        }

        /// <summary>[x, y, z] (or {x, y, z}) as a vector; false: neither.</summary>
        public static bool Vector(JToken t, out Vector3 v)
        {
            v = default;
            if (t is JArray a && a.Count == 3 && a.All(Number)) { v = new Vector3((float)a[0], (float)a[1], (float)a[2]); return true; }
            if (t is JObject o && Number(o["x"]) && Number(o["y"]) && Number(o["z"])) { v = new Vector3((float)o["x"], (float)o["y"], (float)o["z"]); return true; }
            return false;
        }

        static bool Number(JToken t) => t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer);

        // ---- the game's form -> the tools' ---------------------------------------------------------------------------

        public static JObject Friendly(MovieTimeline movie)
        {
            var o = JObject.Parse(movie.ToJson());
            ToFriendly(o);
            return o;
        }

        static void ToFriendly(JToken t)
        {
            if (t is JArray list) { foreach (var e in list) ToFriendly(e); return; }
            if (!(t is JObject o)) return;
            foreach (var p in o.Properties().ToList())
            {
                if (Vectors.Contains(p.Name) && Vector(p.Value, out var v)) p.Value = Vec(v);
                else if (Rotations.Contains(p.Name) && p.Value is JObject q && Number(q["w"]))
                    p.Value = Euler(new Quaternion((float)q["x"], (float)q["y"], (float)q["z"], (float)q["w"]));
                else if (p.Value.Type == JTokenType.Float) p.Value = Round((float)p.Value, 4);   // (7.000000476837158: a float as a double)
                else ToFriendly(p.Value);
            }
            if (o["values"] is JArray values && o["modes"] is JArray modes)
            {
                // An effect key: its look by name.
                for (int i = 0; i < values.Count && i < MovieEffects.ValueNames.Length; i++) o[MovieEffects.ValueNames[i]] = Round((float)values[i], 3);
                for (int i = 0; i < modes.Count && i < MovieEffects.ModeNames.Length; i++)
                {
                    var names = MovieEffects.ModeChoices(i);
                    o[MovieEffects.ModeNames[i]] = names[Mathf.Clamp((int)modes[i], 0, names.Length - 1)];
                }
                o.Remove("values");
                o.Remove("modes");
            }
        }

        /// <summary>The look of the picture now, by name (what an effect key written without a number takes for it).</summary>
        public static JObject LookNow()
        {
            var key = new MovieEffectKey();
            MovieEffects.Capture(key);
            var o = new JObject { ["values"] = new JArray(key.values), ["modes"] = new JArray(key.modes) };
            ToFriendly(o);
            return o;
        }

        // ---- the tools' form -> the game's ---------------------------------------------------------------------------

        /// <summary>A movie from the tools' JSON (or the file's own); null and 'error': not one. 'ignored': the paths of
        /// the keys the game doesn't know.</summary>
        public static MovieTimeline Read(JObject friendly, out string error, List<string> ignored = null)
        {
            error = null;
            var o = (JObject)friendly.DeepClone();
            MovieTimeline m;
            try
            {
                ToRaw(o, "");
                m = MovieTimeline.FromJson(o.ToString(Formatting.None));
            }
            catch (ArgumentException e) { error = e.Message; return null; }
            catch (Exception e) { error = "Not a movie: " + e.Message; return null; }
            if (m == null) { error = "Not a movie."; return null; }
            if (ignored != null) Unknown(o, JObject.Parse(m.ToJson()), "", ignored);
            return m;
        }

        static void ToRaw(JToken t, string path)
        {
            if (t is JArray list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (path.EndsWith("effects") && list[i] is JObject fx) EffectToRaw(fx, $"{path}/{i}");
                    ToRaw(list[i], $"{path}/{i}");
                }
                return;
            }
            if (!(t is JObject o)) return;
            if (o["lookAt"] != null)
            {
                if (!Vector(o["lookAt"], out var at) || !Vector(o["position"], out var from))
                    throw new ArgumentException($"{path}: lookAt needs \"position\": [x, y, z] and \"lookAt\": [x, y, z].");
                if (o["attach"] is JValue av && av.ToString().Length > 0)
                    throw new ArgumentException($"{path}: a key attached to a ship has its place in that ship's frame, so lookAt can't aim it: give \"look\": \"<ship>\" instead.");
                if (!LookRotation(from, at, out var q)) throw new ArgumentException($"{path}: lookAt is the key's own position.");
                o["rotation"] = Quat(q);
                o.Remove("lookAt");
            }
            foreach (var p in o.Properties().ToList())
            {
                string at = path.Length > 0 ? path + "/" + p.Name : p.Name;
                if (Vectors.Contains(p.Name))
                {
                    if (!Vector(p.Value, out var v)) throw new ArgumentException($"{at}: [x, y, z] expected.");
                    p.Value = new JObject { ["x"] = v.x, ["y"] = v.y, ["z"] = v.z };
                }
                else if (Rotations.Contains(p.Name))
                {
                    if (p.Value is JArray a && a.Count == 3 && a.All(Number)) p.Value = Quat(Quaternion.Euler((float)a[0], (float)a[1], (float)a[2]));
                    else if (p.Value is JArray f && f.Count == 4 && f.All(Number)) p.Value = Quat(new Quaternion((float)f[0], (float)f[1], (float)f[2], (float)f[3]).normalized);
                    else if (!(p.Value is JObject r && Number(r["w"]))) throw new ArgumentException($"{at}: [pitch, yaw, roll] in degrees expected.");
                }
                else ToRaw(p.Value, at);
            }
            // (a pose key without a rotation: level, not Unity's all-zero quaternion)
            if (o["position"] != null && o["time"] != null && o["rotation"] == null) o["rotation"] = Quat(Quaternion.identity);
        }

        static JObject Quat(Quaternion q) => new JObject { ["x"] = q.x, ["y"] = q.y, ["z"] = q.z, ["w"] = q.w };

        static void EffectToRaw(JObject o, string path)
        {
            if (o["values"] != null && o["modes"] != null) return;   // the file's own form
            var now = new MovieEffectKey();
            MovieEffects.Capture(now);
            now.values[MovieEffects.ShakeIndex] = 0f;   // (the shake isn't part of a look: none unless the key says so)
            for (int i = 0; i < MovieEffects.ValueNames.Length; i++)
            {
                var v = o[MovieEffects.ValueNames[i]];
                if (v == null) continue;
                if (!Number(v)) throw new ArgumentException($"{path}/{MovieEffects.ValueNames[i]}: a number expected.");
                now.values[i] = (float)v;
                o.Remove(MovieEffects.ValueNames[i]);
            }
            for (int i = 0; i < MovieEffects.ModeNames.Length; i++)
            {
                var v = o[MovieEffects.ModeNames[i]];
                if (v == null) continue;
                var names = MovieEffects.ModeChoices(i);
                int n = v.Type == JTokenType.Integer ? (int)v : Array.FindIndex(names, s => string.Equals(s, v.ToString(), StringComparison.OrdinalIgnoreCase));
                if (n < 0 || n >= names.Length) throw new ArgumentException($"{path}/{MovieEffects.ModeNames[i]}: one of {string.Join(", ", names)}.");
                now.modes[i] = n;
                o.Remove(MovieEffects.ModeNames[i]);
            }
            o["values"] = new JArray(now.values);
            o["modes"] = new JArray(now.modes);
        }

        /// <summary>The keys of 'given' that the game's own JSON of the movie made from it doesn't have.</summary>
        static void Unknown(JToken given, JToken kept, string path, List<string> ignored)
        {
            if (given is JObject g && kept is JObject k)
            {
                foreach (var p in g.Properties())
                {
                    string at = path.Length > 0 ? path + "/" + p.Name : p.Name;
                    if (k[p.Name] == null) ignored.Add(at); else Unknown(p.Value, k[p.Name], at, ignored);
                }
            }
            // (the lists are sorted by time when read: by place only while they are as long)
            else if (given is JArray ga && kept is JArray ka && ga.Count == ka.Count && ga.Count > 0 && ga[0] is JObject)
                for (int i = 0; i < ga.Count; i++) Unknown(ga[i], ka[i], $"{path}/{i}", ignored);
        }
    }
}
