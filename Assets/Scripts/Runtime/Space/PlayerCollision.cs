// PlayerCollision.cs
// PlayerEgo::calcCollision 0xab550 (Reference/research/ship_combat.md 2.9), on the player ship. Runs after the ship has
// moved each frame, like PlayerEgo::update, over the landmarks, then the NPC ships, then the asteroids:
//   station, jumpgate, freighters (Obstacle)   the ship is put on the surface of the volumes it is inside
//                                              (projectCollisionOnSurface) and keeps flying, so it slides along them;
//                                              camera hit() (shake 1000 ms, +-6 units); no damage
//   NPC fighters                               none: the player flies through them (they have no volumes)
//   asteroids                                  the asteroid is destroyed (damage 9999, normal death), the player takes
//                                              20 (shield -> armor -> hull), camera hit(); no push
//   the wormhole (Wormhole)                    visible and not shrinking, within 40000 units: its loop sound, the ship
//                                              pulled toward it by (40000 - d) / 256 units per original frame, camera
//                                              hit(); within 1000 units the ship is inside (PlayerEgo+0x25)
// Collision is off during the launch / arrival camera and the jump scenes (PlayerEgo+0x144, set by the level), while
// mining (PlayerEgo+0x356 with a mining phase 1-3) and once dead.
// The 1000 ms jitter of the ship model after a hit (PlayerEgo+0x328 / +0x32c, +-0.006 units) is too small to see and
// isn't reproduced.
// Remake: a phase cloak (PlayerCloak.Phasing, a mod item's attribute 104) lets the ship pass through the landmarks, the
// freighters, other players' ships and the asteroids while it is cloaked; the wormhole still pulls.
// Remake haptics: running into a landmark is a knock, then a scraping rumble while the ship slides along it; an asteroid a
// knock; the wormhole's pull a rumble that grows toward it.
// Remake (2026-11-02, Options > Gameplay "Collision damage", Settings.CollisionDamage, off by default): EVERSPACE 2's
// collision damage (decompiled: BP_CollisionDamageComponent's ComponentHit graph, on every ship; the player's
// CollisionDamageFactor attribute 1). Per hit: strength = |impulse| / mass / DamagePercentageDivisor 50 000, i.e. the speed
// lost into the surface in cm/s over 50 000; from MinDamagePercent 0.01 (5 m/s) and outside the GracePeriodDuration 0.5 s
// after a hit, damage = strength ^ 1.5 x the ship's maximum hit points x DamageMultiplier 1 x the factor (the whole hull at
// 500 m/s, a quarter at 200 m/s, 3 % at 50 m/s, 0.1 % at 5 m/s), dealt as a point hit (its Kinetic half and Energy third the remake's one
// number through the shield first). Here the speed into the surface is the ship's velocity against the push-out normal
// (a landmark's volume, a hull), or toward the asteroid's centre (which the original's rule destroys; with the option on
// the asteroid costs this instead of 20), and the maximum hit points are the hull's and the armour's.


using System;
using UnityEngine;

namespace GoF2Remake.Flight
{
    [DefaultExecutionOrder(50)]   // after ShipController has moved the ship
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // 'overlaps' is a scratch buffer: nothing to reset
    public class PlayerCollision : MonoBehaviour
    {
        /// <summary>Set by the level each frame: launch / arrival camera, jump scenes (collision off).</summary>
        [NonSerialized] public bool off;
        /// <summary>Set by the level: the autopilot flies into the jumpgate's sphere to use it (SystemJump).</summary>
        [NonSerialized] public bool ignoreGate;
        /// <summary>This frame the ship touched the station (MGame::dockEvent: with the autopilot to it, that docks).</summary>
        public bool TouchingStation { get; private set; }
        /// <summary>The orbit's wormhole (landmark 3), null = none.</summary>
        [NonSerialized] public GoF2Remake.World.Wormhole wormhole;
        /// <summary>Set by the level: the wormhole neither pulls nor takes the player now (SpaceLevel.WormholeHeld).</summary>
        [NonSerialized] public Func<bool> wormholeHeld;
        /// <summary>Set by the level: the wormhole doesn't pull, but entering it still counts (SpaceLevel.WormholeNoPull).</summary>
        [NonSerialized] public Func<bool> wormholeNoPull;
        /// <summary>PlayerEgo::isInWormhole: pulled within 1000 units (and alive).</summary>
        public bool InWormhole { get; private set; }
        /// <summary>Remake events: an event's wormhole (SpaceLevel.OpenEventWormhole), null = none; it pulls like the story's.</summary>
        [NonSerialized] public GoF2Remake.World.Wormhole eventWormhole;
        /// <summary>Within 1000 units of the event's wormhole: SpaceLevel rides it to its destination.</summary>
        public bool InEventWormhole { get; private set; }

