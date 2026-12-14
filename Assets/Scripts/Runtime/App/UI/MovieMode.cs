// MovieMode.cs
// Remake-only: Movie mode (the pause menu's "Movie mode", single player in flight), players' request 2026-11-28: making
// films of the game. The world stands still while a scene is set up with the photo tools' free camera and Camera
// settings (PhotoTools: the lens, depth of field, the grade, hide the ship...) and a timeline (Events.MovieTimeline):
//   cues         any event command at a time (spawn, npc orders, camera shots, cutscene, fade, letterbox, title, dialog,
//                radio, sound, music, kill, tp...): typed, or started from the Insert buttons (placed where the camera
//                looks); Test runs one at once
//   camera keys  the camera's pose (K): the take flies a path through them; "cut" jumps instead, "ease" stops there,
//                "look at" keeps a ship in the picture, a key made with the depth of field on Manual pulls the focus
//   object tracks a lane per ship ("player", a spawn's name): its keys move it along a path (MovieModeObjects.cs)
//   speed keys   slow motion from a time on, reached over a ramp (Navigation.MovieScale)
//   start        the player's ship is put back there before each take (Set start)
// Editing (MovieModeEditing.cs): undo / redo (Ctrl+Z / Ctrl+Y), duplicate to the playhead (Ctrl+D), the lanes zoomed by
// the wheel, Preview (P: the camera path played with the world held), the paths drawn in the world and their keys
// dragged there, the timeline folded away for that (T), Help (F1).
// Play (F5, the controller's Start) runs a take: the scene's last take cleared (its ships and objects), the ship placed,
// the world running, the cues as one event run (EventRunner.StartText), the camera on the keys (or the chase camera and
// any camera cues when there are none), the HUD hidden (FlightHud's hud-cinematic: radio and fades show), the player
// free to fly. Esc / Start or the end stops it and the world stands again where it was. "Record takes" saves each take
// as a clip (ScreenRecorder, the game locked to the clip's frame rate so no frame is skipped); any other screen recorder
// works too: nothing of the editor shows during a take. The timeline's clock is the clip's (real time: the cues' waits
// and the camera keys alike), whatever the world's speed. The timeline is kept for the run (static) and saved to
// <data>/Movies (Save / Open). Plain class driven by FlightHud.

