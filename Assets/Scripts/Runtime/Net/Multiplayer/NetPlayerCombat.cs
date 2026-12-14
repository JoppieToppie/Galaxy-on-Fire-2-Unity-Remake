// NetPlayerCombat.cs
// NetPlayer: The collision-mode check and the hits, shots, interceptions, blasts and EMPs checked by the server and passed on (part of the partial NetPlayer; its fields are in NetPlayer.cs).

using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.UI;
using GoF2Remake.Visuals;
using GoF2Remake.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using GoF2Remake.Events;

namespace GoF2Remake.Multiplayer
{
    public partial class NetPlayer
    {
        /// <summary>Whether this pilot has confirmed that its weapon hit tests use the server's collision rule.</summary>
        internal bool CollisionModeCompliant => IsOwner && IsServer
            ? HullCollision.Mode == NetRules.HostCollision
            : reportedCollisionMode == (byte)NetRules.HostCollision;
        /// <summary>The owner's effective collision mode, not its saved preference. Repeated reports recover from a lost
        /// update and let the server block weapon damage from a client that remains on a different mode.</summary>
        void ReportCollisionModeIfNeeded()
        {
            if (!IsOwner || IsServer || !NetGame.Active || !NetRules.TryGetCollision(out _)) return;
            float now = Time.unscaledTime;
            byte actual = (byte)HullCollision.Mode;
            if (actual == lastCollisionModeReported && now < nextCollisionModeReport) return;
            lastCollisionModeReported = actual;
            nextCollisionModeReport = now + CollisionModeReportInterval;
            ReportCollisionModeRpc(actual);
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ReportCollisionModeRpc(byte mode, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId) return;
            if (!NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Request)) return;
            if (mode > SessionRules.CollisionOriginal)
            {
                NetRateLimit.Reject(OwnerClientId, "an invalid collision-mode report");
                return;
            }

