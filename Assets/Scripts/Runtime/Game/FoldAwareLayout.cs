using UnityEngine;

namespace GoF2Remake.Data
{
    public static class FoldAwareLayout
    {
        public static Rect Avoid(Rect desired, Rect screen, DuoPostureState state, float gap = 12f)
        {
            if (!Settings.FoldAwareLayout || (!state.HasDivision && !state.HasOcclusion)) return desired;
            Rect result = desired;
            if (state.HasDivision && result.Overlaps(state.Division)) result = MoveAway(result, state.Division, state.HorizontalCrease, gap);
            if (state.HasOcclusion && result.Overlaps(state.Occlusion)) result = MoveAway(result, state.Occlusion, state.HorizontalCrease, gap);
            return result;
        }
        public static Rect CameraViewport(Rect screen, DuoPostureState state)
        {
            if (!Settings.FoldAwareLayout || !state.HasDivision || !state.HorizontalCrease) return screen;
            return new Rect(screen.x, state.Division.yMax, screen.width, screen.yMax - state.Division.yMax);
        }
        static Rect Move(Rect r, float x, float y) => new Rect(Mathf.Clamp(r.x + x, 0, Mathf.Max(0, Screen.width - r.width)), Mathf.Clamp(r.y + y, 0, Mathf.Max(0, Screen.height - r.height)), r.width, r.height);
        static Rect MoveAway(Rect r, Rect blocked, bool horizontal, float gap) => horizontal
            ? r.yMin >= blocked.center.y ? Move(r, 0, blocked.yMax + gap - r.yMin) : Move(r, 0, blocked.yMin - gap - r.yMax)
            : r.xMin >= blocked.center.x ? Move(r, blocked.xMax + gap - r.xMin, 0) : Move(r, blocked.xMin - gap - r.xMax, 0);
    }
}
