// PlayerHealth.cs
// The player ship's Player object (Reference/research/ship_combat.md 2, 6), on the player next to ShipController:
//   Level::createPlayer 0xbca00     hull = ships.json armor, shield = attr 18 of the mounted shield (sort 9), armor = attr
//                                   20 of the mounted armor (sort 10); hit cube half-size 1200; no EMP points (immune)
//   PlayerEgo::update               shield regen (100 ms remake ticks, + max * 100 / attr 19, no delay after hits), repair bot
//                                   (Ketar 600 / 1000 ms, Ketar II 420 / 700 ms); invulnerable during the launch / arrival
//                                   camera and the jump scenes (LevelScript, startJumpScene)
//                                   hit feedback when shield + armor + hull dropped: camera shake 1000 ms (+-6 units),
//                                   sound 25 / 23 / 24 by the layer hit, the shield icon turns red for 500 ms (while
//                                   shield >= 2), a directional arc (left / right / top / bottom) for 300 ms
//   PlayerEgo::calcCollision 0xab550  collisions: PlayerCollision (asteroids cost 20, stations / ships none)
//   MGame::gameOverCheck / PlayerEgo::explode  hull < 1: the camera freezes, the ship tumbles, explodes at 3 s, "Game Over"
//                                   and sound 37 at 8 s; then FlightHud offers "Tap to load last savegame." (196)
// Hull / shield / armor are kept in Session between levels (-1 = full; docking repairs, see StationLevel).
// Emergency system (item 185, combat_equipment.md 2): the hull running out sets it to 1 instead, 10 s invulnerable (attr 41)
//   inside the v_shield bubble (grows / shrinks over 5 %), sound 1115, the item is used up; kills meanwhile count for
//   medal 43. Shield injector (227, 3.5): an empty shield takes 30 t Blue Plasma (item 202) and refills at 150 points per second
//   by default, sounds 2258 / 2257 / 2259. Gamma (3.6): in the supernova orbits (109-113) a 0..100 pool drains
//   at the station's rate (less with a gamma shield: x (100 - attr 52) / 100), "Warning: Gamma shield low" (3201) below 15,
//   death at 0; full again in any other orbit.
// Not yet: volatile cargo. EMP immunity is implicit (no points).