        PlayerHealth health;
        ChaseCamera chase;
        Mining mining;
        ShipController ship;
        // EVERSPACE 2's collision damage (Settings.CollisionDamage)
        public const float DamageDivisorMps = 500f, MinDamageStrength = 0.01f, DamageExponent = 1.5f, GraceSeconds = 0.5f;
        float graceLeft;
        bool scraping, scrapedLastFrame;   // haptics: touching a landmark this frame / the frame before
        const float ScrapeRumble = 0.35f;
        /// <summary>Docking at a story object: no collision while easing in, docked or leaving (set by the level).</summary>
        [System.NonSerialized] public ObjectDocking docking;
        /// <summary>The player's cloak (set by the level), for the phase cloak.</summary>
        [NonSerialized] public PlayerCloak cloak;

        public void Setup(PlayerHealth playerHealth, ChaseCamera chaseCamera, Mining miningSystem)
        {
            health = playerHealth;
            chase = chaseCamera;
            mining = miningSystem;
        }

        /// <summary>The local player's collision shapes for SMEP's reciprocal NPC contact. Uses the native hull boxes
        /// when available and falls back to the existing probe sphere.</summary>
        internal int SmepShapeCount => hullBoxes.Count > 0 ? hullBoxes.Count : probe != null ? 1 : 0;
        internal Collider SmepShapeAt(int index) => hullBoxes.Count > 0
            ? (Collider)hullBoxes[index] : index == 0 ? probe : null;
        internal SphereCollider Probe => probe;

        // Remake: where the ship was after last frame's collision, for the hull sweep (none after a skipped frame)
        Vector3 lastPosition;
        Quaternion lastRotation;
        bool hasLastPosition;
        const float MaxSweepMeters = 300f;   // a longer step is a teleport (a jump, a launch, an event's move), not flight

        /// <summary>EVERSPACE 2's collision damage for a hit at 'intoSpeedMps' (the speed lost into the surface, m/s) on a ship of
        /// 'maxHealth' hit points: strength = the speed over 500 m/s (50 000 cm/s), nothing below 0.01 (5 m/s), else
        /// strength ^ 1.5 x maxHealth.</summary>
        public static float CollisionDamage(float intoSpeedMps, float maxHealth)
        {
            float strength = Mathf.Max(0f, intoSpeedMps) / DamageDivisorMps;
            if (strength < MinDamageStrength) return 0f;
            return Mathf.Pow(strength, DamageExponent) * Mathf.Max(0f, maxHealth);
        }

        /// <summary>The ship's velocity (m/s, world): free flight's own, the original's along the nose.</summary>
        Vector3 Velocity()
        {
            if (ship == null) ship = GetComponent<ShipController>();
            if (ship == null) return Vector3.zero;
            return ship.Model.FreeFlight ? ship.Model.FreeVelocity * (ship.metersPerUnit * 1000f) : transform.forward * ship.SpeedMetersPerSecond;
        }

        /// <summary>Remake: EVERSPACE 2's collision damage for a hit whose surface pushed the ship along 'normal' (an asteroid:
        /// the way to it, negated), within the grace period none.</summary>
        void Ram(Vector3 normal)
        {
            if (!GoF2Remake.Data.Settings.CollisionDamage || graceLeft > 0f || health == null || health.Target == null || normal.sqrMagnitude < 1e-8f) return;
            float into = Mathf.Max(0f, -Vector3.Dot(Velocity(), normal.normalized));
            float maxHealth = health.Hp != null ? health.Hp.maxHull + health.Hp.maxArmor : health.Target.maxHp;
            float dmg = CollisionDamage(into, maxHealth);
            if (dmg <= 0f) return;
            graceLeft = GraceSeconds;
            if (!health.invulnerable) health.Target.Damage(dmg);
        }

