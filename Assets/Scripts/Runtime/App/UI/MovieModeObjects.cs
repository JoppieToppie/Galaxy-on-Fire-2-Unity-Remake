// MovieModeObjects.cs
// Movie mode's object tracks (MovieMode.cs has the fields and the frame), asked for 2026-12-02: "like the timeline in
// Unity / Unreal, so you can control any object". A lane per object (Events.MovieObjectTrack: "player", a ship's name,
// any scene object's), under the cue lanes:
//   keys     the object's pose at a time, the camera's key type (cut, ease, "moves with", "looks at" all work). Placed
//            with the camera: the object goes a few lengths ahead of it, facing the way it looks (O; the view from
//            behind the ship is the one a flight path is judged from), or where the object is now (Shift+O: after
//            a take the player flew, a "tp" cue's Test)
//   driving  from a track's first key to its last the object is on the path (set after its own flying each frame:
//            the ships move by their transforms, ShipController / NpcShip); outside them it flies itself. With the
//            world standing the objects are where the playhead has them, so scrubbing shows the scene at that time
//   spawning a track with a "spawn" makes its ship when the time reaches its first key and, with "leaves", takes it
//            away after its last (asked for the same day: a scene's ships needn't all be there from the start). The
//            same while scrubbing: the scene shows the ships that are in it at the playhead. A new track is such a
//            ship (the player's own type, neutral: an actor, not a fighter); unticked, the name is an object that is
//            already there ("player", a cue's spawn, a scene object)
//   sub-tracks  (asked for 2026-12-02: "collapsable subtracks where properties of that object can be edited over time,
//            like speed, rotation, events", and "the main track should only show all keys of the subtracks read only, the
//            subtracks actually edit all values, like Unity / Unreal timeline") an object's own row is a summary: every
//            marker of its sub-tracks, dimmed, not picked. The arrow at its name unfolds the lanes that are edited:
//            Path (the pose keys), and once they have a key Speed (its pace along the path), Rotation (a turn on top
//            of the path's: MovieTimeline.PathTime / TurnAt) and Events (the cues naming the ship: its spawn, its
//            orders). The track's inspector adds a key or an event to them
// Not here: keyed properties other than those (the cues do them: cloak, orders, kill...), a gizmo to drag an object.

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public sealed partial class MovieMode
    {
        readonly Dictionary<string, Transform> spawnedByTrack = new(StringComparer.OrdinalIgnoreCase);
        static readonly Color ObjectPathColor = new Color(0.24f, 0.78f, 1f, 0.9f);

        /// <summary>The track a key belongs to; null: the camera's (or none).</summary>
        MovieObjectTrack TrackOf(MovieCameraKey key) => movie.tracks.Find(t => t.keys.Contains(key));

        /// <summary>The track a key of any sub-track belongs to; below 0: none (the camera's, the world's speed, a cue).</summary>
        int TrackIndexOf(object item) => movie.tracks.FindIndex(t =>
            item is MovieCameraKey k ? t.keys.Contains(k) : item is MovieSpeedKey s ? t.speeds.Contains(s) : item is MovieTurnKey r && t.turns.Contains(r));

        /// <summary>The list a speed key is in: its object's, else the world's.</summary>
        List<MovieSpeedKey> SpeedsOf(MovieSpeedKey key) => movie.tracks.Find(t => t.speeds.Contains(key))?.speeds ?? movie.speeds;

        /// <summary>The tracks' objects at 't': a spawning track's ship made or taken away (MovieTimeline.Wanted), each
        /// object on its path while its track has it (ObjectAt).</summary>
        void DriveObjects(float t)
        {
            foreach (var track in movie.tracks)
            {
                bool spawns = track.spawn.Length > 0 && track.target.Length > 0;
                if (spawns && !MovieTimeline.Wanted(track, t)) { if (trackSpawned.Contains(track.target)) RemoveSpawn(track.target); continue; }
                var at = Find(track.target);
                if (at == null && spawns) at = Spawn(track, t);
                if (at != null && MovieTimeline.ObjectAt(track, t, out var p, out var r, Where)) at.SetPositionAndRotation(OrbitScale.ToUnity(p), r);
            }
            // A ship whose track is gone or renamed (deleted, an undo).
            if (trackSpawned.Count > 0 && trackSpawned.RemoveWhere(n => !movie.tracks.Exists(k => k.spawn.Length > 0 && string.Equals(k.target, n, StringComparison.OrdinalIgnoreCase)) && Unspawn(n)) > 0)
                lookTargets.Clear();
        }

        /// <summary>The track's ship made where its path is at 't' (the /spawn command, as a cue would). In a take once: a
        /// ship shot down stays down. Null: not (yet) there.</summary>
        Transform Spawn(MovieObjectTrack track, float t)
        {
            if (Playing && trackSpawned.Contains(track.target)) return null;
            if (spawnTried.TryGetValue(track.target, out int tried) && Time.frameCount - tried < 60) return null;
            spawnTried[track.target] = Time.frameCount;
            if (!MovieTimeline.PathAt(track.keys, t, out var p, out _, out _, out _, Where)) return null;
            lookTargets.Remove(track.target);
            var existing = Find(track.target);
            if (existing != null) return existing;
            string said = GoF2Remake.Multiplayer.NetCommands.RunOnServer("spawn",
                $"@a {track.spawn} named {track.target} at {Mathf.RoundToInt(p.x)} {Mathf.RoundToInt(p.y)} {Mathf.RoundToInt(p.z)}", null);
            trackSpawned.Add(track.target);
            lookTargets.Remove(track.target);
            var at = Find(track.target);
            if (at != null) spawnedByTrack[track.target] = at;
            if (at == null && !Playing && !string.IsNullOrEmpty(said)) Say(said);
            return at;
        }

        /// <summary>A track's ship taken out of the scene: gone at once (NpcShip.Vanish: no explosion, no wreck).</summary>
        bool Unspawn(string name)
        {
            spawnedByTrack.TryGetValue(name, out var at);
            spawnedByTrack.Remove(name);
            if (at != null)
            {
                var ship = at.GetComponentInParent<NpcShip>();
                if (ship != null) ship.Vanish(); else UnityEngine.Object.Destroy(at.gameObject);
            }
            spawnTried.Remove(name);
            return true;
        }

        void RemoveSpawn(string name)
        {
            Unspawn(name);
            trackSpawned.Remove(name);
            lookTargets.Remove(name);
        }

        void RemoveTrackSpawns()
        {
            foreach (var n in new List<string>(trackSpawned)) RemoveSpawn(n);
        }

        /// <summary>A lane for a new ship of the track's own: the player's type, neutral, named Ship1, Ship2...</summary>
        /// <summary>A movie without a player ship (the menu's "No ship"): the level still has its ship, so it is put out of
        /// the picture: unseen, held where it is, its guns off, nothing targets or hurts it. The camera is all the player is.</summary>
        void HideShip()
        {
            var ship = level.Player;
            if (ship.visualModel != null) ship.visualModel.gameObject.SetActive(false);
            ship.externalControl = true;
            ship.ExternalSpeedMetersPerSecond = 0f;
            if (level.Weapons != null) level.Weapons.Blocked = true;
            if (level.Health != null)
            {
                level.Health.invulnerable = true;
                if (level.Health.Target != null) level.Health.Target.untargetable = true;
            }
        }

        void AddTrack()
        {
            Change();
            movie.tracks.Add(new MovieObjectTrack { target = NewShipName(), spawn = Session.ShipIndex + " neutral", open = true });
            activeTrack = movie.tracks.Count - 1;
            selected = null;
            Rebuild();
        }

        /// <summary>How far ahead of the camera an object key puts its object: three of its lengths.</summary>
        static float PlaceDistance(Transform at)
        {
            if (at == null) return 60f;
            var rs = at.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return 60f;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return Mathf.Clamp(b.extents.magnitude * 3f, 20f, 3000f);
        }

        /// <summary>A key at the playhead on the active track (a first track is made): its object ahead of the camera, facing
        /// the way the camera looks; 'whereItIs': the object's pose now instead. A key there is updated.</summary>
        void AddObjectKey(bool whereItIs = false)
        {
            bool create = activeTrack < 0 || activeTrack >= movie.tracks.Count;
            if (create && whereItIs) return;
            if (create) AddTrack();
            var track = movie.tracks[activeTrack];
            var at = Find(track.target);
            if (at == null && (whereItIs || track.target.Length == 0 || track.spawn.Length == 0)) { Say(string.Format(T("movieNoShip", "No \"{0}\" here now. A ship a cue spawns is there after a take."), track.target)); return; }
            if (!create) Change();
            var key = track.keys.Find(k => Mathf.Abs(k.time - playhead) < Snap * 0.5f);
            string attach = key != null ? key.attach : "";
            if (key == null) { key = new MovieCameraKey { time = playhead }; track.keys.Add(key); }
            key.attach = "";
            key.position = OrbitScale.ToGame(whereItIs ? at.position : cam.transform.position + cam.transform.forward * PlaceDistance(at));
            key.rotation = whereItIs ? at.rotation : cam.transform.rotation;
            if (attach.Length > 0) MovieTimeline.Attach(key, attach, Where(attach), Where);
            movie.Sort();
            selected = key;
            Rebuild();
        }

        /// <summary>A speed key of the active track's own at the playhead (its pace along its path): half speed from
        /// its keyed pace, back to it from anything else.</summary>
        void AddObjectSpeed(MovieObjectTrack track)
        {
            Change();
            var key = track.speeds.Find(k => Mathf.Abs(k.time - playhead) < Snap * 0.5f);
            if (key == null) { key = new MovieSpeedKey { time = playhead, speed = Mathf.Abs(MovieTimeline.SpeedAt(track.speeds, playhead, 0f) - 1f) < 0.01f ? 0.5f : 1f }; track.speeds.Add(key); }
            ShowKey(track, key);
        }

        /// <summary>A rotation key of the active track's own at the playhead: the turn it has there, to be changed.</summary>
        void AddTurn(MovieObjectTrack track)
        {
            Change();
            var key = track.turns.Find(k => Mathf.Abs(k.time - playhead) < Snap * 0.5f);
            if (key == null) { key = new MovieTurnKey { time = playhead, turn = MovieTimeline.TurnAt(track, playhead) }; track.turns.Add(key); }
            ShowKey(track, key);
        }

        void ShowKey(MovieObjectTrack track, object key)
        {
            track.open = true;
            movie.Sort();
            selected = key;
            Rebuild();
        }

        /// <summary>A sub-track's lane and its name under the track's own.</summary>
        VisualElement SubLane(int index, string text)
        {
            var name = new Label(text);
            name.AddToClassList("movie-track-name");
            name.AddToClassList("movie-track-name--sub");
            name.RegisterCallback<PointerDownEvent>(_ => { Unfocus(); activeTrack = index; selected = null; Rebuild(); });
            trackNames.Add(name);
            subNames.Add(name);
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("movie-lane");
            row.AddToClassList("movie-lane--sub");
            lanes.Insert(lanes.IndexOf(ruler), row);
            subLanes.Add(row);
            return row;
        }

        /// <summary>The object lanes and their names under the cue lanes (the playhead stays on top): per track its own
        /// row, a read-only summary of all its markers, and when unfolded the sub-tracks they are edited on.</summary>
        void BuildObjectLanes()
        {
            foreach (var list in new[] { objectRows, objectNames, subLanes, subNames })
            {
                foreach (var e in list) e.RemoveFromHierarchy();
                list.Clear();
            }
            for (int i = 0; i < movie.tracks.Count; i++)
            {
                int index = i;
                var track = movie.tracks[i];
                var name = new Label(track.target.Length > 0 ? track.target : "?");
                name.AddToClassList("movie-track-name");
                name.AddToClassList("movie-track-name--object");
                name.EnableInClassList("movie-track-name--active", i == activeTrack);
                name.RegisterCallback<PointerDownEvent>(_ => { Unfocus(); activeTrack = index; selected = null; Rebuild(); });
                var fold = new Label(track.open ? "▼" : "▶") { name = "movieFold" };
                fold.AddToClassList("movie-track-fold");
                fold.RegisterCallback<PointerDownEvent>(e => { e.StopPropagation(); Unfocus(); track.open = !track.open; activeTrack = index; selected = null; Rebuild(); });
                name.Add(fold);
                trackNames.Add(name);
                objectNames.Add(name);
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("movie-lane");
                row.AddToClassList("movie-lane--object");
                lanes.Insert(lanes.IndexOf(ruler), row);
                objectRows.Add(row);
                var cues = movie.cues.FindAll(c => TrackNaming(c.command) == index);
                for (int pass = 0; pass < (track.open ? 2 : 1); pass++)
                {
                    bool summary = pass == 0;
                    var lane = summary ? row : SubLane(index, T("movieSubPath", "Path"));
                    foreach (var k in track.keys) Marker(lane, k, k.time, k.cut ? "movie-marker--object-cut" : "movie-marker--object", summary);
                    if (!summary && track.speeds.Count > 0) lane = SubLane(index, T("movieTrackSpeed", "Speed"));
                    foreach (var k in track.speeds) Marker(lane, k, k.time, "movie-marker--speed", summary);
                    if (!summary && track.turns.Count > 0) lane = SubLane(index, T("movieSubTurn", "Rotation"));
                    foreach (var k in track.turns) Marker(lane, k, k.time, "movie-marker--turn", summary);
                    if (!summary && cues.Count > 0) lane = SubLane(index, T("movieSubEvents", "Events"));
                    foreach (var c in cues) Marker(lane, c, c.time, null, summary);
                }
            }
            namesHead.BringToFront();   // (over the names when the list is scrolled)
            // Another track became the active one: scrolled into view once it is laid out.
            if (activeTrack == scrolledTrack) return;
            scrolledTrack = activeTrack;
            trackScroll.schedule.Execute(() =>
            {
                if (activeTrack >= 0 && activeTrack < objectNames.Count) trackScroll.ScrollTo(objectNames[activeTrack]);
            }).ExecuteLater(50);
        }

        /// <summary>The track whose ship the command names; below 0: none. The player's track takes its own orders only
        /// ("npc @a player fire"): "player" is in half of the other commands.</summary>
        int TrackNaming(string command) => TrackNaming(movie, command);

        internal static int TrackNaming(MovieTimeline movie, string command)
        {
            if (movie.tracks.Count == 0) return -1;
            string actor = MovieCueWords.NpcShip(command);
            if (actor.Length > 0)
                return movie.tracks.FindIndex(t => string.Equals(t.target, actor, StringComparison.OrdinalIgnoreCase));
            var words = MovieTimeline.Clean(command).Split(' ');
            for (int i = 0; i < movie.tracks.Count; i++)
            {
                string target = movie.tracks[i].target;
                if (target.Length == 0) continue;
                if (string.Equals(target, "player", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.Equals(MovieCueWords.NpcShip(command), "player", StringComparison.OrdinalIgnoreCase)) return i;
                    continue;
                }
                foreach (var w in words) if (string.Equals(w, target, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        /// <summary>The active track's own fields (no marker selected): its object, whether the track makes it (which ship
        /// type and side, from lists: the scene shows it at once), a key for each of its sub-tracks, removing it.</summary>
        void BuildTrackInspector(MovieObjectTrack track)
        {
            // (a ship the track makes: its name is typed; one that is there already: from the list)
            if (track.spawn.Length > 0) Field(Pair(T("movieTrackObject", "Object")), "movie-field--name", v => SetTrack(track, v.Trim(), track.spawn)).SetValueWithoutNotify(track.target);
            else PickName(T("movieTrackObject", "Object"), track, "object", ShipNames(), track.target, false, v => { if (v.Length > 0) SetTrack(track, v, track.spawn); });
            Check(T("movieTrackSpawns", "The track spawns it"), track.spawn.Length > 0,
                  v => { if (track.spawn.Length > 0) RemoveSpawn(track.target); track.spawn = v ? Session.ShipIndex + " neutral" : ""; if (v && string.Equals(track.target, "player", StringComparison.OrdinalIgnoreCase)) track.target = NewShipName(); });
            if (track.spawn.Length > 0)
            {
                SpawnPicks(track.spawn, v => SetTrack(track, track.target, v));
                Field(inspector, "movie-field--name", v => SetTrack(track, track.target, MovieTimeline.Clean(v))).SetValueWithoutNotify(track.spawn);
                Check(T("movieTrackLeaves", "Leaves after its last key"), track.leaves, v => track.leaves = v);
            }
            Btn(inspector, T("movieObjectKey", "OBJECT KEY (O)"), () => AddObjectKey());
            if (track.spawn.Length == 0) Btn(inspector, T("movieObjectKeyHere", "KEY WHERE IT IS (SHIFT+O)"), () => AddObjectKey(true));
            // Its sub-tracks: its pace along the path, a turn on top of the path's, an order at the playhead.
            Btn(inspector, T("movieSubSpeedKey", "SPEED KEY"), () => AddObjectSpeed(track));
            Btn(inspector, T("movieSubTurnKey", "ROTATION KEY"), () => AddTurn(track));
            Button events = null;
            events = Btn(inspector, T("movieSubEventAdd", "ADD EVENT ▼"), () => { track.open = true; ToggleEventMenu(events, track); });
            Btn(inspector, T("movieTrackRemove", "REMOVE TRACK"), () =>
            {
                Change();
                movie.tracks.Remove(track);
                activeTrack = -1;
                Rebuild();
            });
        }

        /// <summary>The track's object or what it spawns changed: its ship of before goes (the new one shows at once).</summary>
        void SetTrack(MovieObjectTrack track, string target, string spawn)
        {
            Change();
            if (track.spawn.Length > 0) RemoveSpawn(track.target);
            track.target = target;
            track.spawn = spawn;
            lookTargets.Clear();
            Rebuild();
        }

    }
}
