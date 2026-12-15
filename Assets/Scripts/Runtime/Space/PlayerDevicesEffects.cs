// PlayerDevicesEffects.cs
// PlayerDevices, part: what each device does when fired (Flight.Device.Type), its shots, wave, beams and deflected shots.

using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public partial class PlayerDevices
    {
        const float M = Gun.MetersPerUnit;
        /// <summary>Explosion type 11 (the shock blast) at scale 1 is the shock blast's reach, 80000 units.</summary>
        const float ShockScaleUnits = 80000f;
        /// <summary>The Dia EMP Mk III (item 18): the EMP shots' gun and their look when the device has no fx of its own.</summary>
        const int EmpLookItem = 18;
        const float ShotLifetimeMs = 5000f, ShotSpeedUnits = 11.4f, DeflectLifetimeMs = 4000f, BeamShowMs = 400f;

        /// <summary>A gun the devices fire from: an EMP device's shots, or the shots the deflector turns back (one per look).</summary>
        sealed class Shot
        {
            public Entry e;
            public Gun gun;
            public GunRig rig;
            public float[] damage, emp;   // per bullet (the deflected shots carry their shooter's)
        }

        sealed class Wave
        {
            public Entry e;
            public Vector3 centre;
            public float ms;
            public readonly HashSet<Target> reached = new HashSet<Target>();
        }

        void SetupEffects()
        {
            fxRoot = new GameObject("Player device fx").transform;
            deflect = Deflect;
            var empItem = db.Item(EmpLookItem);
            foreach (var e in devices)
            {
                if ((e.rules.type != Device.Type.EmpShot && e.rules.type != Device.Type.ShieldDisruptor) || empItem == null) continue;
                float speed = e.item.HasAttr(13) ? e.item.Attr(13) : ShotSpeedUnits;
                float life = e.item.HasAttr(12) ? e.item.Attr(12) : ShotLifetimeMs;
                var s = new Shot { e = e, gun = new Gun(empItem, 0f, 1f, 2, life, speed, true) { owner = self } };
                s.rig = new GunRig(s.gun, WeaponFx.Load(e.item.index) ?? WeaponFx.Load(EmpLookItem), fxRoot, null);
                s.gun.Hit += (b, t, p) => OnShotHit(s, b, t, p);
                shots[e] = s;
            }
        }

        void DestroyEffects()
        {
            EndHunt();
            EndFuryLook();
            EndStar(false);
            starShare = 1f; ApplyModelShare();
            if (held != null) Unjam(held);
            if (thrown != null) Unjam(thrown);
            held = thrown = null;
            if (tethered != null) Tether(null, null);
            overchargeBubble?.Hide(); overchargeShell?.Hide();
            overchargeBubble = null; overchargeShell = null; overchargeEntry = null;
            if (self != null) self.Damaged -= OnSelfDamaged;
            if (fxRoot != null) Destroy(fxRoot.gameObject);
            foreach (var b in beamPool) if (b != null) Destroy(b.gameObject);
        }

        /// <summary>What must hold before 'e' fires: the overcharger needs the shield it spends; a repair something to repair, the
        /// restock a selected secondary, the charger a cooldown to end (EVERSPACE 2's CanBeUsed of each consumable).</summary>
        bool CanFire(Entry e)
        {
            var hp = self.hitpoints;
            switch (e.rules.type)
            {
                case Device.Type.OverchargeArea:
                case Device.Type.OverchargeBeam:
                {
                    int cost = hp != null ? Device.OverchargeCost(hp.maxShield, e.shieldCost) : 0;
                    if (cost > 0 && hp.shield >= cost) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNoShield", "{0}: not enough shield"), e.name));
                    return false;
                }
                case Device.Type.HullRepair:
                    if (hp != null && hp.hull < hp.maxHull) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNothingToRepair", "{0}: nothing to repair"), e.name));
                    return false;
                case Device.Type.ArmorRepair:
                    if (hp != null && hp.maxArmor > 0 && hp.armor < hp.maxArmor) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNothingToRepair", "{0}: nothing to repair"), e.name));
                    return false;
                case Device.Type.Restock:
                    if (weapons != null && weapons.SelectedSecondary >= 0) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNoSecondary", "{0}: no secondary weapon selected"), e.name));
                    return false;
                case Device.Type.DeviceCharger:
                    foreach (var o in devices) if (o != e && o.rules.State == Device.Phase.Cooldown) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNoCooldowns", "{0}: no device is cooling down"), e.name));
                    return false;
                case Device.Type.RepairKit:
                    if (Overheat.AnyHot) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNothingToRepair", "{0}: nothing to repair"), e.name));
                    return false;
                case Device.Type.Recovery:
                    if (PlayerDebuffs.Any) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNoDebuff", "{0}: no debuff on the ship"), e.name));
                    return false;
                case Device.Type.Corrosion:
                case Device.Type.QuantumTether:
                case Device.Type.Entangler:
                case Device.Type.Virus:
                    if (LockWithin(e) != null) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNoTarget", "{0}: no ship locked in reach"), e.name));
                    return false;
                case Device.Type.Teleport:
                case Device.Type.SpectralShift:
                    if (BlinkDistance(e.radius * M) > 0f) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNoRoom", "{0}: no room ahead"), e.name));
                    return false;
                case Device.Type.RiteControl:
                    if (RiteTarget(e, Controllable) != null) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNoRiteTarget", "{0}: no ship in the sights"), e.name));
                    return false;
                case Device.Type.RiteStorm:
                    if (StormTarget(e) != null) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNoRiteTarget", "{0}: no ship in the sights"), e.name));
                    return false;
                case Device.Type.RiteHunt:
                {
                    var t = HuntTarget(e);
                    if (t == null)
                    {
                        Message?.Invoke(string.Format(Localization.Extra("deviceNoHuntTarget", "{0}: no ship to leap at"), e.name));
                        return false;
                    }
                    if (HuntRoom(e, t) > 0f) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNoRoomBehind", "{0}: no room behind the target"), e.name));
                    return false;
                }
                case Device.Type.FusionHook:
                    if (HookTarget(e) != null) return true;
                    Message?.Invoke(string.Format(Localization.Extra("deviceNoHookTarget", "{0}: nothing in the sights"), e.name));
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>The targeted devices' target: the lock, hostile and within deviceRadius.</summary>
        Target LockWithin(Entry e)
        {
            var t = weapons != null ? weapons.LockTarget : null;
            if (!Affects(t)) return null;
            float r = e.radius * M;
            return (t.transform.position - transform.position).sqrMagnitude <= r * r ? t : null;
        }

        /// <summary>The fusion hook's target: the lock if it is in the sights, else the nearest hostile ship there (within deviceRadius
        /// and ES2's aim cone, dot 0.95 with the nose).</summary>
        Target HookTarget(Entry e)
        {
            float r = e.radius * M;
            var pos = transform.position;
            bool InSights(Target t)
            {
                var d = t.transform.position - pos;
                return d.sqrMagnitude <= r * r && d.sqrMagnitude > 1e-4f && Vector3.Dot(transform.forward, d.normalized) > Device.HookAimDot;
            }
            var lockT = weapons != null ? weapons.LockTarget : null;
            if (Affects(lockT) && InSights(lockT)) return lockT;
            Target best = null;
            float bestD = float.MaxValue;
            foreach (var t in Target.All)
            {
                if (!Affects(t) || !InSights(t)) continue;
                float d = (t.transform.position - pos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = t; }
            }
            return best;
        }

        /// <summary>The ship's probe for a blink: a third of its model's largest extent (PlayerCollision's), 3..60 m.</summary>
        float BlinkProbe()
        {
            var ship = GetComponent<ShipController>();
            var model = ship != null ? ship.visualModel : null;
            if (model == null) return 10f;
            var b = new Bounds(model.position, Vector3.zero);
            foreach (var mr in model.GetComponentsInChildren<MeshRenderer>()) b.Encapsulate(mr.bounds);
            return Mathf.Clamp(Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) / 3f, 3f, 60f);
        }

        /// <summary>How far ahead the ship may blink of 'want' metres: short of the first hull, landmark volume or asteroid on the
        /// way by ES2's SafetyMargin and the probe (Device.Blink); 0 or less = no room.</summary>
        float BlinkDistance(float want) => BlinkDistance(transform.position, transform.forward, want, null);

        /// <summary>The same from 'from' along 'dir', 'ignore''s own hull left out (the Hunt's way back from its target).</summary>
        float BlinkDistance(Vector3 from, Vector3 dir, float want, Target ignore) =>
            BlinkContact(from, dir, want, ignore, out _);

        float BlinkContact(Vector3 from, Vector3 dir, float want, Target ignore, out Target blocker)
        {
            blocker = null;
            float probe = BlinkProbe();
            float hit = float.MaxValue;
            if (HullCollision.Any && HullCollision.SweepContact(from, from + dir * want, probe,
                    b => b != null && b.obstacle != null && b.obstacle.Active && b.Collides && (ignore == null || b.target != ignore), out float hullHit, out var body, out _))
            {
                hit = hullHit;
                blocker = body.target;
            }
            // the landmarks' volumes (those without hulls): sampled along the way
            var all = Obstacle.All;
            for (int i = 0; i < all.Count; i++)
            {
                var o = all[i];
                if (o == null || !o.Active || o.UsesHull) continue;
                for (int k = 1; k <= 20; k++)
                {
                    float d = want * k / 20f;
                    if (d >= hit) break;
                    if (!o.Touches(from + dir * d, out _)) continue;
                    var owner = o.GetComponentInParent<Target>();
                    if (ignore != null && owner == ignore) break;
                    hit = d;
                    blocker = owner;
                    break;
                }
            }
            // the asteroids' cubes as spheres of their radius
            var targets = Target.All;
            for (int i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                if (t == null || !t.isAsteroid || !t.Alive || t == ignore) continue;
                var c = t.transform.position - from;
                float along = Vector3.Dot(c, dir);
                if (along < 0f || along - t.radius > want) continue;
                float side = (c - dir * along).magnitude;
                if (side > t.radius + probe) continue;
                if (along - t.radius < hit) { hit = along - t.radius; blocker = null; }
            }
            return Device.Blink(want, hit, probe);
        }

        /// <summary>The ship's top speed in m/s: the Rites' distances are seconds of it (Chorus's at 140 m/s).</summary>
        float TopSpeedMs()
        {
            var ship = GetComponent<ShipController>();
            return ship != null ? ship.Model.TopSpeed * 1000f * ship.metersPerUnit : 100f;
        }

        /// <summary>A Rite's reach (deviceRadius, else Chorus's 1000 m as seconds of the top speed).</summary>
        float RiteRange(Entry e) => e.radius > 0 ? e.radius * M
            : (e.rules.type == Device.Type.RiteControl ? Device.ControlGrabTops : Device.HuntRangeTops) * TopSpeedMs();

        /// <summary>How far behind its target the Hunt lands (deviceRange2, else Chorus's 180 m as seconds of the top speed).</summary>
        float HuntBehind(Entry e) => e.range2 > 0 ? e.range2 * M : Device.HuntBehindTops * TopSpeedMs();

        /// <summary>How far the Storm jumps (deviceRange2, else Chorus's 100 m as seconds of the top speed).</summary>
        float StormReach(Entry e) => e.range2 > 0 ? e.range2 * M : (e.A ? Device.StormChainTopsA : Device.StormChainTops) * TopSpeedMs();

        static bool IsPursuer(Target t)
        {
            var npc = t.GetComponent<GoF2Remake.World.NpcShip>();
            return npc != null && npc.Role == NpcRoles.Role.Pursuer;
        }

        /// <summary>A ship the Hunt may leap at: one the devices act on, not a capital ship, a weak spot passing its hits on, an
        /// unharmable one or the pursuer (Blink's ValidTargetsBlacklist: BP_NPC_Ship_Fortress and BP_NPC_Guilt).</summary>
        bool Huntable(Target t) =>
            Affects(t) && t.forwardTo == null && !t.invulnerable && t.GetComponentInParent<GoF2Remake.World.CapitalShip>() == null && !IsPursuer(t);

        /// <summary>A ship the Storm may strike: one the devices act on, its turrets and weak spots too, not a capital ship's hull,
        /// an unharmable one or the pursuer (Pulse Zap's whitelist: SpaceNPC, turrets, weak points; its blacklist: the
        /// Fortress, Guilt, the Disruptor, the bosses' weak points).</summary>
        bool Stormable(Target t) =>
            Affects(t) && !t.invulnerable && t.GetComponent<GoF2Remake.World.CapitalShip>() == null && !IsPursuer(t);

        /// <summary>A Rite's target: the lock if 'ok' and within reach, else the nearest such ship in the sights
        /// (Device.HuntAimDot of the nose).</summary>
        Target RiteTarget(Entry e, System.Func<Target, bool> ok)
        {
            float r = RiteRange(e);
            var pos = transform.position;
            var lockT = weapons != null ? weapons.LockTarget : null;
            if (ok(lockT) && (lockT.transform.position - pos).sqrMagnitude <= r * r) return lockT;
            Target best = null;
            float bestD = float.MaxValue;
            foreach (var t in Target.All)
            {
                if (!ok(t)) continue;
                var d = t.transform.position - pos;
                float sq = d.sqrMagnitude;
                if (sq > r * r || sq < 1e-4f || Vector3.Dot(transform.forward, d / Mathf.Sqrt(sq)) < Device.HuntAimDot) continue;
                if (sq < bestD) { bestD = sq; best = t; }
            }
            return best;
        }

        Target HuntTarget(Entry e) => RiteTarget(e, Huntable);
        Target StormTarget(Entry e) => RiteTarget(e, Stormable);

        /// <summary>How far behind 't' the Hunt can land: its distance, short of what is in the way back from the target.</summary>
        float HuntRoom(Entry e, Target t) => BlinkDistance(t.transform.position, -t.transform.forward, HuntBehind(e), t);

        /// <summary>The ship's velocity (Unity units a second, along its nose).</summary>
        Vector3 ShipVelocity()
        {
            var ship = GetComponent<ShipController>();
            return ship != null ? transform.forward * ship.SpeedMetersPerSecond : Vector3.zero;
        }

        /// <summary>The item's Rite looks (items.json fx "rite"), null = none.</summary>
        RiteLook LookOf(Entry e) => WeaponFx.Load(e.item.index)?.rite;

        // ---- Rite of the Hunt: Blink's timelines (Blink_Disappear, then the leap, Blink_Reappear) -------------------------
        Entry huntEntry; Target huntTarget; int huntPhase; float huntMs, huntRate = 1f;
        // the ship's model shrunk away by the Hunt and the Star (each its share, the smaller shown), as it was once both are 1
        Transform hiddenModel; Vector3 hiddenScale = Vector3.one; float huntShare = 1f, starShare = 1f;

        // ---- Rite of the Star: Drill's drive, its hidden ship and its burning sphere ----------------------------------------
        Entry starEntry; float starTickMs, starTailMs, starShowMs; bool starWasInvulnerable;
        readonly List<Vector3> starCentres = new List<Vector3>();
        GameObject starLoopFx;
        AudioSource starLoopSound;
        const float StarFadeMs = 150f;   // (the model shrinking away and back: Drill_Activate / Drill_Deactivate, not read)

        // ---- Rite of Control: Telekinesis's hold and toss ----------------------------------------------------------------
        Entry controlEntry; Target held; float heldBeamMs;
        Target thrown, tossAt; Entry thrownEntry; Vector3 thrownDir; float thrownMs, thrownSpeed;

        // ---- Rite of the Senses: Scan's short range -------------------------------------------------------------------
        Entry sensesEntry; float sensesMs, sensesReach, sensesWaveMs; int sensesFound;

        // ---- Rite of the Storm: Pulse Zap's strike, BP_Buff_Pulse's jam, its chain ------------------------------------------
        Entry stormEntry; Target stormLast; Vector3 stormLastAt; int stormLeft; float stormMs;
        readonly HashSet<Target> stormZapped = new HashSet<Target>();

        // the running devices' state: the corrosion's target and tick, the hook, the tether, the entangler's sum
        Target corroding; float corrosionTickMs; Entry corrosionEntry;
        // the Shield Overcharge's look (Chorus's BP_Effect_Auxiliary_Shield_PlayerCapitalShip: a shield round the hull): the
        // ship's own shell (ships.json "overcharge": ShieldShell, Chorus's M_Shield), else the emergency system's refraction
        // bubble while it runs
        EmergencyBubble overchargeBubble; ShieldShell overchargeShell; Entry overchargeEntry;
        Target hooked; Entry hookEntry; float hookMs, hookPullSpeed, hookTargetSpeed, hookBeamMs;
        Target tethered; Entry tetherEntry; bool sharing;
        Target entangled; Entry entanglerEntry; float entangledDamage;

        // the sensor cloud: where it was dropped and its reach (Unity metres); the ship hidden by it this frame
        Entry cloud;
        Vector3 cloudCentre;
        bool hiddenByCloud;
        internal bool HiddenByCloud => hiddenByCloud;

        // the nanobots' repair over time, the virus's infected ships
        Entry repairEntry, virusEntry;
        int repairTotal, repairDone;
        float virusSpreadMs;
        readonly List<Target> infected = new List<Target>();

        // ---- the Rites' upgrades: the Hunt's fury (B), the Storm's shield steal (B), the Star's heal (B) ----------------
        float furyMs;
        GameObject furyFx;
        AudioSource furySound;

    }
}
