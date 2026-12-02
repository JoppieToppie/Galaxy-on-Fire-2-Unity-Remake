// CustomShipData.cs
// The mods' ship data tables: CustomShipData and its fx, wrecks, traffic, loot and materials (moved out of Database.cs, which loads them).

using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using GoF2Remake.Flight;

namespace GoF2Remake.Data
{
    [System.Serializable] public class CustomShipData : ShipData
    {
        public int race = -1;              // 0 Terran, 1 Vossk, 2 Nivelian, 3 Midorian, 8 pirate, 9 void (Shop.ShipRace)
        public int priceDefault;           // the Default Economy's price (0 = the same as 'price')
        public int hangarHeight = 250;     // StationTables.ShipY: pivot height above the hangar floor, game units
        public string assembly;            // set by ModContent: "ship_NNN_mod" (Database.ShipAssembly finds it by number)
        public List<WeaponMount> mounts;   // like weapons_hd.json: slotType 0 primary, 1 secondary, 2 turret, 3 exhaust, 4 manoeuvring jet, 8 external-docking hardpoint
        public string model;               // the glTF / GLB file in the mod, or "gof2:<model>" (Modding.GameModels)
        public string icon;                // the shop icon (PNG, 180 x 88 like the originals); none = the Phantom's
        /// <summary>Remake (Modding.GameModels): with a "gof2:" model, the original ship that model belongs to (its hangar
        /// height and icon when the entry gives none), else -1; hangarHeight -1 = take that ship's.</summary>
        [System.NonSerialized] public int gameModelShip = -1;
        public float modelLength = 1000f;  // nose to tail in game units (0.05 m each) after scaling
        public float modelYaw;             // degrees about Unity y, when the model's nose doesn't face +Z
        public float modelPitch, modelRoll; // degrees about Unity x / z, for a model lying on its side or nose up in its file
        public float[] modelOffset;        // game units (x, y, z in the ship's frame like the mounts): the sized model moved off the pivot
        public float engineGlowRadius = 24f;   // game units, the glow disc at each exhaust mount
        public float[] engineGlowColor;    // RGB 0..1: every exhaust's flame colour (a mount's glowColor wins); none = the original glow
        public List<CustomShipMaterial> materials;   // replace the model's materials on the renderers / submeshes they name
        public ShipAnimations animations;  // Remake: the model's clips by what the ship does (Modding.ModShipAnimator); null = its first clip loops
        // Remake: keep the model's skinned meshes skinned, so clips that bend it (a creature's tentacles: Chorus's Guilt) play;
        // otherwise they are baked to their rest pose (ModShipBuilder.FlattenSkinned). Measuring and collision read the bind pose.
        public bool skinned;
        public CustomThrottleGlow throttleGlow;   // a glow on part of the hull that follows the throttle (no mask = none)
        public List<CustomThrottleGlow> extraGlows;   // more of them (each its own mask, colour, levels and trail)
        public CustomEngineFx engineFx;    // remake mods: Galaxy on Fire 3's engine effect at every exhaust (Modding.EngineFx); null = none
        public List<CustomAddPart> addParts;   // remake mods: the original's additive layers (lights, engine glows) beside the hull
        public CustomLoungeSeller lounge;  // a lounge visitor who sells it (AgentGenerator.AddCustomShipSellers); null = none
        public CustomDealer dealer;        // remake mods: ship dealers may stock it (Modding.ModUnlocks.AddDealerShips); null = never
        public bool kaamoDealer;           // remake mods (a modder's request, 2026-11-20): Umnar Zoboon at the Kaamo Club may offer it (KaamoClub.DealerCandidates)
        public CustomTraffic traffic;      // remake mods: how NPC fighters fly it (Modding.ModTraffic); null = its race's, weight 1
        public string kit, kitType;        // remake mods: a customizable ship (Modding.ModShipKits): its kit ("mod_id:kit_id") and type
        [System.NonSerialized] public string defaultBuild;   // its "build" as build text (ModShipKits.Build)
        // Remake mods: a capital ship's subsystems (ships.json "subsystems", World.CapitalSubsystems; resolved into
        // Database.ShipSubsystems): while any part with "shields" stands the hull takes 'shieldedDamage' of every hit (0 =
        // none) and its renderers with a material named like 'shieldMaterial' show (its energy fields), hidden once they fall.
        public string shieldMaterial;
        public float shieldedDamage;
        // Remake mods (2026-11-11, Chorus's warship barriers): the shield fields (shieldMaterial) block the way while they show.
        public bool shieldBlocks;
        // Remake mods (2026-11-11, Chorus's warships): the share of a direct hit on the hull it takes (after the shields); 0 = it is
        // hurt only through its weak spots (their passed-on hits and bonuses), Chorus's DefaultDamageMultiplier 0.
        public float hullDamage = 1f;
        public float hullFactor = 1f;     // remake mods: a mod capital ship's hull x this (Modding.ModCapitalShips.Spawn)
        /// <summary>Remake mods (Chorus's player capital ship): the player's hull mends by this many points a second
        /// (PlayerHealth, Hitpoints.RegenerateHull); 0 = only a repair bot's.</summary>
        public float hullRegen;
        /// <summary>"es2": EVERSPACE 2's engine effects (Modding.Es2EngineVfx: the glow, trails and lights at the exhaust and
        /// booster mounts) without flame materials of its own and without the glow discs (a capital ship's sockets).</summary>
        public string engineStyle;
        /// <summary>Which of EVERSPACE 2's engine effects an "es2" ship (or one with flames) shows (ships.json "es2Engine";
        /// null = all; Modding.Es2EngineVfx).</summary>
        public CustomEs2Engine es2Engine;
        /// <summary>A mod capital ship that jumps away when its hull is depleted instead of being destroyed (World.CapitalRetreat:
        /// EVERSPACE 2's Dreadnought), so an encounter with it can come again.</summary>
        public bool retreat;
        /// <summary>Remake mods: the loot container this ship leaves when it dies or is robbed (Modding.ModCrates): a glTF / GLB
        /// file in the mod, drawn in place of its race's container, as big as that container unless 'crateSize' (its largest
        /// extent, game units) says otherwise; none = the race's.</summary>
        public string crate;
        public float crateSize;
        /// <summary>Remake mods (2026-11-11, Chorus's wrecks): what the ship breaks into where it explodes (World.WreckBreakup);
        /// null = it explodes and is gone.</summary>
        public CustomWreck wreck;
        /// <summary>Remake mods (2026-11-11, Chorus's BP_Effect_Auxiliary_Shield_PlayerCapitalShip): the Shield Overcharge's look
        /// on this ship (Flight.ShieldShell): a shell model in the ship model's own frame, painted with the ship's materials (a
        /// "shield" block); null = the emergency system's bubble.</summary>
        public CustomOvercharge overcharge;
        /// <summary>Remake mods (2026-11-11, Chorus's explosions): a JSON file in the mod with the ship's own death effects
        /// (CustomFxFile, World.ModDeathFx) instead of the game's explosion; null = the game's.</summary>
        public string deathFx;
        /// <summary>Remake mods (2026-11-19, Chorus's Forsaken): the look of Chorus flight's drift on this ship, the player's
        /// (CustomDriftFx, World.ModDriftFx): effects on nodes of its model, switched on as the drift starts and off as it
        /// ends; null = none.</summary>
        public CustomDriftFx driftFx;
        /// <summary>Remake mods (2026-11-11, Chorus's warships): a capital ship's reactor going critical when its hull runs out
        /// (CustomDeathThroes, NpcShipDamage); null = it burns and explodes as the game's do.</summary>
        public CustomDeathThroes deathThroes;
        /// <summary>Remake mods: its NPCs materialize where they arrive in flight (World.HullWarpIn); null = they just appear.</summary>
        public CustomWarpIn warpIn;
        /// <summary>Remake mods (after Galaxy on Fire 3's wingmen): the device a hired wingman flying this hull uses: "repair",
        /// "ammo" or "charged" (Flight.WingmanDevice); none = none, like the game's wingmen.</summary>
        public string wingmanDevice;
    }

