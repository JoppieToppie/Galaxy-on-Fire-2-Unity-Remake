// MovieModeEditing.cs
// Movie mode's editing helpers (MovieMode.cs has the fields and the frame): what other games' movie tools taught
// (docs/notes/event-graphs.md "Movie mode": the Minecraft Replay Mod, the Rockstar Editor, TrackMania's MediaTracker):
//   undo / redo   the whole movie as JSON before each change (Ctrl+Z, Ctrl+Y / Ctrl+Shift+Z), 100 steps
//   duplicate     the selected marker copied to the playhead (Ctrl+D; a camera key copied later holds the pose)
//   zoom          the lanes show a window of time (the wheel over them, Shift + wheel or a right / middle drag slides
//                 it, the - / + buttons, Fit); it follows the playhead and isn't bound to the movie's end
//   the end       two seconds after the last marker by itself; its mark on the lanes is dragged or typed (SetEnd)
//   preview       P plays the camera path from the playhead with the world held (the keys' view)
//   path          the camera path and its keys drawn in the world while flying the free camera; a key's dot is
//                 picked and dragged there (across the view: fly round it for the third direction); T folds the
//                 timeline away for it
//   look at       a key's ship by name ("player", a spawn's "named"); gone, the camera keeps looking where it was
//   moves with    a key attached to a ship keeps its place and view in that ship's frame (MovieTimeline.Attach)
//   help          F1: a page of steps in place of the old footer line
//   focus         a key's focus over the Camera settings' own while the path shows it, given back after