        void Update()
        {
            TouchingStation = false;
            scraping = false;
            if (graceLeft > 0f) graceLeft -= Time.deltaTime;
            // Remake: the enemies' shots hit the collision probe too, not only the hull (Target.hitSphereRadius).
            if (health != null && health.Target != null) health.Target.hitSphereRadius = ProbeRadius();
            if (off || health == null || health.Dead) { wormhole?.SetSound(false); eventWormhole?.SetSound(false); scrapedLastFrame = false; hasLastPosition = false; return; }
            if (mining != null && mining.State != Mining.Phase.Idle) { scrapedLastFrame = false; hasLastPosition = false; return; }
            if (docking != null && docking.Busy && docking.State != ObjectDocking.Phase.Approach) { scrapedLastFrame = false; hasLastPosition = false; return; }   // easing onto a docking point
            CheckWormhole();
            if (cloak != null && cloak.Phasing) { scrapedLastFrame = false; hasLastPosition = false; return; }   // phased out: nothing solid
            SweepHulls();
            CheckObstacles(true);
            CheckHulls(true);
            CheckObstacles(false);
            CheckHulls(false);
            CheckAsteroids();
            if (scraping)
            {
                if (!scrapedLastFrame) Haptics.Play(Haptics.Impact);
                Haptics.Rumble(ScrapeRumble);
            }
            scrapedLastFrame = scraping;
            lastPosition = transform.position;
            lastRotation = transform.rotation;
            hasLastPosition = true;
        }

        void Hit()
        {
            if (chase != null && chase.enabled) chase.Shake(1000f, 6f);   // TargetFollowCamera::hit
        }

        void CheckObstacles(bool landmarks)
        {
            var all = Obstacle.All;
            for (int i = 0; i < all.Count; i++)
            {
                var o = all[i];
                if (o == null || o.landmark != landmarks || !o.Active || (o.UsesHull && !o.isStation)) continue;   // station volumes supplement the mesh hull
                if (ignoreGate && o.cubeIsContact) continue;
                // Remake: the object being docked at doesn't block its own approach (the original's autopilot could pin the
                // ship on a hull face when it started beside the object; from afar it comes in over the top anyway).
                if (docking != null && docking.State == ObjectDocking.Phase.Approach && docking.Target != null
                    && (o.gameObject == docking.Target.gameObject
                        // ... nor the station a docking target stands in for (102: Tadram's pads)
                        || (o.isStation && (o.transform.position - docking.Target.transform.position).sqrMagnitude < 1f))) continue;
                var pos = transform.position;
                float radius = o.isStation ? ProbeRadius() : 0f;
                if (o.isStation ? !o.TouchesSphere(pos, radius, out _) : !o.Touches(pos, out _)) continue;
                transform.position = o.isStation ? o.PushOutSphere(pos, radius) : o.PushOut(pos);
                Ram(transform.position - pos);
                if (o.isStation) TouchingStation = true;
                scraping = true;
                Hit();
            }
        }

        // Remake (HullCollision): the landmarks' / freighters' real shapes. The ship is a sphere (ProbeRadius) pushed out of
        // every hull it overlaps (Physics.ComputePenetration), so it slides along the hull as on the original's volumes,
        // flies through its gaps and doesn't stop short of it in a box's empty corner.
        static readonly Collider[] overlaps = new Collider[32];
        SphereCollider probe;

        Func<HullBody, bool> solid;