    /// <summary>Remake mods (ships.json "deathThroes", 2026-11-11, after Chorus's BP_NPC_Warship_Base: StartDeathThroes, its
    /// countdown and its blast): when the hull runs out, "{name}'s reactor is going critical" and 'seconds' of blasts over the
    /// hull ('blasts' of them, the ship's "dying" death effect where it has one), then the explosion hurts everything within
    /// 'radius' game units: 'damage' x a ship's maximum hull (shields first) at its middle, falling off to nothing at the
    /// edge; the player's camera shakes within twice that.</summary>
    /// <summary>Remake mods (2026-11-11, Chorus's Omen tissue warping in): an NPC ship of this type arriving in flight
    /// materializes over 'seconds', its hull cut away by noise that shrinks to nothing, the cut's 'edge' (a share of the noise)
    /// glowing in 'color' (HDR; World.HullWarpIn, the hull shader's wreck cut run backward).</summary>
    [System.Serializable] public class CustomWarpIn
    {
        public float seconds = 2f, edge = 0.02f;
        public float[] color;
    }

    [System.Serializable] public class CustomDeathThroes
    {
        public float seconds = 10f, radius = 16000f, damage = 1f;
        public int blasts = 12;
    }

    /// <summary>Remake mods (ships.json "deathFx", 2026-11-11, after Chorus's Cascade explosions): the ship's death effects,
    /// a JSON file in the mod: 'main' at the explosion, 'dying' 'dyingCount' times over its tumble (at points on the hull),
    /// in place of the game's explosion (its sound stays).</summary>
    [System.Serializable] public class CustomFxFile
    {
        public CustomFx main, dying;
        public int[] dyingCount;
    }

    /// <summary>One effect: its emitters, each a particle system, together.</summary>
    [System.Serializable] public class CustomFx
    {
        public CustomFxEmitter[] emitters;
    }

