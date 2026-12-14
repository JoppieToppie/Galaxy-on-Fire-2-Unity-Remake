// GunHits.cs
// Gun: Hit tests: hulls, asteroids, ships, aimed and wide beams, scatter cubes, who a shot may hit (part of the partial Gun; its fields are in Gun.cs).

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public partial class Gun
    {
        bool ArmedAt(in Bullet b, Vector3 point)
        {
            float speed = b.velocity.magnitude;
            float remaining = speed > 1e-6f ? Mathf.Max(0f, Vector3.Dot(b.position - point, b.velocity) / (speed * speed)) : 0f;
            return BombArmed(b.age - remaining, speedUnitsPerMs, Settings.BombArming);
        }

        /// <summary>Modified (a player's request): every shot, friend's or foe's, stops on the orbit's station and jumpgate
        /// (HullCollision.CastScenery) instead of flying through them as in the original: a ship in front of the hull is
        /// still hit first; else the shot ends at the hull with its impact (a bomb goes off there, a scatter shot bursts).
        /// Hulls only (Mixed / Precise collision; Original collision has none).</summary>
        void TestHits(int i, ref Bullet b, IReadOnlyList<Target> targets, Vector3 from)
        {
            var wall = b.position;
            HullBody sceneryBody = null;
            bool onHull = HullCollision.Any && BulletBatch.CastScenery(from, b.position, HullShotRadius, out wall, out sceneryBody);
            // Modified (a player's request): an NPC's shots (a gun whose targets hold no asteroid, so it can't hit one) stop on
            // asteroids, on the hit sphere the player's shots have (PlayerAsteroid: mesh radius x0.7); they flew through
            // the rocks. The player's own shots keep the original's rules (they hit asteroids as targets).
            Target rock = null;
            var rockPoint = b.position;
            if (!ShootsAsteroids(targets)) rock = FirstAsteroid(from, onHull ? wall : b.position, out rockPoint);
            if ((object)rock != null) { onHull = false; wall = rockPoint; }
            if (!onHull && (object)rock == null)
            {
                TestTargets(i, ref b, targets, from, b);
                return;
            }
            bool dud = onHull && IsBomb && !ArmedAt(b, wall);
            var fullStep = b;   // keep the endpoint for contact age even when scenery clips the path
            b.position = wall;   // the path ends at the hull / rock: only what lies before it can be hit
            TestTargets(i, ref b, targets, from, fullStep, dud);
            if (b.timer <= -1e8f) return;   // a target took it on the way
            if (onHull && sceneryBody != null) sceneryImpact?.Invoke(i, sceneryBody, wall);
            if (IsBomb)
            {
                if (!dud) { Ignite(targets); return; }
                b.timer = -1e9f;
                SceneryHit?.Invoke(wall);
                Struck(wall);
                return;
            }
            b.timer = -1e9f;   // gone
            SceneryHit?.Invoke(wall);
            if (scatter) { AreaDamage(wall, targets, false, shot: i); ignited?.Invoke(wall); }
            Struck(i, wall);
        }
        /// <summary>Modified: 'targets' holds an asteroid (the player's guns), looked up once a frame per list.</summary>
        bool ShootsAsteroids(IReadOnlyList<Target> targets)
        {
            int frame = Time.frameCount;
            if (!ReferenceEquals(targets, rockCheckList) || frame != rockCheckFrame)
            {
                rockCheckList = targets;
                rockCheckFrame = frame;
                rockCheck = false;
                for (int k = 0; k < targets.Count; k++)
                    if ((object)targets[k] != null && targets[k].isAsteroid) { rockCheck = true; break; }
            }
            return rockCheck;
        }
        /// <summary>Modified: of the alive asteroids, the first whose hit sphere (Target.radius: the player's shots' sphere,
        /// the mesh radius x0.7) the segment 'from' -> 'to' enters; where it enters.</summary>
        static Target FirstAsteroid(Vector3 from, Vector3 to, out Vector3 point)
        {
            point = to;
            var d = to - from;
            float len = d.magnitude;
            if (len < 1e-5f) return null;
            var dir = d / len;
            Target first = null;
            float best = len;
            // Remake (BulletBatch): the rocks its Burst job found near this very path, in the list's order; else every rock.
            int picked = BulletBatch.RockPicks(from, to, out int start);
            if (picked >= 0)
                for (int n = 0; n < picked; n++) NearerRock(BulletBatch.PickedRock(start + n), from, dir, ref best, ref first);
            else
            {
                var all = Rocks();
                for (int k = 0; k < all.Count; k++) NearerRock(all[k], from, dir, ref best, ref first);
            }
            if ((object)first != null) point = from + dir * best;
            return first;
        }
        static void NearerRock(in Rock rock, Vector3 from, Vector3 dir, ref float best, ref Target first)
        {
            if (!Enters(rock.centre, rock.radius, from, dir, best, out float at) || !rock.target.Alive) return;   // (alive: one shot down earlier this frame)
            best = at;
            first = rock.target;
        }
        /// <summary>The path from 'from' along 'dir' (unit) enters the sphere ('centre', 'r') before 'best' metres: 'at', where
        /// (0 from inside).</summary>
        internal static bool Enters(Vector3 centre, float r, Vector3 from, Vector3 dir, float best, out float at)
        {
            at = 0f;
            var m = from - centre;
            float bd = Vector3.Dot(m, dir), c = m.sqrMagnitude - r * r;
            if (c > 0f && bd > 0f) return false;   // outside it and heading away
            float disc = bd * bd - c;
            if (disc < 0f) return false;
            at = Mathf.Max(0f, -bd - Mathf.Sqrt(disc));
            return at < best;
        }
        internal static void InvalidateRocks() => rocksFrame = -1;

        internal static List<Rock> Rocks()
        {
            int frame = Time.frameCount;
            if (frame == rocksFrame && Application.isPlaying) return rocks;   // (an edit-mode test's frame never ends)
            rocksFrame = frame;
            rocks.Clear();
            var all = Target.All;
            for (int k = 0; k < all.Count; k++)
            {
                var t = all[k];
                if ((object)t == null || !t.isAsteroid || !t.Alive) continue;
                rocks.Add(new Rock { target = t, centre = t.transform.position, radius = t.radius });
            }
            return rocks;
        }
        void TestTargets(int i, ref Bullet b, IReadOnlyList<Target> targets, Vector3 from, Bullet fullStep, bool dud = false)
        {
            int frame = Time.frameCount;
            var probe = scatter || isBeam ? b.position - b.velocity : from;
            var end = scatter || isBeam ? probe : b.position;
            // Remake (HullCollision): ships, stations' objects and turrets are hit on their real shape: the first hull along
            // this frame's path whose target this gun may hit. Scatter guns keep their proximity cube.
            // Scatter guns keep their proximity cube for fighters but burst on a big object's (hit boxes: the carrier, a
            // station's object) real hull: its boxes, grown by the fuse's x1.5-x3, filled the sky around the 102 carrier.
            bool hulls = HullCollision.Any;
            // Remake (Settings.BombArming): an unarmed bomb meets no hull and no ship; it still kills asteroids (the loop).
            bool unarmed = dud || (IsBomb && !BombArmed(b.age, speedUnitsPerMs, Settings.BombArming));
            castTargets = targets;
            mayHitFn ??= t => MayHit(t, castTargets);   // one delegate per gun, not one per shot and frame
            mayHitBigFn ??= t => BigTarget(t) && MayHit(t, castTargets);
            if (hulls && !unarmed && BulletBatch.Cast(from, b.position, HullShotRadius, scatter ? mayHitBigFn : mayHitFn, out var hullTarget, out var hullPoint)
                && (!IsBomb || ArmedAt(fullStep, hullPoint)))
            {
                if (IsBomb) { b.position = hullPoint; Ignite(targets); return; }
                b.timer = -1e9f;   // gone
                if (!Strike(i, hullTarget, hullPoint)) return;
                if (scatter) { AreaDamage(hullPoint, targets, false, shot: i); ignited?.Invoke(hullPoint); }   // + the burst around
                Struck(i, hullPoint);
                return;
            }
            // Remake: a hull target with a hit sphere (Target.hitSphereRadius: the player's collision probe) is hit within it too.
            if (hulls && !unarmed)
            {
                // Only the players' probes have one: the grid keeps them apart (TargetGrid.Spheres), the first of the list wins.
                var withSphere = Gridded(targets) ? TargetGrid.Spheres(frame) : targets;
                Target s = null;
                int first = int.MaxValue;
                for (int t = 0; t < withSphere.Count; t++)
                {
                    var o = withSphere[t];
                    if ((object)o == null || o.hitSphereRadius <= 0f || o == null || !o.HasHull) continue;
                    // The distance first: MayHit walks the whole list (both are free of side effects; Ignores only reads).
                    if (DistanceToSegment(o.transform.position, from, b.position) > o.hitSphereRadius || !MayHit(o, targets)) continue;
                    if (IsBomb && !ArmedAt(fullStep, ClosestOnSegment(o.transform.position, from, b.position))) continue;
                    if (ReferenceEquals(withSphere, targets)) { s = o; break; }
                    int at = IndexIn(targets, o);
                    if (at < first) { first = at; s = o; }
                }
                if (s != null)
                {
                    var c = s.transform.position;
                    var seg = b.position - from;
                    float k = seg.sqrMagnitude > 1e-12f ? Mathf.Clamp01(Vector3.Dot(c - from, seg) / seg.sqrMagnitude) : 1f;
                    var at = from + seg * k;
                    if (IsBomb) { b.position = at; Ignite(targets); return; }
                    b.timer = -1e9f;   // gone
                    if (!Strike(i, s, at)) return;
                    if (scatter) { AreaDamage(at, targets, false, shot: i); ignited?.Invoke(at); }
                    Struck(i, at);
                    return;
                }
            }
            // A long list: only the grid's targets near the shot (TargetGrid), taken in the list's order as the walk finds them.
            bool gridded = !scatter && Gridded(targets) && TargetGrid.SameCells(probe, end);
            if (gridded)
            {
                nearShot.Clear();
                TargetGrid.Near(probe, frame, nearShot);
            }
            for (int after = -1; ;)
            {
                Vector3 contact;
                var target = gridded ? FirstStruckNear(targets, probe, end, frame, hulls, after, out after, out contact)
                                     : FirstStruck(targets, probe, end, frame, hulls, scatter, after, out after, out contact);
                if ((object)target == null) return;
                // Remake: a shot inside a big hull's boxes and a smaller target's cube (a capital ship's turret on its hull)
                // hits the smaller one. Gun::calcCharacterCollision takes the first target of the list, and the host comes
                // before its turrets, so most turrets, inside the hull's boxes, couldn't be shot (the hull took it); shots
                // anywhere else on the hull still hit the hull.
                if (target.boxes != null && target.boxes.Length > 0) target = SmallerInside(target, probe, targets, frame);
                var point = scatter || isBeam ? b.position : contact;
                if (target.isAsteroid && KillsAsteroids)
                {
                    // Asteroid contact: destroyed outright, the rocket / bomb keeps flying (not consumed).
                    hit?.Invoke(i, target, point);
                    continue;
                }
                if (IsBomb && (unarmed || !ArmedAt(fullStep, point))) continue;   // not armed yet: flies on through the ship's cube
                if (IsBomb) { b.position = point; Ignite(targets); return; }   // contact: area damage, no direct hit
                b.timer = -1e9f;   // gone
                if (!Strike(i, target, point)) return;
                if (scatter) { AreaDamage(point, targets, false, shot: i); ignited?.Invoke(point); }   // + the burst around
                Struck(i, point);
                return;
            }
        }
        /// <summary>Remake (#192): an aimed beam whose first pass met nothing still hits its target. Its sweep ends at the
        /// target's centre, which isn't always inside the hull: the Midorian freighter's lies between its four parts, so
        /// from about 6 % of the angles the beam went through the gap and did nothing. The original parks the beam at the
        /// centre, in its target's cube (Gun::shootAt): it hits there. The hit point is on the hull, swept on past the
        /// centre to its far side, else the centre.</summary>
        void AimedBeamHit(int i, ref Bullet b, IReadOnlyList<Target> targets, Vector3 from)
        {
            var aimed = beamAim;
            if (aimed == null || !MayHit(aimed, targets)) return;
            var at = aimed.transform.position;
            if (aimed.HasHull)
            {
                float reach = 0f;
                foreach (var c in aimed.hull.colliders)
                    if (c != null) reach = Mathf.Max(reach, Vector3.Distance(c.bounds.center, at) + c.bounds.extents.magnitude);
                aimedOnlyFn ??= t => t == beamAim;
                if (HullCollision.Cast(from, at + BeamDir * reach, HullShotRadius, aimedOnlyFn, out _, out var p)) at = p;
            }
            b.timer = -1e9f;   // gone
            if (Strike(i, aimed, at)) Struck(i, at);
        }
        /// <summary>Remake mods (beamRadius, Chorus's Death Ray): the beam's pass also hits every target within beamRadius (and
        /// its own size) of its line from the muzzle 'from', out to its reach (its target or beamReach, the further), but the one it met (lastStruck); asteroids and what BeamSweeps refuses stay out.</summary>
        void WideBeamHit(int i, Vector3 from, IReadOnlyList<Target> targets)
        {
            var met = lastStruck;
            var to = from + BeamDir * Mathf.Max(BeamLengthUnits, beamReach) * MetersPerUnit;
            if (HullCollision.Any && BulletBatch.CastScenery(from, to, HullShotRadius, out var wall, out _)) to = wall;
            float r = beamRadius * MetersPerUnit;
            for (int k = 0; k < targets.Count; k++)
            {
                var t = targets[k];
                if ((object)t == null || t == met || t == owner || t.isAsteroid || !t.Alive || t.phased) continue;
                if (Ignores != null && Ignores(t)) continue;
                if (BeamSweeps != null && !BeamSweeps(t)) continue;
                var p = t.transform.position;
                if (WithinBeam(p, from, to, r + t.radius) && Strike(i, t, p)) Struck(i, p);
            }
        }
        /// <summary>Whether 'p' lies within 'radius' metres of the beam a..b.</summary>
        public static bool WithinBeam(Vector3 p, Vector3 a, Vector3 b, float radius) => DistanceToSegment(p, a, b) <= radius;
        /// <summary>A shot's hit on 'target': Hit, unless the target turns it back (Target.Deflects, the Carom Deflector's
        /// PlayerDevices: the shot is gone and does nothing here). False = turned back.</summary>
        bool Strike(int i, Target target, Vector3 at)
        {
            lastStruck = target;
            if ((object)target.Deflects != null && target.Deflects(this, i)) return false;
            if (target.Mounts == null) hit?.Invoke(i, target, at);
            else
            {
                var previous = target.LocalImpact;
                target.LocalImpact = target.MountFrame.InverseTransformPoint(at);
                try { hit?.Invoke(i, target, at); }
                finally { target.LocalImpact = previous; }
            }
            return true;
        }
        /// <summary>The first target of 'targets' after index 'after' the shot at 'probe' strikes, and its index; null = none.</summary>
        Target FirstStruck(IReadOnlyList<Target> targets, Vector3 probe, Vector3 end, int frame, bool hulls, bool scatter, int after, out int index, out Vector3 contact)
        {
            contact = probe;
            for (int t = after + 1; t < targets.Count; t++)
                if (Strikes(targets[t], probe, end, frame, hulls, scatter, out contact)) { index = t; return targets[t]; }
            index = targets.Count;
            return null;
        }
        /// <summary>FirstStruck through the grid: of the targets near the shot (nearShot, from TargetGrid) it strikes, the one
        /// first in 'targets' after 'after'.</summary>
        Target FirstStruckNear(IReadOnlyList<Target> targets, Vector3 probe, Vector3 end, int frame, bool hulls, int after, out int index, out Vector3 contact)
        {
            contact = probe;
            Target struck = null;
            index = int.MaxValue;
            for (int t = 0; t < nearShot.Count; t++)
            {
                var o = nearShot[t];
                if (!Strikes(o, probe, end, frame, hulls, false, out var point)) continue;
                int at = IndexIn(targets, o);
                if (at > after && at < index) { index = at; struck = o; contact = point; }
            }
            if ((object)struck == null) index = targets.Count;
            return struck;
        }
        /// <summary>The shot at 'probe' (the bullet's last position) strikes 'target' (not one a hull test handles).</summary>
        bool Strikes(Target target, Vector3 probe, Vector3 end, int frame, bool hulls, bool scatter, out Vector3 contact)
        {
            contact = probe;
            // The cheap sphere test first (Target.MayContain, measured once a frame): most targets are nowhere near the
            // bullet, and Unity's null check and HasHull cost a native call each (every shot against every target was a
            // third of a 20-fleet-battle frame). Scatter guns' cube grows with the distance, so they keep the full test.
            if ((object)target == null) return false;
            if (!scatter)
            {
                float reach = target.BroadSphere(frame, out var centre);
                if (reach < 0f || (centre - ClosestOnSegment(centre, probe, end)).sqrMagnitude > reach * reach) return false;
            }
            if (hulls && target != null && target.HasHull && (!scatter || BigTarget(target))) return false;   // tested above
            if (target == null || target == owner || !target.Alive || target.phased) return false;   // phased: flies through
            if (Ignores != null && Ignores(target)) return false;
            if (scatter) return InScatterCube(target, probe);
            if (target.Contains(probe)) return true;
            if (end == probe) return false;
            float first = float.MaxValue;
            if (target.boxes == null || target.boxes.Length == 0)
            {
                if (target.radius <= 0f) return false;
                first = Entry(new Bounds(target.transform.position, Vector3.one * (2f * target.radius)), probe, end);
            }
            else
            {
                var a = target.transform.InverseTransformPoint(probe);
                var b = target.transform.InverseTransformPoint(end);
                foreach (var box in target.boxes) first = Mathf.Min(first, Entry(box, a, b));
            }
            if (first > 1f) return false;
            contact = Vector3.Lerp(probe, end, first);
            return true;
        }

        static float Entry(Bounds box, Vector3 from, Vector3 to)
        {
            var delta = to - from;
            return box.IntersectRay(new Ray(from, delta), out float distance) && distance >= 0f && delta.sqrMagnitude > 0f
                ? distance / delta.magnitude : float.MaxValue;
        }
        static bool Gridded(IReadOnlyList<Target> targets) => targets.Count >= GridFrom && Application.isPlaying;
        static int IndexIn(IReadOnlyList<Target> targets, Target t)
        {
            for (int k = 0; k < targets.Count; k++) if ((object)targets[k] == t) return k;
            return int.MaxValue;
        }
        /// <summary>How far 'p' is from the segment a..b (metres).</summary>
        internal static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b) => Vector3.Distance(p, ClosestOnSegment(p, a, b));

        static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            float t = len2 > 1e-12f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2) : 0f;
            return a + ab * t;
        }
        /// <summary>A big object with a mesh hull: hit boxes (capital ships, freighters) or a hit radius past 2000 units (the
        /// story's static objects: 102's carrier is +-6000, its fuse cube up to 900 m across).</summary>
        static bool BigTarget(Target t) => t.HasHull && ((t.boxes != null && t.boxes.Length > 0) || BigCube(t));
        static bool BigCube(Target t) => t.radius > 2000f * MetersPerUnit;
        /// <summary>A hull's target this gun's shots may hit: in its list, alive, not its own ship, not phased or ignored.</summary>
        bool MayHit(Target t, IReadOnlyList<Target> targets)
        {
            if (t == owner || !t.Alive || t.phased || (Ignores != null && Ignores(t))) return false;
            for (int k = 0; k < targets.Count; k++) if ((object)targets[k] == t) return true;
            return false;
        }
        /// <summary>seekNearest: the ship nearest 'p' it may hit, friend or foe (not cloaked or untargetable), null = none.</summary>
        Target NearestShip(Vector3 p, IReadOnlyList<Target> targets)
        {
            Target best = null;
            float bestSq = float.MaxValue;
            if (targets == null) return null;
            for (int k = 0; k < targets.Count; k++)
            {
                var t = targets[k];
                if (t == null || !t.isShip || t == owner || !t.Alive || t.cloaked || t.untargetable || t.phased
                    || (Ignores != null && Ignores(t))) continue;
                float d = (t.transform.position - p).sqrMagnitude;
                if (d < bestSq) { bestSq = d; best = t; }
            }
            return best;
        }
        /// <summary>The first target without hit boxes whose cube holds 'p' (a turret on 'hull'), else 'hull'.</summary>
        Target SmallerInside(Target hull, Vector3 p, IReadOnlyList<Target> targets, int frame)
        {
            for (int t = 0; t < targets.Count; t++)
            {
                var o = targets[t];
                if ((object)o == null || o == hull || (o.boxes != null && o.boxes.Length > 0) || !o.MayContain(p, frame)) continue;
                if (o == null || o == owner || !o.Alive || o.phased || o.isAsteroid) continue;
                if (Ignores != null && Ignores(o)) continue;
                if (o.Contains(p)) return o;
            }
            return hull;
        }
        /// <summary>Scatter guns: the hit cube grows with the shooter's distance to the target (a proximity fuse). Remake: not
        /// a big object's (BigCube: the pirate outpost's +-7500, the story's static objects): Gun::calcCharacterCollision
        /// grows it too (only a station, KIPlayer+0x6d, gets x0.5), and x1.5 / x2 / x3 the outpost's reached 560 m / 750 m /
        /// 1.1 km out, past the shooter: every scatter shot near it burst at the ship's nose (a player's report with a
        /// video, under Original collision, which has no hulls).</summary>
        bool InScatterCube(Target target, Vector3 p)
        {
            float distUnits = owner != null ? (target.transform.position - owner.transform.position).magnitude / MetersPerUnit : 0f;
            float k = BigCube(target) ? 1f : distUnits <= 10000f ? 1.5f : distUnits <= 20000f ? 2f : 3f;
            var d = target.transform.position - p;
            float r = target.radius * k;
            if (target.boxes != null && target.boxes.Length > 0) return target.Contains(p);
            return Mathf.Abs(d.x) < r && Mathf.Abs(d.y) < r && Mathf.Abs(d.z) < r;
        }
    }
}