        /// <summary>A hull the ship collides with: an obstacle's (Active: it has volumes too, so a mod station's "collision":
        /// "none" has no hull contact either), not the gate the autopilot flies into, not the object being docked at (nor the
        /// station a docking target stands in for).</summary>
        bool Solid(HullBody body)
        {
            if (body == null || !body.Collides) return false;
            var o = body.obstacle;
            // Capital subsystems, turrets and some assembled mod parts have a real hull but no Obstacle. They are
            // non-flyable hulls, so they must still block the player; only a flyable hull (and our own hull) is allowed
            // through here. Original mode still leaves these out through HullBody.Collides.
            if (o == null)
                return UnownedHullBlocksPlayer(body, health != null ? health.Target : null);
            if (!o.Active) return false;   // not taken by the ship collision mode: the volumes (CheckLandmarks)
            if (ignoreGate && o.cubeIsContact) return false;
            if (docking != null && docking.State == ObjectDocking.Phase.Approach && docking.Target != null
                && (o.gameObject == docking.Target.gameObject
                    || (o.isStation && (o.transform.position - docking.Target.transform.position).sqrMagnitude < 1f))) return false;
            return true;
        }

        internal static bool UnownedHullBlocksPlayer(HullBody body, Target ownTarget) =>
            body != null && body.target != ownTarget && !body.flyableShip;

        /// <summary>Remake (after a contributor's precise-collision version, 2026-10-11): the probe sphere swept from last
        /// frame's place to this one; a hull it runs into on the way stops the ship short of it, so a fast ship (boost,
        /// fast-forward: up to ~25 m a frame) can't pass a thin part between two frames. The push below then slides it.</summary>
        void SweepHulls()
        {
            if (!HullCollision.Any || !hasLastPosition) return;
            var pos = transform.position;
            var step = pos - lastPosition;
            float len = step.magnitude;
            float r = ProbeRadius();
            if (len < 0.0001f || len > MaxSweepMeters) return;
            EnsureHullBoxes();
            solid ??= Solid;
            if (hullBoxes.Count > 0)
            {
                var previous = lastRotation * Quaternion.Inverse(transform.rotation);
                float fraction = 1f;
                HullBody contact = null;
                Vector3 normal = default;
                foreach (var box in hullBoxes)
                {
                    var t = box.transform;
                    var end = t.TransformPoint(box.center);
                    var start = lastPosition + previous * (end - pos);
                    var ext = Abs(Vector3.Scale(box.size * 0.5f, t.lossyScale));
                    float radius = Mathf.Min(ext.x, Mathf.Min(ext.y, ext.z));
                    if (radius <= 0f || !HullCollision.SweepContact(start, end, radius, solid, out float distance, out var body, out var n)) continue;
                    float at = distance / Vector3.Distance(start, end);
                    if (at > fraction) continue;
                    fraction = at;
                    contact = body;
                    normal = n;
                }
                if (contact != null)
                {
                    transform.position = lastPosition + step * fraction;
                    // A tangent stop has no penetration for the push pass to report.
                    HullImpact(contact.obstacle, normal);
                }
                return;
            }
            if (len < r * 0.5f) return;
            // Half the probe: a ship the push left resting on a hull touches it with the whole probe, and a cast that starts
            // inside a collider never reports it (distance 0); the half is clear of it. Stopped the other half short of the
            // hit, so at most that much overlap is left for the push.
            // And the ship's centre as a ray (the contributor's way), which can't start inside: a slanted face beside the path
            // already touches the half sphere where it starts. The nearer stop wins.
            float half = r * 0.5f, stop = float.MaxValue;
            if (HullCollision.Sweep(lastPosition, pos, half, solid, out float sphereHit)) stop = sphereHit - half;
            if (HullCollision.Sweep(lastPosition, pos, 0.01f, solid, out float centreHit)) stop = Mathf.Min(stop, centreHit - r);
            if (stop == float.MaxValue) return;
            transform.position = lastPosition + step / len * Mathf.Max(0f, stop);
        }

        /// <summary>The hulls push the ship out of them: its slice boxes (HullBoxes), else the probe sphere.</summary>
        void CheckHulls(bool landmarks)
        {
            if (!HullCollision.Any) return;
            ProbeRadius();
            EnsureHullBoxes();
            if (hullBoxes.Count == 0) PushOutOfHulls(probe, landmarks);
            else foreach (var box in hullBoxes) PushOutOfHulls(box, landmarks);
        }

