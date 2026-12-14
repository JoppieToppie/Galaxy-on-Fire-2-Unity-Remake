// Backdrop.cs
// Sun, planets, planet rings and the sun streak of the current orbit (StarSystem::render 0x15db84,
// renderSunStreak). They are quads on the original's `plane` (65000 units wide) kept 20000 units (1000 m) from the
// camera every frame, so they stay at infinity; the GoF2/Backdrop shader draws them behind all geometry.
//   Sun: additive, faces the camera with the camera's up, swells by e = max((I - 10) / 64, 0) where I is the lens
//        flare intensity 64 * (1 - d / (H / 2)) (d = sun distance from the screen centre in pixels).
//   Streak: the sun texture stretched horizontally by e (invisible when the sun is off-centre).
//   The supernova system (StarSystem+0xc, OrbitLayout.supernovaSun): the sun faces the camera with game +x as its up (no
//        roll with the camera; also in Tadram's / Naneroh's orbits, whose sun lies 0.02 deg off game x) and never swells; the streak layer (sn_sun_011) is drawn twice: right after the sun as a
//        glow of 0.3 s + e facing the camera with the camera's up, then as the streak (that glow scaled again). After the
//        explosion the ring takes the sun's part and the core mesh the streak layer's (both drawings).
//   Planets: fixed orientation (not billboards), alpha blended, mirrored so the lit rim faces the sun; the orbit
//        planet (straight ahead, Unity +Z) grows up to +0.2 scale as the camera flies toward it.
//   Rings: the planet's quad x4 with sn_planet_ring.
//   Remake mods: a station's planet with a "planetSphere" (Modding.ModWorld.PlanetSphereSpec, EVERSPACE 2's planets) is a
//        lit sphere (GoF2/Es2Planet) in place of its quad: as big on screen as its quad's disc (DiscShare of the quad), placed
//        SphereFar times farther (so a planet near the size of the view never takes the camera in), its pole on the quad's
//        up, lit by the orbit's sun; no mirroring, no ring.
//   Remake (Options > Graphics "3D planets", World.RebuiltPlanets): a game planet with a rebuilt sphere is drawn as that sphere
//        (GoF2/RebuiltPlanetBackdrop) in place of its quad: the disc where the quad's png has it (its centre and radius in the
//        png), SphereFar times farther, its frame the quad's (mirrored with it), lit by its png's own light, so the orbit looks
//        as its png; a companion in its png (025's moon) beside it. Not planet_void, nor a planet a mod's texture replaces.
//   Remake mods: a planet whose texture a mod replaces is drawn as a star when a mod's backdrop.json asks for it
//        (ModBackdrop.StarPlanets): it faces the camera with the camera's up like the sun, isn't mirrored, has no ring, and
//        its near-white core is lifted to planetGlow under the remake's bloom (a small glow); looked at, it gets the sun's
//        flare at planetFlare of its strength: a slight swell and a horizontal streak (its own texture, additive).
// Materials come from Resources/GoF2Backdrop/<texture> (made by GoF2 > Scenes > Space Scene), so only the current
// orbit's textures are loaded.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GoF2Remake.World
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class Backdrop : MonoBehaviour
    {
        public const string MaterialFolder = "GoF2Backdrop";
        const float Distance = OrbitLayout.BackdropDistance * OrbitLayout.MetersPerUnit;   // 1000 m
        const float QuadMeters = OrbitLayout.PlaneSize * OrbitLayout.MetersPerUnit;        // 3250 m at scale 1

        [Tooltip("HDR multiplier on the sun's near-white core so it blooms under the remake's bloom (the original bloom and no bloom draw it at 1).")]
        public float sunGlow = 1.6f;
        int sunGlowStyle = -1;

        class Body
        {
            public Transform t;
            public MeshRenderer r;       // t's renderer (the streak's is updated every frame)
            public Vector3 dir, dir0;    // Unity direction from the camera, as now and as the orbit has it
            public Quaternion rot, rot0; // fixed orientation (planets)
            public float scale;
            public bool orbitPlanet;
            public bool star;            // remake mods: drawn as a star (faces the camera, its core glows)
            public bool sphere;          // remake mods: a lit sphere (planetSphere)
            public string rebuilt;       // remake: the rebuilt sphere's key (RebuiltPlanets), null for a png's quad
            public bool mirror;          // (the rebuilt sphere's: mirrored as the quad would be)
            public Vector2 discCentre;   // (and its disc in the png: its centre, its radius, in the png's width)
            public float discRadius;
            public readonly List<MeshRenderer> extra = new List<MeshRenderer>();   // (its companions' renderers)
            public Body ring;            // remake (HyperJump): its ring billboard, if it has one
            public readonly List<(Vector3 at, float radius)> extraAt = new List<(Vector3, float)>();   // (and where they lie, in its radii)
            public MeshRenderer shell;   // remake mods: its atmosphere (GoF2/Es2Atmosphere), faded with it
            public Body starStreak;      // remake mods: the star's horizontal streak (additive)
        }

        // Remake mods: the star planets' streak: its length and height at full flare, in the star's own size.
        const float StarStreakLength = 8f, StarStreakHeight = 0.15f;

        /// <summary>Modified: the sun's streak a third longer than renderSunStreak's, both ways from the sun (matched by eye
        /// to the original's in a screenshot).</summary>
        const float StreakLength = 1.35f;
        /// <summary>Modified: and 25 % thicker (its height on screen).</summary>
        const float StreakThickness = 1.25f;
        readonly List<Material> ownMaterials = new List<Material>();
        void OnDestroy() { foreach (var m in ownMaterials) if (m != null) Destroy(m); }

        Camera cam;
        OrbitLayout layout;
        Body sun, streak, glow;
        readonly List<Body> planets = new List<Body>(), bodies = new List<Body>();

        /// <summary>StarSystem::getPlanetTargets: one per planet billboard with its station (the orbit planet = the current
        /// station's own, never lockable). The transforms follow the camera, 1000 m out.</summary>
        public readonly List<(int station, Transform transform, bool orbitPlanet)> PlanetTargets = new List<(int, Transform, bool)>();
        readonly List<Body> rings = new List<Body>();
        float flareIntensity;

        /// <summary>StarSystem::render2D: the sun projects in front and within -W..2W, -H..2H (the flare is drawn).</summary>
        public bool FlareVisible { get; private set; }
        /// <summary>LensFlare+0: K * (1 - d / (H / 2)), K = 64 (80 for flare colour 5).</summary>
        public float FlareIntensity => flareIntensity;
        /// <summary>DAT_002589ac[system]: the flare colour index.</summary>
        public int FlareColor => layout != null ? layout.flareColor : 3;
        /// <summary>The sun's screen position (pixels, origin bottom-left).</summary>
        public Vector2 SunScreen { get; private set; }
        static Mesh quad;

        public void Build(OrbitLayout orbit, Camera camera)
        {
            layout = orbit;
            cam = camera;
            placedValid = false;
            var sunDir = OrbitLayout.DirToUnity(orbit.lightDirection).normalized;
            var sunMat = Load(orbit.sunTexture, true);
            sun = Make("Sun", sunMat, 2900, sunDir, Quaternion.identity, orbit.sunScale);
            // StarSystem::renderSunStreak: the supernova system draws its streak with sn_sun_011 (StarSystem+0x10, 0x2dde).
            var streakMat = orbit.supernovaSun ? Load("sn_sun_011") ?? sunMat : sunMat;
            streak = Make("SunStreak", streakMat, 2903, sunDir, Quaternion.identity, 0f);
            // The supernova system's glow (StarSystem::render: renderSunStreak right after the sun). Additive like the sun,
            // so the shared queue doesn't matter.
            if (orbit.supernovaSun) glow = Make("SunGlow", streakMat, 2900, sunDir, Quaternion.identity, 0f);
            sunGlowStyle = -1;
            ApplySunGlow();   // after the planets (below): sets their glow too

            Color tint = orbit.fog ? (orbit.systemTexture == 15 ? orbit.fogColor : orbit.fogColor * 0.7f) : Color.clear;
            var ringMat = orbit.planets.Exists(p => p.ring) ? Load("sn_planet_ring") : null;
            foreach (var p in orbit.planets)
            {
                // StarSystem: rotation (pitch, yaw, 0) then moveForward(-20000), a quad facing the origin.
                var gameDir = OrbitLayout.Direction(p.pitch, p.yaw);
                var dir = OrbitLayout.DirToUnity(-gameDir).normalized;
                var up = OrbitLayout.DirToUnity(new Vector3(0f, Mathf.Cos(p.pitch), Mathf.Sin(p.pitch)));
                var rot = Quaternion.LookRotation(dir, up);
                // The planet PNGs have their lit rim on the right: mirror when the sun is on the left as seen.
                bool mirror = Vector3.Dot(sunDir, rot * Vector3.right) < 0f;
                var sphereMat = SphereMaterial(Modding.ModWorld.PlanetSphereOf(p.station), sunDir, orbit);
                if (sphereMat != null)
                {
                    var ball = Make(p.texture, sphereMat, 2901, dir, rot, p.scale);
                    ball.t.GetComponent<MeshFilter>().sharedMesh = SphereMesh;
                    ball.sphere = true;
                    ball.orbitPlanet = p.isOrbitPlanet;
                    ball.shell = AtmosphereShell(ball.t, Modding.ModWorld.PlanetSphereOf(p.station), sunDir, orbit);
                    planets.Add(ball);
                    PlanetTargets.Add((p.station, ball.t, p.isOrbitPlanet));
                    continue;
                }
                var pngMat = Load(p.texture, false, out bool modTexture);
                // Remake: the rebuilt sphere of a game planet (not one a mod's texture replaces)
                string rebuiltKey = !modTexture && RebuiltPlanets.Enabled ? RebuiltPlanets.KeyOfTexture(p.texture) : null;
                var rebuiltMat = rebuiltKey != null ? RebuiltPlanets.MakeMaterial(rebuiltKey, true) : null;
                if (rebuiltMat != null)
                {
                    ownMaterials.Add(rebuiltMat);
                    var rb = Make(p.texture, rebuiltMat, 2901, dir, rot, p.scale);
                    MakeRebuilt(rb, rebuiltKey, mirror, tint);
                    rb.orbitPlanet = p.isOrbitPlanet;
                    planets.Add(rb);
                    PlanetTargets.Add((p.station, rb.t, p.isOrbitPlanet));
                    if (p.ring && ringMat != null)
                    {
                        var ring = Make(p.texture + "_ring", ringMat, 2902, dir, rot, p.scale * 4f);
                        SetProps(ring.t, mirror, Color.clear);
                        rings.Add(ring);
                        rb.ring = ring;
                    }
                    continue;
                }
                var body = Make(p.texture, pngMat, 2901, dir, rot, p.scale);
                body.orbitPlanet = p.isOrbitPlanet;
                bool starStyle = Modding.ModBackdrop.StarPlanets(out _, out float flare);
                body.star = modTexture && starStyle;
                SetProps(body.t, mirror && !body.star, tint);
                // Remake mods: the star's streak, its own texture added (weighted by its alpha) like the sun's streak.
                var starMat = body.t.GetComponent<MeshRenderer>().sharedMaterial;
                if (body.star && flare > 0f && starMat != null)
                {
                    var starStreakMat = new Material(starMat) { name = starMat.name + " (streak)", renderQueue = 2903 };
                    starStreakMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);   // the PNG's transparent texels are white: weighted by alpha
                    starStreakMat.SetFloat("_DstBlend", (float)BlendMode.One);
                    ownMaterials.Add(starStreakMat);
                    body.starStreak = Make(p.texture + "_streak", starStreakMat, 2903, dir, rot, p.scale);
                    SetProps(body.starStreak.t, false, Color.clear);
                    body.starStreak.t.gameObject.SetActive(false);
                }
                planets.Add(body);
                PlanetTargets.Add((p.station, body.t, p.isOrbitPlanet));
                if (p.ring && ringMat != null && !body.star)
                {
                    var ring = Make(p.texture + "_ring", ringMat, 2902, dir, rot, p.scale * 4f);
                    SetProps(ring.t, mirror, Color.clear);
                    rings.Add(ring);
                    body.ring = ring;
                }
            }
            sunGlowStyle = -1;
            ApplySunGlow();   // the star planets' glow (remake mods)
        }

        // ---- the orbit seen from outside it, the ship flying in (SystemApproach)

        MaterialPropertyBlock fadeBlock;
        /// <summary>How much of the sun's swell shows, and the camera's z the orbit planet's size goes by, in place of its own.</summary>
        [System.NonSerialized] public float swell = 1f;
        /// <summary>How much of the lens flare shows (LensFlareView): it eases in with an arrival from between the systems, which
        /// has none, or its glare greys the whole screen in one frame at the load.</summary>
        [System.NonSerialized] public float flareShown = 1f;
        /// <summary>The planets' and rings' size of their own: they grow on the way in from between the systems.</summary>
        [System.NonSerialized] public float planetSize = 1f;
        [System.NonSerialized] public float? orbitZ;

        /// <summary>Everything turned by 'turn', the sun's light (with its streak) drawn along from 'sunFrom' as 'sunAt' goes to 1:
        /// it starts as the star ahead and ends where the orbit has it.</summary>
        public void Turn(Quaternion turn, Vector3 sunFrom, float sunAt)
        {
            foreach (var b in bodies)
            {
                b.dir = turn * b.dir0;
                b.rot = turn * b.rot0;
            }
            sun.dir = streak.dir = Vector3.Slerp(sunFrom, sun.dir, sunAt);
            if (glow != null) glow.dir = sun.dir;
            placedValid = false;
        }

        /// <summary>The bodies' opacity: the planets and rings 'planets', the sun's layers 'sunLayers'.</summary>
        public void Fade(float planetLayers, float sunLayers)
        {
            fadeBlock ??= new MaterialPropertyBlock();
            foreach (var b in bodies)
            {
                float f = b == sun || b == streak || b == glow ? sunLayers : planetLayers;
                bool added = b.r.sharedMaterial != null && b.r.sharedMaterial.HasProperty("_DstBlend") && b.r.sharedMaterial.GetFloat("_DstBlend") == (float)BlendMode.One;
                b.r.GetPropertyBlock(fadeBlock);
                fadeBlock.SetColor("_Color", added ? new Color(f, f, f, f) : new Color(1f, 1f, 1f, f));
                b.r.SetPropertyBlock(fadeBlock);
                if (b.shell != null) b.shell.SetPropertyBlock(fadeBlock);
                foreach (var e in b.extra)
                {
                    e.GetPropertyBlock(fadeBlock);
                    fadeBlock.SetColor("_Color", new Color(1f, 1f, 1f, f));
                    e.SetPropertyBlock(fadeBlock);
                }
            }
        }

        /// <summary>Where the sun stands, seen from the camera.</summary>
        public Vector3 SunDirection => sun.dir;

        /// <summary>A planet's size of its own here, by its transform (PlanetTargets).</summary>
        public float PlanetScale(Transform planet) => planets.Find(p => p.t == planet)?.scale ?? 0f;

        // ---- the seamless planet jump (HyperJump): the planet flown at handed from one orbit's backdrop to the next one's

        /// <summary>Remake (HyperJump): a planet of this backdrop as drawn now: its direction from the camera, its quad's turn, its
        /// size on its quad (its own scale x planetSize; the orbit planet's zoom in), its png's mirroring and tint. False when
        /// it isn't this backdrop's.</summary>
        public bool PlanetLook(Transform planet, out Vector3 dir, out Quaternion rot, out float drawn, out bool mirror, out Color tint)
        {
            var b = planets.Find(p => p.t == planet);
            dir = b != null ? b.dir : Vector3.forward;
            rot = b != null ? b.rot : Quaternion.identity;
            drawn = b == null ? 0f : (b.orbitPlanet ? OrbitPlanetBase() : b.scale) * planetSize;
            mirror = false;
            tint = Color.clear;
            if (b == null) return false;
            propsBlock ??= new MaterialPropertyBlock();
            b.r.GetPropertyBlock(propsBlock);
            mirror = propsBlock.GetFloat(MirrorId) > 0.5f;
            tint = propsBlock.GetColor(TintId);
            return true;
        }

        /// <summary>Remake (HyperJump): the orbit planet's direction and quad turn as this orbit has them (before any Turn).</summary>
        public bool OrbitPlanetPose(out Vector3 dir, out Quaternion rot)
        {
            var b = planets.Find(p => p.orbitPlanet);
            dir = b != null ? b.dir0 : Vector3.forward;
            rot = b != null ? b.rot0 : Quaternion.identity;
            return b != null;
        }

        /// <summary>Remake (HyperJump): the orbit planet's size on its quad before planetSize, as LateUpdate draws it now (its own
        /// scale and the zoom by orbitZ or the camera; none in a ring orbit or the alien orbit). 0 without an orbit planet.</summary>
        public float OrbitPlanetBase()
        {
            var b = planets.Find(p => p.orbitPlanet);
            if (b == null) return 0f;
            return layout != null && !layout.ringOrbit && !layout.alienOrbit ? b.scale + Zoom(cam != null ? cam.transform.position : Vector3.zero) : b.scale;
        }

        /// <summary>Remake (HyperJump): the orbit planet's png mirroring and tint as this orbit built it (its lit rim on its sun's
        /// side). False without an orbit planet.</summary>
        public bool OrbitPlanetOwnLook(out bool mirror, out Color tint)
        {
            var b = planets.Find(p => p.orbitPlanet);
            mirror = false;
            tint = Color.clear;
            if (b == null) return false;
            builtLook ??= (MirrorOf(b), TintOf(b));
            (mirror, tint) = builtLook.Value;
            return true;
        }

        /// <summary>Remake (HyperJump): the orbit planet mirrored as 'mirror' says (null: its own) and tinted 'tint' blended
        /// 'ownTint' (0..1) toward its own tint (another orbit's look of the same planet). A rebuilt sphere's companions move
        /// with its mirroring.</summary>
        public void OrbitPlanetLook(bool? mirror, Color tint, float ownTint = 0f)
        {
            var b = planets.Find(p => p.orbitPlanet);
            if (b == null) return;
            builtLook ??= (MirrorOf(b), TintOf(b));
            bool m = mirror ?? builtLook.Value.mirror;
            var c = Color.Lerp(tint, builtLook.Value.tint, Mathf.Clamp01(ownTint));
            if (b.rebuilt != null && b.mirror != m)
            {
                // (the companions' places mirror with it, RebuiltPlanets.Companions)
                for (int i = 0; i < b.extraAt.Count; i++) b.extraAt[i] = (new Vector3(-b.extraAt[i].at.x, b.extraAt[i].at.y, b.extraAt[i].at.z), b.extraAt[i].radius);
                b.mirror = m;
                placedValid = false;
            }
            SetLook(b.r, m, c);
            foreach (var e in b.extra) SetLook(e, m, c);
            if (b.ring != null) SetLook(b.ring.r, m, Color.clear);
        }
        (bool mirror, Color tint)? builtLook;

        // ---- the orbit planet's stand-in (HyperJump) -------------------------------------------------------------------

        /// <summary>The orbit planet as another orbit draws it, drawn over it (AddOrbitPlanetStandIn), null without one.</summary>
        Body standIn;

        /// <summary>Remake (HyperJump; the user, 2026-12-13: the planet flown at turned upside down at once where the two orbits
        /// mirror it the other way): a copy of the orbit planet (its companions, its ring) drawn over it, turned half round the
        /// way to it and mirrored 'mirror', tinted 'tint': the other orbit's look of it, where this one is laid on half round
        /// (HyperJump.HandOverTurn), until it fades (FadeOrbitPlanetStandIn) under the warp. Not for a mod's star or lit sphere.
        /// False when there is nothing to copy.</summary>
        public bool AddOrbitPlanetStandIn(bool mirror, Color tint)
        {
            var b = planets.Find(p => p.orbitPlanet);
            if (b == null || standIn != null || b.sphere || b.star) return false;
            var roll = Quaternion.AngleAxis(180f, b.dir0);
            standIn = CopyBody(b, roll, mirror, tint);
            if (b.ring != null)
            {
                standIn.ring = CopyBody(b.ring, roll, mirror, Color.clear);
                rings.Add(standIn.ring);
            }
            placedValid = false;
            return true;
        }

        /// <summary>The stand-in's opacity and its ring's.</summary>
        public void FadeOrbitPlanetStandIn(float shown, float ringShown)
        {
            if (standIn == null) return;
            FadeBody(standIn, shown);
            if (standIn.ring != null) FadeBody(standIn.ring, ringShown);
        }

        /// <summary>The stand-in gone (faded out).</summary>
        public void DropOrbitPlanetStandIn()
        {
            if (standIn == null) return;
            foreach (var x in new[] { standIn.ring, standIn })
            {
                if (x == null) continue;
                bodies.Remove(x);
                rings.Remove(x);
                Destroy(x.t.gameObject);
            }
            standIn = null;
        }

        /// <summary>The stand-in's transform as LateUpdate placed it (tests), null without one.</summary>
        public Transform OrbitPlanetStandIn => standIn?.t;

        /// <summary>A copy of 'b' turned 'roll' (about its own way) with its png mirrored 'mirror' and tinted 'tint', drawn after it
        /// (one sorting order up, its queue kept: a lower one went under the sky's layers), turning with the bodies (Turn).</summary>
        Body CopyBody(Body b, Quaternion roll, bool mirror, Color tint)
        {
            var go = Instantiate(b.t.gameObject, transform);
            go.name = b.t.name + " (stand-in)";
            var turn = b.rot * Quaternion.Inverse(b.rot0);
            var c = new Body
            {
                t = go.transform, r = go.GetComponent<MeshRenderer>(), dir = b.dir, dir0 = b.dir0,
                rot0 = roll * b.rot0, scale = b.scale, rebuilt = b.rebuilt, mirror = mirror,
                discCentre = b.discCentre, discRadius = b.discRadius,
            };
            c.rot = turn * c.rot0;
            for (int i = 0; i < b.extra.Count; i++)
            {
                var e = go.transform.GetChild(b.extra[i].transform.GetSiblingIndex()).GetComponent<MeshRenderer>();
                c.extra.Add(e);
                var (at, radius) = b.extraAt[i];
                // (the companions' places mirror with it, RebuiltPlanets.Companions)
                c.extraAt.Add((mirror != b.mirror && b.rebuilt != null ? new Vector3(-at.x, at.y, at.z) : at, radius));
                SetLook(e, mirror, tint);
            }
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sortingOrder += 1;
            SetLook(c.r, mirror, tint);
            bodies.Add(c);
            return c;
        }

        /// <summary>Remake (HyperJump): a ring billboard for the orbit planet of a planet ring orbit (the orbit itself draws the ring
        /// sky instead; the planet seen from afar, flown at, has its ring as the other orbits show it).</summary>
        public void AddOrbitPlanetRing()
        {
            var b = planets.Find(p => p.orbitPlanet);
            if (b == null || b.ring != null || layout == null || !layout.ringOrbit) return;
            var ringMat = Load("sn_planet_ring");
            if (ringMat == null) return;
            var ring = Make(b.t.name + "_ring", ringMat, 2902, b.dir0, b.rot0, b.scale * 4f);
            SetProps(ring.t, MirrorOf(b), Color.clear);
            ring.dir = b.dir;
            ring.rot = b.rot;
            rings.Add(ring);
            b.ring = ring;
            placedValid = false;
        }

        /// <summary>Remake (HyperJump): one planet's opacity, and its ring's (after Fade, which sets every body).</summary>
        public void FadePlanet(Transform planet, float shown, float ringShown) => FadePlanet(planets.Find(p => p.t == planet), shown, ringShown);

        /// <summary>Remake (HyperJump): the orbit planet's opacity, and its ring's.</summary>
        public void FadeOrbitPlanet(float shown, float ringShown) => FadePlanet(planets.Find(p => p.orbitPlanet), shown, ringShown);

        void FadePlanet(Body b, float shown, float ringShown)
        {
            if (b == null) return;
            FadeBody(b, shown);
            if (b.ring != null) FadeBody(b.ring, ringShown);
        }

        void FadeBody(Body b, float f)
        {
            fadeBlock ??= new MaterialPropertyBlock();
            bool added = b.r.sharedMaterial != null && b.r.sharedMaterial.HasProperty("_DstBlend") && b.r.sharedMaterial.GetFloat("_DstBlend") == (float)BlendMode.One;
            b.r.GetPropertyBlock(fadeBlock);
            fadeBlock.SetColor("_Color", added ? new Color(f, f, f, f) : new Color(1f, 1f, 1f, f));
            b.r.SetPropertyBlock(fadeBlock);
            if (b.shell != null) b.shell.SetPropertyBlock(fadeBlock);
            foreach (var e in b.extra)
            {
                e.GetPropertyBlock(fadeBlock);
                fadeBlock.SetColor("_Color", new Color(1f, 1f, 1f, f));
                e.SetPropertyBlock(fadeBlock);
            }
        }

        static readonly int MirrorId = Shader.PropertyToID("_Mirror"), TintId = Shader.PropertyToID("_Tint");
        MaterialPropertyBlock propsBlock;

        bool MirrorOf(Body b)
        {
            propsBlock ??= new MaterialPropertyBlock();
            b.r.GetPropertyBlock(propsBlock);
            return propsBlock.GetFloat(MirrorId) > 0.5f;
        }

        Color TintOf(Body b)
        {
            propsBlock ??= new MaterialPropertyBlock();
            b.r.GetPropertyBlock(propsBlock);
            return propsBlock.GetColor(TintId);
        }

        /// <summary>A renderer's _Mirror and _Tint (SetProps's) set, its other block values (the fade's _Color) kept.</summary>
        void SetLook(Renderer r, bool mirror, Color tint)
        {
            if (r == null) return;
            propsBlock ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(propsBlock);
            propsBlock.SetFloat(MirrorId, mirror ? 1f : 0f);
            propsBlock.SetColor(TintId, tint);
            r.SetPropertyBlock(propsBlock);
        }

        /// <summary>getPlanetScaleFactor's zoom for a camera at 'at' (Unity), or by orbitZ when that is set.</summary>
        float Zoom(Vector3 at)
        {
            // (OrbitScale: the camera's place in the original's coordinates; an approach's orbitZ comes unmapped)
            float gameZ = orbitZ.HasValue ? -orbitZ.Value / OrbitLayout.MetersPerUnit
                        : layout != null && layout.Scaled ? layout.Unplace(new Vector3(at.x, at.y, -at.z) / OrbitLayout.MetersPerUnit).z
                        : -at.z / OrbitLayout.MetersPerUnit;
            return Mathf.Clamp(gameZ / -800000f, -0.2f, 0.2f);
        }

        /// <summary>A level script's scale on the sun billboard (the supernova cutscenes: planets[0] x0.95 / x4 per frame).</summary>
        [System.NonSerialized] public float sunScaleFactor = 1f;

        // ---- the supernova explosion (StarSystem::switchSunForSupernovaIntro 0x15d904, scaleSunDuringSupernovaIntro, updateSupernova)

        enum NovaPart { Ring, CoreGlow, CoreStreak }
        readonly List<(Transform t, float norm, NovaPart kind)> supernova = new List<(Transform, float, NovaPart)>();
        float supernovaRing;

        /// <summary>The sun becomes the explosion: planets[0] the ring mesh 0x2df1 at a uniform 0.68665 with texture 0x2df3
        /// (sn_sun_explosion_core), the streak layer the core mesh 0x2df2 with 0x2df4 (sn_sun_explosion_ring), both animations
        /// restarted; StarSystem::render then sizes them from the ring's scale like the sun's (the core 0.3 x the ring + e,
        /// drawn as the glow and as the streak). Remake: the converted meshes are ~4 m across where the plane quad is 3250 m,
        /// so they are scaled by that ratio to keep the original's proportions; far-plane additive like the sky layers.</summary>
        public void StartSupernovaExplosion(GameObject ringPrefab, Texture ringTexture, GameObject corePrefab, Texture coreTexture, Material template)
        {
            if (template == null) return;
            foreach (var b in new[] { sun, streak, glow }) if (b != null) b.t.gameObject.SetActive(false);
            supernovaRing = 0.6866455078125f;
            Add(ringPrefab, ringTexture, 2900, NovaPart.Ring);
            Add(corePrefab, coreTexture, 2900, NovaPart.CoreGlow);
            Add(corePrefab, coreTexture, 2903, NovaPart.CoreStreak);

            void Add(GameObject prefab, Texture tex, int queue, NovaPart kind)
            {
                if (prefab == null) return;
                var go = Instantiate(prefab, transform, false);
                var size = new Bounds(); bool first = true;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh != null) { if (first) { size = mf.sharedMesh.bounds; first = false; } else size.Encapsulate(mf.sharedMesh.bounds); }
                float norm = QuadMeters / Mathf.Max(0.01f, Mathf.Max(size.size.x, size.size.y));
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var m = new Material(template) { renderQueue = queue };
                    ownMaterials.Add(m);
                    m.SetTexture("_MainTex", tex);
                    m.SetFloat("_UseVertexColor", 0f);
                    r.sharedMaterial = m;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                foreach (var a in go.GetComponentsInChildren<Visuals.PartAnimation>(true)) a.applyMaterialChannels = true;
                Visuals.PartAnimation.PlayOnce(go);
                supernova.Add((go.transform, norm, kind));
            }
        }

        /// <summary>scaleSunDuringSupernovaIntro: the ring grows by 4e-5 per ms.</summary>
        public void GrowSupernova(float dtMs)
        {
            if (supernova.Count == 0) return;
            supernovaRing += 4e-5f * dtMs;
        }

        /// <summary>StarSystem::switchPlanetForIntro 0x15d820 (the prologue's time jump): the orbit planet gets planet_000_big
        /// and twice its size.</summary>
        public void SwitchOrbitPlanetForIntro()
        {
            var mat = Load("planet_000_big");
            placedValid = false;
            foreach (var p in planets)
            {
                if (!p.orbitPlanet) continue;
                if (p.rebuilt != null)   // (a rebuilt sphere: the rebuilt planet_000, its companions gone)
                {
                    var m000 = RebuiltPlanets.MakeMaterial("000", true);
                    if (m000 == null) continue;
                    ownMaterials.Add(m000);
                    p.r.sharedMaterial = m000;
                    p.rebuilt = "000";
                    RebuiltPlanets.Disc("000", out p.discCentre, out p.discRadius);
                    foreach (var e in p.extra) e.gameObject.SetActive(false);
                    continue;
                }
                // StarSystem::switchPlanetForIntro also doubles the scaling, but StarSystem::render sets the orbit planet's
                // scale to +0x58 + zoom every frame (0x15de6c), so the x2 never shows: the size stays.
                if (mat != null) p.t.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }
        }

        static void SetProps(Transform t, bool mirror, Color tint)
        {
            var block = new MaterialPropertyBlock();
            block.SetFloat("_Mirror", mirror ? 1f : 0f);
            block.SetColor("_Tint", tint);
            t.GetComponent<MeshRenderer>().SetPropertyBlock(block);
        }

        static Material Load(string texture, bool sun = false) => Load(texture, sun, out _);

        /// <summary>'modTexture': a mod's texture replaces the game's (ModTextures).</summary>
        static Material Load(string texture, bool sun, out bool modTexture)
        {
            modTexture = false;
            // Remake mods: a mod's planet / sun PNG ("mod:<id>|<path>", ModBackdrop).
            if (Modding.ModBackdrop.IsMod(texture)) return Modding.ModBackdrop.Material(texture, sun);
            var m = Visuals.OriginalBackdrop.Get(texture);   // (Resources', else made from the player's copy)
            if (m == null) Debug.LogWarning($"Backdrop: missing material Resources/{MaterialFolder}/{texture}");
            // Remake mods: a texture replacement named like the game's (textures/planet_000_small.png...), as on the ships.
            var replaced = Modding.ModTextures.Replace(m);
            // Keep the textured quad while a replacement is pending so the batch can update it in place.
            modTexture = replaced != m || Modding.ModTextures.PendingBackdrop(m);
            if (replaced != m && replaced.HasProperty("_MainTex") && replaced.GetTexture("_MainTex") is Texture t)
                t.wrapMode = TextureWrapMode.Clamp;   // a single planet / sun image: no bleeding from the opposite edge
            return replaced;
        }

        Body Make(string name, Material mat, int queue, Vector3 dir, Quaternion rot, float scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = Quad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            if (mat != null && mat.renderQueue != queue)
            {
                var instance = new Material(mat) { renderQueue = queue };
                ownMaterials.Add(instance);
                r.sharedMaterial = instance;
            }
            var body = new Body { t = go.transform, r = r, dir = dir, dir0 = dir, rot = rot, rot0 = rot, scale = scale };
            bodies.Add(body);
            return body;
        }

        static Mesh Quad
        {
            get
            {
                if (quad != null) return quad;
                quad = new Mesh { name = "BackdropQuad" };
                quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
                quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
                quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                quad.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);   // never frustum-culled by its own size
                return quad;
            }
        }

        // Placed again right before the camera renders: the chase / cutscene cameras move in their own LateUpdate, which
        // may run after this one, and the bodies then trailed the camera by a frame (a stutter at fast-forward's x5).
        void OnEnable() => RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        void OnDisable() => RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        // LateUpdate stays (the HUD's planet markers read PlanetTargets in their LateUpdate, the lens flare FlareVisible);
        // the callback places again only when something the placement goes by changed since (mostly the camera).
        void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera == cam && (!placedValid || !placedFor.Equals(PlacementKey()))) LateUpdate();
        }

        /// <summary>What LateUpdate's placement goes by, besides the bodies' own directions (Turn, SwitchOrbitPlanetForIntro
        /// clear placedValid).</summary>
        (Vector3, Quaternion, Matrix4x4, Vector2Int, Vector4, float?, bool, int) PlacementKey()
        {
            var t = cam.transform;
            return (t.position, t.rotation, cam.projectionMatrix, new Vector2Int(Screen.width, Screen.height),
                new Vector4(planetSize, sunScaleFactor, swell, supernovaRing), orbitZ, NoSwell, supernova.Count);
        }
        (Vector3, Quaternion, Matrix4x4, Vector2Int, Vector4, float?, bool, int) placedFor;
        bool placedValid;

        /// <summary>SetActive only on a change.</summary>
        static void Show(GameObject go, bool on)
        {
            if (go.activeSelf != on) go.SetActive(on);
        }

        /// <summary>The sun layers' HDR core for the bloom option in force (the remake's bloom: sunGlow on the near-white
        /// texels; the original bloom and none: the texture as it is, like the original's additive sun). The whole quad at
        /// x1.6 had made the bright suns' halos (Mido's sun_009) far brighter and larger than the original's.</summary>
        void ApplySunGlow()
        {
            int style = Data.Settings.BloomStyle;
            if (style == sunGlowStyle) return;
            sunGlowStyle = style;
            float core = style == Data.Settings.BloomRemake ? sunGlow : 1f;
            foreach (var b in new[] { sun, streak, glow })
            {
                if (b == null) continue;
                var block = new MaterialPropertyBlock();
                b.r.GetPropertyBlock(block);
                // The streak (and the supernova glow) get the core's HDR lift like the sun; over the sun's disc the streak
                // still can't add past the sun's white (GoF2/Backdrop's _SunInStreak limit, applied before the lift).
                block.SetFloat("_CoreGlow", core);
                b.r.SetPropertyBlock(block);
            }
            sunInStreak = null;   // (the streak's block replaced: SunInStreak sets it again)
            // Remake mods: the star planets' small glow (only under the remake's bloom, like the sun's core).
            Modding.ModBackdrop.StarPlanets(out float planetGlow);
            foreach (var p in planets)
            {
                if (!p.star) continue;
                var r = p.t.GetComponent<MeshRenderer>();
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);   // keeps _Mirror / _Tint
                block.SetFloat("_CoreGlow", style == Data.Settings.BloomRemake ? planetGlow : 1f);
                r.SetPropertyBlock(block);
            }
        }

        void LateUpdate()
        {
            if (cam == null || sun == null) return;
            ApplySunGlow();
            var c = cam.transform.position;

            // Lens flare intensity (StarSystem::render2D): from the sun's screen position, used for the swelling.
            flareIntensity = 0f;
            var sp = cam.WorldToScreenPoint(c + sun.dir * Distance);
            float W = Screen.width, H = Screen.height;
            // An orbit with no sun of its own (the space between the systems, InterstellarSpace.Clear) has no flare and no swell:
            // both come from the sun's direction alone, so a flight toward it grew a stray sun and greyed the view with its glare.
            FlareVisible = layout.sunScale > 0f && sp.z > 0f && sp.x > -W && sp.x < 2f * W && sp.y > -H && sp.y < 2f * H;
            SunScreen = new Vector2(sp.x, sp.y);
            if (FlareVisible)
            {
                float d = Vector2.Distance(new Vector2(sp.x, sp.y), new Vector2(W * 0.5f, H * 0.5f));
                flareIntensity = (layout.flareColor == 5 ? 80f : 64f) * (1f - d / (H * 0.5f));
            }
            float e = NoSwell ? 0f : Mathf.Max((flareIntensity - 10f) / 64f, 0f) * swell;

            float s = layout.sunScale * sunScaleFactor;
            var sunRot = Quaternion.LookRotation(sun.dir, cam.transform.up);
            if (!layout.supernovaSun)
            {
                Place(sun, c, sunRot, new Vector3(s + e, s + e, 1f));
                // renderSunStreak: the scaled sun matrix scaled again by (e * (s + e + 1), s / ((1 - e) * 6 + 6)).
                float streakY = (s + e) * s / ((1f - e) * 6f + 6f) * StreakThickness;
                float streakX = (s + e) * e * (s + e + 1f) * StreakLength;
                Place(streak, c, sunRot, new Vector3(streakX, streakY, 1f));
                Show(streak.t.gameObject, e > 0f);
                SunInStreak(streak, new Vector2(s + e, s + e), new Vector2(streakX, streakY));
            }
            else
            {
                // StarSystem::render with +0xc: the sun (or the explosion ring) looks at the camera with up = game (1, 0, 0)
                // at its own scale; the streak layer at v = 0.3 x that scale with the camera's up, (v + e, v + e) as the
                // glow, then scaled again by (e (v + e + 1), v / ((1 - e) 6 + 6)) as the streak.
                var fixedRot = SupernovaSunRotation(sun.dir, sunRot);
                float baseScale = supernova.Count > 0 ? supernovaRing : s;
                float v = 0.3f * baseScale;
                var glowScale = new Vector3(v + e, v + e, v);
                var streakScale = Vector3.Scale(glowScale, new Vector3(e * (v + e + 1f) * StreakLength, v / ((1f - e) * 6f + 6f) * StreakThickness, v));
                if (supernova.Count == 0)
                {
                    Place(sun, c, fixedRot, new Vector3(s, s, 1f));
                    Place(glow, c, sunRot, new Vector3(glowScale.x, glowScale.y, 1f));
                    Place(streak, c, sunRot, new Vector3(streakScale.x, streakScale.y, 1f));
                    Show(streak.t.gameObject, e > 0f);
                    // Limited against the glow quad only (the streak's own texture, the same up): the sun under both has
                    // its own texture and a world-fixed roll, which _SunInStreak's axis-aligned uv mapping can't follow,
                    // so over the supernova sun's disc the streak can still add past its white.
                    SunInStreak(streak, new Vector2(glowScale.x, glowScale.y), new Vector2(streakScale.x, streakScale.y));
                }
                for (int i = 0; i < supernova.Count; i++)
                {
                    var (part, norm, kind) = supernova[i];
                    if (part == null) continue;
                    var scale = kind == NovaPart.Ring ? Vector3.one * baseScale : kind == NovaPart.CoreGlow ? glowScale : streakScale;
                    part.SetPositionAndRotation(c + sun.dir * Distance, kind == NovaPart.Ring ? fixedRot : sunRot);
                    part.localScale = scale * norm;
                    if (kind == NovaPart.CoreStreak) Show(part.gameObject, e > 0f);
                }
            }

            // getPlanetScaleFactor: f = clamp(camera game z / -800000, -0.2, 0.2) (game z = -Unity z / 0.05).
            float zoom = Zoom(c);
            foreach (var p in planets)
            {
                // StarSystem::render: not in the alien orbit or a planet ring orbit (the orbit planet stays at its size).
                float k = (p.orbitPlanet && !layout.ringOrbit && !layout.alienOrbit ? p.scale + zoom : p.scale) * planetSize;
                if (p.rebuilt != null) { PlaceRebuilt(p, c, k); continue; }
                if (p.sphere) { PlaceSphere(p, c, k); continue; }
                if (!p.star) { Place(p, c, p.rot, Vector3.one * k); continue; }
                // Remake mods: a star faces the camera with its roll, like the sun, and gets the sun's flare (render2D's
                // intensity from its own screen position) at planetFlare: it swells a little and streaks sideways.
                Modding.ModBackdrop.StarPlanets(out _, out float flare);
                float ef = 0f;
                var ps = cam.WorldToScreenPoint(c + p.dir * Distance);
                if (ps.z > 0f)
                {
                    float pd = Vector2.Distance(new Vector2(ps.x, ps.y), new Vector2(W * 0.5f, H * 0.5f));
                    ef = Mathf.Max((64f * (1f - pd / (H * 0.5f)) - 10f) / 64f, 0f) * flare;
                }
                var starRot = Quaternion.LookRotation(p.dir, cam.transform.up);
                float size = k * (1f + ef);
                Place(p, c, starRot, Vector3.one * size);
                if (p.starStreak != null)
                {
                    Place(p.starStreak, c, starRot, new Vector3(size * (1f + ef * StarStreakLength), size * StarStreakHeight, 1f));
                    Show(p.starStreak.t.gameObject, ef > 0f);
                }
            }
            if (standIn != null)
            {
                // (as big as the orbit planet it stands over)
                float k = (standIn.scale + (!layout.ringOrbit && !layout.alienOrbit ? zoom : 0f)) * planetSize;
                if (standIn.rebuilt != null) PlaceRebuilt(standIn, c, k);
                else Place(standIn, c, standIn.rot, Vector3.one * k);
            }
            foreach (var r in rings) Place(r, c, r.rot, Vector3.one * (r.scale * planetSize));
            placedFor = PlacementKey();
            placedValid = true;
        }

        /// <summary>The supernova sun's world-fixed rotation: facing 'dir' with game +x (Unity +x) as its up, as
        /// MatrixGetLookAt builds it (up = normalize(cross(cross(x, f), f))). Sun slot 6 (Tadram 113, Naneroh 109) lies at
        /// yaw 0x3FFC, 0.02 deg off the x axis: the original's cross product is tiny but well defined there, so the up is
        /// x projected onto the sun's plane, in double precision (a float threshold took it as parallel and used the
        /// camera's up: the sun rolled with the view in those orbits). Only an exactly parallel direction keeps 'fallback'.</summary>
        static Quaternion SupernovaSunRotation(Vector3 dir, Quaternion fallback)
        {
            double fx = dir.x, fy = dir.y, fz = dir.z;
            double len = System.Math.Sqrt(fx * fx + fy * fy + fz * fz);
            if (len < 1e-12) return fallback;
            fx /= len; fy /= len; fz /= len;
            double ux = fy * fy + fz * fz, uy = -fx * fy, uz = -fx * fz;   // x - (x . f) f (1 - fx^2 written without the cancellation)
            double ul = System.Math.Sqrt(ux * ux + uy * uy + uz * uz);
            if (ul < 1e-9) return fallback;
            return Quaternion.LookRotation(dir, new Vector3((float)(ux / ul), (float)(uy / ul), (float)(uz / ul)));
        }

        MaterialPropertyBlock streakBlock;
        Vector4? sunInStreak;   // what SunInStreak last set (null: not since the block was replaced)
        static readonly int SunInStreakId = Shader.PropertyToID("_SunInStreak");

        /// <summary>Modified: the sun never swells or streaks (the station's rooms: StationLevel).</summary>
        [System.NonSerialized] public bool NoSwell;

        /// <summary>Modified: where the sun's quad lies in the streak's uv (GoF2/Backdrop _SunInStreak), so the streak adds
        /// over the sun only up to white, like the original's gamma-space blending.</summary>
        void SunInStreak(Body b, Vector2 sunSize, Vector2 streakSize)
        {
            if (b == null || !b.t.gameObject.activeSelf || streakSize.x <= 0f || sunSize.y <= 0f) return;
            var value = new Vector4(sunSize.x / streakSize.x, streakSize.y / sunSize.y, 0f, 0f);
            if (sunInStreak is Vector4 set && set.Equals(value)) return;   // (only on a change: a block set dirties the renderer)
            sunInStreak = value;
            var r = b.r;
            streakBlock ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(streakBlock);   // keeps _Color / _CoreGlow
            streakBlock.SetVector(SunInStreakId, value);
            r.SetPropertyBlock(streakBlock);
        }

        /// <summary>The planet disc's share of its quad (the es2 importer's planet images: radius 250 of 512 px), and how much
        /// farther than the quads a sphere lies.</summary>
        const float DiscShare = 250f / 512f, SphereFar = 10f;

        /// <summary>A sphere as big on screen as a quad of 'k' with its disc: the same angle, SphereFar farther out.</summary>
        static void PlaceSphere(Body b, Vector3 camPos, float k)
        {
            float angle = Mathf.Atan(QuadMeters * k * DiscShare / Distance);
            float far = Distance * SphereFar;
            b.t.SetPositionAndRotation(camPos + b.dir * far, b.rot);
            b.t.localScale = Vector3.one * (far * Mathf.Sin(angle));   // (SphereMesh: radius 1)
        }

        /// <summary>Remake: a rebuilt sphere's quad, frame and companions (RebuiltPlanets), its props as the png quad's would be.</summary>
        void MakeRebuilt(Body b, string key, bool mirror, Color tint)
        {
            b.t.GetComponent<MeshFilter>().sharedMesh = RebuiltPlanets.Quad;
            b.rebuilt = key;
            b.mirror = mirror;
            RebuiltPlanets.Disc(key, out b.discCentre, out b.discRadius);
            SetProps(b.t, mirror, tint);
            foreach (var (ck, at, cr) in RebuiltPlanets.Companions(key, mirror))
            {
                var cm = RebuiltPlanets.MakeMaterial(ck, true);
                if (cm == null) continue;
                ownMaterials.Add(cm);
                var go = new GameObject(b.t.name + " " + ck);
                go.transform.SetParent(b.t, false);
                go.transform.localPosition = at;
                go.transform.localScale = Vector3.one * cr;
                go.AddComponent<MeshFilter>().sharedMesh = RebuiltPlanets.Quad;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = cm;
                // (behind its planet by the backdrop pass's back-to-front order in their queue: a lower sorting order drew it before the
                //  sky's layers, which then covered it)
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                SetProps(go.transform, mirror, tint);
                b.extra.Add(r);
                b.extraAt.Add((at, cr));
            }
        }

        /// <summary>Remake: a rebuilt sphere where its png's disc is on the quad of 'k' (its centre off the quad's, mirrored with it),
        /// the same angle across, SphereFar farther out.</summary>
        static void PlaceRebuilt(Body b, Vector3 camPos, float k)
        {
            float side = QuadMeters * k;
            var local = new Vector3((b.discCentre.x - 0.5f) * (b.mirror ? -1f : 1f), 0.5f - b.discCentre.y, 0f) * side;
            var onQuad = b.dir * Distance + b.rot * local;   // (the disc's centre on the quad, from the camera)
            float d0 = Mathf.Max(1e-3f, onQuad.magnitude), disc = side * b.discRadius;
            b.t.SetPositionAndRotation(camPos + onQuad * SphereFar, b.rot);
            float radius = d0 * SphereFar * Mathf.Sin(Mathf.Atan(disc / d0));
            b.t.localScale = Vector3.one * radius;
            // (a companion behind or before it where the png has it: its offset across and its size grown with its distance, the
            //  png being a flat picture; at its own depth alone the perspective drew 025's moon a third nearer the planet, behind it)
            for (int i = 0; i < b.extra.Count; i++)
            {
                var (at, cr) = b.extraAt[i];
                float grow = (d0 * SphereFar + at.z * radius) / (d0 * SphereFar);
                b.extra[i].transform.localPosition = new Vector3(at.x * grow, at.y * grow, at.z);
                b.extra[i].transform.localScale = Vector3.one * (cr * grow);
            }
        }

        static Shader es2Planet;
        static Mesh sphereMesh;

        /// <summary>A planetSphere's material (GoF2/Es2Planet), its maps from its mod; null without one (or the shader).</summary>
        Material SphereMaterial(Modding.ModWorld.PlanetSphereSpec spec, Vector3 sunDir, OrbitLayout orbit)
        {
            if (spec == null) return null;
            if (spec.look == "chorus") return ChorusPlanetMaterial(spec, sunDir, orbit);
            if (es2Planet == null) es2Planet = Resources.Load<Shader>("GoF2Sky/Es2Planet");
            if (es2Planet == null) return null;
            var m = new Material(es2Planet) { name = "ES2 planet " + spec.look, renderQueue = 2901 };
            ownMaterials.Add(m);
            foreach (var (role, prop) in new[] { ("surface", "_SurfaceMap"), ("normal", "_SurfaceNormal"), ("surface2", "_SurfaceMap2"), ("normal2", "_SurfaceNormal2"), ("capNormal", "_CapNormal"), ("capColour", "_CapColour"), ("noise", "_Noise"), ("noise2", "_Noise2"), ("clouds", "_Clouds"), ("cloudsNormal", "_CloudsNormal") })
                if (spec.maps.TryGetValue(role, out var file) && Modding.ModMaterials.Texture(spec.mod, file, true) is Texture2D t) m.SetTexture(prop, t);
            m.SetFloat("_Look", System.Array.IndexOf(Modding.ModWorld.PlanetSphereLooks, spec.look));
            m.SetVector("_SunDir", sunDir);
            var c = orbit.SunLightColor;
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b), 1e-3f);
            // the sun's light at the hulls' strength (OrbitBuilder.SetupLights: 1.6), its tint halved (ES2 desaturates its sun
            // light by MPC_Environment's SunLightSaturation: a tinted sun greyed the sand)
            m.SetColor("_SunColor", Color.Lerp(Color.white, c / max, 0.5f) * 1.6f);
            if (spec.atmosphere is Color a) m.SetColor("_Atmosphere", new Color(a.r, a.g, a.b, 1f));
            if (spec.color1 is Vector3 c1) m.SetVector("_Color1", c1);   // (ES2's linear colours as they are)
            if (spec.color2 is Vector3 c2) m.SetVector("_Color2", c2);
            m.SetFloat("_Variation", spec.variation);
            return m;
        }

        static Shader es2Atmosphere;
        /// <summary>The atmosphere's radius in the planet's (EVERSPACE 2's shell sits just above the surface).</summary>
        public const float AtmosphereScale = 1.04f;

        /// <summary>A planetSphere's atmosphere shell (GoF2/Es2Atmosphere, after M_Planet_Atmosphere_001): a child sphere of
        /// AtmosphereScale x the planet's, drawn right after it; null without an atmosphere colour (or the shader).</summary>
        MeshRenderer AtmosphereShell(Transform planet, Modding.ModWorld.PlanetSphereSpec spec, Vector3 sunDir, OrbitLayout orbit)
        {
            if (spec?.chorusAtmosphere != null) return ChorusAtmosphereShell(planet, spec, sunDir);
            if (spec?.atmosphere == null) return null;
            if (es2Atmosphere == null) es2Atmosphere = Resources.Load<Shader>("GoF2Sky/Es2Atmosphere");
            if (es2Atmosphere == null) return null;
            var m = new Material(es2Atmosphere) { name = "ES2 atmosphere", renderQueue = 2902 };
            ownMaterials.Add(m);
            var a = spec.atmosphere.Value;
            m.SetVector("_AtmosColor", new Vector4(a.r, a.g, a.b, 0f));
            m.SetFloat("_Variation", spec.variation);
            m.SetVector("_SunDir", sunDir);
            var c = orbit.SunLightColor;
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b), 1e-3f);
            m.SetColor("_SunColor", Color.Lerp(Color.white, c / max, 0.5f) * 1.6f);   // (as the planet's: SphereMaterial)
            var go = new GameObject("Atmosphere");
            go.transform.SetParent(planet, false);
            go.transform.localScale = Vector3.one * AtmosphereScale;
            go.AddComponent<MeshFilter>().sharedMesh = SphereMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        static Shader chorusPlanet, chorusAtmosphere;

        /// <summary>A Chorus planet (planetSphere "look": "chorus", GoF2/ChorusPlanet): its maps by role from its mod (linear,
        /// the curves clamped), its Chorus values by their parameter names into the shader's vectors.</summary>
        Material ChorusPlanetMaterial(Modding.ModWorld.PlanetSphereSpec spec, Vector3 sunDir, OrbitLayout orbit)
        {
            var c = spec.chorus;
            if (c == null) return null;
            if (chorusPlanet == null) chorusPlanet = Resources.Load<Shader>("GoF2Sky/ChorusPlanet");
            if (chorusPlanet == null) return null;
            var m = new Material(chorusPlanet) { name = "Chorus planet", renderQueue = 2901 };
            ownMaterials.Add(m);
            bool cheap = c.kind == "cheap";
            var roles = cheap
                ? new[] { ("normal", "_CPTerrainNormal"), ("diffuse", "_CPDiffuse"), ("night", "_CPNight"), ("clouds", "_CPClouds") }
                : new[] { ("terrainNormal", "_CPTerrainNormal"), ("macroNormal", "_CPMacroNormal"), ("macroHeight", "_CPMacroHeight"), ("terrainHeight", "_CPTerrainHeight"),
                          ("grunge", "_CPGrunge"), ("curves", "_CPCurves"), ("clouds", "_CPClouds"), ("cloudsFlow", "_CPCloudsFlow"), ("flowNoise", "_CPFlowNoise") };
            foreach (var (role, prop) in roles)
                if (spec.maps.TryGetValue(role, out var file) && Modding.ModMaterials.Texture(spec.mod, file, !c.srgb.Contains(role)) is Texture2D t)
                {
                    t.wrapMode = role == "curves" ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                    m.SetTexture(prop, t);
                    if (role == "curves") m.SetVector("_CPFlags2", new Vector4(0f, 0f, t.height, 0f));
                }
            float V(string n, float f) => c.Value(n, f);
            m.SetFloat("_CPKind", cheap ? 1f : 0f);
            m.SetVector("_CPFlags", new Vector4(c.water ? 1 : 0, c.clouds ? 1 : 0, c.macroNormal ? 1 : 0, c.macroThreshold ? 1 : 0));
            float rows = m.GetVector("_CPFlags2").z;
            m.SetVector("_CPFlags2", new Vector4(c.roughnessConstant ? 1 : 0, c.shadedSpecular ? 1 : 0, rows > 0 ? rows : 3, c.simple ? 1 : 0));
            m.SetVector("_CPTiling", new Vector4(V("Tiling | Terrain Base", 24), V("Tiling | Macro Tile Factor", 0.2f), V("Grunge | Tiling Factor", 0.5f), V("PanSpeed | Terrain", 0)));
            m.SetVector("_CPNormal", new Vector4(V("Terrain | Normal Intensity", 1), V("Macro | Normal Intensity", 1), V("Macro | Treshold", 0.5f), V("Macro | Treshold Contrast", 1)));
            m.SetVector("_CPFresnel", new Vector4(V("Atmosphere Fresnel Exp", 8), V("Atmosphere Fresnel Base", 0.05f), V("Terminator Tightness (for Opacity)", 10), V("Atmosphere Clouds Emissive", 0)));
            m.SetVector("_CPAtmos", new Vector4(V("Atmosphere Directional Emissive", 1), V("Fresnel Lit Intensity", 1), V("Fresnel Shade Intensity", 1), V("Atmosphere Fresnel Emissive", 1)));
            m.SetVector("_CPBright", new Vector4(V("Overall Brightness Lit Side", 1), V("Overall Brightness Shadowed Side", 0.05f), V("Overall Specular Shadowed Side", 0.5f), V("Roughness | Grunge/Height Balance", 0.5f)));
            m.SetVector("_CPColor", new Vector4(V("Color | Dimming Factor", 1), V("Grunge | Intensity", 0), V("Atmosphere Roughness", 0.85f), V("Macro | Color Influence", 0)));
            m.SetVector("_CPWater", new Vector4(V("Water Level", 0), V("Water Density", 1), V("Underwater Normal Intensity", 0.1f), V("Terrain Macro Height Strength", 1)));
            m.SetVector("_CPWater2", new Vector4(V("Water Metallic", 0), V("Water Specular", 0.5f), V("Water Roughness", 0.1f), V("Roughness | Constant", 0.7f)));
            m.SetVector("_CPWaterDeep", c.Colour("Water Color Deep", Vector4.zero));
            m.SetVector("_CPWaterShallow", c.Colour("Water Color Shallow", Vector4.zero));
            m.SetVector("_CPCloudsA", new Vector4(V("Tiling Clouds", 11), V("PanSpeed_Clouds", 0.005f), V("Cloud Coverage", 0.5f), V("Cloud Contrast", 0.5f)));
            m.SetVector("_CPCloudsB", new Vector4(V("Flowmap Tiling", 5), V("PanSpeed_CloudsFlow", 0), V("Flowmap Speed", 0.01f), V("Flowmap Offsets", 0.3f)));
            m.SetVector("_CPCloudsC", new Vector4(V("Flowmap Noise Tiling", 10), V("Flowmap Noise", 0), V("Flowmap Mip Level", 3), V("Clouds Brightness Min", 0)));
            m.SetVector("_CPCloudsD", new Vector4(V("Clouds Emissive", 0), 0, 0, 0));
            m.SetVector("_CPCloudsTint", c.Colour("Clouds Tint", Vector4.one));
            m.SetVector("_CPBaseTint", c.Colour("Overall Basecolor Tint", Vector4.one));
            m.SetVector("_CPEmissiveTint", c.Colour("Overall Emissive Tint", Vector4.one));
            m.SetVector("_CPCheap", new Vector4(V("PlanetSpeed", 0), V("CloudSpeed", 0), V("NightIntensity", 0.2f), V("Normal Intensity", 1)));
            m.SetVector("_CPCheap2", new Vector4(V("AreaCoverage", 0.5f), V("AreaContrast", 5), V("RimContrast", 4), V("BlueRimContrast", 30)));
            m.SetVector("_CPInside", c.Colour("InsideColor", Vector4.zero));
            m.SetVector("_CPRim", c.Colour("RimColor", Vector4.zero));
            m.SetVector("_CPBlueRim", c.Colour("BlueRimColor", Vector4.zero));
            m.SetVector("_SunDir", sunDir);
            var sc = orbit.SunLightColor;
            float max = Mathf.Max(sc.r, Mathf.Max(sc.g, sc.b), 1e-3f);
            m.SetColor("_SunColor", Color.Lerp(Color.white, sc / max, 0.5f) * 1.6f);   // (as the ES2 planets': SphereMaterial)
            return m;
        }

        /// <summary>A Chorus planet's atmosphere shell (planetSphere "chorusAtmosphere", GoF2/ChorusAtmosphere): a child sphere
        /// just past the atmosphere's height (AtmosphereHeightUU / PlanetRadiusUU of the planet's radius), drawn additively.</summary>
        MeshRenderer ChorusAtmosphereShell(Transform planet, Modding.ModWorld.PlanetSphereSpec spec, Vector3 sunDir)
        {
            var c = spec.chorusAtmosphere;
            if (chorusAtmosphere == null) chorusAtmosphere = Resources.Load<Shader>("GoF2Sky/ChorusAtmosphere");
            if (chorusAtmosphere == null) return null;
            var m = new Material(chorusAtmosphere) { name = "Chorus atmosphere", renderQueue = 2902 };
            ownMaterials.Add(m);
            if (spec.maps.TryGetValue("atmosphereCurves", out var file) && Modding.ModMaterials.Texture(spec.mod, file, true) is Texture2D t)
            {
                t.wrapMode = TextureWrapMode.Clamp;
                m.SetTexture("_CACurves", t);
            }
            float V(string n, float f) => c.Value(n, f);
            float height = V("AtmosphereHeightUU", 6e6f) / Mathf.Max(V("PlanetRadiusUU", 2e8f), 1f);
            float scale = 1f + height * 1.05f;
            m.SetVector("_CAShape", new Vector4(height, V("AtmosphereExponent", 3), scale, V("Terminator Tightness (for Opacity)", 10)));
            m.SetVector("_CAColour", new Vector4(V("Atmosphere Directional Emissive", 1), V("Atmosphere Fresnel Exp", 8), V("Atmosphere Fresnel Base", 0.05f), V("Atmosphere Fresnel Emissive", 1)));
            m.SetVector("_CABright", new Vector4(V("Fresnel Lit Intensity", 1), V("Fresnel Shade Intensity", 1), V("Overall Brightness Lit Side", 1), V("Overall Brightness Shadowed Side", 1)));
            m.SetVector("_CATint", c.Colour("Overall Emissive Tint", Vector4.one));
            m.SetVector("_SunDir", sunDir);
            var go = new GameObject("Atmosphere");
            go.transform.SetParent(planet, false);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = SphereMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        /// <summary>A unit sphere, fine enough for a planet filling the view (its silhouette stays round).</summary>
        static Mesh SphereMesh
        {
            get
            {
                if (sphereMesh != null) return sphereMesh;
                const int Lon = 192, Lat = 96;
                var v = new List<Vector3>((Lon + 1) * (Lat + 1));
                for (int y = 0; y <= Lat; y++)
                    for (int x = 0; x <= Lon; x++)
                    {
                        float th = Mathf.PI * y / Lat, ph = 2f * Mathf.PI * x / Lon;
                        v.Add(new Vector3(Mathf.Sin(th) * Mathf.Sin(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Cos(ph)));
                    }
                var tri = new List<int>(Lon * Lat * 6);
                for (int y = 0; y < Lat; y++)
                    for (int x = 0; x < Lon; x++)
                    {
                        int a = y * (Lon + 1) + x, b = a + Lon + 1;
                        tri.Add(a); tri.Add(b); tri.Add(a + 1);   // (clockwise seen from outside: Unity's front faces)
                        tri.Add(a + 1); tri.Add(b); tri.Add(b + 1);
                    }
                sphereMesh = new Mesh { name = "BackdropSphere", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                sphereMesh.SetVertices(v);
                sphereMesh.SetTriangles(tri, 0);
                sphereMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);   // never frustum-culled by its own size
                return sphereMesh;
            }
        }

        static void Place(Body b, Vector3 camPos, Quaternion rot, Vector3 scale)
        {
            b.t.SetPositionAndRotation(camPos + b.dir * Distance, rot);
            b.t.localScale = scale * QuadMeters;
        }
    }
}
