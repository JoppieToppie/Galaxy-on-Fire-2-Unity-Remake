// HyperJumpTimeline.cs
// Remake, experimental (the user's request, 2026-12-12; Options > Cosmetics "Seamless planet travel", Settings.SeamlessPlanetJump):
// the planet jump (PlayerEgo::dockToPlanet: sound 5, straight on at 8 u/ms for 3 s, then the next orbit loads) as one
// unbroken flight into the next orbit, at most 8 s from the start to the stop. This is its clock, plain C# (World.HyperJump
// flies it, Visuals.HyperWarpPass draws its warp):
//   spool       0 .. SpoolMs        the ship computer's "Activating hyperdrive." (RADIO_0_12), the ship turns onto the
//                                   planet at its own speed while the next orbit's tables, sky and models load
//   accelerate  .. SwapMs           the speed climbs from the ship's own to PeakSpeed as the cube of the time (ever harder);
//                                   past ClearUnits from the start (30 km on the HUD) the orbit's ships are gone
//   swap        SwapMs              at the peak, the warp at its fullest, the next orbit takes over (SpaceLevel.SwapScene)
//                                   with nothing to hide it: everything on the screen goes on as it was (no flash)
//   decelerate  .. TotalMs          from far out the speed falls to the ship's own as the cube of the time left, ending
//                                   before the station, facing the planet flown at (OrbitLayout.PlanetArrivalPose); the next
//                                   orbit's ships show on the radar within RevealUnits (30 km)
// The planet flown at grows the whole way as a real one would (PlanetSize: its size against the way left, as the eye sees a
// thing it closes in on), from the size it has in the orbit left to its own at the stop; the orbit left's shrink behind
// (LeaveSize).
// Distances in game units (0.05 m each; the HUD's metres are units / 16, Navigation.FormatDistance), speeds in units / ms.

using UnityEngine;

namespace GoF2Remake.Data
{
    public static class HyperJumpTimeline
    {
        public const float SpoolMs = 1600f, AccelerateMs = 2200f, DecelerateMs = 4000f;
        public const float SwapMs = SpoolMs + AccelerateMs, TotalMs = SwapMs + DecelerateMs;
        /// <summary>The speed at the swap: 1200 u/ms (60 km/s in the scene; 75 km of the HUD a second).</summary>
        public const float PeakSpeed = 1200f;
        /// <summary>30 km on the HUD (units / 16 = metres): past it the orbit left loses its ships, within it the next one's show.</summary>
        public const float ClearUnits = 480000f, RevealUnits = 480000f;
        /// <summary>The sky's hand-over to the next orbit's (SpaceSky's blend) runs through the acceleration's second half.</summary>
        const float SkyBlendFrom = 0.45f;

        // ---- the speed ---------------------------------------------------------------------------------------------

        /// <summary>The speed 'ms' into the jump, the ship's own being 'cruise' before it and 'arrival' after it.</summary>
        public static float Speed(float ms, float cruise, float arrival)
        {
            if (ms <= SpoolMs) return cruise;
            if (ms <= SwapMs) { float x = (ms - SpoolMs) / AccelerateMs; return cruise + (PeakSpeed - cruise) * x * x * x; }
            float u = Mathf.Clamp01((ms - SwapMs) / DecelerateMs);
            float left = 1f - u;
            return arrival + (PeakSpeed - arrival) * left * left * left;
        }

        /// <summary>How far the ship has come from its start (units), up to the swap.</summary>
        public static float Departed(float ms, float cruise)
        {
            ms = Mathf.Clamp(ms, 0f, SwapMs);
            if (ms <= SpoolMs) return cruise * ms;
            float t = ms - SpoolMs, x = t / AccelerateMs;
            return cruise * ms + (PeakSpeed - cruise) * AccelerateMs * x * x * x * x / 4f;
        }

        /// <summary>The way from the swap to the arrival point (units): where the next orbit starts the ship.</summary>
        public static float ArrivalWay(float arrival) => arrival * DecelerateMs + (PeakSpeed - arrival) * DecelerateMs / 4f;

        /// <summary>How far the ship still is from the arrival point 'ms' into the jump (after the swap).</summary>
        public static float Remaining(float ms, float arrival)
        {
            float u = Mathf.Clamp01((ms - SwapMs) / DecelerateMs);
            float left = 1f - u;
            return arrival * DecelerateMs * left + (PeakSpeed - arrival) * DecelerateMs * left * left * left * left / 4f;
        }

        // ---- the look ----------------------------------------------------------------------------------------------

        // The look crests at the swap (the user, 2026-12-13: the stretched picture snapped back to normal there): each curve
        // levels off into it (Rise, no change at the swap itself) and leaves it slowly (Release), so the next orbit takes over
        // in the one moment nothing on the screen moves; the camera's push goes from pressed back to thrown forward through
        // the deceleration, not in one frame.