        void PushOutOfHulls(Collider shape, bool landmarks)
        {
            var t = shape.transform;
            int n = shape is BoxCollider b
                ? HullCollision.OverlapBox(t.TransformPoint(b.center), Abs(Vector3.Scale(b.size * 0.5f, t.lossyScale)), t.rotation, overlaps)
                : HullCollision.Overlap(t.position, probe.radius, overlaps);
            for (int k = 0; k < n; k++)
            {
                var c = overlaps[k];
                var body = HullCollision.BodyOf(c);
                if (!Solid(body) || body.obstacle.landmark != landmarks || !HullCollision.Shown(c)) continue;
                var o = body.obstacle;
                if (!Physics.ComputePenetration(shape, t.position, t.rotation, c, c.transform.position, c.transform.rotation, out var dir, out float dist)) continue;
                transform.position += dir * dist;   // moves 'shape' with it
                HullImpact(o, dir);
            }
        }

        void HullImpact(Obstacle o, Vector3 normal)
        {
            Ram(normal);
            if (o.isStation) TouchingStation = true;
            if (!scraping) Hit();
            scraping = true;
        }

        /// <summary>Metres: the probe sphere round the ship's centre, a third of the model's largest extent (the original
        /// tests the ship's centre point, so half the hull sank into a station). Made once per model.</summary>
        float ProbeRadius()
        {
            if (ship == null) ship = GetComponent<ShipController>();
            var model = ship != null ? ship.visualModel : null;
            bool created = probe == null;
            if (created)
            {
                var go = new GameObject("CollisionProbe") { layer = HullCollision.ProbeLayer };
                go.transform.SetParent(transform, false);
                probe = go.AddComponent<SphereCollider>();
                probe.isTrigger = true;
            }
            if (created || model != probeModel)
            {
                probeModel = model;
                float size = 20f;
                if (model != null)
                {
                    var b = new Bounds(model.position, Vector3.zero);
                    foreach (var mr in model.GetComponentsInChildren<MeshRenderer>()) b.Encapsulate(mr.bounds);
                    size = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                }
                probe.radius = Mathf.Clamp(size / 3f, 3f, 60f);
            }
            return probe.radius;
        }

        Transform probeModel;

        // Remake (2026-11-20, after SpectreAnims's #364): the ship's own outline against the hulls, so its nose and wings
        // don't sink into a station where the probe sphere round its centre didn't reach. ModCapitalShips.Measure's
        // slices along the ship's length (up to 8 boxes round its hull's points), as trigger boxes on the model, turned
        // with it. Only against hulls (Mixed / Exact): the original's volumes keep testing the ship's centre point.
        readonly System.Collections.Generic.List<BoxCollider> hullBoxes = new System.Collections.Generic.List<BoxCollider>();
        Transform hullBoxModel;