    /// <summary>Remake mods (ships.json "driftFx", 2026-11-19, after Chorus's Forsaken: BP_Player_Ship_Phoenix's "FX Drift
    /// Started" activates its four Cascade systems on the skeleton's SCK_VFX_Drift sockets, "FX Drift Recovery Started"
    /// deactivates them): the drift's look on the player's ship (World.ModDriftFx). Each part sits on a node of the ship's
    /// model, by name ('node'; none = the ship itself), in that node's frame: 'fx' its particle emitters (a "loop" one keeps
    /// emitting until the drift ends, then its particles live out), 'fields' its energy-field shells.</summary>
    [System.Serializable] public class CustomDriftFx
    {
        public CustomDriftPart[] parts;
    }

    [System.Serializable] public class CustomDriftPart
    {
        public string node;
        public CustomFx fx;
        public CustomDriftField[] fields;
    }

    /// <summary>One energy-field shell of the drift (Chorus's M_Drift_MagnetField on a mesh particle of SM_Drift_HalfSphere,
    /// emitted again every 0.2 s for as long as the drift lasts: a shell that stays): 'mesh' a JSON file in the mod
    /// (CustomFxMesh, made in its part's frame, game units), drawn on GoF2/ChorusDriftField with 'band' (T_ShockWave_Rect_G),
    /// 'mask' (T_VFX_Masks_Ellipse), 'distort' (T_Noise_Fractal_07), 'line' (T_Line_01) and 'background' (T_Noise_Tiled03),
    /// PNGs in the mod; 'color' the particle's colour (HDR), 'exposure' Chorus's brightness to the remake's. The other values
    /// are the material's parameters (Chorus's defaults): 'offset' Upositon, 'pan' Panning V, 'tiling' [Tiling U, Tiling V],
    /// 'core' [pow_core, mul_core], 'coreLine' [Panning_V_CoreLine, Tiling U_CoreLine, Tiling_V_CoreLine, mul_CoreLine],
    /// 'distortRing' Distort_Ring, 'tilingBg' [Tiling U_BG, Tiling V_BG], 'bg' [pow_BG, Mul_BG], 'textures' [Textures Exp,
    /// Textures Mult], 'fresnel' Fresnel_pow.</summary>
    [System.Serializable] public class CustomDriftField
    {
        public string mesh, band, mask, distort, line, background;
        public float[] color;
        public float exposure = 1f;
        public float offset = 0.5f, pan = 0.2f, distortRing = 0.06f, fresnel = 1.6f;
        public float[] tiling = { 1f, 0.12f }, core = { 1f, 5f }, coreLine = { 2f, 1f, 1f, 12f }, tilingBg = { 1.5f, 0.45f },
            bg = { 1.5f, 2f }, textures = { 1f, 4f };
    }

    /// <summary>A small mesh as JSON (a drift field's shell): 'positions' and 'normals' [x, y, z, ...] in game units (Unity's
    /// axes: x right, y up, z forward), 'uvs' [u, v, ...] (Unreal's: v down), 'triangles' three indices each.</summary>
    [System.Serializable] public class CustomFxMesh
    {
        public float[] positions, normals, uvs;
        public int[] triangles;
    }

    /// <summary>Remake mods (items.json fx "rite", 2026-11-13, after Chorus's Rites' particle systems and FMOD events): a Rite's
    /// looks, a JSON file in the mod (Flight.RiteLook, PlayerDevices): 'start' at the ship as it fires (its sound the fx's
    /// "shot"), 'vanish' where the Hunt leaves, 'appear' where it lands, 'hit' on each ship the Storm or the Star strikes
    /// (following it), 'loop' on the ship while the Star runs (its sound looping), 'end' where the Star ends; the upgrades':
    /// 'fury' on the ship while the Hunt's B lasts (its sound looping), 'absorb' as the Storm's B fills the shield, 'heal' as
    /// the Star's B repairs the hull; each with its sound (a file or several, one at random). Every part may be left out.</summary>
    [System.Serializable] public class CustomRiteFx
    {
        public CustomFx start, vanish, appear, hit, loop, end, fury, absorb, heal;
        public string[] vanishSound, appearSound, hitSound, loopSound, endSound, furySound, absorbSound, healSound;
    }