using System;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Flight
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class PlayerHealth : MonoBehaviour
    {
        const float M = 0.05f;
        public const float HitRadiusUnits = 1200f;

        public Target Target { get; private set; }
        public Hitpoints Hp => Target.hitpoints;
        public bool HasShield { get; private set; }
        public bool HasArmor { get; private set; }
        /// <summary>ms left of the red shield icon (Hud::playerHit).</summary>
        public float ShieldHitMs { get; private set; }
        /// <summary>ms left per hit arc: 0 left, 1 right, 2 top, 3 bottom (Hud::draw, 300 ms).</summary>
        public readonly float[] ArcMs = new float[4];
        public bool Dead { get; private set; }
        /// <summary>The gamma shield's loop plays in the engine's place (PlayerEngine stays silent).</summary>
        public bool GammaLoopActive { get; private set; }
        public bool GameOver { get; private set; }
        /// <summary>Set by the level each frame: the launch camera / jump scenes (Player::setVulnerable(false)).</summary>
        [NonSerialized] public bool invulnerable;
        public event Action GameOverStarted;
        /// <summary>A HUD message ("-30t Blue Plasma", "Warning: Gamma shield low").</summary>
        public event Action<string> Message;
        /// <summary>The emergency system's bubble is up (PlayerEgo::emergencySystemActive).</summary>
        public static bool EmergencyActive { get; private set; }
        /// <summary>Multiplayer (NetPlayer): the emergency bubble's time left and its whole length (ms); 0 left = none.</summary>
        public float EmergencyLeftMs => EmergencyActive ? Mathf.Max(0f, emergencyMs) : 0f;
        public float EmergencyLengthMs => emergencyLength;
        /// <summary>The supernova radiation pool (0..100), -1 = none in this orbit.</summary>
        public float Gamma { get; private set; } = -1f;

        ShipController ship;
        ChaseCamera chase;
        WeaponSystem weapons;
        CombatAssets assets;
        AudioSource sfx;
        int shieldRechargeMs;
        float repairHullMs, repairArmorMs;
        bool hasRepair, exploded;
        /// <summary>Remake mods: the ship's own hull regeneration a second (ships.json "hullRegen"), 0 = none.</summary>
        float hullRegen;
        float deathMs;

        void ApplyShieldResistances(ItemData shieldItem)
        {
            // Optional resistances on the mounted shield; unset values leave the original damage model unchanged.
            Hp.energyResistance = shieldItem != null ? Mathf.Clamp01(shieldItem.Attr(183) / 100f) : 0f;
            Hp.ballisticResistance = shieldItem != null ? Mathf.Clamp01(shieldItem.Attr(184) / 100f) : 0f;
        }
        // emergency system
        bool hasEmergency;
        float emergencyMs, emergencyLength = 10000f;
        int emergencyItem = 185;   // the mounted emergency system (used up when it fires)
        EmergencyBubble bubble;
        // shield injector
        bool hasInjector, injecting;
        // remake mods: the shield look (ShieldLook) for this shield item on this model
        int shieldLookItem = -1;
        /// <summary>The mounted shield item (-1: none): multiplayer shows its shield look on the other players' copies.</summary>
        public int ShieldItem => shieldLookItem;
        Transform shieldLookModel;
        float injectorCooldownLeftMs;
        ItemData injectorItem;
        AudioSource injectorLoop;
        public int ShieldInjectorItem => Hp.maxShield > 0f && injectorItem != null ? injectorItem.index : -1;
        public bool ShieldInjecting => injecting;
        public bool ShieldInjectorReady => !injecting && injectorCooldownLeftMs <= 0f;
        public float ShieldInjectionProgress => Hp.ShieldFraction;
        public float ShieldInjectorCooldownRemaining => InjectorCooldownRemaining(injectorItem, injectorCooldownLeftMs);

        public static int InjectorCooldownMs(ItemData item) => Mathf.Max(0, item?.Attr(Device.CooldownAttr) ?? 0);

        static float InjectorCooldownRemaining(ItemData item, float remainingMs)
        {
            int duration = InjectorCooldownMs(item);
            return duration > 0 ? Mathf.Clamp01(remainingMs / duration) : 0f;
        }

        public static int InjectorFuelItem(ItemData item) => item.HasAttr(38) && item.Attr(38) >= 0 ? 122 : 202;

        public static int InjectorFuelCost(ItemData item) =>
            InjectorFuelItem(item) == 122 ? item.Attr(38) : Mathf.Max(0, item.Attr(59, 30));

        internal static float TickInjectorCooldown(float remainingMs, float dtMs) =>
            Cheats.NoEquipmentCooldown ? 0f : Mathf.Max(0f, remainingMs - dtMs);
        // gamma
        float gammaRate;
        bool gammaWarned;

        public void Setup(Database db, ShipController controller, ChaseCamera chaseCamera, WeaponSystem weaponSystem)
        {
            ship = controller;
            chase = chaseCamera;
            weapons = weaponSystem;
            assets = CombatAssets.Load();
            sfx = gameObject.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            sfx.spatialBlend = 0f;

            int hull = Career.HullPoints(Modding.ModShipKits.Armor(db.Ship(Session.ShipIndex), 100) + 40 * Session.ModLevel(0));   // Ship::getMaxHP: +40 per mod 0 (remake: the career's Reinforced Hull, ship mastery)
            var shieldItem = Shop.FirstMounted(db, 9);
            var armorItem = Shop.FirstMounted(db, 10);
            var repair = Shop.FirstMounted(db, 15);
            int shield = shieldItem != null ? Career.ShieldPoints(shieldItem.Attr(18)) : 0;   // remake: Shield Tuning, ship mastery
            shieldLookItem = shieldItem != null ? shieldItem.index : -1; shieldLookModel = null;
            shieldRechargeMs = shieldItem != null ? Career.ShieldRechargeMs(shieldItem.Attr(19)) : 0;   // remake: Shield Recharge
            int armor = armorItem != null ? armorItem.Attr(20) : 0;
            HasShield = shield > 0;
            HasArmor = armor > 0;
            if (repair != null) { hasRepair = true; RepairRates(repair, out repairHullMs, out repairArmorMs); }
            hullRegen = Mathf.Max(0f, CustomShips.Get(Session.ShipIndex)?.hullRegen ?? 0f);

            Target = gameObject.AddComponent<Target>();
            Target.isPlayer = true;
            Target.isShip = true;
            Target.race = 0;   // the player's ship counts as Terran in NPC race checks
            Target.customDeath = true;
            Target.radius = HitRadiusUnits * M;
            Target.hitpoints = new Hitpoints(hull, shield, armor) { shieldRechargeDelayMs = Modding.ModContent.ShieldRechargeDelayMs };
            ApplyShieldResistances(shieldItem);
            if (Session.PlayerHull >= 0) Hp.hull = Mathf.Clamp(Session.PlayerHull, 1, hull);
            if (Session.PlayerArmor >= 0) Hp.armor = Mathf.Clamp(Session.PlayerArmor, 0, armor);
            if (Session.PlayerShield >= 0f) Hp.shield = Mathf.Clamp(Session.PlayerShield, 0f, shield);
            Target.hp = Hp.hull;
            Target.maxHp = hull;
            if (weapons != null) weapons.Owner = Target;

            var emergency = Shop.FirstMounted(db, 27);
            if (emergency != null) { hasEmergency = true; emergencyItem = emergency.index; emergencyLength = emergency.Attr(41, 10000); }
            Target.SaveFromDeath = TryEmergency;
            EmergencyActive = false;
            var injector = Shop.FirstMounted(db, 43);
            injectorItem = injector;
            hasInjector = injector != null;
            SetupGamma(db);
            SetupBlaze(db);
        }

        /// <summary>PlayerEgo::update's repair bot: hull +1 per 'hullMs', then armor +2 per 'armorMs' (the Mk II's 420 / 700 ms,
        /// else 600 / 1000; remake: an item's repairHullMs / repairArmorMs in their place); the item details' per-second rows
        /// read it too (ItemInfo).</summary>
        public static void RepairRates(ItemData repair, out float hullMs, out float armorMs)
        {
            bool mk2 = repair != null && repair.Look != 75;
            hullMs = mk2 ? 420f : 600f;
            armorMs = mk2 ? 700f : 1000f;
            if (repair == null) return;
            if (repair.Attr(ItemData.RepairHullMsAttr) > 0) hullMs = repair.Attr(ItemData.RepairHullMsAttr);
            if (repair.Attr(ItemData.RepairArmorMsAttr) > 0) armorMs = repair.Attr(ItemData.RepairArmorMsAttr);
        }

        /// <summary>Shield points per second while a player or crew shield injector is active.</summary>
        public static int InjectorRate(ItemData injector)
        {
            int rate = injector?.Attr(ItemData.InjectorRateAttr) ?? 0;
            return rate > 0 ? rate : 150;
        }

        public static float InjectorRefill(ItemData injector, float shield, float maxShield, float dtMs) =>
            Mathf.Min(maxShield, shield + dtMs * InjectorRate(injector) / 1000f);

        /// <summary>Remake debug: the hull, shield and armor maxima, the shield recharge, the repair bots, the emergency system
        /// and the shield injector from the ship and equipment now (the Ships tab's hull swap, a preset loaded in flight;
        /// Setup's rules). 'keepFractions': each pool keeps its share of the new maximum (the Ships tab), else all full (a
        /// preset).</summary>
        public void RefreshLoadout(Database db, bool keepFractions = false)
        {
            if (Target == null) return;
            float hullShare = Hp.maxHull > 0 ? (float)Hp.hull / Hp.maxHull : 1f;
            float shieldShare = Hp.maxShield > 0 ? Hp.shield / Hp.maxShield : 1f;
            float armorShare = Hp.maxArmor > 0 ? (float)Hp.armor / Hp.maxArmor : 1f;
            int hull = Career.HullPoints(Modding.ModShipKits.Armor(db.Ship(Session.ShipIndex), 100) + 40 * Session.ModLevel(0));
            var shieldItem = Shop.FirstMounted(db, 9);
            ApplyShieldResistances(shieldItem);
            var armorItem = Shop.FirstMounted(db, 10);
            var repair = Shop.FirstMounted(db, 15);
            int shield = shieldItem != null ? Career.ShieldPoints(shieldItem.Attr(18)) : 0;   // remake: Shield Tuning, ship mastery
            shieldLookItem = shieldItem != null ? shieldItem.index : -1; shieldLookModel = null;
            shieldRechargeMs = shieldItem != null ? Career.ShieldRechargeMs(shieldItem.Attr(19)) : 0;   // remake: Shield Recharge
            int armor = armorItem != null ? armorItem.Attr(20) : 0;
            HasShield = shield > 0;
            HasArmor = armor > 0;
            hasRepair = repair != null;
            if (repair != null) RepairRates(repair, out repairHullMs, out repairArmorMs);
            hullRegen = Mathf.Max(0f, CustomShips.Get(Session.ShipIndex)?.hullRegen ?? 0f);
            Hp.maxHull = hull; Hp.hull = keepFractions ? Mathf.Clamp(Mathf.RoundToInt(hull * hullShare), 1, hull) : hull;
            Hp.maxShield = shield; Hp.shield = keepFractions ? shield * shieldShare : shield;
            Hp.maxArmor = armor; Hp.armor = keepFractions ? Mathf.RoundToInt(armor * armorShare) : armor;
            Target.hp = Hp.hull;
            Target.maxHp = hull;
            var emergency = Shop.FirstMounted(db, 27);
            hasEmergency = emergency != null;
            if (emergency != null) { emergencyItem = emergency.index; emergencyLength = emergency.Attr(41, 10000); }
            var injector = Shop.FirstMounted(db, 43);
            if (injectorItem?.index != injector?.index)
            {
                injecting = false;
                injectorCooldownLeftMs = 0f;
                if (injectorLoop != null) injectorLoop.Stop();
            }
            hasInjector = injector != null;
            injectorItem = injector;
        }

        // ---- emergency system (PlayerEgo::tryToStartEmergencySystem 0xad6f0) ------------------------------------

        bool TryEmergency()
        {
            if (!hasEmergency || emergencyMs > 0f || Dead) return false;
            bool keep = Cheats.NoEquipmentCooldown;   // remake debug: not used up, it saves again once its shield ends
            hasEmergency = keep;
            Hp.hull = 1;
            Target.hp = 1;
            emergencyMs = emergencyLength;
            Hp.vulnerable = false;   // at once: a second hit before the next Update (a laser's tick) killed the saved ship
            EmergencyActive = true;
            // used up for good (the one mounted: a mod's emergency system based on 185 too, which a check of 185 kept for ever)
            int used = emergencyItem;
            int at = Session.Equipment.FindIndex(e => e.item == used);
            if (at >= 0 && !keep) Session.Equipment.RemoveAt(at);
            // 1115 Invincibile is a loop: PlayerEgo::update stops it when the shield ends.
            if (assets != null && assets.invincibility != null)
            {
                if (invincibleLoop == null) { invincibleLoop = gameObject.AddComponent<AudioSource>(); invincibleLoop.loop = true; invincibleLoop.spatialBlend = 0f; invincibleLoop.playOnAwake = false; }
                invincibleLoop.clip = GoF2Remake.Modding.ModSounds.Get(assets.invincibility);
                invincibleLoop.volume = Settings.SfxVolume;
                invincibleLoop.Play();
            }
            // Material 27150 (type 0x22) draws with EnergyShield: the screen behind the sphere bent, and a blue rim (#251).
            bubble?.Hide();
            bubble = EmergencyBubble.Show(assets, ship.visualModel != null ? ship.visualModel : transform,
                                          ship.visualModel != null ? ship.visualModel.GetComponentInChildren<Renderer>() : null);
            return true;
        }

        /// <summary>Remake mods: the ship's or the shield item's shield bubble (ShieldLook) on the model, again when the model or
        /// the shield item changes.</summary>
        void UpdateShieldLook()
        {
            var model = ship != null && ship.visualModel != null ? ship.visualModel : null;
            if (model == shieldLookModel) return;
            shieldLookModel = model;
            if (model != null) ShieldLook.Attach(model, Modding.ModShieldLook.For(Session.ShipIndex, shieldLookItem), () => Hp.maxShield > 0 ? Hp.shield / Hp.maxShield : -1f);
        }

        void UpdateEmergency(float dtMs)
        {
            if (emergencyMs <= 0f) return;
            emergencyMs -= dtMs;
            Hp.vulnerable = false;
            bubble?.Update(Mathf.Max(0f, emergencyMs), emergencyLength);
            if (emergencyMs <= 0f) EndEmergency();
        }

        AudioSource invincibleLoop;

        void EndEmergency()
        {
            EmergencyActive = false;
            if (invincibleLoop != null) invincibleLoop.Stop();
            bubble?.Hide();
            bubble = null;
        }

        // ---- shield injector (PlayerEgo::update 0xa8f4e) ------------------------------------------------------

        internal static bool ShouldStartInjection(float shield, float maxShield, bool automatic, bool manual) =>
            shield < maxShield && (manual || (automatic && shield < 1f));

        void UpdateInjector(float dtMs)
        {
            injectorCooldownLeftMs = TickInjectorCooldown(injectorCooldownLeftMs, dtMs);
            if (!hasInjector || Hp.maxShield <= 0 || dtMs <= 0f) return;
            if (!injecting)
            {
                bool manual = !Navigation.PressesBlocked && GameControls.ShieldInjector.WasPressedThisFrame();
                if (injectorCooldownLeftMs > 0f || !ShouldStartInjection(Hp.shield, Hp.maxShield, Settings.AutoShieldInjection, manual)) return;
                int fuel = InjectorFuelItem(injectorItem), cost = InjectorFuelCost(injectorItem);
                if (Shop.CargoOf(fuel) < cost) return;
                if (cost > 0)
                {
                    Shop.RemoveFromCargo(fuel, cost);
                    Message?.Invoke($"-{cost} {GameNames.Item(fuel)}");
                }
                injecting = true;
                if (assets != null && assets.injectorInit != null) sfx.PlayOneShot(GoF2Remake.Modding.ModSounds.Get(assets.injectorInit), Settings.SfxVolume);
                if (assets != null && assets.injectorLoop != null)
                {
                    if (injectorLoop == null) { injectorLoop = gameObject.AddComponent<AudioSource>(); injectorLoop.loop = true; injectorLoop.spatialBlend = 0f; }
                    injectorLoop.clip = GoF2Remake.Modding.ModSounds.Get(assets.injectorLoop);
                    injectorLoop.volume = Settings.SfxVolume;
                    injectorLoop.Play();
                }
            }
            if (Hp.shield < Hp.maxShield)
            {
                Hp.shield = InjectorRefill(injectorItem, Hp.shield, Hp.maxShield, dtMs);
                if (injectorLoop != null) injectorLoop.pitch = 0.8f + 0.4f * Hp.ShieldFraction;   // FMOD parameter 0 = the shield fraction
                if (Hp.shield < Hp.maxShield) return;
            }
            injecting = false;
            injectorCooldownLeftMs = InjectorCooldownMs(injectorItem);
            if (injectorLoop != null) injectorLoop.Stop();
            if (assets != null && assets.injectorEnd != null) sfx.PlayOneShot(GoF2Remake.Modding.ModSounds.Get(assets.injectorEnd), Settings.SfxVolume);
        }

        // ---- gamma (Status::getGammaRayDamagePerSecond 0xba160, Level::update) ------------------------------------

        void SetupGamma(Database db)
        {
            int st = Session.StationIndex, cm = Session.CampaignMission;
            float[] early = { 0.7f, 0.4f, 0.4f, 0.3f, 0.2f }, mid = { 3f, 2f, 1f, 0.5f, 0.3f };
            // After the story only Naneroh keeps 1/s; also the multiplayer's completed world (index 162: #80, players asked for
            // the original's rays back there; the remake had none at all).
            float rate = st < 109 || st > 113 ? 0f : cm < 106 ? early[st - 109] : cm < 158 ? mid[st - 109] : st == 109 ? 1f : 0f;
            var gammaShield = Shop.FirstMounted(db, 38);
            if (rate > 0f && gammaShield != null) rate *= (100 - gammaShield.Attr(52)) / 100f;
            gammaRate = rate;
            if (rate <= 0f) { Gamma = -1f; Session.PlayerGamma = -1f; return; }
            Gamma = Session.PlayerGamma >= 0f ? Session.PlayerGamma : 100f;
            gammaWarned = Gamma < 15f;
            var clip = gammaShield == null || assets == null ? null : gammaShield.Look == 205 ? assets.gammaShield1 : assets.gammaShield2;   // PlayerEgo::PlayerEgo: 0xcd 2261, else 2260
            if (clip != null)
            {
                // The gamma shield's loop takes the engine sound's slot (PlayerEgo+0x1c): event volume 0.09.
                var loop = gameObject.AddComponent<AudioSource>();
                loop.clip = GoF2Remake.Modding.ModSounds.Get(clip); loop.loop = true; loop.spatialBlend = 0f; loop.volume = 0.09f * Sfx.EventGain * Settings.SfxVolume; loop.Play();
                GammaLoopActive = true;
            }
        }

        // ---- the gamma shield's blaze (PlayerEgo::PlayerEgo 0xa5d8c, PlayerEgo::update 0xa9b7c, PlayerEgo::render) --------
        // In the supernova system or Luur's orbit (Status::inSupernovaSystem / inSupernovaOrbit) with a gamma shield (sort
        // 0x26) mounted: meshes 18803 sn_ship_blaze_flames_anim_add + 18802 sn_ship_blaze_glow_anim_add in one group (+0x34,
        // shown +0x38), every frame scaled by +0x3c (the ship model's bounding radius x 1.75, PlayerEgo::setShip), turned to
        // the sun's light direction with up (0, 1, 0), at the ship (ship 8 Kinzer: 300 units ahead), its animations running;
        // hidden for good by the death (PlayerEgo::update, hudEvent 0x1a) and the planet jump (dockToPlanet).

        GameObject blaze;
        Vector3 blazeSunDir;
        GoF2Remake.World.SpaceLevel blazeLevel;

        void SetupBlaze(Database db)
        {
            if (assets == null || (assets.gammaBlazeFlames == null && assets.gammaBlazeGlow == null) || Shop.FirstMounted(db, 38) == null) return;
            int st = Session.StationIndex;
            if (!Shop.InSupernovaSystem(Shop.SystemOf(db, st), st) && st != 109) return;
            blazeLevel = FindAnyObjectByType<GoF2Remake.World.SpaceLevel>();
            if (blazeLevel == null || blazeLevel.Layout == null) return;
            blazeSunDir = GoF2Remake.World.OrbitLayout.DirToUnity(blazeLevel.Layout.lightDirection).normalized;
            blaze = new GameObject("GammaShieldBlaze");
            blaze.transform.SetParent(transform, false);
            foreach (var prefab in new[] { assets.gammaBlazeFlames, assets.gammaBlazeGlow })
            {
                if (prefab == null) continue;
                var part = Instantiate(prefab, blaze.transform, false);
                GunRig.StripForFx(part);
                SoftenBlaze(part, BlazeOpacity);
            }
            var r = ship.visualModel != null ? ship.visualModel.GetComponentInChildren<Renderer>() : null;
            float radiusUnits = r != null ? r.bounds.extents.magnitude / M : 1500f;   // the bubble's radius too
            blaze.transform.localScale = Vector3.one * radiusUnits * 1.75f;
        }

        // Modified: the blaze's soft edge and its heat haze (a player's comparison with the original).
        //  - Its textures with each texel's colour ^ BlazeGlowPower (1.5: the player's pick) (Hidden/GoF2/SunGamma, as the star map's suns): added in
        //    linear space, the image's dim tail showed out to the edges of its planes; the original adds it in gamma space,
        //    where it fades out inside them.
        //  - The iOS version's heat haze: GoF2/BlazeHaze bends the frame behind the blaze (the ship among it) through
        //    CloakPass's copy of it, and the flames themselves (GoF2/BlazeAdditive) are drawn after it in that pass, unbent.
        const float BlazeGlowPower = 1.5f;
        readonly System.Collections.Generic.List<UnityEngine.Object> blazeMade = new System.Collections.Generic.List<UnityEngine.Object>();
        Material gammaBlit;
        bool blazeHaze;

        /// <summary>Modified: the blaze (sn_ship_blaze_flames and _glow) at half its strength (a player's pick).</summary>
        const float BlazeOpacity = 0.5f;

        void SoftenBlaze(GameObject part, float opacity)
        {
            var hazeShader = Resources.Load<Shader>("GoF2Combat/BlazeHaze");
            var addShader = Resources.Load<Shader>("GoF2Combat/BlazeAdditive");
            // The cone rounded: its polygons showed along the silhouette (a player's request); two levels of Phong
            // tessellation with smooth normals (MeshSmoother), which GoF2/BlazeAdditive also fades the edge-on sides by.
            var smoothed = new System.Collections.Generic.HashSet<GameObject>();
            var round = new System.Collections.Generic.HashSet<GameObject>();
            foreach (var mf in part.GetComponentsInChildren<MeshFilter>(true))
            {
                var smooth = GoF2Remake.Visuals.MeshSmoother.Smooth(mf.sharedMesh, 2, out bool onSphere);
                if (smooth == null) continue;
                if (onSphere) round.Add(mf.gameObject);
                blazeMade.Add(smooth);
                mf.sharedMesh = smooth;
                smoothed.Add(mf.gameObject);
            }
            foreach (var r in part.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                if (mats.Length == 0 || mats[0] == null) continue;
                var from = mats[0];
                var tex = from.mainTexture;
                var rt = GammaCopy(tex);
                if (hazeShader != null && addShader != null && tex != null)
                {
                    // The flames first (PartAnimation reads the renderer's first material: the fade's _Color, the UV scroll's
                    // _MainTex_ST), drawn after the haze by their queues.
                    var flames = new Material(addShader) { name = from.name + " (blaze)" };
                    flames.mainTexture = rt != null ? rt : tex;
                    flames.mainTextureScale = from.mainTextureScale;
                    flames.mainTextureOffset = from.mainTextureOffset;
                    if (from.HasProperty("_Color")) flames.SetColor("_Color", from.GetColor("_Color"));
                    if (from.HasProperty("_Glow")) flames.SetFloat("_Glow", from.GetFloat("_Glow"));
                    if (from.HasProperty("_UseVertexColor")) flames.SetFloat("_UseVertexColor", from.GetFloat("_UseVertexColor"));
                    // The cone's open centre fades out toward its rim (MeshSmoother's open-edge channel): its cut showed as a
                    // ring round the core (a player's report).
                    flames.SetFloat("_OpenEdges", smoothed.Contains(r.gameObject) ? 1f : 0f);
                    flames.SetFloat("_Opacity", opacity);
                    // A cap rounded onto its sphere (the glow) has a clean outline already: no edge-on fade, which made a
                    // bright spot follow the view (a hot core when looking along it) and flicker as the camera moved.
                    if (round.Contains(r.gameObject)) flames.SetFloat("_EdgeFade", 0f);
                    var haze = new Material(hazeShader) { name = from.name + " (haze)", mainTexture = tex };
                    // Modified: the bend by sn_ship_blaze_flames_normal (CombatAssets.gammaBlazeNormal), else the noise.
                    if (assets.gammaBlazeNormal != null)
                    {
                        haze.SetTexture("_NormalMap", assets.gammaBlazeNormal);
                        haze.SetFloat("_UseNormalMap", 1f);
                    }
                    haze.mainTextureScale = from.mainTextureScale;
                    haze.mainTextureOffset = from.mainTextureOffset;
                    blazeMade.Add(flames);
                    blazeMade.Add(haze);
                    r.sharedMaterials = new[] { flames, haze };
                }
                else
                {
                    var soft = new Material(from) { name = from.name + " (soft)" };
                    if (rt != null) soft.mainTexture = rt;
                    blazeMade.Add(soft);
                    r.sharedMaterial = soft;
                }
            }
        }

        Texture GammaCopy(Texture tex)
        {
            if (tex == null) return null;
            if (gammaBlit == null)
            {
                var shader = Resources.Load<Shader>("GoF2StarMap/SunGamma");
                if (shader == null) return null;
                gammaBlit = new Material(shader);
                blazeMade.Add(gammaBlit);
            }
            var rt = new RenderTexture(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = tex.name + " (soft)", useMipMap = true, autoGenerateMips = true,
                wrapMode = tex.wrapMode, filterMode = tex.filterMode, anisoLevel = tex.anisoLevel,
            };
            gammaBlit.SetFloat("_Power", BlazeGlowPower);
            Graphics.Blit(tex, rt, gammaBlit);
            blazeMade.Add(rt);
            return rt;
        }

        void SetBlazeHaze(bool on)
        {
            if (blazeHaze == on) return;
            blazeHaze = on;
            GoF2Remake.Visuals.CloakPass.Request(this, on);
        }

        void DestroyBlaze()
        {
            SetBlazeHaze(false);
            if (blaze != null) Destroy(blaze);
            blaze = null;
            foreach (var o in blazeMade) if (o != null) Destroy(o);
            blazeMade.Clear();
            gammaBlit = null;
        }

        void LateUpdate()
        {
            if (blaze == null) return;
            if (Dead || (blazeLevel != null && blazeLevel.Navigation != null && blazeLevel.Navigation.Jumping)) { DestroyBlaze(); return; }
            // Remake: hidden with the ship (the jump scenes hide its model: the Khador Drive's fx, the gate).
            bool shown = ship.visualModel == null || ship.visualModel.gameObject.activeInHierarchy;
            if (blaze.activeSelf != shown) blaze.SetActive(shown);
            SetBlazeHaze(shown);
            if (!shown) return;
            var model = ship.visualModel != null ? ship.visualModel : transform;
            var pos = model.position;
            if (Session.ShipIndex == 8) pos += model.forward * (300f * M);
            blaze.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(blazeSunDir, Vector3.up));
        }

        /// <summary>Cheats.Repair's live part (GameHooks.RepairLiveShip): the ship in flight back to full hull, armor and
        /// shield, the gamma pool refilled.</summary>
        public static void RepairLive()
        {
            var health = FindAnyObjectByType<PlayerHealth>();
            if (health == null || health.Dead) return;
            var hp = health.Hp;
            hp.hull = hp.maxHull;
            hp.armor = hp.maxArmor;
            hp.shield = hp.maxShield;
            health.Target.hp = hp.hull;
            health.RefillGamma();
        }

        /// <summary>The Debug panel's repair: the gamma pool back to 100.</summary>
        public void RefillGamma()
        {
            if (Gamma < 0f) return;
            Gamma = 100f;
            Session.PlayerGamma = Gamma;
            gammaWarned = false;
        }

        void UpdateGamma(float dtMs)
        {
            if (Gamma < 0f || !Hp.vulnerable || Cheats.GodMode) return;
            Gamma = Mathf.Max(0f, Gamma - dtMs * gammaRate / 1000f);
            Session.PlayerGamma = Gamma;
            if (!gammaWarned && Gamma < 15f) { gammaWarned = true; Message?.Invoke(Localization.Get(3201)); }
            if (Gamma < 1f) { Hp.hull = 0; Target.hp = 0; }   // PlayerEgo::update: the gamma pool empty = death
        }

        /// <summary>Remake mods (docked inside the orbit, World.Es2Dock): the ship state to Status, as docking does.</summary>
        public void StoreToSession()
        {
            if (Target == null || Hp == null || Dead) return;
            Session.PlayerHull = Hp.hull;
            Session.PlayerArmor = Hp.armor;
            Session.PlayerShield = Hp.shield;
        }

        /// <summary>Remake mods: back from the station docked inside the orbit: the loadout and Status' pools (repaired, a new
        /// hull or shield), as a launch's new level reads them (Setup).</summary>
        public void ReloadFromSession(Database db)
        {
            RefreshLoadout(db);
            if (Session.PlayerHull >= 0) Hp.hull = Mathf.Clamp(Session.PlayerHull, 1, Hp.maxHull);
            if (Session.PlayerArmor >= 0) Hp.armor = Mathf.Clamp(Session.PlayerArmor, 0, Hp.maxArmor);
            if (Session.PlayerShield >= 0f) Hp.shield = Mathf.Clamp(Session.PlayerShield, 0f, Hp.maxShield);
            Target.hp = Hp.hull;
        }

        void OnDestroy()
        {
            OpaqueTexture.Request(this, false);
            DestroyBlaze();   // Modified: the blaze's material copies and its CloakPass request
            EmergencyActive = false;
            bubble?.Hide();   // (its CloakPass request stayed when the ship went inside the bubble's time: docking, a jump)
            // Docking / jumping saves the ship state to Status (MGame::dockEvent, departStation).
            if (Target != null && Hp != null && !Dead)
            {
                Session.PlayerHull = Hp.hull;
                Session.PlayerArmor = Hp.armor;
                Session.PlayerShield = Hp.shield;
            }
        }

        void Update() => Tick(Time.deltaTime * 1000f);

        /// <summary>One frame: 'dtMs' of world time (Time.deltaTime, 0.3 of real time while the time extender runs).</summary>
        internal void Tick(float dtMs)
        {
            if (ship != null && Target != null) ship.Model.ForwardThrustFraction = Target.ForwardThrustFraction;
            if (Target == null) return;
            ShieldHitMs = Mathf.Max(0f, ShieldHitMs - dtMs);
            for (int i = 0; i < 4; i++) ArcMs[i] = Mathf.Max(0f, ArcMs[i] - dtMs);
            if (Dead) { UpdateDeath(dtMs); return; }

            UpdateShieldLook();
            Hp.vulnerable = !invulnerable;
            // MGame::OnUpdate 0x1acb60 gives PlayerEgo::update the player's dt (MGame+0x44, 0.7 dt under the time extender): the
            // bubble (+0x30c), shield regen (+0x118), repair bot (+0x120 / +0x128) and injector run on it; gamma is Level::update's.
            float playerMs = dtMs * TimeExtender.PlayerFactor;
            UpdateEmergency(playerMs);
            UpdateGamma(dtMs);
            Hp.RegenerateShield(playerMs * GoF2Remake.Flight.Overheat.Factor(GoF2Remake.Flight.Overheat.Slot.Shield), shieldRechargeMs, dtMs);   // (remake: overheated, Overheat)
            UpdateInjector(playerMs);
            if (hasRepair) Hp.Repair(playerMs, repairHullMs, repairArmorMs);
            if (hullRegen > 0f) Hp.RegenerateHull(playerMs, hullRegen);   // remake mods: the ship's own (ships.json "hullRegen")
            Target.hp = Hp.hull;
            UpdateDamageSmoke();

            if (Hp.hullHit || Hp.armorHit || Hp.shieldHit || Gamma >= 0f && Gamma < 1f && !Hp.Alive) OnHit();

            if (!Hp.Alive) StartDeath();
        }

        /// <summary>Remake: the ship took damage (a cruise drive's interruption, Navigation).</summary>
        public event Action Hit;

        /// <summary>PlayerEgo::update hit feedback.</summary>
        void OnHit()
        {
            Hit?.Invoke();
            GetComponent<VolatileCargo>()?.Add(0.065f);   // Player::damage: the volatile meter + 0.065 per hit
            if (chase != null && chase.enabled) chase.Shake(1000f, 6f);
            if (Hp.shield >= 2f) ShieldHitMs = 500f;
            AudioClip clip = null;
            if (Hp.hullHit) clip = CombatAssets.Pick(assets?.hitHull);
            else if (Hp.armorHit) clip = CombatAssets.Pick(assets?.hitArmor);
            else if (Hp.shieldHit) clip = CombatAssets.Pick(assets?.hitShield);
            // Remake: haptics by the deepest layer hit, like the sound.
            Haptics.Play(Hp.hullHit ? Haptics.HitHull : Hp.armorHit ? Haptics.HitArmor : Haptics.HitShield);
            if (Hp.hullHit || Hp.armorHit) GoF2Remake.World.HullHitFlash.For(gameObject).Flash(Target.lastHitVector);   // remake mods: a "hit" block (Chorus's)
            Hp.shieldHit = Hp.armorHit = Hp.hullHit = false;
            if (clip != null) sfx.PlayOneShot(GoF2Remake.Modding.ModSounds.Get(clip), Settings.SfxVolume);

            // Hit direction: where the shot came from, seen from the camera (left / right off screen, else top / bottom).
            var cam = Camera.main;
            var v = Target.lastHitVector;
            if (cam == null || v.sqrMagnitude < 1e-10f) return;
            var from = cam.transform.InverseTransformDirection(-v.normalized);
            float halfW = Mathf.Tan(Camera.VerticalToHorizontalFieldOfView(cam.fieldOfView, cam.aspect) * 0.5f * Mathf.Deg2Rad);
            if (from.z <= 0f || from.x / from.z < -halfW) { if (from.x < 0f) ArcMs[0] = 300f; }
            if (from.z <= 0f || from.x / from.z > halfW) { if (from.x > 0f) ArcMs[1] = 300f; }
            if (from.z > 0f) ArcMs[3] = 300f; else ArcMs[2] = 300f;
        }

        // ---- death (PlayerEgo::explode 0xada6c, MGame::gameOverCheck 0x1b0d04) ---------------------------------

        /// <summary>Player::setHitpoints(0) (MGame::OnUpdate: entering the wormhole too early): death at once, no emergency system.
        /// 'force' (multiplayer's /kill) also passes god mode.</summary>
        public void Kill(bool force = false)
        {
            if (Dead || (Cheats.GodMode && !force)) return;
            hasEmergency = false;
            Hp.hull = 0;
            Target.hp = 0;
            StartDeath();
        }

        void StartDeath()
        {
            if (TryEmergency()) return;
            Dead = true;
            GoF2Remake.Modding.ModScripts.Raise("playerDestroyed");
            if (EmergencyActive) EndEmergency();
            if (injectorLoop != null) injectorLoop.Stop();
            deathMs = 0f;
            ship.ExternalSpeedMetersPerSecond = ship.SpeedMetersPerSecond;
            ship.externalControl = true;
            ship.modelTumbling = true;   // the tumble below; the controller's levelling had reset it every frame
            ship.autopilotTarget = null;
            if (weapons != null) weapons.Blocked = true;
            if (chase != null) chase.enabled = false;   // TargetFollowCamera::setActive(false): the camera stays where it is
            Haptics.Play(Haptics.Crippled);   // remake
            // PlayerEgo::explode 0xada6c: the death burn (record 9) from the first frame until the explosion.
            burn ??= new ShipBurn(transform);
            burn.SetBurning(true);
        }

        ShipBurn burn;

        ShipSmoke smoke;
        /// <summary>Remake (Settings.PlayerDamageSmoke): NpcShip.UpdateSmoke's rule on the player's hull, smoke and fire below a
        /// third; the living particles burn out once it is repaired past it (or the option goes off).</summary>
        void UpdateDamageSmoke()
        {
            bool low = Settings.PlayerDamageSmoke && Hp.maxHull > 0 && Hp.hull < 0.33f * Hp.maxHull;
            if (smoke == null)
            {
                if (!low) return;
                smoke = new ShipSmoke(transform, Database.Shared.Ship(Session.ShipIndex)?.smokePoints);
            }
            smoke.SetEmitting(low);
        }

        void UpdateDeath(float dtMs)
        {
            deathMs += dtMs;
            if (!exploded)
            {
                transform.position += transform.forward * ship.ExternalSpeedMetersPerSecond * dtMs / 1000f;
                // PlayerEgo::update 0xab2aa: the model's Euler angles + 0.03 rad per original frame on every axis.
                float step = 0.03f * Mathf.Rad2Deg * (dtMs / OriginalFrame.Ms);
                if (ship.visualModel != null) ship.visualModel.localRotation *= Quaternion.Euler(step, step, step);
            }
            if (!exploded && deathMs >= 3000f)
            {
                exploded = true;
                // a mod ship's own death effect (World.ModDeathFx), else the game's explosion at the ship's own size
                if (!GoF2Remake.World.ModDeathFx.SpawnMain(Session.ShipIndex, transform.position, transform.rotation, transform.forward * ship.ExternalSpeedMetersPerSecond))
                    Explosion.Spawn(transform.position, Database.Shared.Ship(Session.ShipIndex)?.explosionScale ?? 1f);
                Haptics.Play(Haptics.Death);   // remake (the frozen camera takes no explosion rumble)
                // At 3000 ms: the burn stops and record 11 bursts once at the ship.
                if (burn != null) { burn.SetBurning(false); burn.Burst(); }
                // Remake mods: a ship with a "wreck" breaks into its pieces (World.WreckBreakup)
                if (ship.visualModel != null)
                    GoF2Remake.World.WreckBreakup.Spawn(Session.ShipIndex, ship.visualModel.Find("hull") ?? ship.visualModel,
                                                        transform.forward * ship.ExternalSpeedMetersPerSecond);
                if (ship.visualModel != null) ship.visualModel.gameObject.SetActive(false);
                ship.ExternalSpeedMetersPerSecond = 0f;
            }
            // Remake multiplayer: an event's respawn point brings the ship back in space after its delay (EventRespawn).
            if (exploded && GoF2Remake.World.SpaceHooks.RespawnDue != null && GoF2Remake.World.SpaceHooks.RespawnDue(deathMs)) { GoF2Remake.World.SpaceHooks.Respawn?.Invoke(); return; }
            if (!GameOver && deathMs >= 8000f)
            {
                GameOver = true;
                if (assets != null && assets.gameOver != null) sfx.PlayOneShot(GoF2Remake.Modding.ModSounds.Get(assets.gameOver), Settings.SfxVolume);
                GameOverStarted?.Invoke();
            }
        }
    }
}
