// RocketTrail.cs
// The smoke trail behind a player rocket / missile / thermo shot (RocketGun::setRadar 0x18b2b0 / RocketGun::update
// 0x18b600; ParticleSystemMesh::emitTrail 0x1b6678 / setQuadEdge). The original gives each of the player's bullets its
// own mesh particle system on Level+0x80 (the particles.png manager, like the exhaust): a quad-strip trail whose next
// section starts every 'sectionMs' (emitTrail: +0x94 += dt up to the record's +0x28, with the emitter at least sqrt(6000)
// units from the last section's start; counted in units flown, the thermo trail hid inside its own 40 m projectile), the
// sections in a ring of 'pool' (the oldest reused, so the trail spans at most pool x sectionMs), each fading from its start to its end colour over
// the record's lifetime; two ribbons crossing at 45 deg (flags 0x1000 | 0x2000 | 0x20000), edges at +-size.
// ParticleSettings records (ParticleSettings::ParticleSettings, stride 0x9c):
//   39  rockets (sort 4) and missiles (5): size 100, every 125 ms, 29 sections, 3000 ms, white -> transparent,
//       particles.png (0.752, 0.002)-(0.998, 0.498): the white smoke strip
//   25-27  thermo guns 28 / 29 / 30 (25 also the cluster missiles, sort 40): size 50 / 100 / 150, every 50 ms, 25
//       sections, 1000 ms, the gold / red / purple strips (0, 0.625)-(0.125, 0.875) + 0.125 per record
//   28  SunFire o50 (193): on another manager, Level+0x98 (material 24096 v_projectiles.png, additive): size 70, every
//       50 ms, 25 sections, 1000 ms, its orange flame strip (0.75, 0)-(0.871, 0.5) (ParticleSettings::init 0x1b5fe6).
//   12  SET_MISSILE_TRAIL, every other RocketGun sort (BombGun inherits setRadar: the EMP bombs, AMR nukes, ionizing
//       missiles and the Shock Blast): not a ribbon but one sprite system on Level+0x84 (sprite_fire, additive) at the
//       bullet, flags 0x2000021 like record 42: 60/s, 1250 ms, size 250..299 +250/s, local velocity (0, 0, -6000), 700
//       behind the bullet, the 4 x 4 sheet, emitting while it lives (MissileTrail). The Liberator (179) has the system with
//       its emission off (RocketGun::update 0x18b8c4), so none here.
//   47  Fireworks (232): record 12 copied (0x1b6210) on Level+0x9c (material 27321 sn_sprite_fireworks_rocket_sparks.png,
//       additive), its own 4 x 4 sheet. #45: only the EMP bombs had a trail; the nukes and the fireworks had none.
// A launch resets the system; the bullet's death stops the emission and (sorts 4 / 5 / 40) the trail is drawn 2000 ms more
// (RocketGun+0xd4). NPC guns never get one (setRadar is the player's). Remake: one camera-facing ribbon instead of the
// crossed pair (the same from every side), each section showing the whole strip (mirrored every other section).

using UnityEngine;