    /// <summary>A particle emitter (after a Cascade emitter's level 0): sizes and speeds in game units, times in seconds.
    /// 'image' a PNG in the mod (white on black, added; 'sheet' [columns, rows] of frames, 'frames' the frame over the
    /// particle's life as samples 0..1 of the sheet, else 'randomFrame' one at random), 'bursts' [time, count, ...], 'rate'
    /// a second over 'duration'; 'life' / 'size' / 'speed' (outward, or along the effect's forward with 'forward') / 'spin'
    /// (deg a second) [min, max]; 'sphere' the radius they start in; 'drag' as Unreal's (velocity lost a second x it);
    /// 'inherit' of the ship's motion; 'color' its brightest colour (HDR), 'colorOverLife' [r, g, b, ...] and
    /// 'alphaOverLife' samples 0..1 times it, 'sizeOverLife' samples times 'size'; 'stretch' > 0: drawn along its
    /// flight, that long for its width. Remake (2026-11-11): 'blend' "alpha" draws the image over what is behind instead of
    /// adding it (smoke, debris; its colour then a plain tint, 0..1); 'light' &gt; 0 makes it a light, no particles: a point
    /// light of that range (game units) and 'lightIntensity', the colour, colour / alpha / size over its life
    /// (World.FxFlash), from the first burst.</summary>
    [System.Serializable] public class CustomFxEmitter
    {
        public string image, blend;
        public float light, lightIntensity = 1f;
        /// <summary>Remake (2026-11-11, Chorus's SpawnPerUnit trails and VectorFieldLocal turbulence): 'trail' puffs left along each
        /// particle's flight (a particle without an 'image' is only the trail's source); 'noise' [strength game units a second,
        /// cell size game units] a turbulence on the particles.</summary>
        public CustomFxTrail trail;
        public float[] noise;
        /// <summary>Remake (2026-11-19, the drift's Cascade emitters): 'loop' emits again every 'duration' (its bursts) for as
        /// long as the effect runs (Cascade's EmitterLoops 0; a drift part's until the drift ends, World.ModDriftFx; a light's
        /// flash repeats); 'local' its particles move with the effect (bUseLocalSpace); 'at' [x, y, z] where they start, game
        /// units in the effect's frame (Unity's axes; Cascade's Location module).</summary>
        public bool loop, local;
        public float[] at;
        public int[] sheet;
        public float[] frames;
        public bool randomFrame, forward, randomRotation;
        public float[] bursts;
        public float rate, duration = 1f, sphere, drag, inherit = 1f, stretch;
        public float[] life, size, speed, spin, color, colorOverLife, alphaOverLife, sizeOverLife;
    }

    /// <summary>A death effect emitter's trail: puffs of 'image' (a 'sheet' with 'frames', or 'randomFrame') every 'every' game
    /// units along its particle's flight, each living 'life' [min, max] s, 'size' [min, max] game units, 'sizeOverLife',
    /// 'color' (HDR), 'colorOverLife', 'alphaOverLife', added (or "blend": "alpha").</summary>
    [System.Serializable] public class CustomFxTrail
    {
        public string image, blend;
        public int[] sheet;
        public float[] frames, life, size, sizeOverLife, color, colorOverLife, alphaOverLife;
        public bool randomFrame, randomRotation;
        public float every = 100f;
    }

    /// <summary>A ship's Shield Overcharge look (CustomShipData.overcharge; Chorus's P_Buff_Auxiliary_Shield_PlayerCapitalShip,
    /// one mesh particle): 'model' (a glTF / GLB in the mod, made in the ship model's frame and units, its materials from the
    /// ship's "materials": a "shield" block) shown 'delay' seconds after the overcharge starts for 'seconds', its tint 'color'
    /// (RGB, HDR) x 'colorOverLife' (brightness samples over its life, evenly spaced; none: 1) with 'alpha' x 'alphaOverLife'
    /// (likewise).</summary>
    /// <summary>Remake mods (Discord suggestion 2026-10-28): a ship's or shield item's shield look (ships.json / items.json
    /// "shieldLook", read from the JSON by Modding.ModShieldLook for new ships and overrides alike; Flight.ShieldLook): a bubble fitted
    /// round the ship's model x 'size', in 'color' (RGB, HDR above 1) at 'opacity' while the shield is full, turning to
    /// 'emptyColor' as it drains (none: 'color'), with 'texture' (a PNG in the mod: its brightness masks the bubble, its
    /// colour tints it) tiled 'tiling' times round it and moving 'scroll' (tiles a second, u and v); 'rim' the edge glow's
    /// sharpness (0: even all over). Each hit flares the whole bubble to 'flare' in 'flareColor' (none: its colour), fading
    /// over 'flareMs'; the shield running out flares it in 'breakColor' (none: the flare's) and it pops out over 'breakMs'
    /// with the mod sound 'breakSound'; the shield coming back fades it in over 'restoreMs' with 'restoreSound'. On only
    /// with a "color" or a "texture" (JsonUtility fills an absent block with its defaults).</summary>
    [System.Serializable] public class CustomShieldLook
    {
        public string texture, breakSound, restoreSound;
        /// <summary>"bubble" (the default: an ellipsoid round the ship) or "hull" (a Discord request, 2026-12-01: a shell
        /// the hull's own shape, its meshes pushed out along their normals by 'size' x 3 % of the ship's longest side).</summary>
        public string shape;
        public float[] color, emptyColor, flareColor, breakColor, scroll;
        public float size = 1f, opacity = 0.15f, rim = 2f, tiling = 4f, flare = 1f, flareMs = 400f, breakMs = 500f, restoreMs = 600f;
        public bool On => !string.IsNullOrEmpty(texture) || color != null && color.Length >= 3;
        public bool Hull => string.Equals(shape, "hull", System.StringComparison.OrdinalIgnoreCase);
    }

    [System.Serializable] public class CustomOvercharge
    {
        public string model;
        public float seconds = 4.8f, delay = 0.5f, alpha = 1f;
        public float[] color, colorOverLife, alphaOverLife;
    }

