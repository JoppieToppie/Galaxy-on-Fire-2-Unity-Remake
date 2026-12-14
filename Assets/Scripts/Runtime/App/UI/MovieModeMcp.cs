// MovieModeMcp.cs
// Movie mode for the player's AI assistant (MovieMode.cs has the fields and the frame), asked for 2026-12-02: "add full
// mcp support to it as well so user can make movies using llms or llms can make full movies". The Mod Builder's MCP
// server (ModBuilderMcp) also runs while Movie mode is open and offers the movie tools then (ModBuilderMcpMovie.cs);
// this part is what those tools call (External..., as the builder's screens have), the question a change may wait on
// (the server's permission modes) and Movie > AI tools: a box over the editor with the server's switch, permissions and
// the setup text to copy ("put all mcp stuff under a popup, not all in the timeline window").
// docs/notes/mod-builder-mcp.md "Movie mode".

using System;
using GoF2Remake.Data;
using GoF2Remake.Events;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public sealed partial class MovieMode
    {
        /// <summary>The Movie mode that is open now (the MCP server runs while there is one); null: none.</summary>
        public static MovieMode Live { get; private set; }

        void AiEnter()
        {
            Live = this;
            ModBuilderMcpPump.Ensure();
            ModBuilderMcp.Changed += AiChanged;
        }

        void AiExit()
        {
            if (Live == this) Live = null;
            ModBuilderMcp.Changed -= AiChanged;
            ExternalCancelAsk();
            if (aiPage != null) ToggleAi();
        }

        void AiChanged()
        {
            if (Active && aiPage != null) BuildAi();
        }

        // ---- Movie > AI tools ----------------------------------------------------------------------------------------

        /// <summary>Movie > AI tools: the box opened or closed (Esc closes it too).</summary>
        void ToggleAi()
        {
            if (aiPage != null) { aiPage.RemoveFromHierarchy(); aiPage = null; return; }
            if (HelpOpen) ToggleHelp();
            aiPage = new VisualElement();
            aiPage.AddToClassList("movie-help");
            aiPage.style.left = aiPage.style.right = Length.Percent(27f);   // (a few controls: narrower than the help page)
            overlay.Add(aiPage);
            BuildAi();
        }

        /// <summary>The box's rows: what it is, the server's switch and state, the permissions, the setup to copy (the Mod
        /// Builder's AI tools tab has the rest: the port, a new token, other apps).</summary>
        void BuildAi()
        {
            aiPage.Clear();
            var head = Row();
            var title = new Label(T("mbAiTitle", "AI tools (MCP)").UiCaps());
            title.AddToClassList("movie-help-title");
            title.AddToClassList("gof-semibold");
            head.Add(title);
            Btn(head, T("movieClose", "CLOSE"), ToggleAi);
            aiPage.Add(head);
            void Line(string text)
            {
                if (string.IsNullOrEmpty(text)) return;
                var l = new Label(text);
                l.AddToClassList("movie-help-text");
                l.style.whiteSpace = WhiteSpace.Normal;
                l.style.marginBottom = 8f;
                aiPage.Add(l);
            }
            Line(T("movieAiIntro", "Your own AI assistant (an MCP app) can build, watch and record this movie while Movie mode is open. The game sends nothing anywhere."));
            if (!ModBuilderMcp.Supported) { Line(T("mbAiWindowsOnly", "The MCP server is only on Windows for now.")); return; }
            var row = Row();
            aiPage.Add(row);
            var server = Group(row);
            Label(server, T("mbAiServer", "MCP server"));
            Pick(server, new[] { T("mbOff", "Off"), T("mbOn", "On") }, ModBuilderMcp.Enabled ? 1 : 0, i => ModBuilderMcp.Enabled = i == 1);
            var permissions = Group(row);
            Label(permissions, T("mbAiPermissions", "Permissions"));
            Pick(permissions, new[] { T("mbAiPermRead", "Read only"), T("mbAiPermAsk", "Ask always"), T("mbAiPermRemove", "Ask to remove"), T("mbAiPermAll", "Yes to everything") },
                 (int)ModBuilderMcp.Permission, i => ModBuilderMcp.Permission = (ModBuilderMcp.Permissions)i);
            Line(ModBuilderMcp.Problem ?? (ModBuilderMcp.Running ? string.Format(T("mbAiListening", "Listening on {0} (this computer only)."), ModBuilderMcp.Url)
                                           : ModBuilderMcp.Enabled ? T("mbAiStarting", "Starting…") : T("mbAiOff", "The MCP server is off.")));
            if (ModBuilderMcp.Running && ModBuilderMcp.ClientName != null)
                Line(string.Format(T("mbAiClient", "Connected: {0}, last request {1:HH:mm:ss}."), ModBuilderMcp.ClientName, ModBuilderMcp.LastRequest));
            var copyRow = Row();
            aiPage.Add(copyRow);
            string copy = T("mbAiCopy", "Copy").UiCaps();
            Btn(copyRow, copy + ": CLAUDE CODE", () => { GUIUtility.systemCopyBuffer = ModBuilderMcp.ClaudeCodeCommand; Say(T("mbCopied", "Copied.")); });
            Btn(copyRow, copy + ": URL + TOKEN", () => { GUIUtility.systemCopyBuffer = $"http://127.0.0.1:{ModBuilderMcp.Port}/mcp\nAuthorization: Bearer {ModBuilderMcp.Token}"; Say(T("mbCopied", "Copied.")); });
        }

        // ---- the question a change waits on --------------------------------------------------------------------------

        /// <summary>Asks the player (Yes / No / Yes to everything), over the editor. 'details': what would change, a line
        /// each (asked for 2026-12-02: "can we show what it want to edit? now its very unclear").</summary>
        internal void ExternalAsk(string title, string text, Action<bool> answer, Action allowAll = null, string details = null)
        {
            ExternalCancelAsk();
            if (uiHidden) SetUiHidden(false);
            if (aiPage != null) ToggleAi();   // (the question takes its place)
            askBox = new VisualElement();
            askBox.AddToClassList("movie-help");
            askBox.style.top = 170f;   // (under the hints' row)
            var head = new Label(title);
            head.AddToClassList("movie-help-title");
            head.AddToClassList("gof-semibold");
            askBox.Add(head);
            var body = new Label(text);
            body.AddToClassList("movie-help-text");
            askBox.Add(body);
            if (!string.IsNullOrEmpty(details))
                foreach (string line in details.Split('\n'))
                {
                    var l = new Label("•  " + line);
                    l.AddToClassList("movie-help-text");
                    l.style.whiteSpace = WhiteSpace.Normal;
                    askBox.Add(l);
                }
            var row = Row();
            void Done(Action act) { ExternalCancelAsk(); act(); }
            Btn(row, Localization.Get(134).UiCaps(), () => Done(() => answer(true)), true);
            Btn(row, Localization.Get(135).UiCaps(), () => Done(() => answer(false)));
            if (allowAll != null) Btn(row, T("mbAiYesAll", "Yes to everything").UiCaps(), () => Done(allowAll));
            askBox.Add(row);
            overlay.Add(askBox);
        }

        internal void ExternalCancelAsk()
        {
            askBox?.RemoveFromHierarchy();
            askBox = null;
        }

        // ---- what the tools read -------------------------------------------------------------------------------------

        internal MovieTimeline ExternalMovie => movie;
        internal bool ExternalDirty => dirty;
        internal bool ExternalNoShip => noShip;
        internal bool ExternalKeysView => shotView;
        internal float ExternalPlayhead => playhead;
        /// <summary>The running take's clock (the clip's seconds).</summary>
        internal float ExternalClock => clock;
        internal Camera ExternalCamera => cam;
        internal World.SpaceLevel ExternalLevel => level;
        /// <summary>A frame of the clips' frame rate, in seconds.</summary>
        internal static float ExternalFrame => Snap;

        // ---- what the tools do -----------------------------------------------------------------------------------------

        /// <summary>The movie replaced by an edited one: an undo step, its markers on frames. Null, or why not.</summary>
        internal string ExternalEdit(MovieTimeline edited, string what)
        {
            if (Playing) return "A take is running: movie_stop first.";
            Change();
            if (edited.station < 0) edited.station = movie.station;
            edited.SnapTimes(Snap);
            movie = edited;
            selected = null;   // (the markers are new objects)
            if (activeTrack >= movie.tracks.Count) activeTrack = -1;
            lookTargets.Clear();
            playhead = Mathf.Min(playhead, MovieTimeline.MaxLength);
            Rebuild();
            Say(string.Format(T("mbAiChanged", "AI: {0}"), what));
            return null;
        }

        internal bool ExternalUndo(bool redo)
        {
            if (Playing || (redo ? MovieMode.redo : undo).Count == 0) return false;
            if (redo) Redo(); else Undo();
            return true;
        }

        /// <summary>Another movie in the editor (movie_open, movie_new).</summary>
        internal void ExternalOpen(MovieTimeline m)
        {
            if (Playing) StopTake();
            if (m.station < 0) m.station = Session.StationIndex;
            Opened(m);
        }

        /// <summary>Saved to the Movies folder: the path, or null and why not.</summary>
        internal string ExternalSave(out string error)
        {
            error = null;
            try
            {
                string path = movie.Save();
                dirty = false;
                Rebuild();
                return path;
            }
            catch (Exception e) { error = e.Message; return null; }
        }

        /// <summary>The playhead at 'time' (kept: null) and what the screen shows there: the camera keys' view, or the free
        /// camera, put at a pose (Unity space) when one is given.</summary>
        internal void ExternalView(float? time, bool keysView, Vector3? position, Quaternion? rotation, float? fov)
        {
            if (Playing) return;
            previewing = false;
            if (time.HasValue) SetPlayhead(time.Value);
            shotView = keysView && movie.keys.Count > 0;
            if (!shotView)
            {
                ReleaseFocus();
                if (position.HasValue || rotation.HasValue)
                    cam.transform.SetPositionAndRotation(position ?? cam.transform.position, rotation ?? cam.transform.rotation);
                if (fov.HasValue) PhotoSettings.Fov = Mathf.Clamp(fov.Value, PhotoSettings.MinFov, PhotoSettings.MaxFov);
                tools.RestartFree();   // (from the camera's pose)
            }
            Rebuild();
        }

        /// <summary>The editor's panels off the screen for a picture, and back.</summary>
        internal void ExternalHideUi(bool hidden) { if (!Playing) SetUiHidden(hidden); }

        /// <summary>A take from the start (recorded as a clip or not). Null, or why it didn't start.</summary>
        internal string ExternalPlay(bool record)
        {
            if (Playing) return "A take is running already.";
            if (record && !ScreenRecorder.Supported) return "Recording is unavailable.";
            if (record && ScreenRecorder.Recording) return "A recording is already running.";
            bool players = recordTakes;   // (Record takes stays as the player set it)
            recordTakes = record && ScreenRecorder.Supported;
            message.text = "";
            try { Play(); }
            finally { recordTakes = players; }
            if (Playing && record && !takeRecorded) return "The take is playing but recording failed to start.";
            return Playing ? null : message.text.Length > 0 ? message.text : "The take didn't start.";
        }

        internal void ExternalStop() => StopTake();

        /// <summary>The clips' frame rate (an index of Settings.RecordFrameRates): the markers move onto its frames, an undo step.</summary>
        internal void ExternalFrameRate(int index)
        {
            if (index == Settings.RecordFrameRate) return;
            Change();
            Settings.RecordFrameRate = index;
            movie.SnapTimes(Snap);
            SetPlayhead(playhead);
            Rebuild();
        }

    }
}
