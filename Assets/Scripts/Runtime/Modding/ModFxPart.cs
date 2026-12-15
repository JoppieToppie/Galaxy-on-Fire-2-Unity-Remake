// ModFxPart.cs
// Remake mods: one part of a mod weapon's effect (items.json "fx", ModWeapons): a projectile, muzzle flash or impact made
// from the mod's sprite or model. Turns to face the camera (sprites), and over its lifetime (muzzle flashes, impacts)
// grows from 1 to 'grow' times its size and fades out (the GoF2 Shader Graphs' _Color: rgb on additive, alpha otherwise,
// like PartAnimation's `extra` channel). PartAnimation.PlayOnce restarts it and counts its lifetime like an animation, so
// GunRig shows and hides it like the game's own fx (GunRig.MaxLength).
// Remake (Discord suggestion 2026-11-14, "A weapon has multiple visual effects", with Camera-Guy's sprite sheets, turns in
// steps of 90 degrees and colour over life): a sprite list shows one sprite per shot ('variants', at random or in turn), a
// sprite sheet plays its frames (at 'fps' from the shot, else once over the lifetime; 'randomFrame' a random one), 'roll'
// turns each shot by a random multiple of it, 'colorOverLife' / 'alphaOverLife' / 'sizeOverLife' shape it over the lifetime
// (samples spread over 0..1, as the particle emitters'); a part's particle emitters sit on a node of their own whose
// ModFxPart restarts them and holds the part for 'holdMs' (their longest life).

using System.Collections.Generic;
using UnityEngine;