    /// <summary>Remake mods (ships.json "wreck", 2026-11-11, after Chorus's ExplosionPhysics wrecks): 'model' a glTF / GLB in the
    /// mod made in the ship model's own frame and units (it is placed exactly where the hull was), each node with a mesh one
    /// piece, painted with the ship's "materials"; the pieces fly apart from the wreck's middle at 'speed' (x a tenth of the
    /// ship's length a second) with the ship's own motion, turn at 'spin' (x 20-90 deg a second), slow down, burn and are
    /// gone after 'seconds' (shrinking away over the last quarter).</summary>
    [System.Serializable] public class CustomWreck
    {
        public string model;
        public float seconds = 6f, speed = 1f, spin = 1f;
        /// <summary>Remake (2026-11-11, Chorus's MF_WreckBurn / Dissolve): the pieces' glowing burn at first (0 none, 1
        /// Chorus's Burn_Amount), cooling over the first half; 'burnColor' its HDR colour (none: Chorus's 1500 K); 'dissolve'
        /// false: the pieces shrink away instead of disintegrating.</summary>
        public float burn = 1f;
        public float[] burnColor;
        public bool dissolve = true;
        /// <summary>Remake (2026-11-11, MF_WreckBurn's compiled base pass): Chorus's own burn: 'burnMap' (PNG, R the noise,
        /// over UV0 x 'burnTiling', + 'burnOffset'), sharpened by 'burnFalloff', glowing as a blackbody at 'burnTemperature'
        /// (K) x the burn; 'burnVertexRed' the vertex colour's red keeps parts from burning; 'burnUv1' the map over UV1 (the
        /// model's second UV set). None: the value-noise burn.</summary>
        public string burnMap;
        public float burnTiling = 1f, burnOffset, burnFalloff = 3f, burnTemperature = 1500f;
        public bool burnVertexRed, burnUv1;
    }

    /// <summary>Remake mods: EVERSPACE 2's per-ship switches of its engine effects (a ship blueprint's SpawnEngineGlow /
    /// SpawnEngineTrails; EVERSPACE 2's warships and freighters have them off, and EngineVFXEnabled false turns both off):
    /// 'glow' the camera-facing glow at each socket (an NPC's), 'trails' its trail (an NPC's) and the player's veils.</summary>
    [System.Serializable] public class CustomEs2Engine
    {
        public bool glow = true;
        public bool trails = true;
        public bool contrails = true;   // EVERSPACE 2's ContrailsEnabled: the wing-tip contrails while boosting (Modding.Es2Contrails)
    }

    /// <summary>Remake mods: one subsystem of a capital ship (ships.json "subsystems"; World.CapitalSubsystems): a target of
    /// its own on the hull that dies with it. 'kind' "turret" (a turret object of turret item 'item'), "object" (a fixed object
    /// of 'model': "gof2:<assembly>" or a ship, a number or a mod's "mod:id", whose model it shows) or "hangar" (an object
    /// that launches 'ships' (numbers or "mod:id", resolved when they launch) while its capital ship fights the player). 'position' game units in the ship's frame like a mount's
    /// position_engine, 'up' the way it faces (turretUp's axes). 'shields': the hull is shielded while it stands; 'weakspot'
    /// &gt; 0: hits on it also go to the hull x that, and its death takes 'bonus' of the hull's maximum; 'stage' &gt; 0: it can't
    /// be harmed while a part of a lower stage stands. 'hull' its hit points (-1: by kind).</summary>
    public class CapitalSubsystem
    {
        public string kind = "object", name, model;
        public Vector3 position, up = Vector3.up;
        public Vector3 forward;   // remake (2026-11-11, Chorus's warship devices): a part's facing with 'up' (game axes); zero = by 'up' alone
        public int item = -1, hull = -1, stage;
        public bool shields;
        public float thrustWeight = 1f;
        public float weakspot, bonus, scale = 1f, radius = -1f;
        public float shield;   // remake (2026-11-11, Chorus's shielded turret mounts): shield points = its hull x this, taken first, not recharged
        public List<string> ships = new List<string>();
        public float everyMs = 25000f;
        public int perWave = 2, maxAlive = 6, total = -1;
    }

    /// <summary>Remake mods: one of the original's additive layers a ship model brings beside its hull (ships.json "addParts";
    /// Modding.ModShipBuilder), in the hull model's own frame (the original's parts share its origin), drawn like the game's
    /// ships draw theirs: 'role' "lights" (the *_lights_add: always shown, the race's glow material 3460x), "engineGlow" (the
    /// player's *_engine_glow_add: with the engines, in place of the generated glow discs, mat_34813) or "engine" (the NPCs'
    /// *_engine_add: the NPC variant, the race's glow material). 'texture' (a PNG / .aei in the mod) replaces the material's
    /// texture; none = the game's (which skins of that texture still replace).</summary>
    [System.Serializable] public class CustomAddPart
    {
        public string model;
        public string role;
        public string texture;

        public const string Lights = "lights", EngineGlow = "engineGlow", Engine = "engine";
        public static readonly string[] Roles = { Lights, EngineGlow, Engine };
        /// <summary>The game's name ending for the role's part ("_lights_add" ...), which the hull-only code skips.</summary>
        public static string Suffix(string role) => role == EngineGlow ? "_engine_glow_add" : role == Engine ? "_engine_add" : "_lights_add";
    }

