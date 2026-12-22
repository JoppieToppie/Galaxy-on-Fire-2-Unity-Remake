using UnityEngine;

namespace GoF2Remake.Data
{
    public static class FoldAwareLayout
    {
        public static Rect Avoid(Rect desired, Rect screen, DuoPostureState state, float gap = 12f)
        {
            if (!Settings.FoldAwareLayout || (!state.HasDivision && !state.HasOcclusion)) return desired;
            var blocked = state.HasDivision ? state.Division : Rect.zero;
            if (state.HasOcclusion) blocked = blocked.Overlaps(state.Occlusion) ? Union(blocked, state.Occlusion) : state.Occlusion;
            if (!blocked.Overlaps(desired)) return desired;
            if (state.HorizontalCrease)
                return desired.yMin >= blocked.center.y ? Move(desired, 0, blocked.yMax + gap - desired.yMin) : Move(desired, 0, blocked.yMin - gap - desired.yMax);
            return desired.xMin >= blocked.center.x ? Move(desired, blocked.xMax + gap - desired.xMin, 0) : Move(desired, blocked.xMin - gap - desired.xMax, 0);
        }
        public static Rect CameraViewport(Rect screen, DuoPostureState state)
        {
            if (!Settings.FoldAwareLayout || !state.HasDivision || !state.HorizontalCrease) return screen;
            return new Rect(screen.x, state.Division.yMax, screen.width, screen.yMax - state.Division.yMax);
        }
        static Rect Move(Rect r, float x, float y) => new Rect(Mathf.Clamp(r.x + x, 0, Mathf.Max(0, Screen.width - r.width)), Mathf.Clamp(r.y + y, 0, Mathf.Max(0, Screen.height - r.height)), r.width, r.height);
        static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Min(a.xMin,b.xMin), Mathf.Min(a.yMin,b.yMin), Mathf.Max(a.xMax,b.xMax), Mathf.Max(a.yMax,b.yMax));
    }
}