        void EnsureHullBoxes()
        {
            var model = probeModel;   // ProbeRadius has just read the ship's model
            if (model == hullBoxModel) return;
            foreach (var box in hullBoxes) if (box != null) Destroy(box.gameObject);
            hullBoxes.Clear();
            hullBoxModel = model;
            if (model == null) return;
            var volumes = GoF2Remake.Modding.ModCapitalShips.Measure(model.gameObject, Quaternion.identity);
            if (volumes == null) return;
            foreach (var v in volumes)
            {
                if (v.sphere) continue;
                var go = new GameObject("HullBox") { layer = HullCollision.ProbeLayer };
                go.transform.SetParent(model, false);
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = v.centre;
                box.size = v.half * 2f;
                hullBoxes.Add(box);
            }
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        void CheckWormhole()
        {
            if (Pull(wormhole, true)) InWormhole = true;
            if (Pull(eventWormhole, false)) InEventWormhole = true;
        }

        /// <summary>One wormhole's pull (the story's rules only for 'story'); true: the ship is inside.</summary>
        bool Pull(GoF2Remake.World.Wormhole w, bool story)
        {
            if (w == null) return false;
            if (!w.Visible || w.Shrinking) { w.SetSound(false); return false; }
            if (story && wormholeHeld != null && wormholeHeld()) return false;
            var d = w.transform.position - transform.position;
            float units = d.magnitude / GoF2Remake.World.OrbitLayout.MetersPerUnit;
            float pull = GoF2Remake.World.Wormhole.RadiusUnits - units;
            if (pull < 1f) { w.SetSound(false); return false; }
            w.SetSound(true);
            if (!story || wormholeNoPull == null || !wormholeNoPull())
            {
                transform.position += d.normalized * ((int)pull >> 8) * (Time.deltaTime * 1000f / OriginalFrame.Ms) * GoF2Remake.World.OrbitLayout.MetersPerUnit;
                Hit();
                Haptics.Rumble(0.1f + 0.6f * pull / GoF2Remake.World.Wormhole.RadiusUnits);   // remake: stronger closer in
            }
            return units < GoF2Remake.World.Wormhole.InsideUnits;
        }

        /// <summary>The asteroid's cube (+-radius) grown by 'probe'; its own hit boxes (if any) as they are.</summary>
        static bool TouchesAsteroid(Target t, Vector3 pos, float probe)
        {
            if (t.boxes != null && t.boxes.Length > 0) return t.Contains(pos);
            var d = t.transform.position - pos;
            float r = t.radius + probe;
            return Mathf.Abs(d.x) < r && Mathf.Abs(d.y) < r && Mathf.Abs(d.z) < r;
        }

        /// <summary>PlayerEgo::calcCollision: an asteroid touched (the volatile goods' +0.2).</summary>
        public event System.Action AsteroidHit;

        // Reusable scratch buffers for broadphase candidates and measured hull boxes.
        readonly System.Collections.Generic.List<Target> nearbyAsteroids = new System.Collections.Generic.List<Target>();
        readonly System.Collections.Generic.List<AsteroidHullContact.Box> asteroidHull = new System.Collections.Generic.List<AsteroidHullContact.Box>(8);

        void CheckAsteroids()
        {
            var pos = transform.position;
            float probeR = ProbeRadius();
            // Follow the session's existing collision mode. Original retains the legacy probe.
            // Mixed/Exact reuse the same measured slice boxes as the station/ship collision code,
            // including when there are no mesh obstacles in this orbit.
            asteroidHull.Clear();
            Vector3 movement = hasLastPosition ? pos - lastPosition : Vector3.zero;
            if (movement.sqrMagnitude > MaxSweepMeters * MaxSweepMeters) movement = Vector3.zero;
            float reach = probeR;
            if (HullCollision.Mode != GoF2Remake.Data.SessionRules.CollisionOriginal)
            {
                EnsureHullBoxes();
                foreach (var box in hullBoxes)
                {
                    if (box == null) continue;
                    var t = box.transform;
                    var centre = t.TransformPoint(box.center);
                    var half = AsteroidHullContact.Abs(Vector3.Scale(box.size * 0.5f, t.lossyScale));
                    asteroidHull.Add(new AsteroidHullContact.Box(centre, half, t.rotation));
                    reach = Mathf.Max(reach, (centre - pos).magnitude + half.magnitude);
                }
            }

            // The spatial query includes the whole hull and its translation, not its capped central probe.
            // Reuse scratch lists: no allocations or scan of every target on ordinary flight frames.
            if (asteroidHull.Count == 0) movement = Vector3.zero;
            nearbyAsteroids.Clear();
            AsteroidTargetGrid.Query(pos - movement * 0.5f, reach + movement.magnitude * 0.5f, nearbyAsteroids);
            foreach (var asteroid in nearbyAsteroids)
            {
                if (asteroid == null || !asteroid.isAsteroid || !asteroid.Alive) continue;
                Vector3 normal = pos - asteroid.transform.position;
                bool hit = false;
                if (asteroidHull.Count == 0) hit = TouchesAsteroid(asteroid, pos, probeR);
                else
                {
                    foreach (var box in asteroidHull)
                        if (AsteroidHullContact.Touches(box, asteroid, movement, out normal))
                        { hit = true; break; }
                }
                if (!hit) continue;
                asteroid.Damage(9999f);
                if (GoF2Remake.Data.Settings.CollisionDamage) Ram(normal);
                else if (!health.invulnerable) health.Target.Damage(20f);
                AsteroidHit?.Invoke();   // volatile goods: +0.2 (VolatileCargo)
                Hit();
                Haptics.Play(Haptics.Impact);
                if (health.Dead) break;
            }
        }
    }
}
