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
    public partial class Gun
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

        // Hit, AreaHit and Ignited settle the frame's deferred shots before a handler comes or goes (BulletBatch): a hit
        // resolved later in the frame still reaches the handlers that were there when the gun was updated.
        Action<int, Target, Vector3> hit;
        Action<Target, int, int, Vector3> areaHit;
        internal Bullet AreaShot { get; private set; }
        Action<Vector3> ignited;
        /// <summary>Raised when a bullet hits: (bullet index, target, hit point). Rockets on asteroids: the bullet lives on.</summary>
        public event Action<int, Target, Vector3> Hit { add { SettleBatch(); hit += value; } remove { SettleBatch(); hit -= value; } }
        /// <summary>Gun::ignite area damage on one target: (target, hull damage, EMP damage, blast centre).</summary>
        public event Action<Target, int, int, Vector3> AreaHit { add { SettleBatch(); areaHit += value; } remove { SettleBatch(); areaHit -= value; } }
        /// <summary>A rocket / missile's bullet ran out of life without hitting anything (Gun::update, medal 41's reset).</summary>
        public event Action<int> Expired;
        /// <summary>A bomb, mine, scatter shell or the shock blast went off at this point (the explosion).</summary>
        public event Action<Vector3> Ignited { add { SettleBatch(); ignited += value; } remove { SettleBatch(); ignited -= value; } }
        /// <summary>Modified: a shot stopped on the station's or jumpgate's hull there (its GunRig shows the impact).</summary>
        public event Action<Vector3> SceneryHit;

        /// <summary>Bomb or mine detonation with its shot slot and centre. Used to check
        /// proximity to exact player-built gate meshes, including EMP blasts.</summary>
        public event Action<int, Vector3> BlastDetonation { add { SettleBatch(); blastDetonation += value; } remove { SettleBatch(); blastDetonation -= value; } }
        Action<int, Vector3> blastDetonation;

        /// <summary>Exact scenery hull hit: shot slot, hull owner and impact point (player-built gates).
        /// Unlike a generic impact position, the hull identity cannot confuse a nearby station with a gate.</summary>
        public event Action<int, HullBody, Vector3> SceneryImpact { add { SettleBatch(); sceneryImpact += value; } remove { SettleBatch(); sceneryImpact -= value; } }
        Action<int, HullBody, Vector3> sceneryImpact;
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
        public bool Ready
        {
            get
            {
                if (isBeam && pendingBatch) BulletBatch.Settle();   // (a beam's bullet: this frame's pass first)
                return reloadAcc > WaitMs && (!isBeam || bullets[0].timer <= 0f) && overheatLeftMs <= 0f;
            }
        }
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

        public const int BeamAimToleranceAttr = 97;

        public const int ProjectileSpreadAttr = 98;
        public const int DamageTypeAttr = 190;   // (was 182: Core.Device.ElementalAttr's)
        /// <summary>Remake (the beta bra launchers Pulseflect / Retropulse, gone in 1.5.1, wiki "Glitches"): 203 seekNearest 1
        /// homes the shots on the ship nearest each one, friend or foe, instead of the lock (Exploding Bra, GoF2Base).</summary>
        public const int SeekNearestAttr = 203;
        public readonly bool seekNearest;
        /// <summary>Remake mods (a modder's wish, 2026-12-01): 204 scatterShots 1 on a turret fires scatter shells.</summary>
        public const int ScatterShotsAttr = 204;
        /// <summary>Scatter guns, and turrets with scatterShots: the proximity fuse, the burst's area damage (attr 14) and
        /// explosion (GunHits, GunRig.ShowBlast).</summary>
        public readonly bool scatter;
        public static bool Scatters(ItemData item) =>
            item.categoryId == (int)Kind.ScatterGun || item.categoryId == (int)Kind.Turret && item.Attr(ScatterShotsAttr) == 1;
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
        /// <summary>A wide beam's length with nothing aimed, and how far past its target it sweeps (176 beamReach, game units;
        /// default the beams' 30 000; Chorus's ProjectileRange).</summary>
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
            scatter = Scatters(item);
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
            seekNearest = item.Attr(SeekNearestAttr) == 1;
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
            scatter = Scatters(visualItem);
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

        public bool IsActive(int i)
        {
            if (pendingBatch) BulletBatch.Settle();
            return bullets[i].Active(FreeLimit);
        }

        /// <summary>A shot of this gun still flying (WeaponSystem's seekNearest loop).</summary>
        public bool AnyActive()
        {
            SettleBatch();
            for (int i = 0; i < bullets.Length; i++) if (bullets[i].Active(FreeLimit)) return true;
            return false;
        }

        // ---- Bullet update ----
        /// <summary>Remake (BulletBatch): this gun's update of the frame waits in the batch (its hit tests, or all of Step).</summary>
        internal bool pendingBatch;
        internal float FreeLimitMs => FreeLimit;
        void SettleBatch() { if (pendingBatch) BulletBatch.Settle(); }

        /// <summary>Remake (BulletBatch): its shots read nothing another shot's hit can change before their hit test (no
        /// homing, lock, mine pull, blast, beam or rocket warning), so the test may wait for the frame's batch.</summary>
        internal bool Batchable => !Homing && !isBeam && !IsBomb && kind != Kind.Mine && kind != Kind.ShockBlast && kind != Kind.Rocket;

        /// <summary>Gun::update: move bullets, home missiles, test hits. 'lockTarget' may be null.</summary>
        public void Update(float dtMs, IReadOnlyList<Target> targets, Target lockTarget)
        {
            BulletBatch.Settle();   // remake: the shots deferred before this one resolve first, in their order
            Tick(dtMs);
            Step(dtMs, targets, lockTarget, false);
        }

        /// <summary>The reload and the heat: what TryFire's Ready reads (BulletBatch runs it at the caller's turn).</summary>
        internal void Tick(float dtMs)
        {
            reloadAcc += dtMs;
            Cool(dtMs);
        }

        /// <summary>The echo's countdown (Step, or BulletBatch at the gun's turn in the batch).</summary>
        internal void TickEcho(float dtMs)
        {
            if (echo != null && echo.Waiting > 0) echo.Tick(dtMs, echoDue ??= new Action<Vector3>(EchoBlast));
        }

        /// <summary>The rest of Gun::update. 'defer' (BulletBatch, Batchable guns only): the bullets fly, and each one's hit
        /// test (TestShot) and the echo wait for the frame's batch.</summary>
        internal void Step(float dtMs, IReadOnlyList<Target> targets, Target lockTarget, bool defer)
        {
            // Remake: a lock that went away because its ship cloaked (the radar drops it, an NPC stops homing on a cloaked
            // target) shakes off the missiles too, so they don't home again on the next lock or when the cloak ends.
            var previousLock = LastLock;
            bool dropShaken = Homing && previousLock != null && previousLock != lockTarget && previousLock.ShakesMissiles;
            LastLock = lockTarget;
            lastTargets = targets;
            if (!defer) TickEcho(dtMs);
            float limit = FreeLimit;
            // Missiles: 1/6 of the error per 33 ms frame, made frame-rate independent.
            float steerRate = Homing ? 1f - Mathf.Pow(5f / 6f, dtMs / OriginalFrame.Ms) : 0f;
            bool shaken = false;
            for (int i = 0; i < bullets.Length; i++)
            {
                ref var b = ref bullets[i];
                if (b.timer <= limit) continue;
                // A missile with its own target (SetTarget) homes on that one, the others on the gun's lock.
                var homeOn = (object)b.target != null ? b.target : seekNearest ? NearestShip(b.position, targets) : lockTarget;
                float steer = homeOn != null && homeOn.Alive ? steerRate : 0f;
                // Remake: a boost or a cloak shakes off every missile homing on that ship (players only: the local player's
                // ship and, in multiplayer, the other players' copies, NetPlayer); they fly straight on. The original has no
                // evasion.
                if (dropShaken && !b.lockLost && (object)b.target == null && !seekNearest) { b.lockLost = true; shaken = true; }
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
                float moveMs = Mathf.Min(dtMs, b.timer - limit);
                b.timer -= dtMs;
                b.age += moveMs;
                if (Coasts && b.timer <= limit) { Expired?.Invoke(i); continue; }   // Gun::update: a rocket ran out
                if (kind == Kind.ShockBlast) { Ignite(targets); continue; }   // one instant blast at the ship
                var from = b.position;   // the hull test sweeps this frame's path
                // Remake: a beam's bullet is parked at its target's centre (or 30 000 ahead) and barely moves, so the hull
                // test swept a few centimetres inside the hull and never met it (a sphere cast misses what it starts in):
                // beams couldn't hurt anything with a hull (the battlestation's turrets, capital ships, freighters). Its
                // first pass sweeps the whole beam, from where it was fired.
                if (isBeam && fresh) from = b.position - BeamDir * BeamLengthUnits * MetersPerUnit;
                bool fixedBeam = isBeam && hasCustomBeamReach && beamRadius <= 0f;
                if (fixedBeam && !fresh) continue;
                if (kind == Kind.Mine) b.position += b.velocity * moveMs * Mathf.Max(1f - b.age / MineStopMs, 0f);
                else if (!fixedBeam) b.position += b.velocity * moveMs;
                if (kind == Kind.ClusterMissile) Corkscrew(i, ref b, moveMs);
                if (IsBomb && b.timer < 1f) { Ignite(targets); continue; }   // end of life
                // Remake: a homing missile that reaches its goal hits its target there. A salvo's spot on a big hull
                // (CapitalShips.SpreadAim) is a random point in its hit boxes, which can be empty space beside the mesh: the
                // missiles reached it, missed the hull and looped round it.
                if (homing && targets != null && DistanceToSegment(goal, from, b.position) <= HullShotRadius && MayHit(homeOn, targets)
                    && (!IsBomb || ArmedAt(b, goal))
                    && (!HullCollision.Any || !BulletBatch.CastScenery(from, ClosestOnSegment(goal, from, b.position), HullShotRadius, out _, out _)))
                {
                    if (IsBomb) { b.position = goal; Ignite(targets); continue; }
                    b.timer = -1e9f;   // gone
                    if (Strike(i, homeOn, goal)) Struck(i, goal);
                    continue;
                }
                if (targets == null) continue;
                if (defer) BulletBatch.AddShot(this, i, from, fresh);
                else TestShot(i, ref b, targets, from, fresh, dtMs);
            }
            if (shaken) LockShaken?.Invoke(this, dropShaken ? previousLock : lockTarget);
        }

        /// <summary>Bullet 'i''s hit test along this frame's path from 'from' (Step, or BulletBatch in the frame's order).</summary>
        internal void TestShot(int i, ref Bullet b, IReadOnlyList<Target> targets, Vector3 from, bool fresh, float dtMs)
        {
            lastStruck = null;
            if (kind == Kind.Mine) TestMine(i, ref b, targets, Mathf.Max(0f, dtMs + Mathf.Min(0f, b.timer - FreeLimit)));
            else TestHits(i, ref b, targets, from);
            if (isBeam && fresh && b.timer > FreeLimit && (object)beamAim != null) AimedBeamHit(i, ref b, targets, from);
            if (isBeam && fresh && beamRadius > 0f) WideBeamHit(i, from, targets);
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

        // ---- Hit tests ----

        IReadOnlyList<Target> rockCheckList;
        int rockCheckFrame = -1;
        bool rockCheck;

        // The alive asteroids' hit spheres as of this frame (FirstAsteroid): every NPC shot in flight asks, and walking
        // all the orbit's targets and reading each rock's transform for each shot was most of a fleet battle's gun time.
        internal struct Rock { public Target target; public Vector3 centre; public float radius; }
        static readonly List<Rock> rocks = new List<Rock>();
        static int rocksFrame = -1;

        /// <summary>Lists this long are searched through TargetGrid (in Play mode: it files Target.All, which only an enabled
        /// target joins); shorter ones are quicker to walk.</summary>
        const int GridFrom = 24;
        readonly List<Target> nearShot = new List<Target>();

        /// <summary>Metres: a shot's thickness for the hull test (HullCollision.Cast), so a shot grazing an edge hits it (the
        /// original's cube around a ship was +-1000 units, 50 m, whatever its shape).</summary>
        internal const float HullShotRadius = 3f;
        IReadOnlyList<Target> castTargets;
        System.Func<Target, bool> mayHitFn, mayHitBigFn, aimedOnlyFn;

        // ---- Mines, guided bombs and blasts ----

        /// <summary>Attr 15 = 1 (the Liberator): a remote-steered bomb.</summary>
        public bool Guided { get; set; }

        Action<Vector3> echoDue;

        // ---- Render scale ----
        /// <summary>Render scale: projectiles shrink linearly over their last 1000 ms (ObjectGun); rockets, missiles, bombs
        /// and mines keep their size (the original's scale goes negative while coasting).</summary>
        public float VisualScale(int i) => Coasts || missiles || IsBomb || kind == Kind.Mine || isBeam ? 1f : Mathf.Clamp01(bullets[i].timer / 1000f);
    }
}
