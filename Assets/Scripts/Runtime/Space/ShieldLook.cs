// ShieldLook.cs
// Remake mods (Discord suggestion 2026-10-28, "Custom Shield Textures and Impact Effects in Mod Builder"): a mod ship's
// shield bubble (ships.json / a shield item's items.json "shieldLook", Modding.ModShieldLook): an ellipsoid fitted round
// the model's meshes x "size" (GoF2/ModShield), shown while the ship has shield, its colour from "emptyColor" to "color" by
// the shield's charge. It reads only the shield's share, so the player, NPCs and the other players' copies in multiplayer
// (their streamed shield share) all work alike: the share dropping is a hit, which flares the whole bubble (as Halo's
// shields, the suggestion's wish, rather than a spot where the shot landed) and fades over "flareMs"; reaching 0 flares
// it in "breakColor" and pops it out over "breakMs" ("breakSound"); coming back from 0 fades it in over "restoreMs"
// ("restoreSound"). A hit on an overcharged shield takes nothing off, so it shows the overcharge's own look only.
// "shape": "hull" (a Discord request, 2026-12-01) draws the same in the hull's own shape instead: a copy of each of the
// hull's meshes with the shield material, pushed out along its normals (GoF2/ModShield _Inflate; hard edges open a seam).

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public class ShieldLook : MonoBehaviour
    {
        /// <summary>What the bubble shows, stepped by Step (plain: tests).</summary>
        public struct State
        {
            public float last;        // the share last frame (-1: none yet)
            public float flash;       // a hit's flare, 1 at the hit to 0
            public float breakLeftMs; // the break's pop still to go
            public float restoreAgeMs;
            public bool broken;
            public static State Fresh => new State { last = -1f, restoreAgeMs = float.MaxValue };
        }

        public enum Event { None, Hit, Broke, Restored }

        static readonly int ColorId = Shader.PropertyToID("_Color"), ScrollId = Shader.PropertyToID("_Scroll"), RimId = Shader.PropertyToID("_Rim"),
                                 InflateId = Shader.PropertyToID("_Inflate");
        static Mesh sphere;
        static Shader shader;

        ModShieldLook.Look look;
        Func<float> share;
        GameObject bubble;
        Renderer bubbleRenderer;
        Material material;
        Vector3 fitted;
        /// <summary>The "hull" shape's shell pieces (one per hull mesh) and how far out they sit (world units).</summary>
        readonly List<Renderer> shell = new List<Renderer>();
        float inflate;
        bool sized;
        State state = State.Fresh;

        /// <summary>The look on 'model' (the ship's model; the bubble a child of it), driven by 'share' (the shield's share of
        /// its maximum, -1 = the ship has none); 'look' null takes it off. The same look again keeps it as it is.</summary>
        public static ShieldLook Attach(Transform model, ModShieldLook.Look look, Func<float> share)
        {
            if (model == null) return null;
            var had = model.GetComponent<ShieldLook>();
            if (look == null) { if (had != null) Destroy(had); return null; }
            if (had != null && had.look == look) { had.share = share; return had; }
            if (had == null) had = model.gameObject.AddComponent<ShieldLook>();
            else had.Drop();
            had.look = look;
            had.share = share;
            had.Build();
            return had;
        }

        /// <summary>One step: 'fraction' the share now (-1: no shield). Returns what happened.</summary>
        public static Event Step(ref State s, CustomShieldLook spec, float fraction, float dtMs)
        {
            var e = Event.None;
            s.flash = Mathf.Max(0f, s.flash - dtMs / Mathf.Max(1f, spec.flareMs));
            s.breakLeftMs = Mathf.Max(0f, s.breakLeftMs - dtMs);
            if (s.restoreAgeMs < float.MaxValue) s.restoreAgeMs += dtMs;
            if (fraction < 0f) { s = State.Fresh; return e; }
            if (s.last < 0f) { s.last = fraction; s.broken = fraction <= 0f; return e; }
            if (fraction <= 0f && !s.broken) { s.broken = true; s.breakLeftMs = Mathf.Max(1f, spec.breakMs); s.flash = 0f; e = Event.Broke; }
            else if (fraction > 0f && s.broken) { s.broken = false; s.breakLeftMs = 0f; s.restoreAgeMs = 0f; e = Event.Restored; }
            else if (fraction > 0f && fraction < s.last - 1e-4f) { s.flash = 1f; e = Event.Hit; }
            s.last = fraction;
            return e;
        }

        /// <summary>The bubble's colour (rgb) and strength (a) in state 's' at share 'fraction', and its size (1: fitted).</summary>
        public static Vector4 ColorAt(in State s, CustomShieldLook spec, float fraction, out float scale)
        {
            scale = 1f;
            var full = Rgb(spec.color, new Vector3(0.3f, 0.7f, 1f));
            if (s.breakLeftMs > 0f)
            {
                float k = s.breakLeftMs / Mathf.Max(1f, spec.breakMs);
                scale = 1f + 0.2f * (1f - k);
                var b = Rgb(spec.breakColor, Rgb(spec.flareColor, Rgb(spec.emptyColor, full)));
                return new Vector4(b.x, b.y, b.z, Mathf.Max(spec.flare, spec.opacity) * k);
            }
            if (s.broken || fraction < 0f) return Vector4.zero;
            var c = Vector3.Lerp(Rgb(spec.emptyColor, full), full, Mathf.Clamp01(fraction));
            float a = Mathf.Max(0f, spec.opacity) * Mathf.Clamp01(s.restoreAgeMs / Mathf.Max(1f, spec.restoreMs));
            if (s.flash > 0f)
            {
                c = Vector3.Lerp(c, Rgb(spec.flareColor, c), s.flash);
                a += Mathf.Max(0f, spec.flare) * s.flash;
            }
            return new Vector4(c.x, c.y, c.z, a);
        }

        static Vector3 Rgb(float[] v, Vector3 or) => v != null && v.Length >= 3 ? new Vector3(v[0], v[1], v[2]) : or;

        void Build()
        {
            shader ??= Resources.Load<Shader>("GoF2Fx/ModShield");
            if (shader == null) { Debug.LogWarning("ShieldLook: GoF2Fx/ModShield not found"); return; }
            bubble = new GameObject("Shield look");
            bubble.transform.SetParent(transform, false);
            material = new Material(shader);
            var spec = look.spec;
            sized = false;
            state = State.Fresh;
            if (look.texture != null) material.mainTexture = look.texture;
            material.SetVector(ScrollId, spec.scroll != null && spec.scroll.Length >= 2 ? new Vector4(spec.scroll[0], spec.scroll[1], 0f, 0f) : Vector4.zero);
            material.SetFloat(RimId, Mathf.Max(0f, spec.rim));
            if (spec.Hull) { material.mainTextureScale = Vector2.one * Mathf.Max(0.01f, spec.tiling); return; }   // the shell: Fit
            sphere ??= MakeSphere(32, 16);
            bubble.AddComponent<MeshFilter>().sharedMesh = sphere;
            var r = bubble.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            float tiles = Mathf.Max(0.01f, spec.tiling);
            material.mainTextureScale = new Vector2(tiles * 2f, tiles);   // the equator twice the pole-to-pole length: square tiles
            r.sharedMaterial = material;
            bubbleRenderer = r;
            r.enabled = false;
        }

        /// <summary>The model's meshes' box in its own frame (not this bubble's, the trails or the particles), the bubble
        /// round it: an ellipsoid through the box's faces x 1.3, no axis under a quarter of the longest.</summary>
        bool Fit()
        {
            var b = new Bounds();
            bool any = false;
            var toModel = transform.worldToLocalMatrix;
            var meshes = new List<MeshFilter>();
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r == bubbleRenderer || shell.Contains(r) || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null) meshes.Add(mf);
                var lb = r.localBounds;
                var m = toModel * r.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var p = m.MultiplyPoint3x4(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            if (!any) return false;
            if (look.spec.Hull) return BuildShell(meshes, b);
            var size = b.size * 1.3f;
            float floor = Mathf.Max(size.x, Mathf.Max(size.y, size.z)) * 0.25f;
            fitted = new Vector3(Mathf.Max(size.x, floor), Mathf.Max(size.y, floor), Mathf.Max(size.z, floor)) * Mathf.Max(0.05f, look.spec.size);
            bubble.transform.localPosition = b.center;
            return true;
        }

        /// <summary>The "hull" shape: a shell piece on each of the hull's meshes (the "hull" model's only when there is one: not
        /// the engine glows), 3 % of the longest side x "size" out.</summary>
        bool BuildShell(List<MeshFilter> meshes, Bounds b)
        {
            Transform hull = null;
            foreach (var t in GetComponentsInChildren<Transform>()) if (t.name == "hull") { hull = t; break; }
            foreach (var mf in meshes)
            {
                if (hull != null && !mf.transform.IsChildOf(hull)) continue;
                var go = new GameObject("Shield look shell");
                go.transform.SetParent(mf.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var r = go.AddComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                var mats = new Material[Mathf.Max(1, mf.sharedMesh.subMeshCount)];
                for (int i = 0; i < mats.Length; i++) mats[i] = material;
                r.sharedMaterials = mats;
                r.enabled = false;
                shell.Add(r);
            }
            float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) * transform.lossyScale.x;
            inflate = longest * 0.03f * Mathf.Max(0.05f, look.spec.size);
            return shell.Count > 0;
        }

        void Update()
        {
            if (bubble == null || look == null) return;
            if (!sized) sized = Fit();
            float fraction = share != null ? share() : -1f;
            var spec = look.spec;
            var e = Step(ref state, spec, fraction, Time.deltaTime * 1000f);
            if (e == Event.Broke) PlaySound(look.breakSound);
            else if (e == Event.Restored) PlaySound(look.restoreSound);
            var c = ColorAt(state, spec, fraction, out float scale);
            bool on = sized && c.w > 0.001f;
            if (bubbleRenderer != null && bubbleRenderer.enabled != on) bubbleRenderer.enabled = on;
            foreach (var r in shell) if (r != null && r.enabled != on) r.enabled = on;
            if (!on) return;
            material.SetColor(ColorId, new Color(c.x, c.y, c.z, c.w));
            if (bubbleRenderer != null) bubble.transform.localScale = fitted * scale;
            else material.SetFloat(InflateId, inflate * (1f + (scale - 1f) * 5f));   // the break's swell, out to twice as far
        }

        void PlaySound(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            var clip = ModSounds.Named(name);
            if (clip != null) Sfx.PlayAt(clip, transform.position);   // Sfx.VolumeAt applies the SFX volume
        }

        void Drop()
        {
            if (bubble != null) { bubble.SetActive(false); Destroy(bubble); }
            foreach (var r in shell) if (r != null) { r.gameObject.SetActive(false); Destroy(r.gameObject); }
            shell.Clear();
            if (material != null) Destroy(material);
            bubble = null; material = null; bubbleRenderer = null;
        }

        void OnDestroy() => Drop();

        /// <summary>A UV sphere of radius 0.5: u round the equator, v from the bottom pole to the top.</summary>
        public static Mesh MakeSphere(int around, int rings)
        {
            var verts = new Vector3[(around + 1) * (rings + 1)];
            var normals = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];
            for (int y = 0; y <= rings; y++)
                for (int x = 0; x <= around; x++)
                {
                    float v = (float)y / rings, u = (float)x / around;
                    float lat = (v - 0.5f) * Mathf.PI, lon = u * Mathf.PI * 2f;
                    var n = new Vector3(Mathf.Cos(lat) * Mathf.Sin(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Cos(lon));
                    int i = y * (around + 1) + x;
                    verts[i] = n * 0.5f; normals[i] = n; uvs[i] = new Vector2(u, v);
                }
            var tris = new int[around * rings * 6];
            int t = 0;
            for (int y = 0; y < rings; y++)
                for (int x = 0; x < around; x++)
                {
                    int a = y * (around + 1) + x, b = a + 1, c = a + around + 1, d = c + 1;
                    tris[t++] = a; tris[t++] = b; tris[t++] = c;   // clockwise seen from outside: Unity's front faces
                    tris[t++] = b; tris[t++] = d; tris[t++] = c;
                }
            var mesh = new Mesh { name = "Shield look sphere", vertices = verts, normals = normals, uv = uvs, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
