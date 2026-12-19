// WormholeLights.cs
// Remake (the user's request, 2026-12-18; Options > Cosmetics "Wormhole", Settings.SeamlessWormhole): the light on the hulls in
// the passage of the spherical wormhole (WormholeRide). The ship is all there is to light there, and the two regions light it
// differently: another sun, from another side, of another colour. With each level's own lights a hull's lit side jumped across
// and changed colour in the one frame of the swap (seen on the doubles of the ship a passage had then). So the light goes over
// on the way in (WormholeTimeline.Look.light): each region's lights as OrbitBuilder.SetupLights sets them (the scene's two
// lights, GoF2/Hull's globals) and its rim colour, the other region's directions turned as the ride joins the two. What the
// hulls show of a region's sky itself (its reflection, SkyReflection's cube map, and the sky's ambient light) can't go over
// so: it is each scene's own. It fades out toward the swap and the next region's comes after it (Look.lit), so the swap
// changes nothing that shows.

using UnityEngine;

namespace GoF2Remake.World
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class WormholeLights
    {
        struct Set
        {
            public Quaternion sun, planet;
            public Color sunColor, planetColor, rim;
            public float sunIntensity, planetIntensity;
            public Vector4 ambient, gamma, planetGamma, planetLinear;
            public Vector3 planetTo;
        }

        static readonly int AmbientId = Shader.PropertyToID("_GoF2SunAmbient"), GammaId = Shader.PropertyToID("_GoF2SunGamma"),
                            PlanetToId = Shader.PropertyToID("_GoF2PlanetLight"), PlanetGammaId = Shader.PropertyToID("_GoF2PlanetColor"),
                            PlanetLinearId = Shader.PropertyToID("_GoF2PlanetLinear"), RimId = Shader.PropertyToID("_GoF2HullRimColor"),
                            ReflectionId = Shader.PropertyToID("_GoF2HullReflection");
        /// <summary>The Space scene's own reflection intensity (RenderSettings), and the hulls' reflection as SkyReflection.SetSystem
        /// sets it.</summary>
        const float SceneReflection = 1f, HullReflection = 1f;

        readonly SpaceLevel level;
        readonly Set left, ahead;

        /// <summary>From the lights of the region left to those of the region ahead, in 'level' (one of the two); 'turnLeft' and
        /// 'turnAhead' turn a direction of that region into the same one here.</summary>
        public WormholeLights(SpaceLevel level, OrbitLayout regionLeft, Quaternion turnLeft, OrbitLayout regionAhead, Quaternion turnAhead)
        {
            this.level = level;
            // (read back from what the level's own setup makes of each; the level's own last, so that is what stands)
            bool here = regionLeft == level.Layout;
            if (here) ahead = Of(regionAhead, turnAhead);
            left = Of(regionLeft, turnLeft);
            if (!here) ahead = Of(regionAhead, turnAhead);
        }

        Set Of(OrbitLayout region, Quaternion turn)
        {
            level.LightFor(region);
            Set s = default;
            s.sun = s.planet = Quaternion.identity;
            if (level.sunLight != null)
            {
                s.sun = turn * level.sunLight.transform.rotation;
                s.sunColor = level.sunLight.color;
                s.sunIntensity = level.sunLight.intensity;
            }
            if (level.planetLight != null)
            {
                s.planet = turn * level.planetLight.transform.rotation;
                s.planetColor = level.planetLight.color;
                s.planetIntensity = level.planetLight.intensity;
            }
            s.ambient = Shader.GetGlobalVector(AmbientId);
            s.gamma = Shader.GetGlobalVector(GammaId);
            s.planetTo = turn * (Vector3)Shader.GetGlobalVector(PlanetToId);
            s.planetGamma = Shader.GetGlobalVector(PlanetGammaId);
            s.planetLinear = Shader.GetGlobalVector(PlanetLinearId);
            s.rim = SkyReflection.RimColor(region);
            return s;
        }

        /// <summary>This much of the light is the region ahead's (0 .. 1), and the hulls show 'lit' of the sky of the region
        /// they are in (0 .. 1).</summary>
        public void Blend(float t, float lit)
        {
            t = Mathf.Clamp01(t);
            lit = Mathf.Clamp01(lit);
            Shader.SetGlobalFloat(ReflectionId, HullReflection * lit);
            RenderSettings.reflectionIntensity = SceneReflection * lit;
            RenderSettings.ambientIntensity = level.ambientIntensity * lit;
            var sun = level.sunLight;
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Slerp(left.sun, ahead.sun, t);
                sun.color = Color.Lerp(left.sunColor, ahead.sunColor, t);
                sun.intensity = Mathf.Lerp(left.sunIntensity, ahead.sunIntensity, t);
            }
            var planet = level.planetLight;
            if (planet != null)
            {
                planet.transform.rotation = Quaternion.Slerp(left.planet, ahead.planet, t);
                planet.color = Color.Lerp(left.planetColor, ahead.planetColor, t);
                planet.intensity = Mathf.Lerp(left.planetIntensity, ahead.planetIntensity, t);
            }
            Shader.SetGlobalVector(AmbientId, Vector4.Lerp(left.ambient, ahead.ambient, t));
            Shader.SetGlobalVector(GammaId, Vector4.Lerp(left.gamma, ahead.gamma, t));   // (not SetSunGamma: its glow stays as it is)
            // (a direction where both regions have the second light: halfway between two of them is no shorter)
            bool both = left.planetTo.sqrMagnitude > 1e-6f && ahead.planetTo.sqrMagnitude > 1e-6f;
            Shader.SetGlobalVector(PlanetToId, both ? Vector3.Slerp(left.planetTo, ahead.planetTo, t) : Vector3.Lerp(left.planetTo, ahead.planetTo, t));
            Shader.SetGlobalVector(PlanetGammaId, Vector4.Lerp(left.planetGamma, ahead.planetGamma, t));
            Shader.SetGlobalVector(PlanetLinearId, Vector4.Lerp(left.planetLinear, ahead.planetLinear, t));
            Shader.SetGlobalColor(RimId, Color.Lerp(left.rim, ahead.rim, t));
        }

        /// <summary>The level's own lights again, as it sets them.</summary>
        public void End()
        {
            if (level == null || level.Layout == null) return;
            level.LightFor(level.Layout);
            Shader.SetGlobalColor(RimId, SkyReflection.RimColor(level.Layout));
            Shader.SetGlobalFloat(ReflectionId, HullReflection);
            RenderSettings.reflectionIntensity = SceneReflection;
            RenderSettings.ambientIntensity = level.ambientIntensity;
        }
    }
}