    /// <summary>Remake mods: how often NPC fighters fly a mod ship (Modding.ModTraffic, the "Mod ships in traffic" option):
    /// 'weight' against the race's other mod ships (0 = never), 'races' the races whose fighters fly it (none = its own),
    /// 'randomBuild' whether a kit ship's NPCs fly random builds of it.</summary>
    [System.Serializable] public class CustomTraffic
    {
        public float weight = 1f;
        public int[] races;
        /// <summary>A customizable (kit) ship: each NPC flies a random build of it (parts, tier, colours, skin); false = the
        /// ship's default build.</summary>
        public bool randomBuild = true;
        /// <summary>A boss hull: the pirate bosses (TrafficPlan's pirate events) fly it now and then (ModTraffic.PickBoss), and
        /// it never flies as an ordinary fighter. Up to ModTraffic.MaxBossLength long.</summary>
        public bool boss;
        /// <summary>A capital ship (Modding.ModCapitalShips): "battleship" = a parked warship in the orbits' capital ship special
        /// (instead of the Terran battleship / the Vossk battleship, and in Nivelian / Midorian systems, which have none),
        /// "freighter" = it cruises among the orbits' freighters. Either way it never flies as a fighter. Empty = a fighter.</summary>
        public string capital;
        /// <summary>Remake (2026-11-03): its role in a fight (Flight.NpcRoles, EVERSPACE 2's drone types): "sniper", "detonator",
        /// "webber", "shieldCharger", "armorLink", "antiMissile", "jumpSuppressor", "lootDrone" (never a fighter: the loot drone encounter's,
        /// Modding.ModTraffic.PickLootDrone); empty = an ordinary fighter.</summary>
        public string role;
        /// <summary>Remake: "gof3" = Galaxy on Fire 3's fight, "es2" = EVERSPACE 2's fight, "smep" = the native SMEP fighter
        /// mode (ES2 aiming / flight plus SMEP range, strafing and fire rules), all while Options > Gameplay "NPC dogfighting"
        /// is "Mod hulls' own" (the default); else GoF2's. SMEP needs "mobileAi": true below to run on mobile platforms.</summary>
        public string ai;
        /// <summary>Remake: with "ai": "smep", explicitly allow SMEP on mobile builds; off by default. A pilot on a phone or tablet is never fought SMEP's way (SmepAiRules.EnabledForTarget).</summary>
        public bool mobileAi;
        /// <summary>Remake (2026-11-06): with "ai": "gof3", its evasive roll's base chance (GoF3's evadeChanceBase: scouts and T1-T2
        /// hulls 0, T3+ fighters 0.33, T3+ gunships 1, bosses 0.1), capped by the difficulty (Flight.Gof3Dogfight.EvadeChance);
        /// below 0 (unset) = a fighter's 0.33.</summary>
        public float evade = -1f;
        /// <summary>Remake (2026-11-05, GoF3's kamikazes): the devices its NPCs use when hostile to the player, as a Most
        /// Wanted criminal's (wanted.json "devices", Modding.ModWanted.ReadDevices); read apart from JsonUtility, null = none.</summary>
        [System.NonSerialized] public System.Collections.Generic.List<Flight.NpcDeviceSpec> devices;
        /// <summary>Remake (2026-11-04): what its NPCs drop besides their cargo (EVERSPACE 2's loot_npcs.csv): each entry by its
        /// chance, at most lootDrops of them (0 = any number); a Void ship's too, which carries no cargo. Null = none.</summary>
        public CustomLoot[] loot;
        public int lootDrops;
        /// <summary>Remake (2026-11-05, GoF3's NPC loadouts): a second weapon its NPCs may carry, the first entry carried
        /// (CustomSecondary.Carried) at its spawn (World.NpcShip); null = none, as the game's NPCs.</summary>
        public CustomSecondary[] secondaries;
        /// <summary>Remake (2026-11-11, Chorus's NPC weapons, BP_NPC_Weapon_*): the gun its NPCs fire instead of the game's NPC
        /// gun, the first entry carried (World.NpcShip.SetOwnPrimary); null = the game's. A Most Wanted criminal's weapon wins.</summary>
        public CustomPrimary[] primaries;
    }

    /// <summary>A ships.json "traffic.primaries" entry: as a secondary ('item' its look, carried by rank and share), its
    /// 'factor' the damage a second against the game's NPC gun at the same level (1 = as much), fired every 'reloadMs'
    /// (0 = the game's NPC interval: each shot then carries more or less to keep the factor).</summary>
    [System.Serializable] public class CustomPrimary : CustomSecondary
    {
        public float reloadMs;
    }

    /// <summary>A ships.json "traffic.secondaries" entry: 'item' (a reference, "31" or "mod:id"), carried while the player's
    /// rank is within minRank..maxRank (0 = no bound) by 'share' % of the hull's NPCs, its damage x 'factor'.</summary>
    [System.Serializable] public class CustomSecondary
    {
        public string item;
        public int minRank, maxRank;
        public float share = 100f, factor = 1f;

        public bool Carried(int rank, float roll01) =>
            (minRank <= 0 || rank >= minRank) && (maxRank <= 0 || rank <= maxRank) && roll01 * 100f < share;
    }