namespace GoF2Remake.Flight
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class RocketTrail
    {
        const float M = 0.05f;
        /// <summary>The interpolated sections one interval may add, and the ring's room for them (Capacity).</summary>
        const int SubSections = 4;
        int Capacity => rec.pool * SubSections;
        const float MinimumSectionDistance = 3.8729835f; // sqrt(6000) original units, converted to remake metres

        public sealed class Record
        {
            public float size, sectionMs, lifeMs, afterDeathMs;
            public int pool;
            public Rect uv;   // particles.png, GL (bottom-left) UVs
        }

        static readonly Record Rocket = new Record
            { size = 100f, sectionMs = 125f, pool = 29, lifeMs = 3000f, afterDeathMs = 2000f, uv = Rect.MinMaxRect(0.752f, 0.002f, 0.998f, 0.498f) };

        static Record Thermo(int k, float size, bool cluster) => new Record
            { size = size, sectionMs = 50f, pool = 25, lifeMs = 1000f, afterDeathMs = cluster ? 2000f : 1000f,
              uv = Rect.MinMaxRect(0.002f + 0.125f * k, 0.625f, 0.125f + 0.125f * k, 0.875f) };

        /// <summary>Record 28, the SunFire o50's flame ribbon on v_projectiles.png (MaterialFor).</summary>
        static readonly Record Sunfire = new Record
            { size = 70f, sectionMs = 50f, pool = 25, lifeMs = 1000f, afterDeathMs = 1000f, uv = Rect.MinMaxRect(0.75f, 0f, 0.871f, 0.5f) };

        /// <summary>The ribbon's material: the SunFire's on its own atlas (Level+0x98), every other on particles.png.</summary>
        public static Material MaterialFor(Gun gun)
        {
            var assets = CombatAssets.Load();
            if (assets == null) return null;
            return gun != null && gun.kind == Gun.Kind.Thermo && gun.lookIndex == 193 ? assets.sunfireTrailMaterial : assets.particlesMaterial;
        }

        /// <summary>The record for a player gun with a mod's trail (WeaponFx.trail): its width and life over the game's
        /// record, the rocket's for a weapon that has none; null = no trail.</summary>
        public static Record For(Gun gun, TrailLook look)
        {
            var rec = For(gun);
            if (look == null) return rec;
            if (look.none) return null;
            var b = rec ?? Rocket;
            return new Record
            {
                size = look.width > 0f ? look.width : b.size, lifeMs = look.lifeMs > 0f ? look.lifeMs : b.lifeMs, sectionMs = b.sectionMs,
                pool = Mathf.Clamp(Mathf.CeilToInt((look.lifeMs > 0f ? look.lifeMs : b.lifeMs) / b.sectionMs) + 1, 4, 120),
                afterDeathMs = b.afterDeathMs, uv = b.uv,
            };
        }

        /// <summary>The record for a player gun, null = no trail (RocketGun::setRadar's cases).</summary>
        public static Record For(Gun gun)
        {
            if (gun == null) return null;
            if (gun.kind == Gun.Kind.Rocket || gun.kind == Gun.Kind.Missile || gun.missiles) return Rocket;   // + mod guns firing missiles
            if (gun.kind == Gun.Kind.ClusterMissile) return Thermo(0, 50f, true);
            if (gun.kind == Gun.Kind.Thermo)
                return gun.lookIndex switch { 28 => Thermo(0, 50f, false), 29 => Thermo(1, 100f, false), 30 => Thermo(2, 150f, false),
                                              193 => Sunfire, _ => null };
            return null;
        }

        /// <summary>The BombGun sorts with a record-12 / 47 sprite trail (not the Liberator, whose emission stays off).</summary>
        public static bool HasMissileTrail(Gun gun) =>
            gun != null && (gun.kind == Gun.Kind.EmpBomb || gun.kind == Gun.Kind.Nuke || gun.kind == Gun.Kind.Ionizing || gun.kind == Gun.Kind.ShockBlast)
            && gun.lookIndex != 179;

        /// <summary>The minimum distance between smoke sections, in remake metres.</summary>
        public static float SectionDistance => MinimumSectionDistance;

        /// <summary>A single, stable ribbon axis. The fallback is essential when the missile points at the camera.</summary>
        public static Vector3 RibbonSide(Vector3 tangent, Vector3 toCamera, Vector3 fallback)
        {
            var side = Vector3.Cross(tangent, toCamera);
            if (side.sqrMagnitude < 1e-8f) side = fallback;
            return side.sqrMagnitude > 1e-8f ? side.normalized : Vector3.right;
        }

        /// <summary>Record 12 (setRadar's last case, addSystem(Level+0x84, bullet, 0xc)) for a bomb, record 47 on the fireworks'
        /// sparks for the Fireworks (232); null otherwise. Emission off: Play / Stop per launch, the pose set each frame.</summary>
        public static ParticleSystem MissileTrail(Gun gun, Transform parent)
        {
            var assets = CombatAssets.Load();
            var mat = !HasMissileTrail(gun) || assets == null ? null : gun.lookIndex == 232 ? assets.fireworksSparkMaterial : assets.fireMaterial;
            if (mat == null) return null;
            var ps = ShipSmoke.Create(parent, "Missile trail", mat, 1.25f, 250f, 299f, 76, 0f, Vector3.zero, -700f, 250f, 1);
            var main = ps.main;
            main.startSpeed = -6000f * M;   // +0x6c, along the bullet's -Z (the box shape emits along +Z)
            var em = ps.emission;
            em.rateOverTime = 60f;
            return ps;
        }

        readonly Record rec;
        readonly GameObject go;
        readonly Mesh mesh;
        readonly Vector3[] points;     // ring, oldest at 'first'
        readonly float[] born;         // ms
        int first, count;
        float sinceSection, clock, deadFor = -1f;
        Vector3 last;
        Vector3[] verts;
        Vector2[] uvs;
        Color32[] cols;
        int[] tris;
        int trisSet = -1;   // the sections the mesh's triangles cover now, -1 = cleared

        /// <summary>A mod's colour (TrailLook.color), white = the game's.</summary>
        readonly Color tint;

        public RocketTrail(Record record, Transform parent, Material material, Color? tint = null)
        {
            rec = record;
            this.tint = tint ?? Color.white;
            points = new Vector3[Capacity];
            born = new float[Capacity];
            go = new GameObject("Rocket trail");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            mesh = new Mesh { name = "Rocket trail" };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<RocketTrailMesh>().owned = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            int n = Capacity + 1;   // the sections plus the rocket itself
            verts = new Vector3[n * 2];
            uvs = new Vector2[n * 2];
            cols = new Color32[n * 2];
            tris = new int[(n - 1) * 6];
            for (int i = 0; i < n - 1; i++)
            {
                int v = i * 2, t = i * 6;
                tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v + 1; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }
            go.SetActive(false);
        }

        /// <summary>A launch at 'position' (resetSystem + enableSystemEmit).</summary>
        public void Restart(Vector3 position)
        {
            first = count = 0;
            sinceSection = 0f;
            deadFor = -1f;
            last = position;
            Push(position);
            go.SetActive(true);
        }

        /// <summary>The bullet gone: no new sections, drawn for the record's after-death time.</summary>
        public void Stop() { if (go.activeSelf && deadFor < 0f) deadFor = 0f; }

        public void Clear() { count = 0; deadFor = -1f; go.SetActive(false); }

        void Push(Vector3 p)
        {
            if (count == Capacity) { first = (first + 1) % Capacity; count--; }   // the oldest section reused
            int i = (first + count) % Capacity;
            points[i] = p;
            born[i] = clock;
            count++;
        }

        /// <summary>Per frame: 'alive' with the bullet at 'position'; the ribbon faces 'cam'.</summary>
        public void Tick(float dtMs, bool alive, Vector3 position, Camera cam)
        {
            if (!go.activeSelf) return;
            clock += dtMs;
            if (deadFor >= 0f)
            {
                deadFor += dtMs;
                if (deadFor >= rec.afterDeathMs) { Clear(); return; }
            }
            else if (alive)
            {
                // emitTrail: a new section once +0x94 (dt summed) reaches the record's +0x28 ms and the emitter is at least
                // sqrt(6000) units from the last section's start (+0x80); meanwhile the head follows the bullet (Build).
                sinceSection += dtMs;
                if (sinceSection >= rec.sectionMs && (position - last).sqrMagnitude >= MinimumSectionDistance * MinimumSectionDistance)
                {
                    // Preserve the original cadence while filling large frame/speed gaps. A single late section made
                    // the ribbon visibly faceted and changed its apparent LOD from frame to frame.
                    float distance = Vector3.Distance(last, position);
                    // At most SubSections per interval: the ring holds pool x SubSections, so the smoke still lasts its
                    // lifetime (CodeRabbit, PR 31: twenty sections an interval overwrote young smoke in a 29-slot ring).
                    int sections = Mathf.Clamp(Mathf.CeilToInt(distance / MinimumSectionDistance), 1, SubSections);
                    for (int section = 1; section <= sections; section++)
                        Push(Vector3.Lerp(last, position, section / (float)sections));
                    last = position;
                    sinceSection -= rec.sectionMs;
                }
            }
            while (count > 0 && clock - born[first] >= rec.lifeMs) { first = (first + 1) % Capacity; count--; }
            Build(deadFor < 0f && alive ? position : (Vector3?)null, cam);
        }

        void Build(Vector3? head, Camera cam)
        {
            int n = count + (head.HasValue ? 1 : 0);
            if (n < 2 || cam == null) { if (trisSet >= 0) { mesh.Clear(); trisSet = -1; } return; }
            var camPos = cam.transform.position;
            float half = rec.size * M;
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), max = -min;
            Vector3 P(int k) => k < count ? points[(first + k) % Capacity] : head.Value;
            float Age(int k) => k < count ? clock - born[(first + k) % Capacity] : 0f;
            Vector3 trailTangent = n > 1 ? P(n - 1) - P(0) : Vector3.zero;
            Vector3 fallback = cam.transform.right;
            Vector3 sideAxis = RibbonSide(trailTangent, camPos - P(0), fallback) * half;
            for (int k = 0; k < n; k++)
            {
                var p = P(k);
                verts[k * 2] = p - sideAxis;
                verts[k * 2 + 1] = p + sideAxis;
                min = Vector3.Min(min, Vector3.Min(p - sideAxis, p + sideAxis));
                max = Vector3.Max(max, Vector3.Max(p - sideAxis, p + sideAxis));
                // the whole strip per section, mirrored every other one; u across, v along
                float v = (k & 1) == 0 ? rec.uv.yMin : rec.uv.yMax;
                uvs[k * 2] = new Vector2(rec.uv.xMin, v);
                uvs[k * 2 + 1] = new Vector2(rec.uv.xMax, v);
                // FFFFFFFF -> 00000000 over the life (additive: the RGB fades too)
                float f = Mathf.Clamp01(1f - Age(k) / rec.lifeMs);
                cols[k * 2] = cols[k * 2 + 1] = new Color32((byte)(255f * f * tint.r), (byte)(255f * f * tint.g), (byte)(255f * f * tint.b), (byte)(255f * f * tint.a));
            }
            for (int k = n; k < verts.Length / 2; k++) verts[k * 2] = verts[k * 2 + 1] = verts[(n - 1) * 2];
            // The same vertex count every frame: no Clear, the triangles only when the sections change, the bounds from the
            // points (the unused vertices sit on the last one).
            mesh.SetVertices(verts, 0, verts.Length, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            if (trisSet != n) { mesh.SetTriangles(tris, 0, (n - 1) * 6, 0, false); trisSet = n; }
            mesh.bounds = new Bounds((min + max) * 0.5f, max - min);
        }

        public void Destroy()
        {
            if (go != null) Object.Destroy(go);
        }
    }

    // Runtime only: the whole rig can be destroyed without calling RocketTrail.Destroy.
    sealed class RocketTrailMesh : MonoBehaviour
    {
        internal Mesh owned;
        void OnDestroy() { if (owned != null) Destroy(owned); }
    }
}