using System;
using System.Collections.Generic;
using System.Globalization;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.Flight;
using GoF2Remake.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public sealed partial class MovieMode
    {
        const int UndoSteps = 100;
        internal static bool TryFinite(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
            !float.IsNaN(value) && !float.IsInfinity(value);
        static readonly Color PathColor = new Color(1f, 0.65f, 0.19f, 0.9f), PathShadow = new Color(0f, 0f, 0f, 0.45f);
        readonly Dictionary<string, Pose> lookLast = new Dictionary<string, Pose>(StringComparer.OrdinalIgnoreCase);

        // ---- undo ----------------------------------------------------------------------------------------------

        /// <summary>Before every change to the movie: an undo step.</summary>
        void Change()
        {
            discardArmed = null;
            undo.Add((movie.ToJson(), Settings.RecordFrameRate));
            if (undo.Count > UndoSteps) undo.RemoveAt(0);
            redo.Clear();
            dirty = true;
        }

        void Undo() => Step(undo, redo);
        void Redo() => Step(redo, undo);

        void Step(List<(string json, int frameRate)> from, List<(string json, int frameRate)> to)
        {
            if (from.Count == 0) return;
            var entry = from[from.Count - 1];
            var m = MovieTimeline.FromJson(entry.json);
            from.RemoveAt(from.Count - 1);
            if (m == null) return;
            discardArmed = null;
            to.Add((movie.ToJson(), Settings.RecordFrameRate));
            Settings.RecordFrameRate = entry.frameRate;
            movie = m;
            selected = null;   // (the markers are new objects)
            if (activeTrack >= movie.tracks.Count) activeTrack = -1;
            dirty = true;
            lookTargets.Clear();
            ShowEffects();
            Rebuild();
        }

        /// <summary>Another movie in the editor (New, Open): from its start, nothing to undo.</summary>
        void Opened(MovieTimeline m)
        {
            movie = m;
            dirty = false;
            selected = null;
            activeTrack = -1;
            playhead = viewStart = viewSpan = 0f;
            previewing = false;
            undo.Clear();
            redo.Clear();
            lookTargets.Clear();
            ShowEffects();
            Rebuild();
        }

        // ---- markers ---------------------------------------------------------------------------------------------

        static float TimeOf(object item) => item is MovieCue c ? c.time : item is MovieCameraKey k ? k.time : item is MovieSpeedKey s ? s.time : item is MovieEffectKey e ? e.time
                                            : item is MovieTurnKey r ? r.time
                                            : item == EndItem ? movie.length : 0f;

        /// <summary>The end put by hand (never before the last marker).</summary>
        void SetEnd(float t)
        {
            movie.endSet = true;
            movie.length = Mathf.Clamp(Mathf.Max(t, movie.LastTime()), MovieTimeline.MinLength, MovieTimeline.MaxLength);
            Rebuild();
        }

        static void SetTime(object item, float t)
        {
            if (item is MovieCue c) c.time = t;
            else if (item is MovieCameraKey k) k.time = t;
            else if (item is MovieSpeedKey s) s.time = t;
            else if (item is MovieEffectKey e) e.time = t;
            else if (item is MovieTurnKey r) r.time = t;
        }

        /// <summary>The selected marker again at the playhead (a second later when the playhead is on it).</summary>
        void Duplicate()
        {
            if (selected == null || selected == EndItem) return;
            Change();
            float t = Mathf.Abs(TimeOf(selected) - playhead) < Snap * 0.5f ? playhead + 1f : playhead;
            object copy;
            if (selected is MovieCue c) { var n = new MovieCue { time = t, command = c.command }; movie.cues.Add(n); copy = n; }
            else if (selected is MovieCameraKey k) { var n = JsonUtility.FromJson<MovieCameraKey>(JsonUtility.ToJson(k)); n.time = t; (TrackOf(k)?.keys ?? movie.keys).Add(n); copy = n; }
            else if (selected is MovieEffectKey e) { var n = JsonUtility.FromJson<MovieEffectKey>(JsonUtility.ToJson(e)); n.time = t; movie.effects.Add(n); copy = n; }
            else if (selected is MovieTurnKey r) { var n = new MovieTurnKey { time = t, turn = r.turn, tween = r.tween }; movie.tracks[TrackIndexOf(r)].turns.Add(n); copy = n; }
            else { var s = (MovieSpeedKey)selected; var n = new MovieSpeedKey { time = t, speed = s.speed, ramp = s.ramp, tween = s.tween }; SpeedsOf(s).Add(n); copy = n; }
            movie.Sort();
            selected = copy;
            SetPlayhead(t);
            Rebuild();
        }

        /// <summary>A label and its field kept on one line of the inspector.</summary>
        VisualElement Pair(string label)
        {
            var g = Group(inspector);
            Label(g, label);
            return g;
        }

        /// <summary>A tick box of the inspector: one undo step a change.</summary>
        void Check(string text, bool value, Action<bool> set)
        {
            var t = new Toggle { text = text, value = value, focusable = false };   // (the text beside its box, not a label column)
            t.AddToClassList("movie-toggle");
            t.RegisterValueChangedCallback(e => { Change(); set(e.newValue); Rebuild(); });
            inspector.Add(t);
        }

        // ---- the lanes' window -------------------------------------------------------------------------------------

        /// <summary>The seconds the lanes show: as zoomed, else the movie and some room after it (by tens of seconds, so
        /// the markers don't shift with every one added).</summary>
        float ViewSpan => viewSpan > 0f ? viewSpan : Mathf.Max(20f, Mathf.Ceil(movie.length * 1.15f / 10f) * 10f);

        /// <summary>A time's place across the lanes, in percent.</summary>
        float Percent(float time) => (time - viewStart) / ViewSpan * 100f;

        /// <summary>Slides the window so 't' is in it; true when it moved (the markers are to be placed again).</summary>
        bool KeepInView(float t)
        {
            float start = viewStart, span = ViewSpan;
            if (t < viewStart) viewStart = t;
            else if (t > viewStart + span) viewStart = t - span;
            return viewStart != start;
        }

        /// <summary>The window 'factor' times as long (2 s at the least), the time 'around' staying where it is.</summary>
        void Zoom(float factor, float around)
        {
            float span = ViewSpan, to = Mathf.Clamp(span * factor, 2f, MovieTimeline.MaxLength);
            viewStart = around - (around - viewStart) * to / span;
            viewSpan = to;
            Rebuild();   // (keeps the window on the timeline)
        }

        void OnLanesWheel(WheelEvent e)
        {
            if (e.shiftKey) { viewStart += Mathf.Sign(e.delta.y) * ViewSpan * 0.15f; Rebuild(); }
            else Zoom(e.delta.y > 0f ? 1.25f : 0.8f, viewStart + lanes.WorldToLocal(e.mousePosition).x / Mathf.Max(1f, lanes.layout.width) * ViewSpan);
            e.StopPropagation();
        }

        // ---- the camera path -----------------------------------------------------------------------------------------

        /// <summary>P: the camera path played from the playhead in real time, the world held (ships stand; a take runs them).</summary>
        void TogglePreview()
        {
            if (!previewing && movie.keys.Count == 0) { Say(T("movieNoKeys", "No camera keys yet: K adds one from this view.")); return; }
            previewing = !previewing;
            if (previewing)
            {
                shotView = true;
                if (playhead >= movie.length - Snap) playhead = 0f;
            }
            Rebuild();
        }

        /// <summary>An effect key at the playhead: the look of the picture now (Camera settings: the grade, the filter, the
        /// blur, bloom, flares). One there already takes the look again.</summary>
        void AddEffect()
        {
            Change();
            var key = movie.effects.Find(k => Mathf.Abs(k.time - playhead) < Snap * 0.5f);
            if (key == null) { key = new MovieEffectKey { time = playhead }; movie.effects.Add(key); }
            MovieEffects.Capture(key);
            movie.Sort();
            selected = key;
            Rebuild();
        }

        /// <summary>The look the effect keys give at the playhead, on the picture and in the panel's rows (the playhead moved).</summary>
        void ShowEffects()
        {
            if (MovieEffects.Apply(movie, playhead)) tools.RefreshPanel();
        }

        void TickPreview()
        {
            playhead = Mathf.Min(movie.length, playhead + Time.unscaledDeltaTime);   // (unsnapped: a frame is less than a step)
            ShowEffects();
            if (playhead >= movie.length) { previewing = false; Rebuild(); }
            else if (KeepInView(playhead)) Rebuild();
        }

        /// <summary>An object of the orbit by name now: "player"; a living ship (or other target) of that name (a spawn's
        /// "named"); else a scene object of that name. Null: not there.</summary>
        Transform Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (string.Equals(name, "player", StringComparison.OrdinalIgnoreCase)) return level != null && level.Player != null ? level.Player.transform : null;
            // "missile" / "missile of <ship>": the newest rocket or missile in flight (that ship's), asked again every
            // frame: the next one launched takes over.
            if (IsMissileName(name))
            {
                string of = name.Substring(7).Trim();
                if (of.StartsWith("of ", StringComparison.OrdinalIgnoreCase)) of = of.Substring(3).Trim();
                if (of.Length == 0) return MissileWatch.Newest();
                var shooter = Find(of);
                return shooter != null && shooter.TryGetComponent<Target>(out var owner) ? MissileWatch.Newest(owner) : null;
            }
            bool known = lookTargets.TryGetValue(name, out var t);
            // Not there (yet): looked for again twice a second, not every frame (FindShip walks every target).
            if (!There(t) && (!known || Time.frameCount % 30 == 0))
            {
                var ship = EventCutscene.FindShip(name);
                var other = ship == null ? GameObject.Find(name) : null;
                lookTargets[name] = t = ship != null ? ship.transform : other != null ? other.transform : null;
            }
            return There(t) ? t : null;
        }

        static bool IsMissileName(string name) => name.StartsWith("missile", StringComparison.OrdinalIgnoreCase) && (name.Length == 7 || name[7] == ' ');

        /// <summary>A key attached to a missile that isn't there yet: behind and above it (metres), looking along its flight.</summary>
        static readonly Vector3 MissileSeat = new Vector3(0f, 4f, -14f);

        /// <summary>The effect keys' camera shake at clip time 't', on the pose just set (never on one left from the frame
        /// before: it would add up).</summary>
        void ShakeCamera(float t)
        {
            if (MovieEffects.Shake > 0f) cam.transform.rotation *= MovieEffects.ShakeTurn(MovieEffects.Shake, t);
        }

        static bool There(Transform t) => t != null && t.gameObject.activeInHierarchy && (!t.TryGetComponent<Target>(out var target) || target.Alive);

        /// <summary>An object's pose now (Unity space) for the keys attached to it or looking at it; one that is gone: where
        /// it was last (the camera doesn't swing away when its subject is shot down); null: not seen this take.</summary>
        Pose? Where(string name)
        {
            var at = Find(name);
            if (at != null) { var pose = new Pose(at.position, at.rotation); lookLast[name] = pose; return pose; }
            return lookLast.TryGetValue(name, out var last) ? last : (Pose?)null;
        }

        /// <summary>The inspector's "Moves with": the key attached to that ship (or freed, an empty name), its view now kept.</summary>
        void SetAttach(MovieCameraKey key, string name)
        {
            var ship = name.Length > 0 ? Where(name) : null;
            // No missile flies while the scene is set up: the key rides behind it once one does (a cut key at the launch).
            if (!ship.HasValue && IsMissileName(name))
            {
                Change();
                key.attach = name;
                key.position = MissileSeat;
                key.rotation = Quaternion.identity;
                Rebuild();
                return;
            }
            if (name.Length > 0 && !ship.HasValue) { Say(string.Format(T("movieNoShip", "No \"{0}\" here now. A ship a cue spawns is there after a take."), name)); Rebuild(); return; }
            Change();
            if (name.Length == 0 && !MovieTimeline.KeyPose(key, Where, out _, out _))
            {
                // No old frame to convert from. Free the key at the current camera view.
                key.attach = "";
                key.position = OrbitScale.ToGame(cam.transform.position);
                key.rotation = cam.transform.rotation;
            }
            else MovieTimeline.Attach(key, name, ship, Where);
            Rebuild();
        }

        /// <summary>The camera on the path's view; a key's focus over the Camera settings' own until ReleaseFocus.</summary>
        void View(Vector3 gamePosition, Quaternion rotation, float fov, float focus)
        {
            cam.transform.SetPositionAndRotation(OrbitScale.ToUnity(gamePosition), rotation);
            cam.fieldOfView = fov;
            if (focus < 0f) { ReleaseFocus(); return; }
            if (!focusHeld) { focusHeld = true; userFocus = PhotoSettings.Focus; }
            PhotoSettings.Focus = focus;
        }

        void ReleaseFocus()
        {
            if (!focusHeld) return;
            focusHeld = false;
            PhotoSettings.Focus = userFocus;
        }

        /// <summary>The camera's path (orange) and the object tracks' (blue) with a dot at each key (the selected one white),
        /// where the free camera sees them.</summary>
        void DrawPath(MeshGenerationContext ctx)
        {
            if (!Active || Playing || capturing || uiHidden || shotView || cam == null || pathView.panel == null) return;
            DrawPath(ctx.painter2D, movie.keys, PathColor);
            foreach (var track in movie.tracks) DrawPath(ctx.painter2D, track.keys, ObjectPathColor);
        }

        void DrawPath(Painter2D p, List<MovieCameraKey> keys, Color color)
        {
            if (keys.Count == 0) return;
            p.lineJoin = LineJoin.Round;
            float first = keys[0].time, last = keys[keys.Count - 1].time;
            if (last > first)
            {
                var points = new List<List<Vector2>> { new List<Vector2>() };
                int n = Mathf.Clamp(keys.Count * 12, 12, 480);
                for (int i = 0; i <= n; i++)
                {
                    if (MovieTimeline.PathAt(keys, Mathf.Lerp(first, last, i / (float)n), out var g, out _, out _, out _, Where)
                        && OnScreen(OrbitScale.ToUnity(g), out var at)) points[points.Count - 1].Add(at);
                    else if (points[points.Count - 1].Count > 0) points.Add(new List<Vector2>());   // behind the camera: the line breaks
                }
                foreach (var (stroke, width) in new[] { (PathShadow, 5f), (color, 2f) })
                {
                    p.strokeColor = stroke;
                    p.lineWidth = width;
                    foreach (var line in points)
                    {
                        if (line.Count < 2) continue;
                        p.BeginPath();
                        p.MoveTo(line[0]);
                        for (int i = 1; i < line.Count; i++) p.LineTo(line[i]);
                        p.Stroke();
                    }
                }
            }
            foreach (var k in keys)
            {
                if (!MovieTimeline.KeyPose(k, Where, out var g, out _) || !OnScreen(OrbitScale.ToUnity(g), out var at)) continue;
                p.fillColor = k == selected ? Color.white : color;
                p.BeginPath();
                p.Arc(at, k == selected ? 7f : 5f, 0f, 360f);
                p.Fill();
            }
        }

        void SetCollapsed(bool on)
        {
            collapsed = on;
            if (on) files.style.display = DisplayStyle.None;
            Rebuild();
        }

        /// <summary>The key (the camera's, a track's) whose dot is under the pointer; null: none.</summary>
        MovieCameraKey KeyAt(Vector2 screen)
        {
            if (!Active || Playing || shotView || uiHidden || cam == null) return null;
            MovieCameraKey best = null;
            float near = Screen.height * 0.016f;
            void Try(List<MovieCameraKey> keys)
            {
                foreach (var k in keys)
                {
                    if (!MovieTimeline.KeyPose(k, Where, out var g, out _)) continue;
                    var s = cam.WorldToScreenPoint(OrbitScale.ToUnity(g));
                    float d = Vector2.Distance(s, screen);
                    if (s.z > 0.5f && d < near) { near = d; best = k; }
                }
            }
            Try(movie.keys);
            foreach (var t in movie.tracks) Try(t.keys);
            return best;
        }

        /// <summary>A key's dot picked in the world and dragged across the view (at its own distance from the camera); one
        /// undo step a drag. A key attached to a ship stays attached.</summary>
        void TickKeyDrag()
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse == null) { spaceDrag = null; return; }
            Vector2 mp = mouse.position.ReadValue();
            if (spaceDrag == null)
            {
                if (!mouse.leftButton.wasPressedThisFrame || OverUi(mp)) return;
                var key = KeyAt(mp);
                if (key == null) return;
                Unfocus();
                spaceDrag = key;
                spaceDragChanged = false;
                selected = key;
                activeTrack = movie.tracks.FindIndex(t => t.keys.Contains(key));
                Rebuild();
                return;
            }
            if (!mouse.leftButton.isPressed) { spaceDrag = null; return; }
            if (mouse.delta.ReadValue().sqrMagnitude < 0.01f || !MovieTimeline.KeyPose(spaceDrag, Where, out var g, out var rotation)) return;
            float depth = cam.WorldToScreenPoint(OrbitScale.ToUnity(g)).z;
            if (!spaceDragChanged) { spaceDragChanged = true; Change(); }
            string attach = spaceDrag.attach;
            spaceDrag.attach = "";
            spaceDrag.position = OrbitScale.ToGame(cam.ScreenToWorldPoint(new Vector3(mp.x, mp.y, depth)));
            spaceDrag.rotation = rotation;
            if (attach.Length > 0) MovieTimeline.Attach(spaceDrag, attach, Where(attach), Where);
        }

        bool OnScreen(Vector3 world, out Vector2 local)
        {
            local = default;
            var s = cam.WorldToScreenPoint(world);
            if (s.z <= 0.5f) return false;
            local = pathView.WorldToLocal(RuntimePanelUtils.ScreenToPanel(pathView.panel, new Vector2(s.x, Screen.height - s.y)));
            return true;
        }

        // ---- the help page -----------------------------------------------------------------------------------------

        bool HelpOpen => helpPage.style.display == DisplayStyle.Flex;

        void ToggleHelp() => helpPage.style.display = HelpOpen ? DisplayStyle.None : DisplayStyle.Flex;

        /// <summary>F1: how a movie is made, step by step (each text "heading|body").</summary>
        VisualElement BuildHelp()
        {
            var page = new VisualElement();
            page.AddToClassList("movie-help");
            page.style.display = DisplayStyle.None;
            var head = Row();
            var title = new Label(T("movieHelpTitle", "MAKING A MOVIE"));
            title.AddToClassList("movie-help-title");
            title.AddToClassList("gof-semibold");
            head.Add(title);
            Btn(head, T("movieClose", "CLOSE"), ToggleHelp);
            page.Add(head);
            var steps = new VisualElement();
            steps.AddToClassList("movie-help-steps");
            string[] texts =
            {
                T("movieHelp1", "1. Set the scene|The world stands still while you work. Fly the camera to look around; Camera settings has the lens, the depth of field and the look of the picture."),
                T("movieHelp2", "2. Camera keys|Put the playhead at a time, frame the picture and press K. A take flies the camera through the keys, along the orange path. Shift+K cuts to the view instead. Drag a key's dot in space to move it."),
                T("movieHelp3", "3. Follow a ship|With \"Follow my ship\" on, a new key moves with your ship: what you framed stays framed. A key's \"Moves with\" and \"Looks at\" take any ship's name; a ship a cue spawns is there once a take has run."),
                T("movieHelp4", "4. Cues|Add cue lists what can happen at the playhead: spawn a ship, give it orders, fade, letterbox, a title, radio, music. Select a cue to change its text; Test runs it now. Every event command works; @a is you."),
                T("movieHelp5", "5. Object tracks|Object track adds a lane for a ship: \"player\" is yours, a spawned ship has its name. Look from behind where the ship should be, the way it should fly, and press O: a key on its lane. A take moves the ship through its keys, along the blue path; before the first key and after the last it flies itself."),
                T("movieHelp6", "6. Slow motion|Slow motion adds a speed key: from there the world runs at the key's speed, reached over its ramp. A second key brings it back to 1."),
                T("movieHelpEffects", "Effects|Set the look in Camera settings (exposure, colours, a filter, blur, bloom) and press Effects key: the picture has that look at the playhead. Between two keys the look changes gradually; a key with \"Blends in\" off switches at once. Without effect keys the look you set stays for the whole movie."),
                T("movieHelpCues", "Weapons, shake, many tracks|A cue makes a ship act: npc Ship1 fire for 3, npc Ship1 missile at ship Ship2, npc Ship1 cloak on, npc Ship1 boost (\"player\" is your own ship). Moves with / Looks at of a camera key also take \"missile\" (the newest one in flight) or \"missile of Ship1\". An effects key has a camera shake from 0 to 1. A long list of tracks scrolls: the wheel over the names, or the bar."),
                T("movieHelpSubTracks", "Lists, transitions, sub-tracks|Names, orders and ship types are picked from lists; \"Other...\" lets you type a name that isn't in one. A speed, effects or rotation key has a Transition: smooth, linear, ease in or ease out. The arrow at an object's name unfolds its sub-tracks: Path (its keys), Speed (its pace along the path), Rotation (a turn on top of the path: 360 is a full roll) and Events (its orders). The object's own row only shows their markers: they are edited on the sub-tracks."),
                T("movieHelpFrames", "Frames, settings, lists|Markers snap to the frames of the clips' frame rate; zoom in (+) to see a line per frame; , and . step one frame. Movie > Clip settings shows the clips' frame rate, resolution and shape (also in the movie menu before the start). The camera's row folds like an object's: Path has its keys, Time scale the slow motion keys. Add key, Add cue, Edit and Movie are lists."),
                T("movieHelp7", "7. Check it|P plays the camera path with the world standing still. F5 runs a take: the world runs, the cues fire, you can fly. Esc stops it. Set start puts your ship back there before each take."),
                T("movieHelp8", "8. Record|With Record takes on, each take is saved as a clip, frame by frame at the clip's frame rate. Recorded clips has the clips and the recording settings."),
                T("movieHelp9", "Keys|K camera key, Shift+K cut, O object key, V the keys' view, P preview, F5 take. , and . step the playhead (Shift: a second), Home / End. Delete, Ctrl+Z undo, Ctrl+Y redo, Ctrl+D duplicate, Ctrl+S save. The wheel over the lanes zooms (Shift: slides). T folds the timeline away, H hides everything, F1 this page."),
            };
            foreach (var text in texts)
            {
                int bar = text.IndexOf('|');
                var step = new VisualElement();
                step.AddToClassList("movie-help-step");
                var name = new Label(bar < 0 ? "" : text.Substring(0, bar));
                name.AddToClassList("movie-help-name");
                name.AddToClassList("gof-semibold");
                step.Add(name);
                var body = new Label(text.Substring(bar + 1));
                body.AddToClassList("movie-help-text");
                step.Add(body);
                steps.Add(step);
            }
            // A low or enlarged interface (handheld, TV, Interface size 150 %): the steps scroll instead of running off
            // the screen's bottom (the size check of 2026-12-02).
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            // (a ScrollView takes no height from what is in it: as high as its steps, less when the page is at its most)
            scroll.style.flexGrow = 0f; scroll.style.flexShrink = 1f;
            steps.RegisterCallback<GeometryChangedEvent>(_ => scroll.style.height = steps.layout.height);
            scroll.Add(steps);
            page.Add(scroll);
            page.style.maxHeight = Length.Percent(84f);
            return page;
        }

        /// <summary>The selected marker's fields: a cue's time, command and Test; a key's time, field of view, cut, and
        /// Update / Go to.</summary>
        void BuildInspector()
        {
            // The focused field would lose what is being typed: not while one of these has the focus.
            if (Typing && panel.focusController.focusedElement is VisualElement fe && inspector.Contains(fe)) return;
            inspector.Clear();
            if (selected != null || activeTrack >= 0) clipSettings = false;
            if (selected == null && activeTrack >= 0 && activeTrack < movie.tracks.Count) { BuildTrackInspector(movie.tracks[activeTrack]); return; }
            if (selected == null)
            {
                // Movie > Clip settings (set once as a rule, so not here all the time: asked for 2026-12-02); the clips'
                // frame rate is the timeline's frame too.
                if (clipSettings) ClipPicks();
                Label(inspector, T("movieNothingSelected", "Select a marker, or add a cue or a camera key at the playhead."));
                return;
            }
            if (selected == EndItem)
            {
                Field(Pair(T("movieEnd", "End of the movie (s)")), "movie-field--short", v =>
                {
                    if (TryFinite(v, out float s)) { Change(); SetEnd(s); } else Rebuild();
                }).SetValueWithoutNotify(Num(movie.length, "0.##"));
                Check(T("movieEndAuto", "Right after the last marker"), !movie.endSet, v => movie.endSet = !v);
                return;
            }
            var timeField = Field(Pair(T("movieTime", "Time (s)")), "movie-field--short", v =>
            {
                if (!TryFinite(v, out float t)) return;
                t = Mathf.Clamp(Mathf.Round(t / Snap) * Snap, 0f, MovieTimeline.MaxLength);   // (on a frame)
                Change();
                SetTime(selected, t);
                movie.Sort();
                SetPlayhead(t);
                Rebuild();
            });
            timeField.SetValueWithoutNotify(Num(TimeOf(selected), "0.00"));
            if (selected is MovieSpeedKey speedKey)
            {
                // (an object's own speed key: its pace along its path, which can stand still)
                float slowest = SpeedsOf(speedKey) == movie.speeds ? MovieTimeline.MinSpeed : 0f;
                Field(Pair(T("movieSpeed", "Speed (x)")), "movie-field--short", v =>
                {
                    if (TryFinite(v, out float s)) { Change(); speedKey.speed = Mathf.Clamp(s, slowest, MovieTimeline.MaxSpeed); }
                    Rebuild();
                }).SetValueWithoutNotify(Num(speedKey.speed, "0.##"));
                Field(Pair(T("movieRamp", "Ramp (s)")), "movie-field--short", v =>
                {
                    if (TryFinite(v, out float s)) { Change(); speedKey.ramp = Mathf.Clamp(s, 0f, MovieTimeline.MaxRamp); }
                    Rebuild();
                }).SetValueWithoutNotify(Num(speedKey.ramp, "0.##"));
                PickTween(speedKey.tween, i => speedKey.tween = i);
            }
            else if (selected is MovieTurnKey turnKey)
            {
                void Angle(string label, int axis) => Field(Pair(label), "movie-field--short", v =>
                {
                    if (TryFinite(v, out float a)) { Change(); turnKey.turn[axis] = Mathf.Clamp(a, -3600f, 3600f); }
                    Rebuild();
                }).SetValueWithoutNotify(Num(turnKey.turn[axis], "0.#"));
                Angle(T("movieTurnPitch", "Nose up (°)"), 0);
                Angle(T("movieTurnYaw", "To the right (°)"), 1);
                Angle(T("movieTurnRoll", "Roll (°)"), 2);
                PickTween(turnKey.tween, i => turnKey.tween = i);
            }
            else if (selected is MovieEffectKey effectKey)
            {
                Check(T("movieEffectBlend", "Blends in from the key before"), effectKey.blend, v => effectKey.blend = v);
                if (effectKey.blend) PickTween(effectKey.tween, i => effectKey.tween = i);
                Field(Pair(T("movieShake", "Camera shake (0-1)")), "movie-field--short", v =>
                {
                    if (TryFinite(v, out float s)) { Change(); MovieEffects.SetShake(effectKey, s); }
                    Rebuild();
                }).SetValueWithoutNotify(Num(MovieEffects.ShakeOf(effectKey), "0.##"));
                Btn(inspector, T("movieEffectTake", "TAKE THE LOOK NOW"), () => { Change(); MovieEffects.Capture(effectKey); Rebuild(); });
            }
            else if (selected is MovieCue cue)
            {
                CuePicks(cue);
                var command = Field(inspector, "movie-field--command", v => { Change(); cue.command = MovieTimeline.Clean(v); Rebuild(); });
                command.name = "movieCommand";
                command.SetValueWithoutNotify(cue.command);
                var answer = new Label { pickingMode = PickingMode.Ignore };
                answer.AddToClassList("movie-label");
                Btn(inspector, T("movieTest", "TEST"), () =>
                {
                    // Runs the command now, as the take would (its ships stay: they aren't the take's).
                    string line = MovieTimeline.Clean(command.value);
                    int sp = line.IndexOf(' ');
                    string said = GoF2Remake.Multiplayer.NetCommands.RunOnServer(sp < 0 ? line : line.Substring(0, sp), sp < 0 ? "" : line.Substring(sp + 1), null);
                    answer.text = said == null ? string.Format(T("movieUnknownCommand", "No command \"{0}\"."), sp < 0 ? line : line.Substring(0, sp))
                                 : said.Length == 0 ? T("movieTestDone", "Done.") : said;
                });
                inspector.Add(answer);
            }
            else if (selected is MovieCameraKey key)
            {
                // (an object track's key: a pose only, no lens)
                var owner = TrackOf(key);
                Check(T("movieCut", "Cut to it"), key.cut, v => key.cut = v);
                Check(T("movieEase", "Stop here (ease)"), key.ease, v => key.ease = v);
                if (owner == null)
                {
                    var fov = Field(Pair(T("movieFov", "Field of view")), "movie-field--short", v =>
                    {
                        if (TryFinite(v, out float f)) { Change(); key.fov = Mathf.Clamp(f, PhotoSettings.MinFov, PhotoSettings.MaxFov); }
                        Rebuild();
                    });
                    fov.SetValueWithoutNotify(Num(key.fov, "0.#"));
                    // The focus the key was made with (the depth of field on Manual); ticked by hand: the Camera settings' now.
                    Check(string.Format(T("movieFocus", "Focus {0}"), key.hasFocus ? Mathf.RoundToInt(PhotoSettings.FocusMetresOf(key.focus)) + " m" : "—"), key.hasFocus,
                          v => { key.hasFocus = v; if (v) key.focus = PhotoSettings.Focus; });
                }
                var targets = TargetNames(owner?.target);
                PickName(T("movieAttach", "Moves with"), key, "attach", targets, key.attach, true, v => SetAttach(key, v));
                PickName(T("movieLook", "Looks at"), key, "look", targets, key.look, true, v => { Change(); key.look = v; lookTargets.Clear(); Rebuild(); });
                Btn(inspector, T("movieKeyUpdate", "TO THIS VIEW"), () => { SetPlayhead(key.time); if (owner == null) AddKey(); else AddObjectKey(); });
                Btn(inspector, T("movieKeyGo", "GO TO IT"), () =>
                {
                    MovieTimeline.KeyPose(key, Where, out var at, out var facing);
                    // (an object's key: from behind it, as it was placed)
                    cam.transform.SetPositionAndRotation(OrbitScale.ToUnity(at) - (owner != null ? facing * Vector3.forward * PlaceDistance(Find(owner.target)) : Vector3.zero), facing);
                    if (owner == null) PhotoSettings.Fov = key.fov;
                    tools.RestartFree();
                });
            }
        }
    }
}