    /// <summary>A ships.json "traffic.loot" entry: 'item' (a reference, "155" or "mod:id"), its chance 0..1, min..max of it.</summary>
    [System.Serializable] public class CustomLoot
    {
        public string item;
        public float chance = 1f;
        public int min = 1, max = 1;
    }

    /// <summary>Remake mods: a mod ship in the ordinary ship dealers' lists (Shop.GenerateShips): each time a station's dealer
    /// list is made, 'chance' % (0.1 steps; 100 = always) at stations of 'systemRace' systems (-1 = any) with a tech level
    /// of at least 'minTechLevel'.</summary>
    [System.Serializable] public class CustomDealer
    {
        public float chance = 2f;
        public int systemRace = -1;
        public int minTechLevel;
    }

    /// <summary>When a lounge may have a visitor selling a custom ship (AgentOffer.SellShip): each time a station's bar is
    /// generated (Generator::createAgents: a station not among the last 3 visited), 'chance' % in systems of 'systemRace'
    /// (-1 = any), from campaign step 'minCampaign' (free play: from rank 'minRank'), unless the player flies or stores it.</summary>
    [System.Serializable] public class CustomLoungeSeller
    {
        public int systemRace = -1;
        public int minCampaign;
        public int minRank;
        public int chance = 10;
    }