            reportedCollisionMode = mode;
            CheckReportedCollisionMode();
        }
        internal void CheckReportedCollisionMode()
        {
            if (!IsServer || IsOwner) return;
            if (reportedCollisionMode == UnknownCollisionMode && Time.unscaledTime < collisionModeReportDeadline) return;
            bool matches = reportedCollisionMode == NetRules.HostCollision;
            if (matches)
            {
                collisionModeMismatchSince = 0f;
                if (collisionModeWarningSent)
                {
                    collisionModeWarningSent = false;
                    NetState.Instance?.NoticeTo(this, Localization.Extra("mpCollisionModeRestored", "Your ship collision mode now matches the server."));
                }
                return;
            }

            if (collisionModeMismatchSince <= 0f) collisionModeMismatchSince = Time.unscaledTime;
            if (Time.unscaledTime - collisionModeMismatchSince < CollisionModeMismatchGrace) return;
            if (collisionModeWarningSent) return;
            collisionModeWarningSent = true;
            string actual = reportedCollisionMode == UnknownCollisionMode
                ? Localization.Extra("mpCollisionModeUnknown", "not reported")
                : SessionRules.CollisionText(reportedCollisionMode);
            string expected = SessionRules.CollisionText(NetRules.HostCollision);
            string message = string.Format(Localization.Extra("mpCollisionModeMismatch", "Your ship collision mode ({0}) does not match this server's {1} mode. Weapon damage from your game is disabled until it matches."), actual, expected);
            NetState.Instance?.NoticeTo(this, message);
            Debug.LogWarning($"NetPlayer: {DisplayName}'s collision mode is {actual}; server requires {expected}. Weapon damage from this game is blocked.");
        }
        // ---- Hits, shots and blasts through the server -----------------------------------------------------------
        /// <summary>Another game's hit on this player's ship (a player's weapon, or an NPC that orbit's authority runs), through
        /// the server: only a game flying in this player's orbit, never a squadmate's weapon (squadmates are out of each
        /// other's line of fire), a finite damage up to NetGuard.MaxDamage, at its rate. (A direct RPC to the owner let a
        /// modified client destroy any player anywhere, or send NaN damage.)</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void HitUpRpc(float amount, Vector3 hitVector, bool byNpc, float shieldFactor, int weaponItem, ulong sourceObjectId, uint shotId, bool hasImpact, Vector3 impact, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (hasImpact && !NetGuard.Finite(impact)) return;
            ulong shooter = rpc.Receive.SenderClientId;
            if (shooter == OwnerClientId || !NetRateLimit.Allow(shooter, NetRateLimit.Kind.Hit)) return;
            if (shotId != 0 && (sourceObjectId == 0 || NetShotRegistry.IsCanceled(sourceObjectId, shotId))) return;
            if (!NetGuard.Damage(amount) || !NetGuard.Finite(hitVector)) { NetRateLimit.Reject(shooter, $"a hit of {amount}"); return; }
            // a weapon's shield factor (Flight.Gun.ShieldFactor: 0.01 .. 10, or 0 = through the shield); an NPC's shot has none
            shieldFactor = byNpc || float.IsNaN(shieldFactor) ? 1f : shieldFactor <= 0f ? 0f : Mathf.Clamp(shieldFactor, 0.01f, 10f);
            var by = NetSquad.Find(shooter);
            if (!NetGuard.SameOrbit(by, this)) return;   // gone from the orbit a moment ago, or a hit from elsewhere
            if (!byNpc && !ServerPvpWith(by)) return;
            // "byNpc" is supplied by the caller, so it is not proof of an NPC hit. Only the server-selected
            // runner of this orbit may relay NPC damage. This closes the easy bypass where any client could
            // set byNpc=true to ignore PvP and squad protection. The runner still simulates NPC combat locally;
            // fully proving an individual shot requires authoritative NPC combat, not a client flag.
            if (byNpc && !NetGuard.NpcDamageFrom(by, Station))
            {
                NetRateLimit.Reject(shooter, "NPC damage from a client that does not run this orbit");
                return;
            }
            if (!byNpc && weaponItem >= 0)
            {
                var weapon = Database.Shared.Item(weaponItem);
                if (weapon == null || !by.HasWeaponItem(weaponItem) || sourceObjectId != by.NetworkObjectId || !NetShotRegistry.TryConsumePlayerHit(sourceObjectId, shotId, weaponItem, NetworkObjectId))
                { NetRateLimit.Reject(shooter, $"an unregistered or unmounted weapon hit {weaponItem}"); return; }
                amount = Mathf.Min(amount, by.DamageLimit(weapon));
                shieldFactor = Gun.ShieldFactor(weapon); // typed damage never trusts a client-supplied shield multiplier
            }
            else if (!byNpc) amount = Mathf.Min(amount, 100f);
            if (byNpc && weaponItem >= 0 && (by.RunsOrbit != Station || Database.Shared.Item(weaponItem) == null)) { NetRateLimit.Reject(shooter, $"an NPC hit from untrusted weapon {weaponItem}"); return; }
            if (!byNpc && SquadDamageBlocked(by, this)) return;
            if (!by.CollisionModeCompliant)
            {
                by.CheckReportedCollisionMode();
                return;
            }
            if (!byNpc && NetState.Instance != null)
            {
                NetState.Instance.NoteHit(NetworkObjectId, shooter);
                NetState.Instance.NoteBountyCombatHit(this, by);
            }
            HitRpc(amount, hitVector, byNpc, shooter, shieldFactor, weaponItem, hasImpact, impact);
        }
        /// <summary>The checked hit (HitUpRpc): this player's own ship takes it; destroyed by a player = a notice for everyone.</summary>
        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        void HitRpc(float amount, Vector3 hitVector, bool byNpc, ulong shooter, float shieldFactor, int weaponItem, bool hasImpact, Vector3 impact)
        {
            var own = level != null && level.Health != null ? level.Health.Target : null;
            if (own == null) return;
            // A player's hit counts only where players may fight (an arena match, or a -freepvp server) and from the same
            // orbit: a modified game can't hurt anyone in free roam.
            if (!byNpc)
            {
                var from = NetSquad.Find(shooter);
                if (from == null || from.Station != Station || !PvpWith(from)) return;
            }
            bool alive = own.Alive;
            if (alive && !byNpc) NetAggression.Hit(shooter, amount);   // an attack makes them an enemy here (NetAggression)
            var item = weaponItem >= 0 ? GoF2Remake.Data.Database.Shared.Item(weaponItem) : null;
            var damageType = item != null ? (DamageType)Mathf.Clamp(item.Attr(Gun.DamageTypeAttr), 0, 2) : DamageType.None;
            own.lastPlayerWeapon = byNpc ? -1 : weaponItem;
            var previousImpact = own.LocalImpact;
            own.LocalImpact = hasImpact ? impact : (Vector3?)null;
            try { own.Damage(amount, byNpc, hitVector, shieldFactor, damageType); }
            finally { own.LocalImpact = previousImpact; }
            if (alive && !own.Alive && !byNpc && NetState.Instance != null)
                NetState.Instance.DestroyedByRpc(shooter);
        }


        /// <summary>Client: an explosive or EMP blast reached a precise gate mesh.</summary>
        public void ReportJumpgateBlast(int orbitStationIndex, int weaponItem, uint shotId,
            Vector3 detonation, Vector3 gateSurface)
        {
            if (IsOwner && IsSpawned && InSpace && Station == orbitStationIndex &&
                shotId != 0 && NetGuard.Position(detonation) && NetGuard.Position(gateSurface))
                JumpgateBlastUpRpc(orbitStationIndex, weaponItem, shotId, detonation, gateSurface);
        }


        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void JumpgateBlastUpRpc(int orbitStationIndex, int weaponItem, uint shotId,
            Vector3 detonation, Vector3 gateSurface, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId ||
                !InSpace || Station != orbitStationIndex || shotId == 0 ||
                !NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Hit) ||
                !NetGuard.Item(weaponItem) || !HasWeaponItem(weaponItem) ||
                !NetGuard.Position(detonation) || !NetGuard.Position(gateSurface) ||
                !NetPlayerStations.HasAttackableJumpgateAtStation(orbitStationIndex)) return;
            var weapon = NetGame.Db.Item(weaponItem);
            if (weapon == null) return;
            var kind = (Gun.Kind)weapon.categoryId;
            if (kind is not (Gun.Kind.EmpBomb or Gun.Kind.Nuke or Gun.Kind.Ionizing
                or Gun.Kind.Mine or Gun.Kind.ShockBlast)) return;
            float blastRadius = Mathf.Max(0, weapon.Attr(14)) * OrbitLayout.MetersPerUnit;
            if (blastRadius <= 0f) return;
            var layout = OrbitLayout.Build(NetGame.Db, orbitStationIndex);
            if (layout == null || !layout.hasJumpgate) return;
            Vector3 gateCentre = OrbitLayout.ToUnity(layout.Place(layout.jumpgate));
            float gateRadius = layout.JumpgateRadius * OrbitLayout.MetersPerUnit;
            if (!NetShotRegistry.TryConsumeGateBlast(NetworkObjectId, shotId, weaponItem,
                detonation, gateSurface, gateCentre, gateRadius, blastRadius)) return;
            float factor = Mathf.Clamp01((blastRadius - Vector3.Distance(detonation, gateSurface)) / blastRadius);
            float structural = kind == Gun.Kind.EmpBomb ? 0f : Mathf.Max(0, weapon.Attr(9)) * factor;
            float empDamage = Mathf.Max(0, weapon.Attr(10)) * factor;
            if (NetPlayerStations.ApplyJumpgateCombatHit(orbitStationIndex, weaponItem, structural, empDamage))
                NetPlayerStations.NoteOrbitalAggression(this, orbitStationIndex);
        }


        /// <summary>Only an exact local scenery mesh hit can request gate damage. The server
        /// independently checks the recorded shot, mounted weapon, orbit and approximate flight path.</summary>
        public void ReportJumpgateImpact(int orbitStationIndex, int weaponItem, uint shotId, Vector3 point)
        {
            if (IsOwner && IsSpawned && InSpace && Station == orbitStationIndex &&
                shotId != 0 && NetGuard.Position(point))
                JumpgateHitUpRpc(orbitStationIndex, weaponItem, shotId, point);
        }


        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void JumpgateHitUpRpc(int orbitStationIndex, int weaponItem, uint shotId, Vector3 point,
            RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId ||
                !InSpace || Station != orbitStationIndex ||
                !NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Hit) ||
                !NetGuard.Item(weaponItem) || !HasWeaponItem(weaponItem) ||
                !NetGuard.Position(point) || shotId == 0 ||
                !NetPlayerStations.HasAttackableJumpgateAtStation(orbitStationIndex)) return;
            var layout = OrbitLayout.Build(NetGame.Db, orbitStationIndex);
            if (layout == null || !layout.hasJumpgate) return;
            Vector3 gateCentre = OrbitLayout.ToUnity(layout.Place(layout.jumpgate));
            float gateRadius = layout.JumpgateRadius * OrbitLayout.MetersPerUnit;
            if (!NetShotRegistry.TryConsumeGateHit(NetworkObjectId, shotId, weaponItem, point,
                gateCentre, gateRadius)) return;
            var weapon = NetGame.Db.Item(weaponItem);
            if (weapon == null) return;
            // Damage numbers are resolved from the server's item registry, never the client's report.
            float structural = Mathf.Max(0, weapon.Attr(9));
            float empDamage = Mathf.Max(0, weapon.Attr(10));
            if (NetPlayerStations.ApplyJumpgateCombatHit(orbitStationIndex, weaponItem, structural, empDamage))
                NetPlayerStations.NoteOrbitalAggression(this, orbitStationIndex);
        }
        (ulong source, uint id) RegisterDeviceHit(int item)
        {
            uint id = NetShotSender.NextId();
            DeviceHitUpRpc(item, id);
            return (NetworkObjectId, id);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void DeviceHitUpRpc(int item, uint id, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId) || !NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Shot)) return;
            if (!NetGuard.Item(item) || !Shop.IsDevice(Database.Shared.Item(item)) || !HasWeaponItem(item)) return;
            NetShotRegistry.Register(NetworkObjectId, id, item, NetShots.NoTarget, 2000f);
        }

        void SendShot(int item, Vector3 position, Vector3 velocity, Vector3 up, float lifetimeMs, float homingDelayMs, ulong targetId, uint shotId) =>
            ShotUpRpc(new NetShotData(item, position, velocity, up, lifetimeMs, homingDelayMs, targetId, shotId));
        /// <summary>The owner's shot, through the server (only the owner sends this player's shots): checked (a weapon item,
        /// finite values) and limited, then drawn by the mirrors of the players in the same orbit (NetInterest). (Unchecked,
        /// any client could put shots on any player's ship for everyone, or flood them.) Sent once, when fired (NetShotData):
        /// every game flies its own copy.</summary>
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Owner)]
        void ShotUpRpc(NetShotData shot, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Shot)) return;
            if (!NetGuard.Shot(shot.item, shot.position, shot.velocity, shot.up, shot.lifetimeMs, shot.homingDelayMs)) { NetRateLimit.Reject(OwnerClientId, $"a shot of item {shot.item}"); return; }
            NetShotRegistry.Register(NetworkObjectId, shot.shotId, shot.item, shot.targetId,
                Mathf.Max(0f, shot.lifetimeMs + 2000f), shot.position, shot.velocity);
            if (InSpace && NetInterest.OrbitGroup(this, Station, OwnerClientId, out var to)) ShotRpc(shot, to);
        }
        [Rpc(SendTo.SpecifiedInParams, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
        void ShotRpc(NetShotData shot, RpcParams rpc = default)
        {
            if (shown) mirror?.Shot(shot.item, shot.position, shot.velocity, shot.up, shot.lifetimeMs, shot.homingDelayMs, NetShots.Resolve(shot.targetId), shot.shotId, NetworkObjectId, true);
        }
        public static void InterceptMirrorShot(ulong sourceObjectId, uint shotId) => Local?.InterceptUpRpc(sourceObjectId, shotId);
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void InterceptUpRpc(ulong sourceObjectId, uint shotId, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong requester = rpc.Receive.SenderClientId;
            if (requester != OwnerClientId || !NetRateLimit.Allow(requester, NetRateLimit.Kind.Shot)) return;
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(sourceObjectId, out var sourceObject)) return;
            var source = sourceObject.GetComponent<NetPlayer>();
            var defender = NetSquad.Find(requester);
            if (source == null || defender == null || source == this || source.OwnerClientId == requester || source.Station != Station || SquadDamageBlocked(defender, source)) return;
            if (!NetShotRegistry.TryCancel(sourceObjectId, shotId, NetworkObjectId)) return;
            source.CancelShotRpc(shotId);
        }
        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        void CancelShotRpc(uint shotId) => sender?.CancelShot(shotId);
        /// <summary>The owner's blast (a bomb's ignition), through the server like a shot.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void BlastUpRpc(int item, Vector3 point, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Shot)) return;
            if (!NetGuard.Item(item) || !NetGuard.Position(point)) { NetRateLimit.Reject(OwnerClientId, $"a blast of item {item}"); return; }
            if (InSpace && NetInterest.OrbitGroup(this, Station, OwnerClientId, out var to)) BlastRpc(item, point, to);
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void BlastRpc(int item, Vector3 point, RpcParams rpc = default)
        {
            if (shown) mirror?.Blast(item, point);
        }
        // ---- EMP through the server ------------------------------------------------------------------------------
        /// <summary>Another game's EMP on this player's ship, through the server like a hit (the same orbit, no squadmate, a
        /// sane amount, its rate).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void EmpUpRpc(int emp, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong shooter = rpc.Receive.SenderClientId;
            if (shooter == OwnerClientId || !NetRateLimit.Allow(shooter, NetRateLimit.Kind.Hit)) return;
            if (emp <= 0 || emp > NetGuard.MaxDamage) { NetRateLimit.Reject(shooter, $"an EMP of {emp}"); return; }
            var by = NetSquad.Find(shooter);
            if (!NetGuard.SameOrbit(by, this) || SquadDamageBlocked(by, this)) return;
            if (by == null || emp > by.MaxWeaponEmpDamage()) return;
            if (!by.CollisionModeCompliant) { by.CheckReportedCollisionMode(); return; }
            EmpRpc((int)((long)emp * NetGame.EmpShieldPercent / 100), shooter);   // the session's share (server setting "empshield")
        }
        /// <summary>The checked EMP (EmpUpRpc): players have no EMP pool, so it drains that much shield (the server's
        /// NetGame.EmpShieldPercent of the hit) and shows the lightning for 1.5 s (a remake pick).</summary>
        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        void EmpRpc(int emp, ulong shooter)
        {
            var from = NetSquad.Find(shooter);
            if (from == null || from.Station != Station || !PvpWith(from)) return;   // only where players may fight
            var hp = level != null && level.Health != null && level.Health.Target != null ? level.Health.Target.hitpoints : null;
            if (hp == null || !hp.Alive || level.Health.Target.phased) return;   // a phase cloak: it passes through
            PlayerCloak.Of(level.Health)?.Break();   // remake (Settings.EmpBreaksCloak, the session's): the cloak drops
            NetAggression.Hit(shooter, emp);
            hp.shield = Mathf.Max(0f, hp.shield - emp);
            empShockMs = 1500f;
        }
    }
}
