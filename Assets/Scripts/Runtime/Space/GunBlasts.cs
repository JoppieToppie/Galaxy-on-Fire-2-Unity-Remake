// GunBlasts.cs
// Gun: Mines, guided bombs (steering), shooting down, detonation, area damage, splash and echo blasts (part of the partial Gun; its fields are in Gun.cs).

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public partial class Gun
    {
        /// <summary>Gun::calcCharacterCollision, mine branch: hostile ships only; pulled in from 5x their radius, ignite at 1x.</summary>
        void TestMine(int i, ref Bullet b, IReadOnlyList<Target> targets, float dtMs)
        {
            Vector3 pull = Vector3.zero;
            for (int t = 0; t < targets.Count; t++)
            {
                var target = targets[t];
                if (target == null || target == owner || !target.Alive || !target.isShip || !target.hostileToPlayer || target.mineProof) continue;
                var d = target.transform.position - b.position;
                float r = target.radius;
                if (Mathf.Abs(d.x) >= 5f * r || Mathf.Abs(d.y) >= 5f * r || Mathf.Abs(d.z) >= 5f * r) continue;
                if (Mathf.Abs(d.x) < r && Mathf.Abs(d.y) < r && Mathf.Abs(d.z) < r) { Ignite(targets); return; }
                if (pull == Vector3.zero) pull = d.normalized;
            }
            if (pull == Vector3.zero) return;
            b.velocity = pull * MineSpeedUnits * MetersPerUnit;
            b.position += pull * MinePullUnitsPerFrame * MetersPerUnit * (dtMs / OriginalFrame.Ms);
        }
        /// <summary>PlayerEgo::left / right / up / down in rocket control: turns bullet 'i' by the stick (x yaw, y pitch)
        /// at 'rateRadPerMs' (the original's rates were stored but their reader wasn't found: a tuned rate).</summary>
        /// <summary>Turns bullet 'i' by the stick: yaw about 'yawAxis', pitch about 'pitchAxis' (null: the bullet's own up and
        /// right).</summary>
        public void SteerBullet(int i, Vector2 stick, float dtMs, float rateRadPerMs, Vector3? yawAxis = null, Vector3? pitchAxis = null)
        {
            SettleBatch();
            ref var b = ref bullets[i];
            float speed = b.velocity.magnitude;
            if (speed < 1e-9f) return;
            var fwd = b.velocity / speed;
            var right = pitchAxis ?? Vector3.Cross(b.up, fwd).normalized;
            var rot = Quaternion.AngleAxis(stick.x * rateRadPerMs * dtMs * Mathf.Rad2Deg, yawAxis ?? b.up)
                    * Quaternion.AngleAxis(-stick.y * rateRadPerMs * dtMs * Mathf.Rad2Deg, right);
            b.velocity = rot * fwd * speed;
            b.up = rot * b.up;
        }
        /// <summary>Remake (PointDefense): bullet 'i' shot down: gone without a hit. Returns where it was.</summary>
        public Vector3 ShootDown(int i)
        {
            SettleBatch();
            ref var b = ref bullets[i];
            var at = b.position;
            b.timer = -1e9f;
            return at;
        }
        /// <summary>Every bullet gone without effect (PlayerEgo::killLiberator: the rocket is simply removed).</summary>
        public void RemoveAll()
        {
            SettleBatch();
            for (int i = 0; i < bullets.Length; i++) bullets[i].timer = -1e9f;
        }
        /// <summary>Gun::ignite for every bomb in flight (the secondary pressed again).</summary>
        public void Detonate()
        {
            if (!BombInFlight) return;
            Ignite(lastTargets);
        }
        /// <summary>Gun::ignite: area damage around each live bullet; mines chain (every mine with a target in reach goes off).</summary>
        void Ignite(IReadOnlyList<Target> targets)
        {
            for (int i = 0; i < bullets.Length; i++)
            {
                ref var b = ref bullets[i];
                // Fired and not yet gone: a mine only while it lives; bombs and the blast also in the frame their time ran out.
                bool live = kind == Kind.Mine ? b.timer > 0f : b.timer > -1e8f;
                if (!live) continue;
                if (kind == Kind.Mine && !AnyTargetInReach(b.position, targets)) continue;
                var at = b.position;
                b.timer = -1e9f;
                AreaDamage(at, targets, true, shot: i);
                blastDetonation?.Invoke(i, at);
                ignited?.Invoke(at);
                Detonated?.Invoke(this, at);
            }
        }
        bool AnyTargetInReach(Vector3 p, IReadOnlyList<Target> targets)
        {
            if (targets == null) return false;
            float mag = magnitude * MetersPerUnit;
            foreach (var t in targets)
                if (t != null && t != owner && t.Alive && (t.transform.position - p).sqrMagnitude < mag * mag) return true;
            return false;
        }
        /// <summary>The blast: every target within attr 14 (or 'radius', units) takes damage * f * scale and EMP * f * scale.</summary>
        void AreaDamage(Vector3 center, IReadOnlyList<Target> targets, bool bomb, float scale = 1f, float radius = 0f, Target skip = null, int shot = -1)
        {
            float reach = radius > 0f ? radius : magnitude;
            if (targets == null || reach <= 0f) return;
            for (int t = 0; t < targets.Count; t++)
            {
                var target = targets[t];
                if (target == null || target == owner || target == skip || !target.Alive || target.isPlayer || target.phased) continue;
                if (kind == Kind.EmpBomb && target.isAsteroid) continue;   // sort 6 skips asteroids
                float d = (target.transform.position - center).magnitude / MetersPerUnit;
                if (d >= reach) continue;
                float f = kind == Kind.Mine ? (10000f - d) / 10000f : Mathf.Clamp01((reach - d) / reach);
                if (f <= 0f) continue;
                int dmg = 0, e = (int)(f * emp * scale);
                if (kind != Kind.EmpBomb)   // EMP bombs: EMP only, attr 9 is never applied
                {
                    float fd = bomb && target.isAsteroid ? f * 0.6f : f;
                    dmg = (int)(fd * damage * scale);
                }
                if (dmg > 0 || e > 0)
                {
                    AreaShot = shot < 0 ? default : bullets[shot];
                    areaHit?.Invoke(target, dmg, e, center);
                }
            }
        }
        /// <summary>A shot hit at 'point' (a bullet's hit or a homing missile at its goal): its echo, if the item has one.</summary>
        void Struck(Vector3 point) => Struck(-1, point);   // A dud on scenery has no network impact.
        void Struck(int i, Vector3 point)
        {
            if (echo != null) echo.Schedule(point);
            // Remake mods (splash): the blast round the hit, every other target in reach (the one hit took the shot).
            if (splash) { AreaDamage(point, lastTargets, false, 1f, 0f, lastStruck, i); ignited?.Invoke(point); }
        }
        /// <summary>The echo goes off: the blast at percent of the shot's damage, EMP and size (echoRadius, else attr 14).
        /// Its area takes the same rules as a bomb's, the owner and the player aside.</summary>
        void EchoBlast(Vector3 at)
        {
            AreaDamage(at, lastTargets, false, echo.Scale, echo.radiusUnits);
            Echoed?.Invoke(at);
        }
    }
}
