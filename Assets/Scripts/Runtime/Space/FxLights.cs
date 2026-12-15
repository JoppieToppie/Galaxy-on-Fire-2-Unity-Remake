// FxLights.cs
// Remake (a Discord request, 2026-12-01, "Particle lights on all particle FX that glow including projectiles"; Graphics >
// Effects "Shot and explosion lights", Settings.FxLights, off): flying shots and missiles (GunRig.UpdateVisuals, in their
// weapon colour) and explosions (Explosion.LateUpdate, fading) offer a point light each frame; the Max nearest the camera
// get one of a small pool, placed once every script has offered (the runner's LateUpdate runs last). No shadows; the
// pool's size stays inside URP's per-object light limit, so a dogfight costs as much as a lone shot.

using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Flight
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class FxLights
    {
        public const int Max = 8;
        struct Offer { public Vector3 position; public Color colour; public float range, intensity, distance; }
        static readonly Offer[] best = new Offer[Max];
        static int count, frame = -1;
        static readonly System.Collections.Generic.List<Offer> offers = new(64);
        static FxLightsRunner runner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Clear(); frame = -1; runner = null; }

        /// <summary>The option is on (callers skip their work otherwise).</summary>
        public static bool On => Settings.FxLights;

        /// <summary>A light wanted at 'position' this frame ('range' metres); kept when it is among the Max nearest.</summary>
        public static void Add(Vector3 position, Color colour, float range, float intensity)
        {
            if (intensity <= 0f || range <= 0f) return;
            if (frame != Time.frameCount)
            {
                frame = Time.frameCount;
                offers.Clear();
                if (runner == null && Application.isPlaying) runner = new GameObject("Fx lights").AddComponent<FxLightsRunner>();
            }
            offers.Add(new Offer { position = position, colour = colour, range = range, intensity = intensity });
        }

        static void Rank(Offer offer, Vector3 eye)
        {
            float d = (offer.position - eye).sqrMagnitude;
            int at = count;
            while (at > 0 && best[at - 1].distance > d) at--;
            if (at >= Max) return;
            for (int i = Mathf.Min(count, Max - 1); i > at; i--) best[i] = best[i - 1];
            offer.distance = d;
            best[at] = offer;
            if (count < Max) count++;
        }

        /// <summary>Forgets this frame's offers (tests: edit mode runs many in one frame).</summary>
        public static void Clear() { count = 0; offers.Clear(); }

        /// <summary>The order the offers are kept in (tests): the nearest first.</summary>
        public static int Kept => Count(true);
        public static Vector3 KeptAt(int i) { Count(true); return best[i].position; }

        /// <summary>The kept offers of this frame (FxLightsRunner): how many, and each one's light.</summary>
        internal static int Count(bool on)
        {
            if (frame != Time.frameCount || !on) return 0;
            var cam = Camera.main;
            var eye = cam != null ? cam.transform.position : Vector3.zero;
            count = 0;
            foreach (var offer in offers) Rank(offer, eye);
            return count;
        }
        internal static void Get(int i, out Vector3 position, out Color colour, out float range, out float intensity)
        { var o = best[i]; position = o.position; colour = o.colour; range = o.range; intensity = o.intensity; }
    }
}
