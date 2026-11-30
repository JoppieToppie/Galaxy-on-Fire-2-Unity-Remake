// Gun.cs
// One weapon on one mount, like the original's Gun (Reference/research/weapons.md, weapons_special.md): a fixed pool of
// bullets, a reload timer, straight flight along the ship's nose (no convergence, no lead), and the original's hit test.
// Plain C#: WeaponSystem feeds it the ship pose and targets and draws the bullets.
//   Gun::shootAt 0x17d518   spawn at ship + R * (mount + (0, 0, 100)), velocity = R * forward * speed, spread; beams
//                           (items 9-11, 228) are hitscan on the nearest auto-aim target (none: a bullet parked 30000
//                           ahead, the next shot waits for its lifetime); cluster missiles fire every free bullet at once
//   Gun::update 0x17e940    reload += dt; bullets move; lifetime = attr 12 ms ("range" is a time); rockets and
//                           missiles coast and still hit for 2000 ms after their lifetime; bombs ignite at the end
//   Gun::calcCharacterCollision 0x17e154  axis-aligned cube |target - bullet + vel| < radius on every axis; scatter guns
//                           scale the cube with the player-target distance (x1.5 / 2 / 3) and add area damage; bombs and
//                           the shock blast ignite on contact; rockets, missiles and bombs kill an asteroid outright and
//                           are NOT used up by it; mines are pulled toward a hostile ship inside 5x its radius and ignite
//                           inside 1x
//   Gun::ignite 0x17dd08    area damage f = clamp((mag - d) / mag, 0, 1) (mines: (10000 - d) / 10000) to every target
//                           within attr 14; EMP bombs (sort 6) do EMP only and skip asteroids; asteroids take x0.6
//   RocketGun::seekEnemy 0x18bd70  missiles steer 1/6 of the error per original frame toward the locked target (an NPC's:
//                           its current target, from 1000 ms after the launch: NPC rockets have no trails)
//   RocketGun::update       cluster rockets corkscrew around their path (radius ~670 units)
//   MineGun::update 0x181c8c  mines drop (forward + up) at 2 u/ms and stop within 500 ms
//   Level::assignGuns 0xcb638  NPC guns: 4 bullets, 16 u/ms, 3000 ms, the race's reload and damage, mount at the ship
//                           centre (the item only gives the look); 'owner' is never hit by its own bullets
// Units: positions in Unity metres, times in ms, velocities in metres per ms (game speed u/ms * 0.05).

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Flight
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class Gun
    {
        /// <summary>The beam lasers (BeamGun: 9-11, 228; a mod's item by its look): one beam mesh scaled along the shot.</summary>
        public static bool IsBeamLook(int look) => ItemData.IsBeamLook(look);

        public enum Kind
        {
            Laser = 0, Blaster = 1, AutoCannon = 2, Thermo = 3, Rocket = 4, Missile = 5, EmpBomb = 6, Nuke = 7, Turret = 8,
            Mine = 11, ScatterGun = 25, Ionizing = 34, PlasmaCollector = 35, Sentry = 39, ClusterMissile = 40, ShockBlast = 42,
        }

        public struct Bullet
        {
            public Vector3 position, velocity, up;
            public float timer;        // ms left; <= limit = free
            public float age;          // ms since the shot (mines, cluster corkscrew)
            public bool lockLost;      // remake: a missile shaken off by a boost flies straight on (Target.boosting)
            public Vector3 aim;        // remake: where on its lock target it homes, in the target's own frame (SetAim) ...
            public bool aimed;         // ... else on the target's centre
            public Target target;      // remake: its own target instead of the gun's lock (SetTarget), null = the lock
            public uint networkShotId, shotGeneration;
            public ulong networkSourceObjectId;
            public bool networkPlayerShot;
            public bool Active(float limit) => timer > limit;
        }

        public const float MetersPerUnit = 0.05f;
        const float CoastMs = 2000f;          // rockets/missiles keep flying (and hitting) past their lifetime
        const float TerminalHomingMs = 250f;  // remake: a homing missile this close (in flight time) to its goal turns straight at it
        const float SpawnForwardUnits = 100f; // offset = mount + (0, 0, 100)
        public const float BeamRangeUnits = 30000f;  // no target: the beam's bullet is parked this far ahead
        const float MineSpeedUnits = 2f, MineStopMs = 500f, MinePullUnitsPerFrame = 200f;
        const float ShockBlastRadiusUnits = 80000f;

        public readonly int itemIndex;
        /// <summary>The original item this gun looks and works like (a mod's item: its base; Modding.ModContent.ItemLook).</summary>
        public readonly int lookIndex;
        public readonly Kind kind;
        public readonly int categoryId;
        public float damage;
        /// <summary>EMP per hit (attr 10); settable for the wingmen's Dia EMP Mk III.</summary>
        public float emp;
        public float reloadMs;
        public readonly float lifetimeMs, speedUnitsPerMs;
        /// <summary>Attr 14: the blast radius of bombs, mines and scatter guns (units).</summary>
        public readonly float magnitude;
        public readonly Vector3 mountLocal;   // Unity metres, ship space
        public readonly Bullet[] bullets;
        public readonly bool isSecondary;
        /// <summary>Items 9, 10, 11, 228: hitscan beam lasers.</summary>
        public readonly bool isBeam;
        /// <summary>The ship carrying the gun (never hit by it).</summary>
        public Target owner;
        public float reloadAcc;               // ms since the last shot
        public float spreadError;             // Gun+0xe0: 2 auto-cannon/scatter, 20 thermo, 0 otherwise
        /// <summary>Hardpoint-relative launch turn; assigned only to player secondary guns by WeaponSystem.</summary>
        [System.NonSerialized] public Quaternion launchTurn = Quaternion.identity;
        /// <summary>Remake mods (WeaponMount.launchSpread): each shot leaves up to this many degrees off launchTurn, at random.</summary>
        public float launchSpreadDeg;
        /// <summary>RocketGun::update: homing only once the bullet is this old (NPC rockets 1000 ms, the player's at once).</summary>
        public float homingDelayMs;
        /// <summary>Remake (mods, ItemStats 127-130): a second, weaker blast at each hit, a little later. Null = none.</summary>
        public readonly GunEcho echo;

        // Remake, for mods (ItemStats 105-108): a gun or turret whose shots are homing missiles, and salvos.
        /// <summary>Attr 105 = 1: the shots are homing missiles (they home on the lock / the turret's target, keep their size,
        /// trail smoke and burst like a rocket on a hit), whatever the item's category.</summary>
        public readonly bool missiles;
        /// <summary>Explicit mod-defined damage channel (item attribute 182); never inferred from weapon category.</summary>
        public readonly DamageType damageType;
        /// <summary>Attr 106: shots side by side per trigger; attr 107: salvos per magazine, attr 108 ms apart (the reload,
        /// attr 11, comes after the last).</summary>
        public readonly int salvoShots = 1, salvoCount = 1;
        public readonly float salvoGapMs;
        int salvoIndex;
        uint shotGeneration;
        const float SalvoSpreadUnits = 120f;   // sideways between the shots of one salvo

        /// <summary>Multiplayer: targets this gun's bullets pass straight through (a squadmate of the shooter), null = none.</summary>
        public Func<Target, bool> Ignores;
        /// <summary>Multiplayer: another game's shot drawn here (NetShotMirror): only a picture of the real one, which
        /// point defense leaves alone (shooting it down here would leave the real missile flying).</summary>
        public bool Mirror;

        /// <summary>Beams: picks the nearest auto-aim target (on screen, &lt; 60000 units, in the crosshair box), or null.</summary>
        public Func<Target> AutoAim;
        /// <summary>The last beam's world direction and length (units), set when it fires.</summary>
        public Vector3 BeamDir { get; private set; }
        public float BeamLengthUnits { get; private set; }
        /// <summary>The target the last beam locked, null = none (straight ahead).</summary>
        public Transform BeamTarget { get; private set; }
        Target beamAim;   // BeamTarget's Target: what the beam's first pass hits whatever its hull (AimedBeamHit)

        /// <summary>Raised when a bullet hits: (bullet index, target, hit point). Rockets on asteroids: the bullet lives on.</summary>
        public event Action<int, Target, Vector3> Hit;
        /// <summary>Gun::ignite area damage on one target: (target, hull damage, EMP damage, blast centre).</summary>
        public event Action<Target, int, int, Vector3> AreaHit;
        /// <summary>A rocket / missile's bullet ran out of life without hitting anything (Gun::update, medal 41's reset).</summary>
        public event Action<int> Expired;
        /// <summary>A bomb, mine, scatter shell or the shock blast went off at this point (the explosion).</summary>
        public event Action<Vector3> Ignited;
        /// <summary>Modified: a shot stopped on the station's or jumpgate's hull there (its GunRig shows the impact).</summary>
        public event Action<Vector3> SceneryHit;
        /// <summary>Bomb or mine detonation with its shot slot and centre. Used to check
        /// proximity to exact player-built gate meshes, including EMP blasts.</summary>
        public event Action<int, Vector3> BlastDetonation;
        /// <summary>Exact scenery hull hit: shot slot, hull owner and impact point (player-built gates).
        /// Unlike a generic impact position, the hull identity cannot confuse a nearby station with a gate.</summary>
        public event Action<int, HullBody, Vector3> SceneryImpact;
        /// <summary>A shot's echo went off at this point (its damage is done; the explosion is for the view).</summary>
        public event Action<Vector3> Echoed;
        /// <summary>A shot left the gun (gun, bullet index; a cluster salvo: its first bullet). Multiplayer sends it to the
        /// other players (NetProxy, NetPlayer).</summary>
        public event Action<Gun, int> Fired;
        /// <summary>Any gun's bomb / mine / blast went off (gun, Unity point): the gas clouds listen for the ionizing missiles.</summary>
        public static event Action<Gun, Vector3> Detonated;
        /// <summary>Remake: a homing missile lost its lock on this target, which boosted (Target.boosting): any gun, any shooter.</summary>
        public static event Action<Gun, Target> LockShaken;
        /// <summary>The lock the last Update steered toward (multiplayer: NetShotSender sends it with a shot, so a capital
        /// ship's salvo is mirrored at its own target, not the ship's).</summary>
        public Target LastLock { get; private set; }

        public bool Homing => kind == Kind.Missile || kind == Kind.ClusterMissile || kind == Kind.Thermo || missiles || homingBomb;
        /// <summary>Remake mods: a bomb with "missiles": 1 (homes on the lock); a rocket / missile with a blastRadius.</summary>
        readonly bool homingBomb, splash;
        /// <summary>Rockets and missiles: no impact mesh, a rocket burst on a hit (GunRig.ShowImpact), a smoke trail.</summary>
        public bool IsMissile => kind == Kind.Rocket || kind == Kind.Missile || kind == Kind.ClusterMissile || missiles;
        bool Coasts => kind == Kind.Rocket || kind == Kind.Missile || kind == Kind.ClusterMissile;
        /// <summary>Sorts 6 / 7 / 34: slow bombs that go off at the end of life, on contact or on the next press.</summary>
        public bool IsBomb => kind == Kind.EmpBomb || kind == Kind.Nuke || kind == Kind.Ionizing;
        /// <summary>Remake (Settings.BombArming): how far a bomb flies before its contact fuse works (2000 units, 100 m): a
        /// fighter's hit cube is +-1000 units, so with an enemy near the nose the original's bomb went off 35-65 m in front
        /// of the player at once (players' report, 2026-11-04).</summary>
        public const float BombArmingUnits = 2000f;

        /// <summary>A bomb that has flown 'ageMs' at 'speedUnitsPerMs' may go off on contact: always under the original's
        /// rule ('arming' off), else once past BombArmingUnits.</summary>
        public static bool BombArmed(float ageMs, float speedUnitsPerMs, bool arming) =>
            !arming || ageMs * speedUnitsPerMs >= BombArmingUnits;

        /// <summary>Rockets, missiles and bombs kill asteroids outright (9999) and keep flying.</summary>
        bool KillsAsteroids => Coasts || IsBomb || kind == Kind.ShockBlast;
        float FreeLimit => Coasts ? -CoastMs : 0f;
        /// <summary>The wait before the next shot: the reload, or inside a magazine the gap between its salvos.</summary>
        public float WaitMs => salvoCount > 1 && salvoIndex > 0 ? salvoGapMs : reloadMs;
        public bool Ready => reloadAcc > WaitMs && (!isBeam || bullets[0].timer <= 0f) && overheatLeftMs <= 0f;
        /// <summary>Remake (CooldownView's secondary icon): the reload so far, 0 right after a shot .. 1 ready.</summary>
        public float ReloadRate => Ready ? 1f : Mathf.Clamp01(reloadAcc / Mathf.Max(1f, WaitMs));
        /// <summary>The shortest reload the bullet pool sustains: a bullet frees up just as the next shot needs it (the
        /// "No primary weapon cooldown" cheat; faster, the pool empties in a burst and the gun waits out a lifetime).</summary>
        public float SustainedReloadMs => (lifetimeMs - FreeLimit) / bullets.Length;

        IReadOnlyList<Target> lastTargets;

        /// <summary>Remake (mods): a weapon whose shots may be missiles and salvos (ItemStats 105-108): plain shots, not beams,
        /// bombs, mines, cluster salvos, the Shock Blast, sentries or collectors. The Mod Builder offers those stats by it.</summary>
        public static bool FiresPlainShots(ItemData item)
        {
            if (item == null) return false;
            int look = item.Look;
            if (look == 9 || look == 10 || look == 11 || look == 228) return false;   // beams
            return (Kind)item.categoryId is not (Kind.EmpBomb or Kind.Nuke or Kind.Ionizing or Kind.Mine or Kind.ClusterMissile
                                                 or Kind.ShockBlast or Kind.Sentry or Kind.PlasmaCollector);
        }

        /// <summary>Remake: what a hit does to a shield, x the damage (items.json stat shieldDamage, attribute 124, a percentage;
        /// the Disruptor Laser (183) and items based on it 200 %: its description's "destabilizes" shield systems, which the
        /// original never made true; a players' request, 2026-10-16). The players' weapons only: the NPCs' guns (the generic
        /// NPC gun, Level::assignGuns, the Disruptor at step 0x46 too) stay at 1. Only ships with a shield feel it: the players
        /// (in multiplayer each other), not the original's NPCs.</summary>
        [System.NonSerialized] public float shieldFactor = 1f;

        public const int ShieldDamageAttr = 124, DisruptorShieldPercent = 200;
        public const int BeamAimToleranceAttr = 97; // percent of the original beam auto-aim window
        public const int ProjectileSpreadAttr = 98; // integer spreadError, zero = perfectly straight
        public const int DamageTypeAttr = 190;   // (was 182: Core.Device.ElementalAttr's)
        /// <summary>Remake mods (GoF3's abilities): 161 shieldBypass (its hits go past the shield), 162 slowMs / 163 slowPercent
        /// (a hit slows the ship to that share of its speed for that long, turning still allowed: AbilitySlowdown).</summary>
        public const int ShieldBypassAttr = 161, SlowMsAttr = 162, SlowPercentAttr = 163;
        /// <summary>Remake mods: a hit slows the ship for slowMs to slowFactor of its speed (0 = none).</summary>
        [System.NonSerialized] public float slowMs, slowFactor = 1f;
        /// <summary>Remake mods (2026-11-02, EVERSPACE 2's weapon debuffs; Flight.Debuffs): 167 slowFreeze (the slow also stops the
        /// ship turning: ES2's Frozen, "controls disabled"), 168 dotDamage / 169 dotMs (damage every 0.95 s for that long, past
        /// the shield: Corrosion, Infested), 170 vulnerablePercent / 171 vulnerableMs (every hit the ship takes x (1 + % / 100)
        /// for that long, stacking: Destabilized).</summary>
        public const int SlowFreezeAttr = 167, DotDamageAttr = 168, DotMsAttr = 169, VulnerablePercentAttr = 170, VulnerableMsAttr = 171;
        [System.NonSerialized] public bool slowFreeze;
        /// <summary>Remake mods (2026-11-11, Chorus's PCLS Death Ray, BP_Player_Weapon_DeathRay_PlayerCapitalShip): 172 beamRadius
        /// (a beam that also hits every hostile within that many game units of its line, out to its reach: its HitScanRadius),
        /// 173 heatShots (shots before it overheats: MaxHeat / HeatPerShot), 174 heatCoolMs (cooling from full, not firing:
        /// MaxHeat / HeatDissipationRate), 175 overheatMs (overheated: no shots for that long, then cool: OverheatCooldownDuration,
        /// bResetHeatAfterCooldown).</summary>
        public const int BeamRadiusAttr = 172, HeatShotsAttr = 173, HeatCoolMsAttr = 174, OverheatMsAttr = 175, BeamReachAttr = 176;
        /// <summary>177 chargeMs: the trigger held this long before the gun fires (Chorus's Death Ray's ChargeDuration 1 s);
        /// letting go starts it over.</summary>
        public const int ChargeMsAttr = 177;
        public readonly float chargeMs;
        float chargedMs;
        /// <summary>It may fire: no charge-up, or the trigger held through it.</summary>
        public bool Charged => chargeMs <= 0f || chargedMs >= chargeMs;
        /// <summary>The charge-up's share done (0..1; 1 without one).</summary>
        public float Charge01 => chargeMs <= 0f ? 1f : Mathf.Clamp01(chargedMs / chargeMs);
        /// <summary>'dtMs' on with the trigger 'held' (or not: it starts over).</summary>
        public void Charge(float dtMs, bool held) => chargedMs = held ? chargedMs + dtMs : 0f;
        /// <summary>Game units around a beam's line it hits (0 = only what it meets, the original's).</summary>
        public readonly float beamRadius;
        /// <summary>Beam length with nothing aimed (176 beamReach, game units; default 30 000).
        /// Explicit reach also controls acquisition, including narrow beams.</summary>
        public readonly float beamReach = BeamRangeUnits;
        public readonly bool hasCustomBeamReach;
        public readonly int heatShots;
        public readonly float heatCoolMs, overheatMs;
        float heat, overheatLeftMs;
        /// <summary>The heat as a share of heatShots (0 without heat); 1 while overheated.</summary>
        public float Heat01 => heatShots <= 0 ? 0f : overheatLeftMs > 0f ? 1f : Mathf.Clamp01(heat / heatShots);
        public bool Overheated => overheatLeftMs > 0f;
        /// <summary>The gun just overheated (WeaponSystem's HUD message).</summary>
        public event Action<Gun> OverheatStarted;
        /// <summary>Wide beams (beamRadius): which targets near the line it may hit besides the one it met (null = all; the
        /// player's: the hostile ships and the lock, never asteroids, so a friendly beside the line doesn't turn).</summary>
        public Func<Target, bool> BeamSweeps;
        Target lastStruck;   // the shot's hit this pass (Strike), which the wide beam's sweep leaves out
        [System.NonSerialized] public float dotDamage, dotMs, vulnerablePercent, vulnerableMs;

        public static float ShieldFactor(ItemData item)
        {
            if (item == null) return 1f;
            if (item.Attr(ShieldBypassAttr) > 0) return 0f;   // remake mods: shieldBypass (Hitpoints.Damage's 0)
            int pct = item.Attr(ShieldDamageAttr);
            if (pct <= 0) pct = item.Look == 183 ? DisruptorShieldPercent : 100;
            return Mathf.Clamp(pct, 1, 1000) / 100f;
        }

        public Gun(ItemData item, Vector3 mountLocal, bool secondary)
        {
            itemIndex = item.index;
            lookIndex = item.Look;
            categoryId = item.categoryId;
            kind = (Kind)item.categoryId;
            isSecondary = secondary;
            int look = item.Look;   // a mod's item works like its base (Modding.ModContent)
            isBeam = IsBeamLook(look);
            damage = item.AttrF(9);   // (remake mods: with a fraction, ItemData.exactAttrs)
            damageType = (DamageType)Mathf.Clamp(item.Attr(DamageTypeAttr), 0, 2);
            shieldFactor = ShieldFactor(item);
            slowMs = Mathf.Max(0, item.Attr(SlowMsAttr));
            slowFactor = Mathf.Clamp01(item.Attr(SlowPercentAttr, 50) / 100f);
            slowFreeze = item.Attr(SlowFreezeAttr) > 0;
            dotDamage = Mathf.Max(0, item.Attr(DotDamageAttr));
            dotMs = Mathf.Max(0, item.Attr(DotMsAttr));
            vulnerablePercent = Mathf.Max(0, item.Attr(VulnerablePercentAttr));
            vulnerableMs = Mathf.Max(0, item.Attr(VulnerableMsAttr));
            echo = GunEcho.From(item);
            beamRadius = isBeam ? Mathf.Max(0, item.Attr(BeamRadiusAttr)) : 0f;
            hasCustomBeamReach = isBeam && item.HasAttr(BeamReachAttr);
            if (hasCustomBeamReach) beamReach = Mathf.Max(1, item.Attr(BeamReachAttr, (int)BeamRangeUnits));
            heatShots = Mathf.Max(0, item.Attr(HeatShotsAttr));
            chargeMs = Mathf.Max(0, item.Attr(ChargeMsAttr));
            heatCoolMs = Mathf.Max(1, item.Attr(HeatCoolMsAttr, 10000));
            overheatMs = Mathf.Max(0, item.Attr(OverheatMsAttr, 5000));
            emp = item.AttrF(10);
            reloadMs = Mathf.Max(1f, item.AttrF(11, 500f));
            lifetimeMs = kind == Kind.ShockBlast ? 1f : item.AttrF(12, 2000f);
            speedUnitsPerMs = kind == Kind.Mine ? MineSpeedUnits : kind == Kind.ShockBlast ? 0f : item.AttrF(13, 20f);
            magnitude = kind == Kind.ShockBlast ? ShockBlastRadiusUnits : item.AttrF(14);
            // Remake mods (players' request 2026-11-13): "missiles": 1 on a bomb homes it on the lock like a missile, and a
            // rocket or missile with a blastRadius also blasts round where it hits (no original one has attribute 14).
            homingBomb = IsBomb && item.Attr(105) == 1;
            splash = (kind == Kind.Rocket || kind == Kind.Missile) && magnitude > 0f;
            if (FiresPlainShots(item))
            {
                missiles = item.Attr(105) == 1;
                salvoShots = Mathf.Max(1, item.Attr(106, 1));
                salvoCount = Mathf.Max(1, item.Attr(107, 1));
                salvoGapMs = Mathf.Max(0, item.Attr(108));
            }
            this.mountLocal = mountLocal;
            // Level::createGun: pool sizes and spread per sort.
            int pool = kind switch
            {
                Kind.Turret or Kind.PlasmaCollector => 15,   // sorts 8 and 35 (weapons.md 2)
                Kind.AutoCannon or Kind.ScatterGun => 25,
                Kind.Rocket or Kind.Missile => 5,
                Kind.ClusterMissile => Mathf.Max(1, look - 211),   // Shesha 3, Garuda 4, Patala 5
                Kind.EmpBomb or Kind.Nuke or Kind.Ionizing or Kind.ShockBlast => 1,
                Kind.Mine => 10,
                Kind.Sentry => 3,
                _ => isBeam ? 1 : 20,
            };
            spreadError = item.HasAttr(ProjectileSpreadAttr) ? Mathf.Max(0, item.Attr(ProjectileSpreadAttr))
                : kind switch { Kind.AutoCannon or Kind.ScatterGun => 2f, Kind.Thermo => 20f, _ => 0f };
            bullets = new Bullet[pool];
            for (int i = 0; i < pool; i++) bullets[i].timer = -1e9f;
            reloadAcc = reloadMs + 1f;   // ready at start
        }

        /// <summary>Level::assignGuns: an NPC gun with the look of 'visualItem' and the generic NPC stats. Remake: 'missiles' =
        /// homing shots (the devices' EMP shots and deflected shots, PlayerDevices).</summary>
        public Gun(ItemData visualItem, float damage, float reloadMs, int pool, float lifetimeMs, float speedUnitsPerMs, bool missiles = false)
        {
            this.missiles = missiles;
            itemIndex = visualItem.index;
            lookIndex = visualItem.Look;
            categoryId = visualItem.categoryId;
            kind = (Kind)visualItem.categoryId;
            echo = GunEcho.From(visualItem);
            this.damage = damage;
            damageType = (DamageType)Mathf.Clamp(visualItem.Attr(DamageTypeAttr), 0, 2);
            this.reloadMs = Mathf.Max(1f, reloadMs);
            this.lifetimeMs = lifetimeMs;
            this.speedUnitsPerMs = speedUnitsPerMs;
            mountLocal = Vector3.zero;
            bullets = new Bullet[pool];
            for (int i = 0; i < pool; i++) bullets[i].timer = -1e9f;
            reloadAcc = this.reloadMs + 1f;   // Gun::Gun: the delay starts at the reload time, the first shot is ready
        }

        public bool IsActive(int i) => bullets[i].Active(FreeLimit);

        /// <summary>Any bomb of this gun still flying (the next secondary press detonates it).</summary>
        public bool BombInFlight
        {
            get
            {
                if (!IsBomb) return false;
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

            if (salvoShots > 1)
            {
                // Remake (mods): salvoShots shots side by side, each sent on its own (multiplayer mirrors them all).
                int made = 0;
                for (int i = 0; i < bullets.Length && made < salvoShots; i++)
                {
                    if (bullets[i].timer > FreeLimit) continue;
                    ref var c = ref bullets[i];
                    float side = (made - (salvoShots - 1) * 0.5f) * SalvoSpreadUnits * MetersPerUnit;
                    c.position = Spawn() + rotation * Vector3.right * side;
                    c.velocity = Launch(Vector3.forward) * speedUnitsPerMs * MetersPerUnit;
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

            var dir = Vector3.forward;
            if (spreadError > 0f)
            {
                // each axis += rnd(int(err)) * 0.01 - err * 0.005, i.e. uniform in [-err/200, err/200)
                float e = spreadError;
                dir += new Vector3(UnityEngine.Random.Range(0, (int)e) * 0.01f - e * 0.005f,
                                   UnityEngine.Random.Range(0, (int)e) * 0.01f - e * 0.005f, 0f);
            }
            ref var b = ref bullets[free];
            b.position = Spawn();
            b.velocity = kind == Kind.Mine ? (fwd + up).normalized * MineSpeedUnits * MetersPerUnit
                                           : Launch(dir.normalized) * speedUnitsPerMs * MetersPerUnit;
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

        /// <summary>Multiplayer: another player's shot drawn by this (visual-only) gun (NetShotMirror): a free bullet at
        /// that pose with the sender's life left; false when the pool is full.</summary>
        public bool Inject(Vector3 position, Vector3 velocity, Vector3 up, float lifeMs)
            => Inject(position, velocity, up, lifeMs, 0, 0, false, out _);

        public bool Inject(Vector3 position, Vector3 velocity, Vector3 up, float lifeMs, uint shotId, ulong sourceObjectId, bool playerSource, out int index)
        {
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

        /// <summary>Gun::update: move bullets, home missiles, test hits. 'lockTarget' may be null.</summary>
        public void Update(float dtMs, IReadOnlyList<Target> targets, Target lockTarget)
        {
            reloadAcc += dtMs;
            Cool(dtMs);
            // Remake: a lock that went away because its ship cloaked (the radar drops it, an NPC stops homing on a cloaked
            // target) shakes off the missiles too, so they don't home again on the next lock or when the cloak ends.
            var previousLock = LastLock;
            bool dropShaken = Homing && previousLock != null && previousLock != lockTarget && previousLock.ShakesMissiles;
            LastLock = lockTarget;
            lastTargets = targets;
            if (echo != null && echo.Waiting > 0) echo.Tick(dtMs, echoDue ??= new Action<Vector3>(EchoBlast));
            float limit = FreeLimit;
            // Missiles: 1/6 of the error per 33 ms frame, made frame-rate independent.
            float steerRate = Homing ? 1f - Mathf.Pow(5f / 6f, dtMs / OriginalFrame.Ms) : 0f;
            bool shaken = false;
            for (int i = 0; i < bullets.Length; i++)
            {
                ref var b = ref bullets[i];
                if (b.timer <= limit) continue;
                // A missile with its own target (SetTarget) homes on that one, the others on the gun's lock.
                var homeOn = (object)b.target != null ? b.target : lockTarget;
                float steer = homeOn != null && homeOn.Alive ? steerRate : 0f;
                // Remake: a boost or a cloak shakes off every missile homing on that ship (players only: the local player's
                // ship and, in multiplayer, the other players' copies, NetPlayer); they fly straight on. The original has no
                // evasion.
                if (dropShaken && !b.lockLost && (object)b.target == null) { b.lockLost = true; shaken = true; }
                if (steer > 0f && !b.lockLost && homeOn.ShakesMissiles) { b.lockLost = true; shaken = true; }
                if (homeOn != null && homeOn.Alive && !b.lockLost && homeOn.isPlayer &&
                    (steer > 0f || kind == Kind.Rocket || kind == Kind.Nuke))
                    IncomingMissiles.Report(this, i, b.position, b.velocity);
                bool homing = steer > 0f && !b.lockLost && b.age >= homingDelayMs;
                var goal = homing ? (b.aimed ? homeOn.transform.TransformPoint(b.aim) : homeOn.transform.position) : Vector3.zero;
                if (homing)
                {
                    float speed = b.velocity.magnitude;
                    var toGoal = goal - b.position;
                    var desired = toGoal.normalized;
                    var cur = b.velocity / Mathf.Max(speed, 1e-6f);
                    // Remake: within a quarter second of flight of its goal the missile turns straight at it. The original's
                    // steering (RocketGun::seekEnemy: dir += (goal dir - dir) / k at a constant speed) can't turn tighter than
                    // ~150 m at 18 u/ms, so a missile passing its target settles into an orbit around it; the original's
                    // +-1000-unit hit cube caught those near misses, the remake's hull meshes don't (missiles circled ships).
                    float s = toGoal.sqrMagnitude < (speed * TerminalHomingMs) * (speed * TerminalHomingMs) ? 1f : steer;
                    b.velocity = Vector3.Normalize(cur + (desired - cur) * s) * speed;
                }
                bool fresh = b.age <= 0f;   // its first pass since it was fired
                b.timer -= dtMs;
                b.age += dtMs;
                if (Coasts && b.timer <= limit) { Expired?.Invoke(i); continue; }   // Gun::update: a rocket ran out
                if (kind == Kind.ShockBlast) { Ignite(targets); continue; }   // one instant blast at the ship
                var from = b.position;   // the hull test sweeps this frame's path
                // Remake: a beam's bullet is parked at its target's centre (or 30 000 ahead) and barely moves, so the hull
                // test swept a few centimetres inside the hull and never met it (a sphere cast misses what it starts in):
                // beams couldn't hurt anything with a hull (the battlestation's turrets, capital ships, freighters). Its
                // first pass sweeps the whole beam, from where it was fired.
                if (isBeam && fresh) from = b.position - BeamDir * BeamLengthUnits * MetersPerUnit;
                // A range-configured narrow beam is hitscan, not a projectile drifting beyond its endpoint.
                // Keep its bullet alive for the existing visual/reload timing, but only test its first sweep.
                bool fixedBeam = isBeam && hasCustomBeamReach && beamRadius <= 0f;
                if (fixedBeam && !fresh) continue;
                if (kind == Kind.Mine) b.position += b.velocity * dtMs * Mathf.Max(1f - b.age / MineStopMs, 0f);
                else if (!fixedBeam) b.position += b.velocity * dtMs;
                if (kind == Kind.ClusterMissile) Corkscrew(i, ref b, dtMs);
                if (IsBomb && b.timer < 1f) { Ignite(targets); continue; }   // end of life
                // Remake: a homing missile that reaches its goal hits its target there. A salvo's spot on a big hull
                // (CapitalShips.SpreadAim) is a random point in its hit boxes, which can be empty space beside the mesh: the
                // missiles reached it, missed the hull and looped round it.
                if (homing && targets != null && DistanceToSegment(goal, from, b.position) <= HullShotRadius && MayHit(homeOn, targets))
                {
                    b.timer = -1e9f;   // gone
                    if (Strike(i, homeOn, goal)) Struck(goal);
                    continue;
                }
                if (targets != null)
                {
                    lastStruck = null;
                    if (kind == Kind.Mine) TestMine(i, ref b, targets, dtMs);
                    else TestHits(i, ref b, targets, from);
                    if (isBeam && fresh && b.timer > limit && (object)beamAim != null) AimedBeamHit(i, ref b, targets, from);
                    if (isBeam && fresh && beamRadius > 0f) WideBeamHit(i, from, targets);
                }
            }
            if (shaken) LockShaken?.Invoke(this, dropShaken ? previousLock : lockTarget);
        }

        /// <summary>RocketGun::update, sort 40: each rocket winds around its path, phase-shifted by its slot.</summary>
        void Corkscrew(int i, ref Bullet b, float dtMs)
        {
            float speed = b.velocity.magnitude;
            if (speed < 1e-6f) return;
            var dir = b.velocity / speed;
            var side = Vector3.Cross(dir, b.up).normalized;
            float phase = lifetimeMs * i / bullets.Length;
            float a = (b.age + phase) * 0.003f;
            b.position += (side * (2f * Mathf.Sin(a)) + b.up * (2f * Mathf.Cos(a))) * dtMs * MetersPerUnit;
        }

        /// <summary>Modified (a player's request): every shot, friend's or foe's, stops on the orbit's station and jumpgate
        /// (HullCollision.CastScenery) instead of flying through them as in the original: a ship in front of the hull is
        /// still hit first; else the shot ends at the hull with its impact (a bomb goes off there, a scatter shot bursts).
        /// Hulls only (Mixed / Precise collision; Original collision has none).</summary>
        void TestHits(int i, ref Bullet b, IReadOnlyList<Target> targets, Vector3 from)
        {
            var wall = b.position;
            HullBody sceneryBody = null;
            bool onHull = HullCollision.Any && HullCollision.CastScenery(from, b.position, HullShotRadius, out wall, out sceneryBody);
            // Modified (a player's request): an NPC's shots (a gun whose targets hold no asteroid, so it can't hit one) stop on
            // asteroids, on the hit sphere the player's shots have (PlayerAsteroid: mesh radius x0.7); they flew through
            // the rocks. The player's own shots keep the original's rules (they hit asteroids as targets).
            Target rock = null;
            var rockPoint = b.position;
            if (!ShootsAsteroids(targets)) rock = FirstAsteroid(from, onHull ? wall : b.position, out rockPoint);
            if ((object)rock != null) { onHull = false; wall = rockPoint; }
            if (!onHull && (object)rock == null)
            {
                TestTargets(i, ref b, targets, from);
                return;
            }
            b.position = wall;   // the path ends at the hull / rock: only what lies before it can be hit
            TestTargets(i, ref b, targets, from);
            if (b.timer <= -1e8f) return;   // a target took it on the way
            if (onHull && sceneryBody != null) SceneryImpact?.Invoke(i, sceneryBody, wall);
            if (IsBomb) { Ignite(targets); return; }
            b.timer = -1e9f;   // gone
            SceneryHit?.Invoke(wall);
            if (kind == Kind.ScatterGun) { AreaDamage(wall, targets, false); Ignited?.Invoke(wall); }
            Struck(wall);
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
        IReadOnlyList<Target> rockCheckList;
        int rockCheckFrame = -1;
        bool rockCheck;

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
            var all = Rocks();
            for (int k = 0; k < all.Count; k++)
            {
                var rock = all[k];
                float r = rock.radius;
                var m = from - rock.centre;
                float bd = Vector3.Dot(m, dir), c = m.sqrMagnitude - r * r;
                if (c > 0f && bd > 0f) continue;   // outside it and heading away
                float disc = bd * bd - c;
                if (disc < 0f) continue;
                float at = Mathf.Max(0f, -bd - Mathf.Sqrt(disc));
                if (at >= best || !rock.target.Alive) continue;   // (alive: one shot down earlier this frame)
                best = at;
                first = rock.target;
            }
            if ((object)first != null) point = from + dir * best;
            return first;
        }

        // The alive asteroids' hit spheres as of this frame (FirstAsteroid): every NPC shot in flight asks, and walking
        // all the orbit's targets and reading each rock's transform for each shot was most of a fleet battle's gun time.
        struct Rock { public Target target; public Vector3 centre; public float radius; }
        static readonly List<Rock> rocks = new List<Rock>();
        static int rocksFrame = -1;

        static List<Rock> Rocks()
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

        void TestTargets(int i, ref Bullet b, IReadOnlyList<Target> targets, Vector3 from)
        {
            int frame = Time.frameCount;
            var probe = b.position - b.velocity;
            // Remake (HullCollision): ships, stations' objects and turrets are hit on their real shape: the first hull along
            // this frame's path whose target this gun may hit. Scatter guns keep their proximity cube.
            // Scatter guns keep their proximity cube for fighters but burst on a big object's (hit boxes: the carrier, a
            // station's object) real hull: its boxes, grown by the fuse's x1.5-x3, filled the sky around the 102 carrier.
            bool scatter = kind == Kind.ScatterGun;
            bool hulls = HullCollision.Any;
            // Remake (Settings.BombArming): an unarmed bomb meets no hull and no ship; it still kills asteroids (the loop).
            bool unarmed = IsBomb && !BombArmed(b.age, speedUnitsPerMs, Settings.BombArming);
            castTargets = targets;
            mayHitFn ??= t => MayHit(t, castTargets);   // one delegate per gun, not one per shot and frame
            mayHitBigFn ??= t => BigTarget(t) && MayHit(t, castTargets);
            if (hulls && !unarmed && HullCollision.Cast(from, b.position, HullShotRadius, scatter ? mayHitBigFn : mayHitFn, out var hullTarget, out var hullPoint))
            {
                if (IsBomb) { Ignite(targets); return; }   // contact: area damage, no direct hit
                b.timer = -1e9f;   // gone
                if (!Strike(i, hullTarget, hullPoint)) return;
                if (scatter) { AreaDamage(hullPoint, targets, false); Ignited?.Invoke(hullPoint); }   // + the burst around
                Struck(hullPoint);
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
                    if ((object)o == null || o.hitSphereRadius <= 0f || o == null || !o.HasHull || !MayHit(o, targets)) continue;
                    if (DistanceToSegment(o.transform.position, from, b.position) > o.hitSphereRadius) continue;
                    if (ReferenceEquals(withSphere, targets)) { s = o; break; }
                    int at = IndexIn(targets, o);
                    if (at < first) { first = at; s = o; }
                }
                if (s != null)
                {
                    var c = s.transform.position;
                    if (IsBomb) { Ignite(targets); return; }   // contact: area damage, no direct hit
                    var seg = b.position - from;
                    float k = seg.sqrMagnitude > 1e-12f ? Mathf.Clamp01(Vector3.Dot(c - from, seg) / seg.sqrMagnitude) : 1f;
                    var at = from + seg * k;
                    b.timer = -1e9f;   // gone
                    if (!Strike(i, s, at)) return;
                    if (scatter) { AreaDamage(at, targets, false); Ignited?.Invoke(at); }
                    Struck(at);
                    return;
                }
            }
            // A long list: only the grid's targets near the shot (TargetGrid), taken in the list's order as the walk finds them.
            bool gridded = !scatter && Gridded(targets);
            if (gridded)
            {
                nearShot.Clear();
                TargetGrid.Near(probe, frame, nearShot);
            }
            for (int after = -1; ;)
            {
                var target = gridded ? FirstStruckNear(targets, probe, frame, hulls, after, out after)
                                     : FirstStruck(targets, probe, frame, hulls, scatter, after, out after);
                if ((object)target == null) return;
                // Remake: a shot inside a big hull's boxes and a smaller target's cube (a capital ship's turret on its hull)
                // hits the smaller one. Gun::calcCharacterCollision takes the first target of the list, and the host comes
                // before its turrets, so most turrets, inside the hull's boxes, couldn't be shot (the hull took it); shots
                // anywhere else on the hull still hit the hull.
                if (target.boxes != null && target.boxes.Length > 0) target = SmallerInside(target, probe, targets, frame);
                var point = b.position;
                if (target.isAsteroid && KillsAsteroids)
                {
                    // Asteroid contact: destroyed outright, the rocket / bomb keeps flying (not consumed).
                    Hit?.Invoke(i, target, point);
                    continue;
                }
                if (IsBomb && unarmed) continue;   // not armed yet: flies on through the ship's cube
                if (IsBomb) { Ignite(targets); return; }   // contact: area damage, no direct hit
                b.timer = -1e9f;   // gone
                if (!Strike(i, target, point)) return;
                if (kind == Kind.ScatterGun) { AreaDamage(point, targets, false); Ignited?.Invoke(point); }   // + the burst around
                Struck(point);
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
            if (Strike(i, aimed, at)) Struck(at);
        }

        /// <summary>Remake mods (beamRadius, Chorus's Death Ray): the beam's pass also hits every target within beamRadius (and
        /// its own size) of its line from the muzzle 'from', out to its reach (its target or beamReach, the further), but the one it met (lastStruck); asteroids and what BeamSweeps refuses stay out.</summary>
        void WideBeamHit(int i, Vector3 from, IReadOnlyList<Target> targets)
        {
            var met = lastStruck;
            var to = from + BeamDir * Mathf.Max(BeamLengthUnits, beamReach) * MetersPerUnit;
            float r = beamRadius * MetersPerUnit;
            for (int k = 0; k < targets.Count; k++)
            {
                var t = targets[k];
                if ((object)t == null || t == met || t == owner || t.isAsteroid || !t.Alive || t.phased) continue;
                if (Ignores != null && Ignores(t)) continue;
                if (BeamSweeps != null && !BeamSweeps(t)) continue;
                var p = t.transform.position;
                if (WithinBeam(p, from, to, r + t.radius) && Strike(i, t, p)) Struck(p);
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
            Hit?.Invoke(i, target, at);
            return true;
        }

        /// <summary>The first target of 'targets' after index 'after' the shot at 'probe' strikes, and its index; null = none.</summary>
        Target FirstStruck(IReadOnlyList<Target> targets, Vector3 probe, int frame, bool hulls, bool scatter, int after, out int index)
        {
            for (int t = after + 1; t < targets.Count; t++)
                if (Strikes(targets[t], probe, frame, hulls, scatter)) { index = t; return targets[t]; }
            index = targets.Count;
            return null;
        }

        /// <summary>FirstStruck through the grid: of the targets near the shot (nearShot, from TargetGrid) it strikes, the one
        /// first in 'targets' after 'after'.</summary>
        Target FirstStruckNear(IReadOnlyList<Target> targets, Vector3 probe, int frame, bool hulls, int after, out int index)
        {
            Target struck = null;
            index = int.MaxValue;
            for (int t = 0; t < nearShot.Count; t++)
            {
                var o = nearShot[t];
                if (!Strikes(o, probe, frame, hulls, false)) continue;
                int at = IndexIn(targets, o);
                if (at > after && at < index) { index = at; struck = o; }
            }
            if ((object)struck == null) index = targets.Count;
            return struck;
        }

        /// <summary>The shot at 'probe' (the bullet's last position) strikes 'target' (not one a hull test handles).</summary>
        bool Strikes(Target target, Vector3 probe, int frame, bool hulls, bool scatter)
        {
            // The cheap sphere test first (Target.MayContain, measured once a frame): most targets are nowhere near the
            // bullet, and Unity's null check and HasHull cost a native call each (every shot against every target was a
            // third of a 20-fleet-battle frame). Scatter guns' cube grows with the distance, so they keep the full test.
            if ((object)target == null || (!scatter && !target.MayContain(probe, frame))) return false;
            if (hulls && target != null && target.HasHull && (!scatter || BigTarget(target))) return false;   // tested above
            if (target == null || target == owner || !target.Alive || target.phased) return false;   // phased: flies through
            if (Ignores != null && Ignores(target)) return false;
            return scatter ? InScatterCube(target, probe) : target.Contains(probe);
        }

        /// <summary>Lists this long are searched through TargetGrid (in Play mode: it files Target.All, which only an enabled
        /// target joins); shorter ones are quicker to walk.</summary>
        const int GridFrom = 24;
        static bool Gridded(IReadOnlyList<Target> targets) => targets.Count >= GridFrom && Application.isPlaying;
        readonly List<Target> nearShot = new List<Target>();

        static int IndexIn(IReadOnlyList<Target> targets, Target t)
        {
            for (int k = 0; k < targets.Count; k++) if ((object)targets[k] == t) return k;
            return int.MaxValue;
        }

        /// <summary>How far 'p' is from the segment a..b (metres).</summary>
        static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            float t = len2 > 1e-12f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }

        /// <summary>Metres: a shot's thickness for the hull test (HullCollision.Cast), so a shot grazing an edge hits it (the
        /// original's cube around a ship was +-1000 units, 50 m, whatever its shape).</summary>
        const float HullShotRadius = 3f;
        IReadOnlyList<Target> castTargets;
        System.Func<Target, bool> mayHitFn, mayHitBigFn, aimedOnlyFn;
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

        /// <summary>Gun::calcCharacterCollision, mine branch: hostile ships only; pulled in from 5x their radius, ignite at 1x.</summary>
        void TestMine(int i, ref Bullet b, IReadOnlyList<Target> targets, float dtMs)
        {
            for (int t = 0; t < targets.Count; t++)
            {
                var target = targets[t];
                if (target == null || target == owner || !target.Alive || !target.isShip || !target.hostileToPlayer || target.mineProof) continue;
                var d = target.transform.position - b.position;
                float r = target.radius;
                if (Mathf.Abs(d.x) >= 5f * r || Mathf.Abs(d.y) >= 5f * r || Mathf.Abs(d.z) >= 5f * r) continue;
                if (Mathf.Abs(d.x) < r && Mathf.Abs(d.y) < r && Mathf.Abs(d.z) < r) { Ignite(targets); return; }
                b.velocity = d.normalized * MineSpeedUnits * MetersPerUnit;
                b.position += d.normalized * MinePullUnitsPerFrame * MetersPerUnit * (dtMs / OriginalFrame.Ms);   // 200 units per frame
                return;
            }
        }

        /// <summary>Attr 15 = 1 (the Liberator): a remote-steered bomb.</summary>
        public bool Guided { get; set; }

        /// <summary>PlayerEgo::left / right / up / down in rocket control: turns bullet 'i' by the stick (x yaw, y pitch)
        /// at 'rateRadPerMs' (the original's rates were stored but their reader wasn't found: a tuned rate).</summary>
        /// <summary>Turns bullet 'i' by the stick: yaw about 'yawAxis', pitch about 'pitchAxis' (null: the bullet's own up and
        /// right).</summary>
        public void SteerBullet(int i, Vector2 stick, float dtMs, float rateRadPerMs, Vector3? yawAxis = null, Vector3? pitchAxis = null)
        {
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
            ref var b = ref bullets[i];
            var at = b.position;
            b.timer = -1e9f;
            return at;
        }

        /// <summary>Every bullet gone without effect (PlayerEgo::killLiberator: the rocket is simply removed).</summary>
        public void RemoveAll()
        {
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
                AreaDamage(at, targets, true);
                BlastDetonation?.Invoke(i, at);
                Ignited?.Invoke(at);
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
        void AreaDamage(Vector3 center, IReadOnlyList<Target> targets, bool bomb, float scale = 1f, float radius = 0f, Target skip = null)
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
                if (dmg > 0 || e > 0) AreaHit?.Invoke(target, dmg, e, center);
            }
        }

        Action<Vector3> echoDue;

        /// <summary>A shot hit at 'point' (a bullet's hit or a homing missile at its goal): its echo, if the item has one.</summary>
        void Struck(Vector3 point)
        {
            if (echo != null) echo.Schedule(point);
            // Remake mods (splash): the blast round the hit, every other target in reach (the one hit took the shot).
            if (splash) { AreaDamage(point, lastTargets, false, 1f, 0f, lastStruck); Ignited?.Invoke(point); }
        }

        /// <summary>The echo goes off: the blast at percent of the shot's damage, EMP and size (echoRadius, else attr 14).
        /// Its area takes the same rules as a bomb's, the owner and the player aside.</summary>
        void EchoBlast(Vector3 at)
        {
            AreaDamage(at, lastTargets, false, echo.Scale, echo.radiusUnits);
            Echoed?.Invoke(at);
        }

        /// <summary>Render scale: projectiles shrink linearly over their last 1000 ms (ObjectGun); rockets, missiles, bombs
        /// and mines keep their size (the original's scale goes negative while coasting).</summary>
        public float VisualScale(int i) => Coasts || missiles || IsBomb || kind == Kind.Mine || isBeam ? 1f : Mathf.Clamp01(bullets[i].timer / 1000f);
    }
}
