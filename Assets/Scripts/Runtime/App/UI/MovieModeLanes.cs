// MovieModeLanes.cs
// MovieMode: Movie mode's timeline view (MovieMode.cs has the fields and the frame): the ruler, the lanes' markers, and the pointer on the lanes (the playhead, a marker dragged, the view slid). (part of the partial MovieMode; its fields are in MovieMode.cs).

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
    public partial class MovieMode
    {
        // ---- the timeline view -------------------------------------------------------------------------------
        readonly Dictionary<(VisualElement lane, int bucket), List<float>> markerTimes = new();

        void Rebuild()
        {
            if (!dirty) discardArmed = null;
            markerTimes.Clear();
            movie.FitLength();
            nameField.SetValueWithoutNotify(movie.name);
            viewButton.text = shotView ? T("movieViewShot", "VIEW: KEYS (V)") : T("movieViewFree", "VIEW: FREE (V)");
            viewButton.EnableInClassList("movie-button--on", shotView);
            collapseButton.text = collapsed ? "▲" : "▼";
            panel.EnableInClassList("movie-panel--collapsed", collapsed);
            panel.EnableInClassList("movie-panel--no-ship", noShip);
            if (recordButton != null)
            {
                recordButton.text = recordTakes ? T("movieRecordOn", "RECORD TAKES: ON") : T("movieRecordOff", "RECORD TAKES: OFF");
                recordButton.EnableInClassList("movie-button--on", recordTakes);
            }
            // The ruler: about ten labels whatever the window's span.
            viewStart = Mathf.Clamp(viewStart, 0f, Mathf.Max(0f, MovieTimeline.MaxLength - ViewSpan));
            float span = ViewSpan, viewEnd = viewStart + span;
            ruler.Clear();
            float[] steps = { 0.1f, 0.2f, 0.5f, 1f, 2f, 5f, 10f, 15f, 30f, 60f, 120f, 300f };
            float step = steps[steps.Length - 1];
            foreach (var s in steps) if (span / s <= 12f) { step = s; break; }
            for (float t = Mathf.Ceil(viewStart / step - 1e-3f) * step; t < viewEnd - 1e-3f; t += step)
            {
                var tick = new Label(Num(Mathf.Abs(t), step < 1f ? "0.0" : "0") + " s") { pickingMode = PickingMode.Ignore };
                tick.AddToClassList("movie-tick");
                tick.style.left = Length.Percent(Percent(t));
                ruler.Add(tick);
            }
            foreach (var row in laneRows) row.Clear();
            cameraPath.Clear();
            frameGrid.MarkDirtyRepaint();
            // The camera's row shows its sub-tracks' markers; unfolded, they are edited on the path's and the time scale's lanes.
            for (int pass = 0; pass < (movie.cameraOpen ? 2 : 1); pass++)
            {
                bool summary = pass == 0;
                foreach (var k in movie.keys) Marker(summary ? laneRows[(int)MovieTrack.Camera] : cameraPath, k, k.time, k.cut ? "movie-marker--cut" : "movie-marker--key", summary);
                foreach (var k in movie.speeds) Marker(laneRows[(int)(summary ? MovieTrack.Camera : MovieTrack.Speed)], k, k.time, "movie-marker--speed", summary);
            }
            cameraFold.text = movie.cameraOpen ? "▼" : "▶";
            cameraPath.style.display = cameraPathName.style.display = movie.cameraOpen ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var k in movie.effects) Marker(laneRows[(int)MovieTrack.Effects], k, k.time, "movie-marker--effect");
            BuildObjectLanes();
            // A cue naming a track's ship is on that ship's lanes (its spawn, its orders), the others by their kind.
            foreach (var c in movie.cues) if (TrackNaming(c.command) < 0) Marker(laneRows[(int)MovieTimeline.TrackOf(c.command)], c, c.time, null);
            // A cue lane without a cue isn't shown (the camera's always is): the panel stays as low as the movie allows.
            int shown = 1 + (movie.cameraOpen ? 1 : 0) + objectRows.Count + subLanes.Count;
            for (int i = 1; i < laneRows.Length; i++)
            {
                laneRows[i].style.display = laneLabels[i].style.display = laneRows[i].childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (laneRows[i].childCount > 0) shown++;
            }
            trackScroll.style.height = RulerHeight + LaneHeight * Mathf.Min(shown, MaxLanesShown);
            float end = Percent(movie.length);
            endMark.style.display = end >= 0f && end <= 100f ? DisplayStyle.Flex : DisplayStyle.None;
            endMark.style.left = Length.Percent(end);
            endMark.EnableInClassList("movie-end--selected", selected == EndItem);
            endShade.style.left = Length.Percent(Mathf.Clamp(end, 0f, 100f));
            UpdatePlayhead();
            BuildInspector();
        }
        /// <summary>'summary': an object track's own row, which shows its sub-tracks' markers and isn't edited.</summary>
        void Marker(VisualElement lane, object item, float time, string kind, bool summary = false)
        {
            if (time < viewStart - 1e-3f || time > viewStart + ViewSpan + 1e-3f) return;   // outside the lanes' window
            var m = new VisualElement { userData = item };
            m.AddToClassList("movie-marker");
            if (kind != null) m.AddToClassList(kind);
            if (item == selected) m.AddToClassList("movie-marker--selected");
            if (summary) { m.AddToClassList("movie-marker--summary"); m.pickingMode = PickingMode.Ignore; }
            m.style.left = Length.Percent(Percent(time));
            int stacked = 0;
            float width = ViewSpan * 0.006f;
            int bucket = Mathf.FloorToInt((time - viewStart) / width);
            for (int b = bucket - 1; b <= bucket + 1 && stacked < 3; b++)
                if (markerTimes.TryGetValue((lane, b), out var times))
                    foreach (float other in times)
                        if (Mathf.Abs(other - time) < width && ++stacked == 3) break;
            if (!markerTimes.TryGetValue((lane, bucket), out var group)) markerTimes[(lane, bucket)] = group = new List<float>();
            group.Add(time);
            if (stacked > 0) { m.style.top = 6f + Mathf.Min(stacked, 2) * 5f; m.style.marginLeft = -6f + Mathf.Min(stacked, 3) * 6f; }
            if (item is MovieCue c) m.tooltip = MovieTimeline.Clean(c.command);
            else if (item is MovieSpeedKey s) m.tooltip = "x" + Num(s.speed, "0.##");
            else if (item is MovieTurnKey r) m.tooltip = $"{Num(r.turn.x, "0.#")} / {Num(r.turn.y, "0.#")} / {Num(r.turn.z, "0.#")}";
            lane.Add(m);
        }
        float TimeAt(Vector2 panelPosition)
        {
            var local = lanes.WorldToLocal(panelPosition);
            float w = Mathf.Max(1f, lanes.layout.width);
            return Mathf.Clamp(Mathf.Round((viewStart + local.x / w * ViewSpan) / Snap) * Snap, 0f, MovieTimeline.MaxLength);
        }
        /// <summary>The time under the pointer as it is (sliding the view keeps it there).</summary>
        float RawTimeAt(Vector2 panelPosition) => viewStart + lanes.WorldToLocal(panelPosition).x / Mathf.Max(1f, lanes.layout.width) * ViewSpan;
        void OnLanesDown(PointerDownEvent e)
        {
            Unfocus();   // a field being typed in commits first (and the inspector may rebuild)
            if (e.button != 0)
            {
                // The right or middle button slides the view (it isn't bound to the movie's length).
                panning = true;
                if (viewSpan <= 0f) viewSpan = ViewSpan;   // (the fitted view would change under the drag)
                panAnchor = RawTimeAt(e.position);
                lanes.CapturePointer(e.pointerId);
                e.StopPropagation();
                return;
            }
            previewing = false;
            dragChanged = false;
            var target = e.target as VisualElement;
            if (target == endMark)
            {
                selected = dragging = EndItem;
                Rebuild();
            }
            else if (target != null && target.ClassListContains("movie-marker"))
            {
                selected = target.userData;
                activeTrack = selected is MovieCue ? activeTrack : TrackIndexOf(selected);
                dragging = selected;
                SetPlayhead(TimeOf(selected));
                Rebuild();
            }
            else
            {
                dragging = this;
                SetPlayhead(TimeAt(e.position));
            }
            lanes.CapturePointer(e.pointerId);
            e.StopPropagation();
        }
        void OnLanesMove(PointerMoveEvent e)
        {
            if (panning && lanes.HasPointerCapture(e.pointerId))
            {
                viewStart += panAnchor - RawTimeAt(e.position);
                Rebuild();
                return;
            }
            if (dragging == null || !lanes.HasPointerCapture(e.pointerId)) return;
            float t = TimeAt(e.position);
            if (dragging == (object)this) { SetPlayhead(t); return; }
            if (TimeOf(dragging) == t) return;
            if (!dragChanged) { dragChanged = true; Change(); }   // one undo step for the whole drag
            if (dragging == EndItem) { SetEnd(t); return; }
            SetTime(dragging, t);
            SetPlayhead(t);
            Rebuild();
        }
        void OnLanesUp(PointerUpEvent e)
        {
            if (!lanes.HasPointerCapture(e.pointerId)) return;
            lanes.ReleasePointer(e.pointerId);
            panning = false;
            if (dragging != null && dragging != (object)this) { movie.Sort(); Rebuild(); }
            dragging = null;
        }
    }
}
