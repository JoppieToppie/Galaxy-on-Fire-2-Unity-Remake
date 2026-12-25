// TextMarquee.cs
// Modified: a one-line label inside a clipping box: centred and still when it fits; else it slides to its end and back,
// holding a moment at each end, starting again from its first letter whenever it was hidden or its text changed. The label
// is placed by hand (absolute, its text's own width): laid out by its box, it was squeezed to it. Used by the Debug page's
// item grids (CheatsCatalog) and by the options' drop-downs (ChoiceRow).

using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public static class TextMarquee
    {
        const float HoldMs = 1200f, Speed = 40f;   // px per second
        const long TickMs = 33;

        /// <summary>'label' (a child of 'clip') slides inside 'clip' when wider than it; when it fits it is centred, or
        /// (Modified: 'centre' false, a text field's placeholder) at the left.</summary>
        public static void Attach(VisualElement clip, Label label, bool centre = true)
        {
            clip.style.overflow = Overflow.Hidden;
            label.style.position = Position.Absolute;
            label.style.top = 0f;
            label.style.bottom = 0f;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.style.unityTextAlign = TextAnchor.MiddleLeft;
            label.style.transitionDuration = new StyleList<TimeValue>(new System.Collections.Generic.List<TimeValue> { new TimeValue(0f) });
            float ms = 0f, textW = 0f, measuredSize = -1f, lastTime = Time.unscaledTime;
            bool sliding = false;
            string measured = null;

            // MeasureTextSize lays the text out, so it runs only when the text changes (a grid of item cells measured every
            // one of them 30 times a second) or when the box was laid out again (a font size with it: .ui-large).
            bool Measure()
            {
                string t = label.text ?? "";
                float size = label.resolvedStyle.fontSize;
                if (t == measured && measuredSize == size) return true;
                float w = label.MeasureTextSize(t, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                if (float.IsNaN(w)) return false;
                measured = t;
                measuredSize = size;
                textW = w;
                ms = 0f;   // a new text starts sliding from its beginning
                label.style.width = textW + 2f;
                return true;
            }

            void Tick(float elapsedMs)
            {
                if (!Shown(clip)) { ms = 0f; if (sliding) label.style.left = 0f; return; }
                float clipW = clip.layout.width;
                if (float.IsNaN(clipW) || clipW <= 0f || !Measure()) return;
                float over = textW + 2f - clipW;
                sliding = over > 1f;
                if (!sliding) { label.style.left = centre ? (clipW - textW - 2f) * 0.5f : 0f; ms = 0f; return; }
                float travel = over / Speed * 1000f;
                ms = (ms + elapsedMs) % (2f * (HoldMs + travel));
                float t = ms, x;
                if (t < HoldMs) x = 0f;
                else if ((t -= HoldMs) < travel) x = t / travel;
                else if ((t -= travel) < HoldMs) x = 1f;
                else x = 1f - (t - HoldMs) / travel;
                label.style.left = -over * Mathf.SmoothStep(0f, 1f, x);
            }

            label.schedule.Execute(() =>
            {
                float now = Time.unscaledTime;
                Tick(Mathf.Clamp(now - lastTime, 0f, 0.25f) * 1000f);
                lastTime = now;
            }).Every(TickMs);
            clip.RegisterCallback<GeometryChangedEvent>(_ => { measured = null; Tick(0f); });   // placed at once, not a tick later
        }

        static bool Shown(VisualElement e)
        {
            if (e.panel == null) return false;
            for (var v = e; v != null; v = v.parent)
                if (v.resolvedStyle.display == DisplayStyle.None) return false;
            return true;
        }
    }
}
