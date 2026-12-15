// GunFiring.cs
// Gun: Firing: TryFire / Shoot, heat and overheating, salvos, mirrored multiplayer shots (Inject, network tags) and per-bullet aim / target (part of the partial Gun; its fields are in Gun.cs).

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public partial class Gun
    {
        // ---- Firing, heat and salvos ----
        /// <summary>Any bomb of this gun still flying (the next secondary press detonates it).</summary>
        public bool BombInFlight
        {
            get
            {
                if (!IsBomb) return false;
                SettleBatch();
                for (int i = 0; i < bullets.Length; i++) if (bullets[i].timer > 0f) return true;
                return false;
            }
        }
        /// <summary>Gun::shootAt: returns the bullet index, or -1 when reloading or the pool is exhausted.</summary>
        public int TryFire(Transform ship) => TryFire(ship.position, ship.rotation);
        /// <summary>Gun::shootAt from an arbitrary pose (turrets fire from the turret gun's matrix).</summary>
        public int TryFire(Vector3 origin, Quaternion rotation, bool addForwardOffset = true)
        {
            int shot = Shoot(origin, rotation, addForwardOffset);
            if (shot >= 0 && heatShots > 0) AddHeat();
            return shot;
        }
        /// <summary>Remake mods (heatShots): a shot's heat; at heatShots the gun overheats for overheatMs.</summary>
        void AddHeat()
        {
            heat += 1f;
            if (heat < heatShots) return;
            heat = heatShots;
            overheatLeftMs = Mathf.Max(1f, overheatMs);
            OverheatStarted?.Invoke(this);
        }
        /// <summary>'dtMs' on: an overheated gun waits out overheatMs and is cool again; else its heat falls, full to none
        /// over heatCoolMs.</summary>
        public void Cool(float dtMs)
        {
            if (heatShots <= 0) return;
            if (overheatLeftMs > 0f)
            {
                overheatLeftMs -= dtMs;
                if (overheatLeftMs <= 0f) { overheatLeftMs = 0f; heat = 0f; }
                return;
            }
            heat = Mathf.Max(0f, heat - dtMs * heatShots / heatCoolMs);
        }


        /// <summary>Exact muzzle used by Shoot, including the game's forward offset.</summary>
        public Vector3 ShotSpawn(Vector3 origin, Quaternion rotation, bool addForwardOffset = true) =>
            origin + rotation * (mountLocal + (addForwardOffset && kind != Kind.ShockBlast
                ? Vector3.forward * SpawnForwardUnits * MetersPerUnit : Vector3.zero));
        int Shoot(Vector3 origin, Quaternion rotation, bool addForwardOffset)
        {
            if (!Ready) return -1;
            SettleBatch();   // remake (BulletBatch): the slots as this frame's hits left them
            int free = -1;
            for (int i = 0; i < bullets.Length; i++) if (bullets[i].timer <= FreeLimit) { free = i; break; }
            if (free < 0) return -1;

            var fwd = rotation * Vector3.forward;
            var up = rotation * Vector3.up;
            // Each shot its own random tilt within launchSpreadDeg (sqrt: even over the cone's disc), about a random axis.
            Vector3 Launch(Vector3 d) => rotation * (launchTurn * (launchSpreadDeg > 0f
                ? Quaternion.AngleAxis(launchSpreadDeg * Mathf.Sqrt(UnityEngine.Random.value),
                    Quaternion.AngleAxis(UnityEngine.Random.value * 360f, Vector3.forward) * Vector3.right) * d
                : d));
            Vector3 Spawn() => ShotSpawn(origin, rotation, addForwardOffset);

            if (isBeam)
            {
                // Gun::shootAt beam branch: hitscan on the nearest auto-aim target, else a bullet parked 30000 ahead.
                var target = AutoAim?.Invoke();
                ref var bb = ref bullets[0];
                var from = Spawn();
                // Enforce explicit reach at the actual muzzle, even for custom AutoAim providers.
                if (target != null && hasCustomBeamReach &&
                    (target.transform.position - from).sqrMagnitude > Mathf.Pow(beamReach * MetersPerUnit, 2f))
                    target = null;
                if (target != null)
                {
                    var d = target.transform.position - from;
                    BeamDir = d.normalized;
                    BeamLengthUnits = d.magnitude / MetersPerUnit;
                    BeamTarget = target.transform;
                    beamAim = target;
                    bb.position = target.transform.position;
                }
                else
                {
                    BeamDir = fwd;
                    BeamLengthUnits = beamReach;
                    BeamTarget = null;
                    beamAim = null;
                    bb.position = from + fwd * beamReach * MetersPerUnit;
                }
                bb.velocity = fwd * MetersPerUnit;   // a unit vector (1 u/ms): hits the target centre on the next pass
                bb.up = up;
                bb.timer = lifetimeMs;
                bb.age = 0f;
                bb.lockLost = false; bb.aimed = false; bb.target = null;
                TagNewShot(ref bb);
                reloadAcc = 0f;
                Fired?.Invoke(this, 0);
                return 0;
            }

            if (kind == Kind.ClusterMissile)
            {
                // Every free bullet in the same call: one salvo, one ammo.
                for (int i = 0; i < bullets.Length; i++)
                {
                    if (bullets[i].timer > FreeLimit) continue;
                    ref var c = ref bullets[i];
                    c.position = Spawn();
                    c.velocity = Launch(Vector3.forward) * speedUnitsPerMs * MetersPerUnit;
                    c.up = up;
                    c.timer = lifetimeMs;
                    c.age = 0f;
                    c.lockLost = false; c.aimed = false; c.target = null;
                    TagNewShot(ref c);
                }
                reloadAcc = 0f;
                Fired?.Invoke(this, free);
                return free;
            }

            Vector3 Spread()
            {
                var dir = Vector3.forward;
                if (spreadError > 0f)
                {
                    // each axis += rnd(int(err)) * 0.01 - err * 0.005, i.e. uniform in [-err/200, err/200)
                    float e = spreadError;
                    dir += new Vector3(UnityEngine.Random.Range(0, (int)e) * 0.01f - e * 0.005f,
                                       UnityEngine.Random.Range(0, (int)e) * 0.01f - e * 0.005f, 0f);
                }
                return dir.normalized;
            }

            if (salvoShots > 1)
            {
                // Remake (mods): salvoShots shots side by side, each sent on its own (multiplayer mirrors them all).
                int available = 0;
                foreach (var slot in bullets) if (slot.timer <= FreeLimit) available++;
                int shots = Mathf.Min(salvoShots, available);
                int made = 0;
                for (int i = 0; i < bullets.Length && made < shots; i++)
                {
                    if (bullets[i].timer > FreeLimit) continue;
                    ref var c = ref bullets[i];
                    float side = (made - (shots - 1) * 0.5f) * SalvoSpreadUnits * MetersPerUnit;
                    c.position = Spawn() + rotation * Vector3.right * side;
                    c.velocity = Launch(Spread()) * speedUnitsPerMs * MetersPerUnit;
                    c.up = up;
                    c.timer = lifetimeMs;
                    c.age = 0f;
                    c.lockLost = false; c.aimed = false; c.target = null;
                    TagNewShot(ref c);
                    made++;
                    Fired?.Invoke(this, i);
                }
                NextSalvo();
                return free;
            }

            ref var b = ref bullets[free];
            b.position = Spawn();
            b.velocity = kind == Kind.Mine ? (fwd + up).normalized * MineSpeedUnits * MetersPerUnit
                                           : Launch(Spread()) * speedUnitsPerMs * MetersPerUnit;
            b.up = up;
            b.timer = lifetimeMs;
            b.age = 0f;
            b.lockLost = false; b.aimed = false; b.target = null;
            TagNewShot(ref b);
            NextSalvo();
            Fired?.Invoke(this, free);
            return free;
        }
        /// <summary>The reload starts over; with salvos the next one waits salvoGapMs inside the magazine (WaitMs).</summary>
        void NextSalvo()
        {
            reloadAcc = 0f;
            if (salvoCount > 1) salvoIndex = (salvoIndex + 1) % salvoCount;
        }
        // ---- Mirrored shots and per-bullet aim ----
        /// <summary>Multiplayer: another player's shot drawn by this (visual-only) gun (NetShotMirror): a free bullet at
        /// that pose with the sender's life left; false when the pool is full.</summary>
        public bool Inject(Vector3 position, Vector3 velocity, Vector3 up, float lifeMs)
            => Inject(position, velocity, up, lifeMs, 0, 0, false, out _);
        public bool Inject(Vector3 position, Vector3 velocity, Vector3 up, float lifeMs, uint shotId, ulong sourceObjectId, bool playerSource, out int index)
        {
            SettleBatch();
            for (int i = 0; i < bullets.Length; i++)
            {
                if (bullets[i].timer > FreeLimit) continue;
                ref var b = ref bullets[i];
                b.position = position;
                b.velocity = velocity;
                b.up = up;
                b.timer = lifeMs;
                b.age = 0f;
                b.lockLost = false; b.aimed = false; b.target = null;
                TagNewShot(ref b);
                b.networkShotId = shotId;
                b.networkSourceObjectId = sourceObjectId;
                b.networkPlayerShot = playerSource;
                index = i;
                return true;
            }
            index = -1;
            return false;
        }
        void TagNewShot(ref Bullet bullet)
        {
            bullet.shotGeneration = ++shotGeneration;
            bullet.networkShotId = 0;
            bullet.networkSourceObjectId = 0;
            bullet.networkPlayerShot = false;
        }
        public void TagNetworkShot(int index, uint shotId, ulong sourceObjectId, bool playerSource = false)
        {
            if (index < 0 || index >= bullets.Length) return;
            bullets[index].networkShotId = shotId;
            bullets[index].networkSourceObjectId = sourceObjectId;
            bullets[index].networkPlayerShot = playerSource;
        }
        /// <summary>Remake (the capital ships' salvos, CapitalShips.SpreadAim): bullet 'i' homes on 'local', a point in the
        /// lock target's own frame, instead of its centre, so a salvo spreads over a big hull.</summary>
        public void SetAim(int i, Vector3 local)
        {
            if (i < 0 || i >= bullets.Length) return;
            bullets[i].aim = local;
            bullets[i].aimed = true;
        }
        /// <summary>Remake (the capital ships' salvos): bullet 'i' homes on 't' instead of the gun's lock, so one salvo can
        /// go for several ships.</summary>
        public void SetTarget(int i, Target t)
        {
            if (i < 0 || i >= bullets.Length) return;
            bullets[i].target = t;
        }
    }
}