using System;
using System.Collections.Generic;
using System.Globalization;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.Flight;
using GoF2Remake.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed partial class MovieMode
    {
        const string RunName = "movie";
        /// <summary>The markers' and the playhead's step: a frame of the clips' frame rate (asked for 2026-12-02: "make the
        /// keys snap to a frame based on set framerate"; the recording's setting, which the movie menu and the editor show).</summary>
        static float Snap => 1f / Settings.RecordFrameRates[Settings.RecordFrameRate];
        const float AheadMetres = 250f;           // the Insert buttons' place: this far where the camera looks
        const float FreeRangeMetres = 50000f;

        // Kept for the run, like the photo settings: leaving Movie mode (or a death) doesn't lose the scene.
        static MovieTimeline movie = new MovieTimeline();
        static bool dirty;
        /// <summary>The main menu's Movie mode entry started this game: FlightHud opens the editor when the launch is over.</summary>
        public static bool EnterOnLoad;
        /// <summary>...and without a ship of the player's (the menu's "No ship": a film of other ships, the camera alone).</summary>
        public static bool WithoutShip;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { movie = new MovieTimeline(); dirty = false; recordTakes = false; followShip = true; collapsed = false; EnterOnLoad = WithoutShip = false; undo.Clear(); redo.Clear(); }

        // Editing (MovieModeEditing.cs): the movie before each change, as JSON; the lanes' window in seconds (span 0: the
        // whole movie); the camera path's preview; the focus a key pulled away from the Camera settings' own.
        static readonly List<(string json, int frameRate)> undo = new(), redo = new();
        float viewStart, viewSpan;
        bool previewing, focusHeld, dragChanged;
        float userFocus;
        readonly VisualElement pathView;
        readonly Dictionary<string, Transform> lookTargets = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        // The object tracks' lanes (MovieModeObjects.cs), made again with the tracks; the one new object keys go to.
        readonly VisualElement trackNames;
        readonly List<VisualElement> objectRows = new List<VisualElement>(), objectNames = new List<VisualElement>();
        int activeTrack = -1;
        // The timeline folded away (T): the transport and the key buttons stay, the world has the screen for the paths.
        static bool collapsed;
        readonly Button collapseButton, cueButton;
        // The Add cue list's entries (MovieModePicks.cs: a ChoicePopup, it scrolls and stays on screen), and the list a
        // name is being typed for instead ("Other...").
        readonly List<(string text, Func<string> command)> cueTemplates = new List<(string, Func<string>)>();
        object typedFor;
        string typedWhich;
        // The open object tracks' sub-track lanes and their names (made again with the tracks).
        readonly List<VisualElement> subLanes = new List<VisualElement>(), subNames = new List<VisualElement>();
        MovieCameraKey spaceDrag;                 // the key whose dot is being dragged in the world
        bool spaceDragChanged;

        readonly VisualElement root, overlay, hints, panel, lanes, ruler, playheadLine, inspector, files;
        readonly VisualElement[] laneRows = new VisualElement[Enum.GetValues(typeof(MovieTrack)).Length];
        readonly Label message, timeLabel;
        readonly TextField nameField;
        // The movie's end on the lanes (dragged; its inspector: a time, or following the last marker) and the shade
        // past it; the lanes' names (an empty cue lane is hidden); the view slid with the right / middle button.
        static readonly object EndItem = new object();
        readonly VisualElement endMark, endShade;
        readonly Label[] laneLabels = new Label[Enum.GetValues(typeof(MovieTrack)).Length];
        // Many tracks ("should not take too much of the screen space, scroll through the tracks"): the list is at the most
        // MaxLanesShown lanes high and scrolls; the ruler and the names' top stay in view.
        const float RulerHeight = 20f, LaneHeight = 24f;   // (.movie-ruler / .movie-lane)
        const int MaxLanesShown = 6;
        readonly ScrollView trackScroll;
        readonly VisualElement namesHead;
        int scrolledTrack = -1;
        bool panning;
        float panAnchor;
        // The ships the spawning tracks made (by name), and when a spawn was last tried.
        readonly HashSet<string> trackSpawned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, int> spawnTried = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly Button playButton, viewButton, recordButton, previewButton;
        // The camera's own track: its row sums up its sub-tracks, the path (the camera keys) and the time scale (the
        // world's speed keys; "move slow motion (timescale) to a sub track of the camera", 2026-12-02). The frames' lines.
        readonly VisualElement cameraPath, frameGrid;
        readonly Label cameraPathName, cameraFold;
        readonly VisualElement helpPage;
        static bool followShip = true;            // new camera keys move with the player's ship (what is framed stays framed)
        static bool recordTakes;
        bool takeRecorded;
        readonly PhotoTools tools;
        readonly MonoBehaviour host;

        SpaceLevel level;
        Camera cam;
        // A movie without a player ship (HideShip, MovieModeObjects.cs): leaving it goes back to the menu.
        bool noShip;
        /// <summary>Movie > Clip settings: the clips' frame rate, resolution and shape in the inspector, until something is selected.</summary>
        bool clipSettings;
        /// <summary>Movie > AI tools (MovieModeMcp.cs): the MCP server's box over the editor, and the question a change of the AI's waits on.</summary>
        VisualElement aiPage, askBox;
        float bottomTaken = -1f;
        Action toMenu;
        ChaseCamera chase;
        bool chaseWasEnabled, savedFree, uiHidden, shotLatched, shotView, capturing;
        float playhead, clock, messageMs;
        object selected;                          // a MovieCue or a MovieCameraKey
        object dragging;                          // the marker being dragged, or this (the playhead)
        string discardArmed;
        InputKind hintsKind = (InputKind)(-1);
        readonly HashSet<int> takeTags = new HashSet<int>();
        readonly List<GameObject> takeObjects = new List<GameObject>();
        HashSet<GameObject> objectsBefore;

        public bool Active { get; private set; }
        /// <summary>A take runs: the world goes on and the player flies (FlightHud carries on under it).</summary>
        public bool Playing { get; private set; }
        public Action<bool> ButtonSound;

        static string T(string key, string english) => Localization.Extra(key, english);
        static string Num(float v, string format = "0.0#") => v.ToString(format, CultureInfo.InvariantCulture);

        public MovieMode(VisualElement hudRoot, MonoBehaviour coroutineHost)
        {
            root = hudRoot;
            host = coroutineHost;
            overlay = new VisualElement { pickingMode = PickingMode.Ignore };
            overlay.AddToClassList("photo-overlay");
            overlay.AddToClassList("movie-overlay");
            var title = OrbitViewUi.Title();
            title.text = T("movieTitle", "MOVIE MODE");
            overlay.Add(title);
            message = OrbitViewUi.Message();
            message.AddToClassList("movie-message");
            overlay.Add(message);
            hints = OrbitViewUi.Hints();
            overlay.Add(hints);
            // The camera path in the world, under the panel.
            pathView = new VisualElement { pickingMode = PickingMode.Ignore };
            pathView.AddToClassList("movie-path");
            pathView.generateVisualContent += DrawPath;
            overlay.Add(pathView);

            panel = new VisualElement();
            panel.AddToClassList("movie-panel");
            panel.AddToClassList(SafeArea.EdgeClass);

            // The transport, the editing, the recorder and the file: groups that wrap as one (a label never parts from
            // its field).
            var bar = Row();
            bar.style.marginRight = 48f;   // (the fold arrow's corner)
            var transport = Group(bar);
            playButton = Btn(transport, T("moviePlay", "PLAY (F5)"), Play, true);
            previewButton = Btn(transport, T("moviePreview", "PREVIEW (P)"), TogglePreview);
            // The built-in screen recorder: each take its own clip, named after the movie (ScreenRecorder).
            if (ScreenRecorder.Supported) recordButton = Btn(transport, "", () => { recordTakes = !recordTakes; Rebuild(); });
            // A photo of the scene as it stands, nothing of the editor in it (Enter / A too; the hint alone read as a
            // leftover of photo mode's, the user 2026-12-02).
            Btn(transport, T("inspectScreenshot", "SCREENSHOT"), () => { if (!capturing) host.StartCoroutine(Capture()); });
            timeLabel = new Label { pickingMode = PickingMode.Ignore };
            timeLabel.AddToClassList("movie-time");
            timeLabel.AddToClassList("gof-semibold");
            transport.Add(timeLabel);
            Btn(transport, "−", () => Zoom(1.6f, playhead)).AddToClassList("movie-button--small");
            Btn(transport, "+", () => Zoom(1f / 1.6f, playhead)).AddToClassList("movie-button--small");
            Btn(transport, T("movieFit", "FIT"), () => { viewStart = viewSpan = 0f; Rebuild(); });
            viewButton = Btn(transport, "", ToggleShotView);
            // What is added and changed, in three lists instead of a row of buttons each (asked for 2026-12-02: "clean
            // up the ui/buttons ... now its just a whole list of buttons"; MovieModePicks.cs, Menu): keys (the camera's
            // from this view, the time scale, the look, an object's track and key), cues, and the marker's editing.
            var add = Group(bar);
            Button keys = null, edit = null, more = null;
            keys = Btn(add, T("movieAddKey", "ADD KEY ▲"), () => Menu(keys,
                (T("movieKey", "CAMERA KEY (K)"), () => AddKey()),
                (T("movieKeyCut", "CUT (SHIFT+K)"), () => AddKey(true)),
                (T("movieCueSpeed", "SLOW MOTION"), AddSpeed),
                (T("movieEffectKey", "EFFECTS KEY"), AddEffect),
                (T("movieTrackAdd", "OBJECT TRACK"), AddTrack),
                (T("movieObjectKey", "OBJECT KEY (O)"), () => AddObjectKey()),
                // (not in a movie without a player ship: where it starts, whether new camera keys move with it)
                (noShip ? null : T("movieSetStart", "SET START"), SetStart),
                (noShip ? null : followShip ? T("movieFollowOn", "FOLLOW MY SHIP: ON") : T("movieFollowOff", "FOLLOW MY SHIP: OFF"), () => { followShip = !followShip; Rebuild(); })));
            cueButton = Btn(add, T("movieCueAdd", "ADD CUE ▲"), ToggleCueMenu);
            edit = Btn(add, T("movieEdit", "EDIT ▲"), () => Menu(edit,
                (T("movieUndo", "UNDO") + "  (Ctrl+Z)", Undo),
                (T("movieRedo", "REDO") + "  (Ctrl+Y)", Redo),
                (T("movieDuplicate", "DUPLICATE") + "  (Ctrl+D)", Duplicate),
                (T("movieDelete", "DELETE") + "  (Del)", DeleteSelected)));
            // The movie's file, and the rest in a list: a new one, opening one, the clips, the help, leaving.
            var file = Group(bar);
            file.AddToClassList("movie-collapsible");
            Label(file, T("movieName", "Name"));
            nameField = Field(file, "movie-field--name", v => { Change(); movie.name = v; });
            Btn(file, T("movieSave", "SAVE"), Save);
            more = Btn(file, T("movieMore", "MOVIE ▲"), () => Menu(more,
                (T("movieNew", "NEW"), () => Discarding("new", () => Opened(new MovieTimeline { station = Session.StationIndex }))),
                (T("movieOpen", "OPEN"), ShowFiles),
                (ScreenRecorder.Supported ? T("recordedClips", "Recorded clips").UiCaps() : null, ScreenRecorder.ShowClips),
                (ScreenRecorder.Supported ? T("movieClipSettings", "CLIP SETTINGS") : null, () => { selected = null; activeTrack = -1; clipSettings = !clipSettings; Rebuild(); }),
                (ModBuilderMcp.Supported ? T("mbAiTitle", "AI tools (MCP)").UiCaps() : null, ToggleAi),
                (T("movieHelpButton", "HELP (F1)"), ToggleHelp),
                (T("hudBack", "BACK").OgCase(), Leave)));
            panel.Add(bar);
            // The arrow at the panel's top right folds the timeline away (T).
            collapseButton = Btn(panel, "", () => SetCollapsed(!collapsed));
            collapseButton.AddToClassList("movie-collapse");
            collapseButton.tooltip = T("movieCollapse", "Fold the timeline away (T)");

            // Add cue: a list of cues started from a template (placed where the camera looks), at the button.
            void Cue(string text, Func<string> command) => cueTemplates.Add((text, command));
            Cue(T("movieCueBlank", "COMMAND"), () => "");
            Cue(T("movieCueSpawn", "SPAWN SHIP"), () => $"spawn @a {Session.ShipIndex} enemy named {NewShipName()} at {Ahead()}");
            Cue(T("movieCueFly", "FLY HERE"), () => $"npc @a {LastShipName()} goto {Ahead()}");
            Cue(T("movieCueAttack", "ATTACK ME"), () => $"npc @a {LastShipName()} attack player");
            Cue(T("movieCueFire", "FIRE GUNS"), () => $"npc @a {LastShipName()} fire for 3");
            Cue(T("movieCueMissile", "LAUNCH MISSILE"), () => $"npc @a {LastShipName()} missile{(noShip ? "" : " at player")}");
            Cue(T("movieCueCloak", "CLOAK"), () => $"npc @a {LastShipName()} cloak on");
            Cue(T("movieCueBoost", "BOOST"), () => $"npc @a {LastShipName()} boost");
            Cue(T("movieCueShot", "CAMERA SHOT"), () => $"camera @a {Here()} look ship {LastShipName()} follow");
            Cue(T("movieCueFadeOut", "FADE OUT"), () => "fade @a out 1");
            Cue(T("movieCueFadeIn", "FADE IN"), () => "fade @a in 1");
            Cue(T("movieCueBars", "LETTERBOX"), () => "letterbox @a on");
            Cue(T("movieCueTitle", "TITLE"), () => "title @a GALAXY ON FIRE 2 | " + T("movieCueSubtitle", "a film") + " for 4");
            Cue(T("movieCueRadio", "RADIO"), () => "radio @a player : " + T("movieCueRadioText", "Here they come!"));
            Cue(T("movieCueMusic", "MUSIC"), () => "music @a battle");
            Cue(T("movieCueSound", "SOUND"), () => "sound @a alarm");

            // The lanes: names at the left, the ruler and the markers at the right, the playhead over them all.
            // The list scrolls when it is higher than MaxLanesShown lanes: the bar, or the wheel over the names (over the
            // lanes the wheel zooms). The ruler and the names' top follow the scrolling.
            trackScroll = new ScrollView(ScrollViewMode.Vertical);
            trackScroll.AddToClassList("movie-track-scroll");
            trackScroll.AddToClassList("movie-collapsible");
            trackScroll.verticalScroller.valueChanged += v => ruler.style.top = namesHead.style.top = v;
            var tracks = new VisualElement();
            tracks.AddToClassList("movie-tracks");
            var names = trackNames = new VisualElement();
            names.AddToClassList("movie-track-names");
            namesHead = new VisualElement { pickingMode = PickingMode.Ignore };
            namesHead.AddToClassList("movie-names-head");
            names.Add(namesHead);
            string[] laneNames = { T("movieTrackCam", "Camera"), T("movieSubTime", "Time scale"), T("movieTrackEffects", "Effects"), T("movieTrackScene", "Shots & screen"), T("movieTrackShips", "Ships"),
                                   T("movieTrackText", "Text & radio"), T("movieTrackSound", "Sound & music"), T("movieTrackOther", "Other") };
            lanes = new VisualElement();
            lanes.AddToClassList("movie-lanes");
            ruler = new VisualElement { pickingMode = PickingMode.Ignore };
            ruler.AddToClassList("movie-ruler");
            for (int i = 0; i < laneRows.Length; i++)
            {
                var n = new Label(laneNames[i]) { pickingMode = PickingMode.Ignore };
                n.AddToClassList("movie-track-name");
                names.Add(n);
                laneLabels[i] = n;
                laneRows[i] = new VisualElement { pickingMode = PickingMode.Ignore };
                laneRows[i].AddToClassList("movie-lane");
                lanes.Add(laneRows[i]);
                if (i == (int)MovieTrack.Camera)
                {
                    // The camera's row folds like an object's; its path's lane is the one under it, the speed lane after
                    // that is its time scale.
                    n.pickingMode = PickingMode.Position;
                    // (its name: nothing selected, so the panel shows the movie's own settings, the clips' frame rate...)
                    n.RegisterCallback<PointerDownEvent>(_ => { Unfocus(); activeTrack = -1; selected = null; Rebuild(); });
                    n.AddToClassList("movie-track-name--object");
                    cameraFold = new Label { name = "movieFold" };
                    cameraFold.AddToClassList("movie-track-fold");
                    cameraFold.RegisterCallback<PointerDownEvent>(e => { e.StopPropagation(); Unfocus(); movie.cameraOpen = !movie.cameraOpen; Rebuild(); });
                    n.Add(cameraFold);
                    laneRows[i].AddToClassList("movie-lane--object");
                    cameraPathName = new Label(T("movieSubPath", "Path")) { pickingMode = PickingMode.Ignore };
                    cameraPathName.AddToClassList("movie-track-name");
                    cameraPathName.AddToClassList("movie-track-name--sub");
                    names.Add(cameraPathName);
                    cameraPath = new VisualElement { pickingMode = PickingMode.Ignore };
                    cameraPath.AddToClassList("movie-lane");
                    cameraPath.AddToClassList("movie-lane--sub");
                    lanes.Add(cameraPath);
                }
                else if (i == (int)MovieTrack.Speed)
                {
                    n.AddToClassList("movie-track-name--sub");
                    laneRows[i].AddToClassList("movie-lane--sub");
                }
            }
            endShade = new VisualElement { pickingMode = PickingMode.Ignore };
            endShade.AddToClassList("movie-end-shade");
            lanes.Insert(0, endShade);
            // A dim line per frame behind the lanes ("show dim lines for each frame on the timeline").
            frameGrid = new VisualElement { pickingMode = PickingMode.Ignore };
            frameGrid.AddToClassList("movie-frames");
            frameGrid.generateVisualContent += DrawFrames;
            lanes.Insert(0, frameGrid);
            endMark = new VisualElement { tooltip = T("movieEnd", "End of the movie (s)") };
            endMark.AddToClassList("movie-end");
            var endLine = new VisualElement { pickingMode = PickingMode.Ignore };
            endLine.AddToClassList("movie-end-line");
            endMark.Add(endLine);
            lanes.Add(ruler);   // (after the lanes: over them when the list is scrolled)
            lanes.Add(endMark);
            playheadLine = new VisualElement { pickingMode = PickingMode.Ignore };
            playheadLine.AddToClassList("movie-playhead");
            lanes.Add(playheadLine);
            lanes.RegisterCallback<PointerDownEvent>(OnLanesDown);
            lanes.RegisterCallback<PointerMoveEvent>(OnLanesMove);
            lanes.RegisterCallback<PointerUpEvent>(OnLanesUp);
            lanes.RegisterCallback<WheelEvent>(OnLanesWheel);
            lanes.RegisterCallback<GeometryChangedEvent>(_ => Rebuild());
            tracks.Add(names);
            tracks.Add(lanes);
            trackScroll.Add(tracks);
            panel.Add(trackScroll);

            inspector = Row();
            inspector.AddToClassList("movie-collapsible");
            panel.Add(inspector);
            files = Row();
            files.AddToClassList("movie-collapsible");
            files.style.display = DisplayStyle.None;
            panel.Add(files);
            // The message and the drawn camera path stay above the panel, however tall its rows wrap.
            panel.RegisterCallback<GeometryChangedEvent>(e =>
            {
                message.style.bottom = e.newRect.height + 40f;
                pathView.style.bottom = e.newRect.height + 16f;
            });
            overlay.Add(panel);
            helpPage = BuildHelp();
            overlay.Add(helpPage);
            root.Add(overlay);
            SafeArea.KeepClear(overlay);
            tools = new PhotoTools(overlay, s => ButtonSound?.Invoke(s));
            tools.Changed += BuildHints;
            tools.Tapped += () => { if (uiHidden) SetUiHidden(false); };
        }

        // ---- building blocks ----------------------------------------------------------------------------------

        static VisualElement Row()
        {
            var r = new VisualElement();
            r.AddToClassList("movie-row");
            return r;
        }

        /// <summary>Controls that stay on one line together inside a wrapping row.</summary>
        static VisualElement Group(VisualElement row)
        {
            var g = new VisualElement();
            g.AddToClassList("movie-group");
            row.Add(g);
            return g;
        }

        static void Label(VisualElement parent, string text)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList("movie-label");
            parent.Add(l);
        }

        Button Btn(VisualElement parent, string text, Action click, bool primary = false)
        {
            // (a field being typed in commits first: the inspector kept showing the marker before, its field still focused)
            var b = new Button(() => { ButtonSound?.Invoke(false); Unfocus(); click(); }) { text = text, focusable = false };
            b.AddToClassList("movie-button");
            b.AddToClassList("gof-semibold");
            if (primary) b.AddToClassList("movie-button--primary");
            b.RegisterCallback<PointerDownEvent>(_ => ButtonSound?.Invoke(true), TrickleDown.TrickleDown);
            parent.Add(b);
            return b;
        }

        /// <summary>A text field that commits on Enter or when it loses the focus; while one has the focus the camera's and the
        /// timeline's keys rest (Typing).</summary>
        TextField Field(VisualElement parent, string sizeClass, Action<string> commit)
        {
            var f = new TextField { isDelayed = true };
            f.AddToClassList("gof-field");
            f.AddToClassList("movie-field");
            if (sizeClass != null) f.AddToClassList(sizeClass);
            f.RegisterValueChangedCallback(e => commit(e.newValue));
            parent.Add(f);
            return f;
        }

        // ---- entering and leaving -----------------------------------------------------------------------------

        public static bool Available(SpaceLevel level) =>
            level != null && level.Player != null && !level.Cutscene && !GoF2Remake.Multiplayer.NetGame.Active;

        public void Enter(SpaceLevel spaceLevel, bool withoutShip = false, Action leaveToMenu = null)
        {
            if (Active || !Available(spaceLevel)) return;
            cam = Camera.main;
            if (cam == null) return;
            level = spaceLevel;
            Active = true;
            AiEnter();
            if (withoutShip) { noShip = true; toMenu = leaveToMenu; }
            if (noShip) HideShip();
            shotLatched = true;   // the Enter / A that chose it in the menu
            chase = cam.GetComponent<ChaseCamera>();
            chaseWasEnabled = chase != null && chase.enabled;
            if (chase != null) chase.enabled = false;
            ObjectDocking.CameraHeld = true;
            savedFree = PhotoSettings.Free;
            PhotoSettings.Free = true;   // Movie mode works with the free camera (the orbit has nothing to turn here)
            if (movie.station < 0) movie.station = Session.StationIndex;
            Hold(true);
            root.AddToClassList("hud-photo");
            FpsCounter.Suppressed = true;
            overlay.AddToClassList("photo-overlay--shown");
            var ship = level.Player.transform;
            float radius = 30f;
            var rs = ship.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0) { var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); radius = Mathf.Max(5f, b.extents.magnitude); }
            tools.Begin(cam, ship, () => ship != null ? ship.position : Vector3.zero, radius, FreeRangeMetres, float.NegativeInfinity,
                        () => (cam.transform.position, cam.transform.rotation), false);
            SetUiHidden(false);
            files.style.display = DisplayStyle.None;
            if (movie.station != Session.StationIndex) Say(T("movieOtherOrbit", "This movie was made in another orbit: its places are that orbit's."));
            BuildHints();
            Rebuild();
        }

        public void Exit()
        {
            if (!Active) return;
            if (Playing) StopTake();
            Active = false;
            capturing = false;
            AiExit();
            previewing = false;
            RemoveTrackSpawns();   // the tracks' own ships are the movie's, not the game's
            ReleaseFocus();
            tools.End();
            PhotoSettings.Free = savedFree;
            SetUiHidden(false);
            root.RemoveFromClassList("hud-photo");
            FpsCounter.Suppressed = false;
            overlay.RemoveFromClassList("photo-overlay--shown");
            if (chase != null) { chase.enabled = chaseWasEnabled; if (chaseWasEnabled) chase.Snap(); }
            ObjectDocking.CameraHeld = false;
            Hold(false);
            Unfocus();
        }

        /// <summary>Back / Esc. A movie without a ship has no flight to return to: the main menu.</summary>
        void Leave()
        {
            Exit();
            if (noShip) toMenu?.Invoke();
        }

        /// <summary>One of the panel's text fields has the focus (read from the panel: a field removed while focused sends no
        /// focus-out).</summary>
        bool Typing => panel.focusController?.focusedElement is VisualElement v && panel.Contains(v)
                       && (v is TextField || v.GetFirstAncestorOfType<TextField>() != null);

        void Unfocus() => panel.focusController?.focusedElement?.Blur();

        /// <summary>The world stands while the scene is set up (the pause menu's hold: time, sounds and controls).</summary>
        void Hold(bool on)
        {
            if (level != null && level.Navigation != null) level.Navigation.PauseMenuOpen = on;
        }

        // ---- every frame -------------------------------------------------------------------------------------

        /// <summary>FlightHud's Update while active. True: Movie mode had the frame (setting up); false: a take runs and the
        /// game goes on under it.</summary>
        public bool Tick()
        {
            if (!Active) return false;
            if (level == null || level.Player == null || cam == null) { Exit(); return false; }
            var kb = GoF2Remake.Multiplayer.NetChat.Keys;
            var pad = Gamepad.current;
            if (Playing)
            {
                // The clip's clock, as the cues' waits are (EventHost: real time, held while the game is paused), so the
                // camera keys and the cues stay together whatever the world's speed.
                clock += EventHost.DeltaTime;
                level.Navigation.MovieScale = movie.SpeedAt(clock);
                DriveObjects(clock);
                EventRunner.BatchTagsOf(RunName, takeTags);
                // Without a ship and without camera keys the take is filmed by hand: the free camera stays the player's.
                MovieEffects.Apply(movie, clock);   // (no effect keys: the look as it was set stays on the take)
                if (noShip && movie.keys.Count == 0)
                {
                    tools.TickFree(kb, pad, Time.unscaledDeltaTime, _ => false, out _);
                    if (tools.Free) { var (fp, fr) = tools.FreePose; cam.transform.SetPositionAndRotation(fp, PhotoTools.Rolled(fr)); ShakeCamera(clock); }
                }
                tools.LateTick(false);
                if ((kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame)
                    || clock >= movie.length) { StopTake(); return true; }
                return false;
            }
            if (ScreenRecorder.ClipsOpen) return true;   // the clips manager over it has the keys
            if (Typing)
            {
                // Typing: the keys are the field's; Esc gives them back.
                if (kb != null && kb.escapeKey.wasPressedThisFrame) Unfocus();
                kb = null;
            }
            bool panelKeys = tools.TickKeys(kb, pad, out bool backTaken);
            // Always the free camera: the photo tools' F / Camera row would switch to an orbit Movie mode doesn't drive.
            if (!PhotoSettings.Free) { PhotoSettings.Free = true; tools.RestartFree(); }
            if (!panelKeys && !backTaken)
            {
                bool back = (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
                if (back && ChoicePopup.IsOpen) { ChoicePopup.Close(); return true; }
                if (back && aiPage != null) { ToggleAi(); return true; }
                if (back && HelpOpen) { ToggleHelp(); return true; }
                if (back && previewing) { TogglePreview(); return true; }
                if (back) { Leave(); return true; }
                if ((kb != null && kb.f5Key.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame)) { Play(); return true; }
                if (kb != null) Keys(kb);
                // (P is the preview here, not the photo tools' second shutter key)
                if (OrbitViewUi.ShotPressed(kb, pad, ref shotLatched) && !capturing && !(kb != null && kb.pKey.wasPressedThisFrame)) host.StartCoroutine(Capture());
                if ((kb != null && kb.hKey.wasPressedThisFrame) || (pad != null && pad.buttonNorth.wasPressedThisFrame)) SetUiHidden(!uiHidden);
            }
            if (InputMode.Current != hintsKind) BuildHints();
            // Camera settings and the saved notice end above the timeline, whatever its height (the settings lay over
            // its first buttons at every size: the size check of 2026-12-02).
            float taken = uiHidden ? 0f : overlay.worldBound.yMax - panel.worldBound.yMin;
            if (float.IsNaN(taken) || taken < 0f) taken = 0f;
            if (Mathf.Abs(taken - bottomTaken) > 0.5f) tools.BottomTaken = bottomTaken = taken;
            if (messageMs > 0f && (messageMs -= Time.unscaledDeltaTime * 1000f) <= 0f) message.text = "";
            if (previewing) TickPreview();
            TickKeyDrag();
            DriveObjects(playhead);   // the tracks' objects where the playhead has them (the world stands)
            if (shotView && movie.CameraAt(playhead, out var p, out var r, out float fov, out float focus, Where))
            {
                View(p, r, fov, focus);
                ShakeCamera(playhead);
                tools.LateTick(false);
            }
            else
            {
                ReleaseFocus();
                // (Ctrl + Z / Y / D / S are the editor's: the free camera's Ctrl, S and D don't move it then)
                bool ctrl = kb != null && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed);
                tools.TickFree(ctrl ? null : kb, pad, Time.unscaledDeltaTime, OverControl, out bool looking);
                if (tools.Free) { var (fp, fr) = tools.FreePose; cam.transform.SetPositionAndRotation(fp, PhotoTools.Rolled(fr)); }
                overlay.EnableInClassList("photo-overlay--turning", looking && !tools.PanelOpen);
                tools.LateTick();
            }
            pathView.MarkDirtyRepaint();   // the camera moved: the path's place on the screen with it
            UpdatePlayhead();
            return true;
        }

        /// <summary>FlightHud's LateUpdate: during a take the camera keys place the camera (after the chase camera, which is off
        /// then; a camera cue's shot, later in the frame, wins while it runs).</summary>
        public void LateTick()
        {
            if (!Playing || cam == null) return;
            DriveObjects(clock);   // after the ships' own flying this frame, before the camera reads where they are
            if (movie.keys.Count == 0) return;
            if (chase != null && chase.enabled && !chase.scriptCamera) chase.enabled = false;   // a cue's "cutscene end" gave it back
            if (!movie.CameraAt(clock, out var p, out var r, out float fov, out float focus, Where)) return;
            View(p, r, fov, focus);
            ShakeCamera(clock);
        }

        void Keys(Keyboard kb)
        {
            bool shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            bool ctrl = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
            if (kb.kKey.wasPressedThisFrame) AddKey(shift);
            if (kb.oKey.wasPressedThisFrame) AddObjectKey(shift);
            if (kb.f1Key.wasPressedThisFrame) ToggleHelp();
            if (kb.vKey.wasPressedThisFrame) ToggleShotView();
            if (kb.tKey.wasPressedThisFrame) SetCollapsed(!collapsed);
            if (kb.pKey.wasPressedThisFrame) TogglePreview();
            if (kb.deleteKey.wasPressedThisFrame) DeleteSelected();
            if (ctrl && kb.sKey.wasPressedThisFrame) Save();
            if (ctrl && kb.zKey.wasPressedThisFrame) { if (shift) Redo(); else Undo(); }
            if (ctrl && kb.yKey.wasPressedThisFrame) Redo();
            if (ctrl && kb.dKey.wasPressedThisFrame) Duplicate();
            float step = shift ? 1f : Snap;   // (a frame, or a second)
            if (kb.commaKey.wasPressedThisFrame) SetPlayhead(playhead - step);
            if (kb.periodKey.wasPressedThisFrame) SetPlayhead(playhead + step);
            if (kb.homeKey.wasPressedThisFrame) SetPlayhead(0f);
            if (kb.endKey.wasPressedThisFrame) SetPlayhead(movie.length);
        }

        /// <summary>The pointer isn't the camera's: over the panel, or on a key's dot in the world (it is dragged).</summary>
        bool OverControl(Vector2 screen) => OverUi(screen) || spaceDrag != null || KeyAt(screen) != null;

        bool OverUi(Vector2 screen)
        {
            if (uiHidden) return false;
            if (ChoicePopup.IsOpen) return true;   // (a list is over anything: a press outside it closes it)
            if (OrbitViewUi.OverControl(root, null, hints, screen)) return true;
            if (panel.panel == null) return false;
            var p = RuntimePanelUtils.ScreenToPanel(panel.panel, new Vector2(screen.x, Screen.height - screen.y));
            return panel.worldBound.Contains(p) || (HelpOpen && helpPage.worldBound.Contains(p))
                   || (aiPage != null && aiPage.worldBound.Contains(p)) || (askBox != null && askBox.worldBound.Contains(p));
        }

        void SetUiHidden(bool hidden)
        {
            uiHidden = hidden;
            overlay.EnableInClassList("orbit-view--clean", hidden);
        }

        void BuildHints()
        {
            hintsKind = InputMode.Current;
            overlay.EnableInClassList("can-hover", hintsKind == InputKind.KeyboardMouse);
            OrbitViewUi.BuildHints(hints, hintsKind, new[] { "↑", "←", "↓", "→" },
                () => { ButtonSound?.Invoke(false); SetUiHidden(true); },
                () => { ButtonSound?.Invoke(false); if (!capturing) host.StartCoroutine(Capture()); },
                () => { ButtonSound?.Invoke(false); Leave(); },
                () => ButtonSound?.Invoke(true),
                null, tools.ToggleSettings, true);   // no orbit / free switch: always free
        }

        System.Collections.IEnumerator Capture()
        {
            capturing = true;
            pathView.MarkDirtyRepaint();   // the path isn't part of a screenshot
            // (saved: the photo tools' notice says where, above the timeline; "Screenshot saved." lay under it)
            yield return tools.Capture(overlay, ok => { if (!ok) Say(Localization.Get(56)); });
            capturing = false;
        }

        void Say(string text)
        {
            message.text = text;
            messageMs = 5000f;
        }

        // ---- the take ----------------------------------------------------------------------------------------

        void Play()
        {
            if (Playing) return;
            if (EventRunner.Running && !EventRunner.IsRunning(RunName)) { Say(T("movieEventBusy", "Another event is running: a take can't start.")); return; }
            EventRunner.StopText(RunName);
            string script = movie.Script();
            string error = EventRunner.Check(script);
            if (error != null) { Say(error); return; }
            ClearLastTake();
            Unfocus();
            previewing = false;
            lookTargets.Clear();
            lookLast.Clear();
            RemoveTrackSpawns();   // each take makes its ships anew (one shot down in the last take is back)
            if (HelpOpen) ToggleHelp();
            if (movie.hasStart && level.Player != null)
                level.Player.transform.SetPositionAndRotation(OrbitScale.ToUnity(movie.startPosition), movie.startRotation);
            objectsBefore = SpawnedObjects();
            Playing = true;
            clock = 0f;
            files.style.display = DisplayStyle.None;
            overlay.RemoveFromClassList("photo-overlay--shown");
            root.RemoveFromClassList("hud-photo");
            if (chase != null) { chase.enabled = movie.keys.Count == 0 && !noShip; if (chase.enabled) chase.Snap(); }
            if (noShip) HideShip();
            Hold(false);
            // Recorded from this frame on: the editor is already off the screen (no REC mark in a take). Locked: the game
            // runs at the clip's frame rate, each frame drawn is a frame of the clip (no skipped or doubled frame in a pan).
            takeRecorded = recordTakes && !ScreenRecorder.Recording && ScreenRecorder.Begin(movie.name, false, true);
            if (takeRecorded) ScreenRecorder.StopTapped += StopTake;   // the touch stop button ends the take
            string answer = EventRunner.StartText(RunName, script);
            if (!EventRunner.IsRunning(RunName)) { StopTake(); Say(answer); }
        }

        void StopTake()
        {
            if (!Playing) return;
            EventRunner.BatchTagsOf(RunName, takeTags);
            EventRunner.StopText(RunName);   // its cutscene, fade, music... end with it
            Playing = false;
            if (takeRecorded) { takeRecorded = false; ScreenRecorder.StopTapped -= StopTake; ScreenRecorder.Stop(); }
            if (level != null && level.Navigation != null) level.Navigation.MovieScale = 1f;
            ReleaseFocus();
            Hold(true);
            if (objectsBefore != null)
                foreach (var o in SpawnedObjects()) if (!objectsBefore.Contains(o)) takeObjects.Add(o);
            objectsBefore = null;
            if (chase != null) chase.enabled = false;   // after the run's "cutscene end", which gives it back
            SetPlayhead(clock);
            root.AddToClassList("hud-photo");
            overlay.AddToClassList("photo-overlay--shown");
            tools.RestartFree();   // the free camera from where the take left it
        }

        /// <summary>The last take's ships (its spawn batches) and objects go, so the next one starts on the same scene.</summary>
        void ClearLastTake()
        {
            var traffic = UnityEngine.Object.FindAnyObjectByType<Traffic>();
            if (traffic != null && takeTags.Count > 0)
                foreach (var s in traffic.Ships)
                    if (s != null && !s.Gone && s.Spec != null && s.Spec.eventTag != 0 && takeTags.Contains(s.Spec.eventTag)) s.Vanish();
            foreach (var go in takeObjects)
            {
                if (go == null) continue;
                level.Navigation?.Targets.RemoveAll(t => t.kind == Navigation.Kind.Marker && t.transform != null && t.transform.IsChildOf(go.transform));
                UnityEngine.Object.Destroy(go);
            }
            takeTags.Clear();
            takeObjects.Clear();
        }

        /// <summary>The objects /spawn placed (DebugSpawner.SpawnObject: "Debug ..." with an Obstacle).</summary>
        static HashSet<GameObject> SpawnedObjects()
        {
            var set = new HashSet<GameObject>();
            foreach (var o in UnityEngine.Object.FindObjectsByType<Obstacle>())
                if (o != null && o.gameObject.name.StartsWith("Debug ", StringComparison.Ordinal)) set.Add(o.gameObject);
            return set;
        }

        // ---- editing -----------------------------------------------------------------------------------------

        void SetPlayhead(float t)
        {
            playhead = Mathf.Clamp(Mathf.Round(t / Snap) * Snap, 0f, MovieTimeline.MaxLength);
            ShowEffects();
            if (KeepInView(playhead)) Rebuild(); else UpdatePlayhead();
        }

        void UpdatePlayhead()
        {
            bool shown = playhead >= viewStart - 1e-3f && playhead <= viewStart + ViewSpan + 1e-3f;
            playheadLine.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            playheadLine.style.left = Length.Percent(Percent(playhead));
            previewButton.EnableInClassList("movie-button--on", previewing);
            timeLabel.text = $"{Num(playhead, "0.00")} / {Num(movie.length, "0.0")} s   ·   {string.Format(T("movieFrame", "frame {0}"), Mathf.RoundToInt(playhead / Snap))}";
        }

        /// <summary>The camera's pose at the playhead: a key there is updated, else a new one ('cut': the take jumps to it
        /// instead of flying there). With "Keys follow my ship" on a new key moves with the player's ship; an updated
        /// one keeps what it was attached to. With the depth of field on Manual the key takes the focus too (a focus
        /// pull between two such keys).</summary>
        void AddKey(bool cut = false)
        {
            Change();
            var key = movie.keys.Find(k => Mathf.Abs(k.time - playhead) < Snap * 0.5f);
            string attach = key != null ? key.attach : followShip && !noShip ? "player" : "";
            if (key == null) { key = new MovieCameraKey { time = playhead, cut = cut }; movie.keys.Add(key); }
            movie.cameraOpen = true;
            key.attach = "";
            key.position = OrbitScale.ToGame(cam.transform.position);
            key.rotation = cam.transform.rotation;
            if (attach.Length > 0) MovieTimeline.Attach(key, attach, Where(attach), Where);
            key.fov = cam.fieldOfView;
            key.hasFocus = PhotoSettings.Dof == PhotoSettings.DofMode.Manual;
            key.focus = PhotoSettings.Focus;
            movie.Sort();
            selected = key;
            Rebuild();
        }

        void AddCue(string command)
        {
            Change();
            var cue = new MovieCue { time = playhead, command = command };
            movie.cues.Add(cue);
            movie.Sort();
            selected = cue;
            Rebuild();
            inspector.Q<TextField>("movieCommand")?.Focus();
        }

        /// <summary>A speed key at the playhead: slow motion from normal speed, back to normal from anything else.</summary>
        void AddSpeed()
        {
            Change();
            var key = movie.speeds.Find(k => Mathf.Abs(k.time - playhead) < Snap * 0.5f);
            if (key == null) { key = new MovieSpeedKey { time = playhead, speed = Mathf.Abs(movie.SpeedAt(playhead) - 1f) < 0.01f ? 0.25f : 1f }; movie.speeds.Add(key); }
            movie.cameraOpen = true;
            movie.Sort();
            selected = key;
            Rebuild();
        }

        void DeleteSelected()
        {
            if (selected == null) return;
            Change();
            if (selected is MovieCue c) movie.cues.Remove(c);
            else if (selected is MovieCameraKey k) (TrackOf(k)?.keys ?? movie.keys).Remove(k);
            else if (selected is MovieSpeedKey s) SpeedsOf(s).Remove(s);
            else if (selected is MovieEffectKey e) movie.effects.Remove(e);
            else if (selected is MovieTurnKey r) foreach (var t in movie.tracks) t.turns.Remove(r);
            selected = null;
            Rebuild();
        }

        void SetStart()
        {
            Change();
            var t = level.Player.transform;
            movie.hasStart = true;
            movie.startPosition = OrbitScale.ToGame(t.position);
            movie.startRotation = t.rotation;
            Say(T("movieStartSet", "Each take starts with your ship here."));
        }

        void ToggleShotView()
        {
            if (movie.keys.Count == 0 && !shotView) { Say(T("movieNoKeys", "No camera keys yet: K adds one from this view.")); return; }
            shotView = !shotView;
            if (!shotView) { previewing = false; tools.RestartFree(); }
            Rebuild();
        }

        /// <summary>A game coordinate where the camera looks, AheadMetres out ("x y z" for the commands).</summary>
        string Ahead() => Coords(cam.transform.position + cam.transform.forward * AheadMetres);
        string Here() => Coords(cam.transform.position);
        static string Coords(Vector3 unity)
        {
            var g = OrbitScale.ToGame(unity);
            return $"{Mathf.RoundToInt(g.x)} {Mathf.RoundToInt(g.y)} {Mathf.RoundToInt(g.z)}";
        }

        string NewShipName()
        {
            int n = 1;
            while (movie.cues.Exists(c => c.command.Contains("named Ship" + n + " ") || c.command.EndsWith("named Ship" + n))
                   || movie.tracks.Exists(t => t.target == "Ship" + n)) n++;
            return "Ship" + n;
        }

        /// <summary>The name of the last ship a cue spawns ("named X"), Ship1 when none.</summary>
        string LastShipName()
        {
            // The active track's ship first: its orders are what is being added.
            if (activeTrack >= 0 && activeTrack < movie.tracks.Count && movie.tracks[activeTrack].spawn.Length > 0) return movie.tracks[activeTrack].target;
            for (int i = movie.cues.Count - 1; i >= 0; i--)
            {
                var w = MovieTimeline.Clean(movie.cues[i].command).Split(' ');
                for (int j = 0; j + 1 < w.Length; j++) if (w[j] == "named") return w[j + 1];
            }
            return "Ship1";
        }

        void Save()
        {
            try
            {
                string path = movie.Save();
                dirty = false;
                Say(string.Format(T("movieSaved", "Saved: {0}"), path.Replace('\\', '/')));
            }
            catch (Exception e) { Say(e.Message); }
            Rebuild();
        }

        void ShowFiles()
        {
            files.Clear();
            files.style.display = DisplayStyle.Flex;
            Label(files, T("movieOpenWhich", "Open:"));
            var list = MovieTimeline.List();
            if (list.Count == 0) Label(files, string.Format(T("movieNoFiles", "No saved movies in {0}."), MovieTimeline.Folder.Replace('\\', '/')));
            foreach (var n in list)
            {
                string name = n;
                Btn(files, name, () => Discarding("open:" + name, () =>
                {
                    var m = MovieTimeline.Load(name);
                    if (m == null) { Say(string.Format(T("movieUnreadable", "{0} couldn't be read."), name)); return; }
                    files.style.display = DisplayStyle.None;
                    Opened(m);
                    if (movie.station >= 0 && movie.station != Session.StationIndex) Say(T("movieOtherOrbit", "This movie was made in another orbit: its places are that orbit's."));
                }));
            }
            Btn(files, T("movieClose", "CLOSE"), () => files.style.display = DisplayStyle.None);
        }

        /// <summary>Unsaved changes: the first press warns, the second goes ahead.</summary>
        void Discarding(string action, Action go)
        {
            if (dirty && discardArmed != action) { discardArmed = action; Say(T("movieUnsaved", "Unsaved changes: press again to drop them.")); return; }
            discardArmed = null;
            go();
        }

    }
}
