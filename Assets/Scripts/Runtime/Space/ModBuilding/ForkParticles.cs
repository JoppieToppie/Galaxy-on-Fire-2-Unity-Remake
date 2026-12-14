// ForkParticles.cs
// Remake mods: one Fork Particle Studio emitter at a point of a room (interiors.json "particles", ModInteriors; the GoF3
// Manticore hangar's welding sparks, romfs particles/hangar_red_sparks.psb and hangar_shipwheel_sparks.psb). Fork's own
// sequence, as GoF3's runtime runs it (libgofm.so, decompiled):
//   birth   _frkParticleBirthCone: a direction (cos a x r, 10, sin a x r) normalised, a random around the axis, r random up
//           to the emitter's spread (EData +0xe0), turned onto the emitter's axis; a speed in [min, max] along it
//   physics _frkParticleDefaultPhysics: the gravity (EData +0xd0) added to the velocity, the velocity to the position
//   looks   the size and colour keys along the life (CustomForkEmitter, as EngineFx's trails: EngineFx.ForkColour)
//   rate    particles a second (EData +0xcc), or bursts: a rate-0 emitter only bursts when the game fires it
//           (_frkPEmitterBurstProcess, the count the caller's); here every burstEvery seconds, burstCount particles
// Each particle is a quad facing the camera, stretched along its motion (EngineFx.BuildFork's), drawn additively in gamma
// as GoF3 draws them (GoF2/ModUnlit with vertex colours, ModMaterials.ForkParticles). Built into the room's template
// (ModInteriors.Build), so it only runs in a room shown (the template's holder is inactive).

using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Modding
{
    /// <summary>A Fork emitter at a fixed point of a room: thrown, falling particles (a room's "particles").</summary>
    public class ForkParticles : MonoBehaviour
    {
        [SerializeField] CustomForkEmitter em;

        class Particle { public Vector3 pos, vel; public float age, life, s0, s1, s2; }
        readonly List<Particle> particles = new List<Particle>();
        Mesh mesh;
        float carry, nextBurst = -1f;
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<Color> colours = new List<Color>();
        readonly List<int> tris = new List<int>();

        /// <summary>An emitter at 'at' (the parent's space) drawn with 'mat' (ModMaterials.ForkParticles).</summary>
        internal static ForkParticles Add(Transform parent, string name, Vector3 at, CustomForkEmitter em, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var f = go.AddComponent<ForkParticles>();
            f.em = em;
            return f;
        }

        void OnEnable()
        {
            if (mesh == null) { mesh = new Mesh { name = name }; mesh.MarkDynamic(); }
            GetComponent<MeshFilter>().sharedMesh = mesh;
            if (em?.burstEvery != null && em.burstEvery.Length > 0) nextBurst = Range(em.burstEvery);
        }

        void OnDestroy() { if (mesh != null) Destroy(mesh); }

        static float Range(float[] r) => r == null || r.Length == 0 ? 0f : r.Length == 1 ? r[0] : Random.Range(r[0], r[1]);

        void Update() => Step(Time.deltaTime);

        /// <summary>The particles alive (tests).</summary>
        internal int Count => particles.Count;
        /// <summary>A particle's position and velocity (this object's space; tests).</summary>
        internal (Vector3 pos, Vector3 vel) ParticleAt(int i) => (particles[i].pos, particles[i].vel);
        internal void Init(CustomForkEmitter e) { em = e; nextBurst = e?.burstEvery != null && e.burstEvery.Length > 0 ? Range(e.burstEvery) : -1f; }

        /// <summary>One step of 'dt' seconds: age, move, emit, draw.</summary>
        internal void Step(float dt)
        {
            if (em == null || dt <= 0f) return;
            // age, drop, move (Fork's default physics: the gravity on the velocity, the velocity on the position)
            var g = new Vector3(0f, em.gravity, 0f);
            for (int i = particles.Count - 1; i >= 0; i--)
            {
                var p = particles[i];
                p.age += dt;
                if (p.age >= p.life) { particles.RemoveAt(i); continue; }
                p.vel += g * dt;
                p.pos += p.vel * dt;
            }
            // birth: by the rate, or the bursts of a burst-only emitter
            int n = 0;
            if (nextBurst >= 0f)
            {
                nextBurst -= dt;
                for (int burst = 0; burst < 4 && nextBurst <= 0f; burst++)
                {
                    n += em.burstCount != null && em.burstCount.Length > 0
                        ? Random.Range(em.burstCount[0], (em.burstCount.Length > 1 ? em.burstCount[1] : em.burstCount[0]) + 1) : 20;
                    nextBurst += Mathf.Max(0.05f, Range(em.burstEvery));
                }
                nextBurst = Mathf.Max(0f, nextBurst);
            }
            else
            {
                carry += em.rate * dt;
                n = (int)carry;
                carry -= n;
            }
            n = Mathf.Min(n, Mathf.Max(0, em.max - particles.Count));
            if (n > 0)
            {
                var up = em.axis != null && em.axis.Length >= 3 ? new Vector3(em.axis[0], em.axis[1], em.axis[2]) : Vector3.up;
                var turn = Quaternion.FromToRotation(Vector3.up, up.sqrMagnitude > 1e-8f ? up.normalized : Vector3.up);
                for (int i = 0; i < n; i++)
                {
                    float a = Random.value * 2f * Mathf.PI, r = Random.value * em.spread;
                    var dir = turn * new Vector3(Mathf.Cos(a) * r, 10f, Mathf.Sin(a) * r).normalized;
                    particles.Add(new Particle
                    {
                        pos = Vector3.zero, vel = dir * Range(em.speed), life = Mathf.Max(0.01f, Range(em.life)),
                        s0 = Range(em.sizeStart), s1 = Range(em.sizeMid ?? em.sizeStart), s2 = Range(em.sizeEnd ?? em.sizeStart),
                    });
                }
            }
            if (mesh != null) Build();
        }

        /// <summary>The particles as quads facing the camera (this object's space), each stretched along its motion.</summary>
        void Build()
        {
            verts.Clear(); uvs.Clear(); colours.Clear(); tris.Clear();
            var cam = Camera.main;
            var eye = cam != null ? transform.InverseTransformPoint(cam.transform.position) : Vector3.back * 100f;
            foreach (var q in particles)
            {
                float t = Mathf.Clamp01(q.age / q.life), m = em.sizeMidTime;
                float size = t < m ? Mathf.Lerp(q.s0, q.s1, m > 0f ? t / m : 1f) : Mathf.Lerp(q.s1, q.s2, m < 1f ? (t - m) / (1f - m) : 1f);
                if (size <= 0f) continue;
                var view = (eye - q.pos).normalized;
                var along = q.vel - view * Vector3.Dot(q.vel, view);
                if (along.sqrMagnitude < 1e-8f) along = Vector3.Cross(view, Vector3.right);
                along = along.normalized * (0.5f * size);
                var side = Vector3.Cross(along.normalized, view) * (0.5f * size);
                int b = verts.Count;
                verts.Add(q.pos - along - side); uvs.Add(new Vector2(0f, 0f));
                verts.Add(q.pos - along + side); uvs.Add(new Vector2(1f, 0f));
                verts.Add(q.pos + along + side); uvs.Add(new Vector2(1f, 1f));
                verts.Add(q.pos + along - side); uvs.Add(new Vector2(0f, 1f));
                var c = EngineFx.ForkColour(em, t);
                colours.Add(c); colours.Add(c); colours.Add(c); colours.Add(c);
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2); tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
            }
            mesh.Clear();
            if (verts.Count == 0) return;
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetColors(colours); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }
    }
}