namespace GoF2Remake.Modding
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class ModFxPart : MonoBehaviour
    {
        [Tooltip("Milliseconds it lasts (0: as long as it is shown, no growing or fading).")]
        public float lifetimeMs;
        [Tooltip("Its size at the end of the lifetime, times the start.")]
        public float grow = 1f;
        [Tooltip("Fades out over the lifetime.")]
        public bool fade = true;
        [Tooltip("Turns to face the camera (a sprite).")]
        public bool faceCamera;
        [Tooltip("A sprite stretched along its flight: turns about the flight direction to face the camera (laser bolts).")]
        public bool alongFlight;
        [Tooltip("A beam laser's sprite: its length (the quad's y) along the beam (the parent's +Z, scaled to the beam's " +
                 "length by GunRig), its face turned to the camera about it; growing widens it only.")]
        public bool beam;
        [Tooltip("Spins about its facing axis, degrees per second.")]
        public float spin;
        [Tooltip("Fades by _Color's rgb (additive) instead of its alpha.")]
        public bool additive = true;
        [Tooltip("The sprites of a sprite list: one shown per shot (null: just this one).")]
        public Renderer[] variants;
        [Tooltip("The sprite list in turn instead of at random.")]
        public bool cycle;
        [Tooltip("What shares the turn (the part's name: every copy of it).")]
        public string cycleKey;
        [Tooltip("A sprite sheet's columns and rows (1 x 1: a still).")]
        public int columns = 1, rows = 1;
        [Tooltip("The sheet's frames a second, looping from the shot (0: once over the lifetime).")]
        public float fps;
        [Tooltip("A random frame of the sheet per shot (with fps: where it starts).")]
        public bool randomFrame;
        [Tooltip("Each shot turned by a random multiple of this many degrees about its facing axis (0: none).")]
        public float roll;
        [Tooltip("Colour over the lifetime: [r, g, b, ...] samples times its colour.")]
        public float[] colorOverLife;
        [Tooltip("Opacity over the lifetime: samples 0..1 (in place of the fade).")]
        public float[] alphaOverLife;
        [Tooltip("Size over the lifetime: samples times its size (with 'grow').")]
        public float[] sizeOverLife;
        [Tooltip("Milliseconds the part stays shown for its particles (the emitters' node).")]
        public float holdMs;

        static readonly Dictionary<string, int> turns = new Dictionary<string, int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => turns.Clear();

        float ageMs;
        float rollDeg;
        int startFrame, shownFrame = -1;
        Vector3 baseScale;
        Quaternion baseRotation;
        Vector3 lastPosition, flight;
        bool fresh;   // just shown: GunRig moves it to the new bullet after enabling it
        bool initialised;
        Renderer[] renderers;
        Color[] baseColors;
        MaterialPropertyBlock block;
        ParticleSystem[] systems;
        List<Mesh> sheetMeshes;
        List<Vector2> uvs, frameUvs;

        int Frames => Mathf.Max(1, columns) * Mathf.Max(1, rows);
        bool Animated => lifetimeMs > 0f || spin != 0f || fps > 0f;

        void Init()
        {
            if (initialised) return;
            initialised = true;
            baseScale = transform.localScale;
            baseRotation = transform.localRotation;
            var list = new List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>(true)) if (!(r is ParticleSystemRenderer)) list.Add(r);
            renderers = list.ToArray();
            baseColors = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                var m = renderers[i].sharedMaterial;
                baseColors[i] = m != null && m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            }
            block = new MaterialPropertyBlock();
            systems = GetComponentsInChildren<ParticleSystem>(true);
            if (Frames > 1)
            {
                // Each copy's own quads: the frame is in their UVs, so any shader shows it.
                sheetMeshes = new List<Mesh>();
                uvs = new List<Vector2>();
                foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh != null) { var copy = Instantiate(mf.sharedMesh); copy.name = mf.sharedMesh.name + " (frames)"; mf.sharedMesh = copy; sheetMeshes.Add(copy); }
                if (sheetMeshes.Count > 0) sheetMeshes[0].GetUVs(0, uvs);
            }
        }

        /// <summary>From the start again (PartAnimation.PlayOnce).</summary>
        public void Restart()
        {
            Init();
            ageMs = 0f;
            if (variants != null && variants.Length > 1)
            {
                int pick;
                if (cycle)
                {
                    turns.TryGetValue(cycleKey ?? name, out pick);
                    pick = ((pick % variants.Length) + variants.Length) % variants.Length;
                    turns[cycleKey ?? name] = (pick + 1) % variants.Length;
                }
                else pick = Random.Range(0, variants.Length);
                for (int i = 0; i < variants.Length; i++) if (variants[i] != null) variants[i].enabled = i == pick;
            }
            rollDeg = roll > 0f ? Random.Range(0, Mathf.Max(1, Mathf.RoundToInt(360f / roll))) * roll : 0f;
            startFrame = randomFrame ? Random.Range(0, Frames) : 0;
            shownFrame = -1;
            if (systems != null)
                // Emitting again from the start; the last shot's particles live out (a fast gun's sparks overlap).
                foreach (var ps in systems) { ps.Stop(true, ParticleSystemStopBehavior.StopEmitting); ps.Play(true); }
            Apply();
            Orient();   // facing the camera from its first frame (it was placed after this frame's LateUpdate)
        }

        void OnEnable() { Init(); fresh = true; flight = Vector3.zero; }

        void OnDestroy()
        {
            if (sheetMeshes != null) foreach (var m in sheetMeshes) if (m != null) Destroy(m);
        }

        void Update()
        {
            if (!Animated) return;
            ageMs += Time.deltaTime * 1000f;
            Apply();
        }

        /// <summary>The sheet's frame 'ageMs' after the shot: from 'start', at 'fps' looping, else once over 'lifetimeMs'.</summary>
        public static int FrameAt(int frames, int start, float fps, float lifetimeMs, float ageMs, bool random = false)
        {
            if (frames <= 1) return 0;
            if (fps > 0f) return (start + Mathf.FloorToInt(ageMs * 0.001f * fps)) % frames;
            if (!random && lifetimeMs > 0f && start == 0) return Mathf.Min(frames - 1, Mathf.FloorToInt(Mathf.Clamp01(ageMs / lifetimeMs) * frames));
            return start;
        }

        /// <summary>Samples spread evenly over 0..1 read at 't' (straight between them); 'fallback' without any.</summary>
        public static float Sample(float[] s, float t, float fallback = 1f)
        {
            if (s == null || s.Length == 0) return fallback;
            if (s.Length == 1) return s[0];
            float x = Mathf.Clamp01(t) * (s.Length - 1);
            int i = Mathf.Min(s.Length - 2, Mathf.FloorToInt(x));
            return Mathf.Lerp(s[i], s[i + 1], x - i);
        }

        /// <summary>[r, g, b, ...] samples spread over 0..1 read at 't'; white without any.</summary>
        public static Color SampleRgb(float[] rgb, float t)
        {
            int n = rgb != null ? rgb.Length / 3 : 0;
            if (n == 0) return Color.white;
            if (n == 1) return new Color(rgb[0], rgb[1], rgb[2]);
            float x = Mathf.Clamp01(t) * (n - 1);
            int i = Mathf.Min(n - 2, Mathf.FloorToInt(x));
            var a = new Color(rgb[i * 3], rgb[i * 3 + 1], rgb[i * 3 + 2]);
            var b = new Color(rgb[i * 3 + 3], rgb[i * 3 + 4], rgb[i * 3 + 5]);
            return Color.Lerp(a, b, x - i);
        }

        void ShowFrame(int f)
        {
            if (f == shownFrame || sheetMeshes == null || sheetMeshes.Count == 0) return;
            shownFrame = f;
            int c = Mathf.Max(1, columns), r = Mathf.Max(1, rows);
            float du = 1f / c, dv = 1f / r;
            var o = new Vector2(f % c * du, 1f - (f / c + 1) * dv);   // frames row by row from the top left
            var frame = frameUvs ??= new List<Vector2>(uvs.Count);
            frame.Clear();
            foreach (var uv in uvs) frame.Add(new Vector2(o.x + uv.x * du, o.y + uv.y * dv));
            foreach (var m in sheetMeshes) if (m != null && m.vertexCount == frame.Count) m.SetUVs(0, frame);
        }

        void Apply()
        {
            ShowFrame(FrameAt(Frames, startFrame, fps, lifetimeMs, ageMs, randomFrame));
            if (lifetimeMs <= 0f) return;
            float t = Mathf.Clamp01(ageMs / lifetimeMs);
            float g = Mathf.Lerp(1f, grow, t) * Sample(sizeOverLife, t);
            transform.localScale = beam ? new Vector3(baseScale.x * g, baseScale.y, baseScale.z) : baseScale * g;
            bool tinted = colorOverLife != null && colorOverLife.Length >= 3;
            bool faded = alphaOverLife != null && alphaOverLife.Length > 0;
            if (!fade && !tinted && !faded) return;
            float f = faded ? Mathf.Clamp01(Sample(alphaOverLife, t)) : fade ? 1f - t : 1f;
            var tint = SampleRgb(colorOverLife, t);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null || r.sharedMaterial == null || !r.sharedMaterial.HasProperty("_Color")) continue;
                var c = baseColors[i] * new Color(tint.r, tint.g, tint.b, 1f);
                r.GetPropertyBlock(block);
                block.SetColor("_Color", additive ? new Color(c.r * f, c.g * f, c.b * f, c.a) : new Color(c.r, c.g, c.b, c.a * f));
                r.SetPropertyBlock(block);
            }
        }

        void LateUpdate() => Orient();

        void Orient()
        {
            var turn = Quaternion.AngleAxis(spin * ageMs * 0.001f + rollDeg, Vector3.forward);
            if (beam && transform.parent != null)
            {
                // Along the beam whatever the ship does (the beam's root rides on the mount: its movement isn't the beam's).
                var c = Camera.main;
                if (c == null) return;
                var dir = transform.parent.forward;
                var toCam = c.transform.position - transform.position;
                var n = toCam - dir * Vector3.Dot(toCam, dir);
                if (n.sqrMagnitude < 1e-8f) n = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.99f ? Vector3.up : Vector3.right);
                transform.rotation = Quaternion.LookRotation(-n, dir);
                return;
            }
            if (alongFlight)
            {
                var c = Camera.main;
                var moved = fresh ? Vector3.zero : transform.position - lastPosition;
                lastPosition = transform.position;
                fresh = false;
                if (moved.sqrMagnitude > 1e-8f) flight = moved.normalized;
                var dir = flight != Vector3.zero ? flight : transform.parent != null ? transform.parent.forward : transform.forward;
                if (c == null) return;
                // Its length (the quad's y) along the flight, its face turned to the camera about it.
                var toCam = c.transform.position - transform.position;
                var n = toCam - dir * Vector3.Dot(toCam, dir);
                if (n.sqrMagnitude < 1e-8f) n = -c.transform.forward;
                transform.rotation = Quaternion.LookRotation(-n, dir);
                return;
            }
            if (!faceCamera)
            {
                if (spin != 0f || roll > 0f) transform.localRotation = baseRotation * turn;
                return;
            }
            var cam = Camera.main;
            if (cam == null) return;
            // The quad faces local -Z; turned like the camera it faces it.
            transform.rotation = cam.transform.rotation * turn;
        }

        /// <summary>How long the part shows: its lifetime or its particles' hold.</summary>
        public float LengthMs => Mathf.Max(lifetimeMs, holdMs);

        /// <summary>The longest lifetime of the parts under 'root' (GunRig.MaxLength, PartAnimation.PlayOnce).</summary>
        public static float MaxLength(GameObject root)
        {
            float l = 0f;
            foreach (var p in root.GetComponentsInChildren<ModFxPart>(true)) l = Mathf.Max(l, p.LengthMs);
            return l;
        }

        /// <summary>Restarts every part under 'root'; returns the longest lifetime.</summary>
        public static float RestartAll(GameObject root) => RestartAll(root.GetComponentsInChildren<ModFxPart>(true));

        /// <summary>RestartAll on parts collected beforehand (GunRig: per shot and per hit, without a hierarchy walk).</summary>
        public static float RestartAll(ModFxPart[] parts)
        {
            float l = 0f;
            foreach (var p in parts) { p.Restart(); l = Mathf.Max(l, p.LengthMs); }
            return l;
        }
    }
}