    /// <summary>A URP Lit material for the renderers whose name contains 'mesh' (empty = any) and, when 'submesh' >= 0,
    /// only for that submesh (one mesh with several materials); paths inside the mod. 'color' (RGB) tints the
    /// diffuse (or is the colour without one); 'metallic' >= 0 sets the metalness without a mask. 'emission' is an
    /// emission map and / or 'emissionColor' (RGB) its colour, x emissionIntensity (> 1 blooms); 'alphaClip' > 0 cuts the
    /// diffuse's alpha below it (decals). 'detailAlbedo' (linear, 0.5 = neutral) / 'detailNormal' are URP's detail maps,
    /// tiled 'detailTiling' times over the UVs (e.g. brushed metal).</summary>
    [System.Serializable] public class CustomShipMaterial
    {
        public string mesh, diffuse, normal, metallicSmoothness, emission, detailAlbedo, detailNormal;
        public string material;   // remake mods: only where the model's own material's name contains this (empty = any)
        public int submesh = -1;
        public float[] color, emissionColor;
        public float smoothness = 1f, metallic = -1f, emissionIntensity = 1f, alphaClip, normalScale = 1f;
        public float detailTiling = 1f, detailNormalScale = 1f;
        public float tiling = 1f;  // remake mods: the main textures repeat this many times over the UVs (EVERSPACE 2's plating 'Tiling')
        public float opacity;   // 0 / 1 = opaque; below 1 a see-through surface (glass: premultiplied, so reflections stay bright)
        // remake mods: the specular workflow (URP's specular setup) in place of metallic: 'specularGlossiness' a map of the
        // specular colour (RGB, sRGB) and smoothness (A, x 'smoothness'), or 'specularColor' (RGB) without one. Galaxy on
        // Fire 3's hulls light this way (a coloured specular over the diffuse, not a metal).
        public string specularGlossiness;
        public float[] specularColor;
        // With a specular map or colour, GoF3's own terms (GoF2/Hull's GoF3ShipShader, Modding/README.md "materials"): how much
        // the surroundings reflect (GoF3's Environment_Amount, default 1) and its rim light (default 1), GoF3's
        // Specular_Multiplier on the highlight (default 1) and 'multiplierInMap' when the map already carries it.
        public float environment = 1f, rim = 1f, highlightMultiplier = 1f;
        public bool multiplierInMap;
        // With a specular map: GoF3's own environment cube for it to reflect, a 6:1 strip of its faces in the mod (GoF3's generic
        // cube: four blurs in R G B A, the gloss choosing; ModMaterials.GoF3Environment); without one the place's surroundings.
        public string environmentCube;
        // With "additive" (a glow layer): GoF3's effect terms (ModGlbImages.Glow): 'angleFade' [min, max] (|N.E| faded in between),
        // 'pulse' [frequency, min, max, threshold, step 0/1, smooth 0/1, vertexOffset 0/1], 'billboard' (TEXCOORD_1 / UV1 the
        // corners' view-space offsets: sprites that face the camera).
        public float[] angleFade, pulse;
        public bool billboard;
        // Remake mods (a modder's request, 2026-11-02: a reworked Phantom on the Phantom's own textures looked unlike it): lit
        // like the game's own hulls (GoF2/Hull's game variant, a copy of a game ship's material) instead of the PBR templates.
        public bool gameShading;
        public bool doubleSided;   // both faces drawn (models with one-sided panels the camera can see from behind)
        public bool engine;        // its emission shows only while the engines run (dark on a ship parked in a hangar)
        // With "engine": its share of the glow at throttle 0 (0..1); 1 = steady like the game's own engine glow, lit
        // whenever the engines run (dark on a parked ship, full through the take-off and all flight).
        public float engineIdle;
        public bool boost;         // its emission shows only while boosting (a boost vent; dark otherwise)
        public bool livery;        // a kit's liveries are projected onto it (EVERSPACE 2's hull and tech details; ModShips.ApplyLivery)
        public string decal;       // "insignia" / "type": a kit decal's mask goes on it (the parts' decal faces; ModShips.ApplyDecals)
        // A hologram projector (GoF2/ModHologram): additive rings whose emission pattern turns and which bob; UV1 x a ring's
        // spin (-1..1), y its share of the hover; emissionColor x emissionIntensity and emission (the pattern) as usual.
        public bool hologram;
        // A nozzle shimmer (GoF2/ModNozzleShimmer): an additive layer over the nozzle's glowing faces, the glow pattern
        // (emission) times flameNoise scrolling along it; with "engine" it follows the engines like the glow.
        public bool shimmer;
        // An additive glow layer (GoF2/ModGlow): its emission (or diffuse) texture x emissionColor x emissionIntensity x the
        // mesh's vertex colours (not with ignoreVertexColors), added to what is behind it, scrolling by scroll [u, v] a second
        // (Galaxy on Fire 3's gate glows and electricity).
        public bool additive;
        public float[] scroll;
        public bool ignoreVertexColors;
        // Battle damage embers: a mask (PNG) set as this material's emission when it has none, glowing ember-orange with the
        // ship's hull damage (DamageEmbers: from a third of the hull lost, flickering).
        public string damageEmission;
        // Battle damage charring: a detail colour (PNG, its alpha the burn mask) and normal map blended in with the hull
        // damage (URP Lit's detail layer, DamageEmbers raising its strength); dark, matte-looking burn patches under the embers.
        public string damageDetail, damageNormal;
        // EVERSPACE 2's structure layers (GoF2/Hull's Es2StructureLayers, after M_Structures_Parent): with "wear" or "grunge" the
        // vertex alpha is the occlusion and the wear mask. 'wear' (PNG, linear: R colour, G roughness, B metalness, A height)
        // worn in where the vertex alpha is low, 'wearNoise' (R) breaking up its edge, 'wearNormal' its normal map; 'grunge' (R)
        // darkening by grungeAmount and roughening; 'baseRoughness' (0..1) remaps the roughness map (0.5 = as it is);
        // 'rimBoost' brightens the colour at grazing angles (x (1 + rimBoost (1 - N.V)^3); ES2's 5).
        public string wear, wearNormal, wearNoise, grunge;
        public float wearTiling = 1f, wearExponent = 0.5f, wearCap, wearWidth = 0.5f, wearBrightness = 0.5f, wearMetal = 1f;
        public float grungeTiling = 1f, grungeAmount, baseRoughness = -1f, rimBoost;
        // Chorus's trim sheets and platings (GoF2/Hull's ChorusLayers; ChorusLayersSpec): drawn from Chorus's own maps over the
        // model's UV sets 0, 1 and 3 instead of this entry's diffuse / normal / metallicSmoothness. Off without a "kind".
        public ChorusLayersSpec chorus;
        /// <summary>Remake (2026-11-11): Chorus's FTL portal or its glow (GoF2/ChorusPortal, ModMaterials.Portal).</summary>
        public ChorusPortalSpec portal;
        /// <summary>Remake (2026-11-11): Chorus's rift vortex (GoF2/ChorusRift, ModMaterials.Rift).</summary>
        public ChorusRiftSpec rift;
        /// <summary>Remake (2026-11-11): Chorus's flowing lava (M_BrokenPlanet_Core; GoF2/Hull LavaFlow, ModMaterials.LavaFlow).</summary>
        public ChorusLavaSpec lava;
        /// <summary>Remake (2026-11-11): Chorus's shield shell (M_Shield; GoF2/ChorusShield, ModMaterials.Shield; a ship's
        /// "overcharge" model, Flight.ShieldShell).</summary>
        public ChorusShieldSpec shield;
        /// <summary>Remake (2026-11-11): a glow that travels along a pattern (Chorus's M_Phoenix glow lines; GoF2/Hull GlowWave).</summary>
        public GlowWaveSpec wave;
        /// <summary>Remake (2026-11-11): the hull's flash where the player's ship is hit (Chorus's M_Phoenix MF_HitEffect; GoF2/Hull
        /// HitFlash, World.HullHitFlash).</summary>
        public HitFlashSpec hit;
        // An engine flame (GoF2/ModEngineFlame, Modding.EngineFlame): the surfaces are flame stubs whose UV u runs from the
        // nozzle (0) to the tip (1), stretched backward by the throttle; emissionColor x emissionIntensity is its colour.
        public bool flame;
        public float flameLength = 5f;     // model units at full throttle (the stub's own length comes on top)
        public float flameIdle = 0.15f;    // the length at idle, a share of flameLength
        public string flameNoise;          // a PNG in the mod (grey noise, tiling), streaked along the flame
        public float[] boostColor;         // RGB 0..1 while boosting (default a hot blue), x emissionIntensity
    }
}