        /// <summary>0..1 over 'x' 0..1, flat at both ends (smoothstep).</summary>
        static float Rise(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>1..0 over 'v' 0..1, flat at both ends: (1 - v)^n (1 + n v); the higher 'n', the sooner it falls.</summary>
        static float Release(float v, float n) { v = Mathf.Clamp01(v); return Mathf.Pow(1f - v, n) * (1f + n * v); }

        /// <summary>The warp's strength 0..1: a shimmer as the drive spools, full at the swap, gone at the stop.</summary>
        public static float Warp(float ms)
        {
            if (ms <= 0f || ms >= TotalMs) return 0f;
            if (ms <= SpoolMs) { float s = ms / SpoolMs; return 0.22f * s * s; }
            if (ms <= SwapMs) return Mathf.Lerp(0.22f, 1f, Rise((ms - SpoolMs) / AccelerateMs));
            return Release((ms - SwapMs) / DecelerateMs, 3f);
        }

        /// <summary>The field of view added (degrees): drawn in a little as the drive spools, flung wide by the acceleration,
        /// back as the ship slows.</summary>
        public static float FovAdd(float ms)
        {
            if (ms <= 0f || ms >= TotalMs) return 0f;
            if (ms <= SpoolMs) return -4f * Mathf.Sin(ms / SpoolMs * Mathf.PI * 0.5f);
            if (ms <= SwapMs) return Mathf.Lerp(-4f, 32f, Rise((ms - SpoolMs) / AccelerateMs));
            return 32f * Release((ms - SwapMs) / DecelerateMs, 4f);
        }

        /// <summary>Where the camera wants to be along the ship (metres, + ahead): pressed back as it accelerates, eased out of
        /// that and thrown forward past the ship's tail as it brakes (the hull pushed back at the viewer), settled at the stop.</summary>
        public static float CameraPush(float ms)
        {
            if (ms <= SpoolMs || ms >= TotalMs) return 0f;
            if (ms <= SwapMs) return -7f * Rise((ms - SpoolMs) / AccelerateMs);
            float u = (ms - SwapMs) / DecelerateMs;
            float thrown = Mathf.Sin(Mathf.PI * Mathf.Clamp01(u / 0.75f));
            return -7f * Release(u / 0.35f, 3f) + 4f * thrown * thrown;
        }

        /// <summary>How much of the next orbit's sky shows (SpaceSky's _SkyBlend) before the swap.</summary>
        public static float SkyBlend(float ms)
        {
            if (ms <= SpoolMs) return 0f;
            float x = (ms - SpoolMs) / AccelerateMs;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SkyBlendFrom, 1f, x));
        }

        // ---- the planets ---------------------------------------------------------------------------------------------

        /// <summary>The whole way from the start to the stop (units).</summary>
        public static float TotalWay(float cruise, float arrival) => Departed(SwapMs, cruise) + ArrivalWay(arrival);

        /// <summary>The way left to the stop 'ms' into the jump, 'departed' flown so far (units).</summary>
        public static float WayLeft(float ms, float departed, float cruise, float arrival) =>
            ms < SwapMs ? Mathf.Max(0f, Departed(SwapMs, cruise) - departed) + ArrivalWay(arrival) : Remaining(ms, arrival);

        /// <summary>The distance at which the planet shows half its own size, for it to start at 'startSize' 'total' away.</summary>
        public static float GrowthUnits(float startSize, float total)
        {
            startSize = Mathf.Clamp(startSize, 0.005f, 0.95f);
            return total * startSize / (1f - startSize);
        }

        /// <summary>The planet flown at, 'left' units short of the stop: its own size there, less as 1 / distance farther out.</summary>
        public static float PlanetSize(float left, float growthUnits) => growthUnits <= 0f ? 1f : 1f / (1f + Mathf.Max(0f, left) / growthUnits);

        /// <summary>The orbit left's planets and sun, 'departed' units behind: they shrink the same way.</summary>
        public const float LeaveUnits = 160000f;
        public static float LeaveSize(float departed) => 1f / (1f + Mathf.Max(0f, departed) / LeaveUnits);

        /// <summary>How far the planets and sun of the orbit left have handed over to the next one's (0..1): early in the
        /// acceleration, while the two still stand where they stood (the planet flown at is the next one's from here on).</summary>
        public static float HandOver(float ms) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SpoolMs - 200f, SpoolMs + 600f, ms));

        /// <summary>The lights' and the sun's turn to the next orbit's (0..1), through the acceleration.</summary>
        public static float LightTurn(float ms) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SpoolMs, SwapMs - 200f, ms));
    }
}
