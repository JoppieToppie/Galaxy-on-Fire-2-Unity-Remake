// MovieTimeline.cs
// Remake-only: Movie mode's timeline (UI.MovieMode edits it in flight), players' request 2026-11-28 ("many people want to
// make movies of the game ... a timeline where you can move / spawn / call anything based on time"). A take is two
// things on one clock:
//   cues         any event command line (spawn, npc, camera, fade, letterbox, title, dialog, radio, sound, music, kill,
//                tp, ...: CLAUDE.md "Events" in docs/notes/event-graphs.md) at a time in seconds; Script() writes them as
//                the event runner's line form (sorted, a "wait" between), so a take is a global event run
//                (EventRunner.StartText) and every command the graphs have is a cue
//   camera keys  the camera's pose (orbit game coordinates, Unity world rotation with its roll, field of view) at a
//                time; between two keys a Catmull-Rom path, the rotation slerped; a key marked "cut" jumps there at its
//                time instead (the camera holds the key before it until then). The path is a cubic through the keys by
//                their times (unevenly timed keys neither stall nor overshoot the way a uniform spline's do, the
//                complaint about other games' path tools), the rotation and the field of view on the same curve; an
//                "ease" key is a stop (the camera slows into it and out of it); a key with a "look" ship keeps that
//                ship in the middle of the picture; a key with a focus pulls the depth of field's focus; a key
//                attached to a ship ("player", a spawn's name) moves with it: the first test movie's ship had flown
//                out of every shot by the time the take reached it, a key in the world only suits what stands still
//   object tracks a lane per object (Unity's Timeline and Unreal's Sequencer have a track per bound object; asked for
//                2026-12-02): "player", a ship's name (a spawn's "named"), any object's; its keys are camera keys (a
//                pose, cut, ease, attach, look) and the take moves the object along the same path through them. From
//                its first key to its last the track has the object; outside them it flies itself (one key: it stays
//                there from that time on). A track with a "spawn" makes its ship at its first key and, with "leaves",
//                takes it away after its last: a scene's ships needn't all be there from the start
//   the end      'length': two seconds after the last marker, until the end is set by hand (endSet); the editor's lanes
//                aren't bound to it (asked for 2026-12-02: no set length, move around the timeline freely)
//   speed keys   the world's speed from a time on (slow motion 0.05 .. 4), reached over the key's ramp seconds; the
//                timeline's own clock is the clip's (real time), so cues and camera keys stay where they were put
//   effect keys  the picture's look at a time (the photo tools' effects, UI.MovieEffects): before the first key and
//                after the last the look is that key's; between two the numbers blend and the modes are the earlier
//                key's, or with the later key's 'blend' off all of it holds and switches at that key
//   tweens       how a speed, effect or rotation key's number is reached from the one before (asked for 2026-12-02:
//                "add tweens so transitions are smooth"): smooth (the default, also for the files of before), linear,
//                ease in, ease out (Ease). The camera's and the objects' paths have their own curve and "ease" stops
//   sub-tracks   an object track's own lanes (asked for the same day: "subtracks where properties of that object can
//                be edited over time, like speed, rotation, events"): its path (the pose keys), 'speeds', its pace
//                along that path (1 = as keyed; slower and it is at its last key later than that key's time, 0 and
//                it stands), 'turns', a turn in degrees on top of the path's rotation (a bank, a barrel roll: the
//                numbers blend, so 0 to 360 is a full turn), and its events, which are the cues that name it
// Saved as JSON (<data>/Movies/<name>.gof2movie). Plain C#.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace GoF2Remake.Events
{
    [Serializable]
    public sealed class MovieCue
    {
        public float time;
        public string command = "";
    }

    [Serializable]
    public sealed class MovieCameraKey
    {
        public float time;
        public Vector3 position;                       // orbit game coordinates (World.OrbitScale.ToGame)
        public Quaternion rotation = Quaternion.identity;
        public float fov = 60f;
        public bool cut;                               // a hard cut to this key at its time
        public bool ease;                              // a stop: no speed through this key
        public string look = "";                       // "player" or a ship's name: the camera looks at it, not along 'rotation'
        public string attach = "";                     // "player" or a ship's name: the key moves with that ship; 'position' is
                                                       // then metres in the ship's frame and 'rotation' is relative to it
        public bool hasFocus;                          // 'focus' is this key's (UI.PhotoSettings.Focus, 0..1): a focus pull
        public float focus;
    }

    [Serializable]
    public sealed class MovieSpeedKey
    {
        public float time;
        public float speed = 0.25f;                    // the world's speed from here on (1 = normal)
        public float ramp = 0.5f;                      // seconds to get there (0: at once)
        public int tween;                              // how (MovieTimeline.Ease)
    }

    /// <summary>A turn on top of an object's path rotation, in degrees: x the nose up, y to the right, z a roll to the right.</summary>
    [Serializable]
    public sealed class MovieTurnKey
    {
        public float time;
        public Vector3 turn;
        public int tween;                              // how it is reached from the key before
    }

    /// <summary>An object's own track: it is moved along the path through the keys.</summary>
    [Serializable]
    public sealed class MovieObjectTrack
    {
        public string target = "player";               // "player", a ship's name (a spawn's "named"), an object's
        public string spawn = "";                      // the track makes its ship: the /spawn command's words for it
                                                       // ("12 neutral": ship, race, side...); empty: it is there already
        public bool leaves = true;                     // a spawned ship is gone after the last key (else it flies on)
        public List<MovieCameraKey> keys = new List<MovieCameraKey>();   // (their fov and focus aren't used)
        public List<MovieSpeedKey> speeds = new List<MovieSpeedKey>();   // its pace along the path (PathTime)
        public List<MovieTurnKey> turns = new List<MovieTurnKey>();      // a turn on top of the path's (TurnAt)
        public bool open;                              // the editor shows its sub-tracks
    }

    [Serializable]
    public sealed class MovieEffectKey
    {
        public float time;
        public bool blend = true;                      // off: the look before holds until here, then switches
        public float[] values = new float[0];          // UI.MovieEffects' numbers and modes, in its order
        public int[] modes = new int[0];
        public int tween;                              // how the numbers blend in (MovieTimeline.Ease)
    }

    public enum MovieTrack { Camera, Speed, Effects, Scene, Ships, Text, Sound, Other }

    [Serializable]
    public sealed class MovieTimeline
    {
        public const string Extension = "gof2movie";
        public const float MinLength = 1f, MaxLength = 1800f;
        public const float MinSpeed = 0.05f, MaxSpeed = 4f, MaxRamp = 30f;
        public const float Tail = 2f;                  // s after the last marker to the end, while the end follows them
        public const int Smooth = 0, Linear = 1, EaseIn = 2, EaseOut = 3, TweenCount = 4;   // a key's 'tween'

        public int version = 2;                        // 2: endSet (a version 1 movie's length was typed: it is kept)
        public string name = "movie";
        public float length = Tail;                    // the end: a take stops there
        public bool endSet;                            // the end was put by hand; else it follows the last marker (FitLength)
        public int station = -1;                       // where it was made (its coordinates are that orbit's)
        public bool hasStart;                          // the player's ship is put here before each take
        public Vector3 startPosition;
        public Quaternion startRotation = Quaternion.identity;
        public List<MovieCue> cues = new List<MovieCue>();
        public List<MovieCameraKey> keys = new List<MovieCameraKey>();
        public List<MovieSpeedKey> speeds = new List<MovieSpeedKey>();
        public List<MovieEffectKey> effects = new List<MovieEffectKey>();
        public List<MovieObjectTrack> tracks = new List<MovieObjectTrack>();
        public bool cameraOpen = true;                 // the editor shows the camera's sub-tracks (its path, the time scale)

        /// <summary>The cue's lane by its command word (the timeline's rows).</summary>
        public static MovieTrack TrackOf(string command)
        {
            string w = Word(command);
            switch (w)
            {
                case "camera": case "cutscene": case "fade": case "letterbox": return MovieTrack.Scene;
                case "spawn": case "npc": case "kill": case "heal": case "provoke": case "tp": case "ship": case "lend":
                case "wormhole": case "pickup": return MovieTrack.Ships;
                case "title": case "dialog": case "radio": case "timer": return MovieTrack.Text;
                case "sound": case "music": return MovieTrack.Sound;
                default: return MovieTrack.Other;
            }
        }

        static string Word(string command)
        {
            string c = Clean(command);
            int sp = c.IndexOf(' ');
            return (sp < 0 ? c : c.Substring(0, sp)).ToLowerInvariant();
        }

        /// <summary>One line, no leading "/" (the chat's form is accepted).</summary>
        public static string Clean(string command)
        {
            string c = (command ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            return c.StartsWith("/") ? c.Substring(1).TrimStart() : c;
        }

        /// <summary>In time order; cues at the same time keep the order they were added in (OrderBy is stable, List.Sort isn't).</summary>
        public void Sort()
        {
            cues = System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderBy(cues, c => c.time));
            keys = System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderBy(keys, k => k.time));
            speeds = System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderBy(speeds, k => k.time));
            effects = System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderBy(effects, k => k.time));
            foreach (var t in tracks)
            {
                t.keys = System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderBy(t.keys, k => k.time));
                t.speeds = System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderBy(t.speeds, k => k.time));
                t.turns = System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderBy(t.turns, k => k.time));
            }
        }

        /// <summary>Every marker put on the nearest multiple of 'step' seconds (the editor's frame, when the frame rate
        /// changes: the keys stay on frames).</summary>
        public void SnapTimes(float step)
        {
            if (step <= 0f) return;
            float On(float t) => Mathf.Round(t / step) * step;
            foreach (var c in cues) c.time = On(c.time);
            foreach (var k in keys) k.time = On(k.time);
            foreach (var k in speeds) k.time = On(k.time);
            foreach (var k in effects) k.time = On(k.time);
            foreach (var t in tracks)
            {
                foreach (var k in t.keys) k.time = On(k.time);
                foreach (var k in t.speeds) k.time = On(k.time);
                foreach (var k in t.turns) k.time = On(k.time);
            }
            Sort();
        }

        /// <summary>The last marker's time (cues, camera, speed and object keys).</summary>
        public float LastTime()
        {
            float last = 0f;
            foreach (var c in cues) last = Mathf.Max(last, c.time);
            foreach (var k in keys) last = Mathf.Max(last, k.time);
            foreach (var k in speeds) last = Mathf.Max(last, k.time);
            foreach (var k in effects) last = Mathf.Max(last, k.time);
            foreach (var t in tracks)
            {
                foreach (var k in t.keys) last = Mathf.Max(last, k.time);
                foreach (var k in t.speeds) last = Mathf.Max(last, k.time);
                foreach (var k in t.turns) last = Mathf.Max(last, k.time);
            }
            return last;
        }

        /// <summary>The end after a change: Tail seconds past the last marker; one set by hand stays, pushed on by a
        /// marker beyond it.</summary>
        public void FitLength()
        {
            float last = LastTime();
            length = Mathf.Clamp(endSet ? Mathf.Max(length, last) : last + Tail, MinLength, MaxLength);
        }

        /// <summary>A spawning track's ship is in the scene at 't': from its first key, with "leaves" until its last (a
        /// track of one key keeps it).</summary>
        public static bool Wanted(MovieObjectTrack track, float t)
        {
            var k = track.keys;
            return k.Count > 0 && t >= k[0].time - 1e-4f && (!track.leaves || k.Count < 2 || PathTime(track, t) <= k[k.Count - 1].time + 1e-4f);
        }

        /// <summary>The take as the event runner's line form: the cues in time order with a wait before each, then a wait to
        /// the end. autostop off: the take's ships out of sight mustn't end it.</summary>
        public string Script()
        {
            var ordered = new List<(float t, int i, string c)>();
            for (int i = 0; i < cues.Count; i++)
            {
                string c = Clean(cues[i].command);
                if (c.Length > 0) ordered.Add((Mathf.Max(0f, cues[i].time), i, c));
            }
            ordered.Sort((a, b) => a.t != b.t ? a.t.CompareTo(b.t) : a.i.CompareTo(b.i));   // ties: the list's order
            var sb = new StringBuilder("set autostop = 0\n");
            float now = 0f;
            foreach (var (t, _, c) in ordered)
            {
                if (t > now + 0.0005f) sb.Append("wait ").Append(Seconds(t - now)).Append('\n');
                now = Mathf.Max(now, t);
                sb.Append(c).Append('\n');
            }
            if (length > now + 0.0005f) sb.Append("wait ").Append(Seconds(length - now)).Append('\n');
            return sb.ToString();
        }

        static string Seconds(float s) => s.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>The camera at 't' from the keys (false: no keys): its place in orbit game coordinates, its Unity
        /// rotation, its field of view. Before the first key its pose, after the last the last's. 'where': a ship's pose
        /// now in Unity space ("player", a ship's name; null: not there) for the keys attached to one or looking at
        /// one; without it the keys' own numbers.</summary>
        public bool CameraAt(float t, out Vector3 position, out Quaternion rotation, out float fov, Func<string, Pose?> where = null)
            => CameraAt(t, out position, out rotation, out fov, out _, where);

        /// <summary>... and the focus (UI.PhotoSettings.Focus; below 0: the keys there set none).</summary>
        public bool CameraAt(float t, out Vector3 position, out Quaternion rotation, out float fov, out float focus, Func<string, Pose?> where = null)
            => PathAt(keys, t, out position, out rotation, out fov, out focus, where);

        /// <summary>An object track's object at 't' (orbit game coordinates, Unity rotation). False: the track doesn't have
        /// it then (before its first key or after its last; a track of one key keeps it there from that key on), or a
        /// ship one of the keys is attached to isn't there.</summary>
        public static bool ObjectAt(MovieObjectTrack track, float t, out Vector3 position, out Quaternion rotation, Func<string, Pose?> where = null)
        {
            position = Vector3.zero; rotation = Quaternion.identity;
            var k = track.keys;
            if (k.Count == 0 || t < k[0].time - 1e-4f) return false;
            float at = PathTime(track, t);
            if ((k.Count > 1 && at > k[k.Count - 1].time + 1e-4f) || !PathAt(k, at, out position, out rotation, out _, out _, where)) return false;
            if (track.turns.Count > 0) { var e = TurnAt(track, t); rotation *= Quaternion.Euler(-e.x, e.y, -e.z); }
            return true;
        }

        /// <summary>Where on its path (the keys' time) an object is at 't': 't' itself without speed keys of its own, else
        /// its pace summed from its first key on.</summary>
        public static float PathTime(MovieObjectTrack track, float t)
        {
            var k = track.keys;
            if (track.speeds.Count == 0 || k.Count == 0 || t <= k[0].time) return t;
            const double Step = 0.02;
            double start = k[0].time, at = start;
            double duration = Math.Min(MaxLength, (double)t - start);
            int steps = (int)Math.Ceiling(duration / Step);
            for (int i = 0; i < steps; i++)
            {
                double d = Math.Min(Step, duration - i * Step);
                at += SpeedAt(track.speeds, (float)(start + i * Step + d * 0.5), 0f) * d;
            }
            return (float)at;
        }

        /// <summary>An object's turn on top of its path's rotation at 't' (degrees: nose up, to the right, roll to the
        /// right): the first key's before it, the last's after it, between two the later key's tween.</summary>
        public static Vector3 TurnAt(MovieObjectTrack track, float t)
        {
            var k = track.turns;
            if (k.Count == 0) return Vector3.zero;
            int next = k.FindIndex(x => x.time > t);
            var a = k[next < 0 ? k.Count - 1 : Mathf.Max(0, next - 1)];
            return next > 0 ? Vector3.LerpUnclamped(a.turn, k[next].turn, Ease(k[next].tween, Mathf.InverseLerp(a.time, k[next].time, t))) : a.turn;
        }

        /// <summary>A key's tween: how far along (0..1) a change is at 'u' of its time.</summary>
        public static float Ease(int tween, float u)
        {
            u = Mathf.Clamp01(u);
            switch (tween)
            {
                case Linear: return u;
                case EaseIn: return u * u;
                case EaseOut: return u * (2f - u);
                default: return u * u * (3f - 2f * u);
            }
        }

        /// <summary>The pose at 't' on the path through 'keys' (the camera's, an object track's). False: no keys, or a
        /// ship the keys there are attached to isn't known.</summary>
        public static bool PathAt(List<MovieCameraKey> keys, float t, out Vector3 position, out Quaternion rotation, out float fov, out float focus, Func<string, Pose?> where = null)
        {
            position = Vector3.zero; rotation = Quaternion.identity; fov = 60f; focus = -1f;
            int n = keys.Count;
            if (n == 0) return false;
            int i = 0;
            while (i < n - 2 && t >= keys[i + 1].time) i++;
            var a = keys[i]; var b = keys[Mathf.Min(i + 1, n - 1)];
            float u = 0f;
            if (n == 1 || t <= keys[0].time) b = a = keys[0];
            else if (t >= keys[n - 1].time) a = b = keys[n - 1];
            else if (b.cut || b.time - a.time < 1e-4f) b = a;
            else u = (t - a.time) / (b.time - a.time);
            if (!KeyPose(a, where, out var pa, out var ra)) return false;
            if (a == b)
            {
                position = pa; rotation = ra; fov = a.fov;
                if (a.hasFocus) focus = a.focus;
            }
            else
            {
                // The neighbours across a cut aren't part of this path: the end key stands in for them.
                var before = i > 0 && !a.cut ? keys[i - 1] : null;
                var after = i + 2 < n && !keys[i + 2].cut ? keys[i + 2] : null;
                if (!KeyPose(b, where, out var pb, out var rb)) return false;
                Vector3 p0 = pa, p3 = pb;
                Quaternion r0 = ra, r3 = rb;
                if (before != null && !KeyPose(before, where, out p0, out r0)) { p0 = pa; r0 = ra; before = null; }
                if (after != null && !KeyPose(after, where, out p3, out r3)) { p3 = pb; r3 = rb; after = null; }
                position = Curve(p0, pa, pb, p3, before, a, b, after, u);
                // The rotation on the same curve, by its four numbers (each neighbour on the near side of the one
                // before: q and -q are one rotation), made a rotation again.
                Vector4 qa = Q(ra), qb = Near(Q(rb), qa);
                var q = Curve(Near(Q(r0), qa), qa, qb, Near(Q(r3), qb), before, a, b, after, u);
                rotation = q.sqrMagnitude > 1e-8f ? new Quaternion(q.x, q.y, q.z, q.w).normalized : Quaternion.Slerp(ra, rb, u);
                // (kept between the two keys' own: a zoom never swings past where it was set)
                fov = Mathf.Clamp(Curve(new Vector4(before != null ? before.fov : 0f, 0f), new Vector4(a.fov, 0f), new Vector4(b.fov, 0f),
                                        new Vector4(after != null ? after.fov : 0f, 0f), before, a, b, after, u).x, Mathf.Min(a.fov, b.fov), Mathf.Max(a.fov, b.fov));
                if (a.hasFocus && b.hasFocus) focus = Mathf.Lerp(a.focus, b.focus, Mathf.SmoothStep(0f, 1f, u));
                else if (a.hasFocus) focus = a.focus;
            }
            if (where != null && (a.look.Length > 0 || b.look.Length > 0))
            {
                var eye = World.OrbitScale.ToUnity(position);
                rotation = Quaternion.Slerp(Looking(a, eye, rotation, where), Looking(b, eye, rotation, where), Mathf.SmoothStep(0f, 1f, u));
            }
            return true;
        }

        /// <summary>A key's pose now: its own (orbit game coordinates, Unity rotation), or for a key attached to a ship
        /// its place and rotation in that ship's frame ('position' in metres there) carried to where the ship is. False:
        /// attached, and the ship isn't known (the key's numbers as they are).</summary>
        public static bool KeyPose(MovieCameraKey k, Func<string, Pose?> where, out Vector3 gamePosition, out Quaternion rotation)
        {
            gamePosition = k.position; rotation = k.rotation;
            if (string.IsNullOrEmpty(k.attach)) return true;
            var ship = where?.Invoke(k.attach);
            if (!ship.HasValue) return false;
            gamePosition = World.OrbitScale.ToGame(ship.Value.position + ship.Value.rotation * k.position);
            rotation = ship.Value.rotation * k.rotation;
            return true;
        }

        /// <summary>Attaches a key to a ship (or frees it, 'ship' null) so that its view now stays what it is.</summary>
        public static void Attach(MovieCameraKey k, string name, Pose? ship, Func<string, Pose?> where)
        {
            if (!KeyPose(k, where, out var game, out var rotation)) return;
            k.attach = ship.HasValue ? name : "";
            if (!ship.HasValue) { k.position = game; k.rotation = rotation; return; }
            var inverse = Quaternion.Inverse(ship.Value.rotation);
            k.position = inverse * (World.OrbitScale.ToUnity(game) - ship.Value.position);
            k.rotation = inverse * rotation;
        }

        static Vector4 Q(Quaternion q) => new Vector4(q.x, q.y, q.z, q.w);
        static Vector4 Near(Vector4 q, Vector4 to) => Vector4.Dot(q, to) < 0f ? -q : q;

        /// <summary>The key's view from 'eye': at its look target when it has one that is there, else 'otherwise'.</summary>
        static Quaternion Looking(MovieCameraKey k, Vector3 eye, Quaternion otherwise, Func<string, Pose?> where)
        {
            if (k.look.Length == 0) return otherwise;
            var at = where(k.look);
            return at.HasValue && (at.Value.position - eye).sqrMagnitude > 1e-4f ? Quaternion.LookRotation(at.Value.position - eye, Vector3.up) : otherwise;
        }

        /// <summary>The cubic from p1 (u 0) to p2 (u 1) whose speed through a key is its neighbours' difference over their
        /// time apart (a Catmull-Rom spline by the keys' times: evenly timed keys give the uniform one); at a path's end
        /// (k0 / k3 null) half the segment's own speed, so the path eases out of it; at an "ease" key none.</summary>
        static Vector4 Curve(Vector4 p0, Vector4 p1, Vector4 p2, Vector4 p3, MovieCameraKey k0, MovieCameraKey k1, MovieCameraKey k2, MovieCameraKey k3, float u)
        {
            float h = k2.time - k1.time;
            Vector4 own = (p2 - p1) * 0.5f;
            Vector4 m1 = k1.ease ? Vector4.zero : k0 != null ? (p2 - p0) * (h / Mathf.Max(1e-4f, k2.time - k0.time)) : own;
            Vector4 m2 = k2.ease ? Vector4.zero : k3 != null ? (p3 - p1) * (h / Mathf.Max(1e-4f, k3.time - k1.time)) : own;
            float u2 = u * u, u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * p1 + (u3 - 2f * u2 + u) * m1 + (-2f * u3 + 3f * u2) * p2 + (u3 - u2) * m2;
        }

        /// <summary>The world's speed at 't': 1 until the first speed key, then each key's speed, reached over its ramp.</summary>
        public float SpeedAt(float t) => SpeedAt(speeds, t, MinSpeed);

        /// <summary>... of any list of speed keys (an object track's pace: 'min' 0, it can stand).</summary>
        public static float SpeedAt(List<MovieSpeedKey> speeds, float t, float min)
        {
            float s = 1f;
            for (int i = 0; i < speeds.Count && speeds[i].time <= t; i++)
            {
                var k = speeds[i];
                float until = i + 1 < speeds.Count && speeds[i + 1].time <= t ? speeds[i + 1].time : t;   // the next key starts from what was reached
                float target = Mathf.Clamp(k.speed, min, MaxSpeed);
                s = k.ramp > 1e-3f ? Mathf.Lerp(s, target, Ease(k.tween, (until - k.time) / k.ramp)) : target;
            }
            return s;
        }

        /// <summary>The look at 't' into 'values' and 'modes' (what the keys don't hold stays as it is); false: no effect
        /// keys. Before the first key its look and after the last its look; between two keys the numbers blend and the
        /// modes are the earlier key's; a later key with 'blend' off: all of the earlier key until it.</summary>
        public bool EffectAt(float t, float[] values, int[] modes)
        {
            if (effects.Count == 0) return false;
            int next = effects.FindIndex(k => k.time > t);
            var a = effects[next < 0 ? effects.Count - 1 : Mathf.Max(0, next - 1)];
            var b = next > 0 && effects[next].blend ? effects[next] : null;
            float u = b == null ? 0f : Ease(b.tween, Mathf.InverseLerp(a.time, b.time, t));
            for (int i = 0; i < values.Length && i < a.values.Length; i++)
                values[i] = b != null && i < b.values.Length ? Mathf.Lerp(a.values[i], b.values[i], u) : a.values[i];
            for (int i = 0; i < modes.Length && i < a.modes.Length; i++) modes[i] = a.modes[i];
            return true;
        }

        // ---- files --------------------------------------------------------------------------------------------

        public static string Folder => Path.Combine(GamePaths.Data, "Movies");

        /// <summary>A file name from 'name': letters, digits, - and _ (others become _), "movie" when nothing is left.</summary>
        public static string SafeName(string name)
        {
            var sb = new StringBuilder();
            foreach (char ch in (name ?? "").Trim()) sb.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '_');
            string s = sb.ToString().Trim('_');
            return s.Length == 0 ? "movie" : s.Length > 64 ? s.Substring(0, 64) : s;
        }

        /// <summary>Writes it to the Movies folder; returns the path.</summary>
        public string Save()
        {
            name = SafeName(name);
            length = Mathf.Clamp(length, MinLength, MaxLength);
            Sort();
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, name + "." + Extension);
            File.WriteAllText(path, ToJson());
            return path;
        }

        /// <summary>A saved movie by name (null: none, or not readable).</summary>
        public static MovieTimeline Load(string name)
        {
            string path = Path.Combine(Folder, SafeName(name) + "." + Extension);
            if (!File.Exists(path)) return null;
            try
            {
                return FromJson(File.ReadAllText(path));
            }
            catch (Exception e) { Debug.LogWarning($"Movie {name}: {e.Message}"); return null; }
        }

        /// <summary>A movie from its JSON (a file, Movie mode's undo steps), whatever version wrote it; null: not one.</summary>
        public static MovieTimeline FromJson(string json)
        {
            var m = JsonUtility.FromJson<MovieTimeline>(json);
            if (m == null) return null;
            m.cues ??= new List<MovieCue>();
            m.keys ??= new List<MovieCameraKey>();
            m.speeds ??= new List<MovieSpeedKey>();
            m.effects ??= new List<MovieEffectKey>();
            foreach (var k in m.effects) { k.values ??= new float[0]; k.modes ??= new int[0]; }
            foreach (var c in m.cues) c.command ??= "";
            m.tracks ??= new List<MovieObjectTrack>();
            foreach (var t in m.tracks) { t.target ??= ""; t.spawn ??= ""; t.keys ??= new List<MovieCameraKey>(); t.speeds ??= new List<MovieSpeedKey>(); t.turns ??= new List<MovieTurnKey>(); }
            if (m.version < 2) { m.endSet = true; m.version = 2; }
            foreach (var k in m.keys) { k.look ??= ""; k.attach ??= ""; }
            float TimeOf(float time) => float.IsFinite(time) ? Mathf.Clamp(time, 0f, MaxLength) : 0f;
            foreach (var t in m.tracks)
            {
                foreach (var k in t.keys) { k.time = TimeOf(k.time); k.look ??= ""; k.attach ??= ""; }
                foreach (var k in t.speeds) k.time = TimeOf(k.time);
                foreach (var k in t.turns) k.time = TimeOf(k.time);
            }
            foreach (var k in m.speeds) { k.speed = Mathf.Clamp(k.speed, MinSpeed, MaxSpeed); k.ramp = Mathf.Clamp(k.ramp, 0f, MaxRamp); }
            m.length = Mathf.Clamp(m.length, MinLength, MaxLength);
            m.Sort();
            return m;
        }

        public string ToJson() => JsonUtility.ToJson(this, true);

        /// <summary>The saved movies' names, newest first.</summary>
        public static List<string> List()
        {
            var list = new List<string>();
            if (!Directory.Exists(Folder)) return list;
            var files = new List<FileInfo>(new DirectoryInfo(Folder).GetFiles("*." + Extension));
            files.Sort((a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
            foreach (var f in files) list.Add(Path.GetFileNameWithoutExtension(f.Name));
            return list;
        }
    }
}
