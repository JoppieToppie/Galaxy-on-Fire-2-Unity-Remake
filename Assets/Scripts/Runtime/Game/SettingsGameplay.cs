// SettingsGameplay.cs
// Settings: the gameplay and game experience options (part of the partial Settings; its fields are in Settings.cs).

using System;
using System.Collections.Generic;
using UnityEngine;
using R = GoF2Remake.Data.SessionRules;

namespace GoF2Remake.Data
{
    public static partial class Settings
    {
        // Save tags keep explicit Off values distinct from a rule missing in an older save.
        static readonly Dictionary<string, (int fallback, string[] values)> CampaignOptions =
            new Dictionary<string, (int, string[])>
            {
                ["wantedRework"] = (0, new[] { "off", "on" }),
                ["randomEncounters"] = (2, new[] { "off", "rare", "normal", "often" }),
                ["crewCargoDrop"] = (CrewCargoHalf, new[] { "all", "half", "none" }),
                ["npcShields"] = (0, new[] { "off", "on" }),
                ["npcMissiles"] = (0, new[] { "off", "on" }),
                ["systemScaling"] = (0, new[] { "off", "on" }),
                ["empBreaksCloak"] = (0, new[] { "off", "on" }),
                ["cloakLosesPursuers"] = (0, new[] { "off", "on" }),
            };

        public static bool IsCampaignOption(string id) => id != null && CampaignOptions.ContainsKey(id);

        public static readonly RuleSet CampaignOptionTags = BuildCampaignOptionTags();

        static RuleSet BuildCampaignOptionTags()
        {
            var tags = RuleSet.Empty;
            foreach (var option in CampaignOptions)
                foreach (string value in option.Value.values) tags = tags.With(option.Key + ":" + value);
            return tags;
        }

        public static int CampaignOption(RuleSet rules, string id, RuleSet previous = null)
        {
            var (fallback, values) = CampaignOptions[id];
            for (int i = 0; i < values.Length; i++)
                if (rules.Has(id + ":" + values[i])) return i;
            return previous != null ? CampaignOption(previous, id) : Mathf.Clamp(Mathf.RoundToInt(Get(id, fallback)), 0, values.Length - 1);
        }

        public static RuleSet WithCampaignOption(RuleSet rules, string id, int index)
        {
            var values = CampaignOptions[id].values;
            foreach (string value in values) rules = rules.Without(id + ":" + value);
            return rules.With(id + ":" + values[index]);
        }

        public static RuleSet CaptureCampaignOptions(RuleSet rules, RuleSet previous = null)
        {
            foreach (string id in CampaignOptions.Keys)
                rules = WithCampaignOption(rules, id, CampaignOption(rules, id, previous));
            return rules;
        }

        public static RuleSet ApplyCampaignPreset(RuleSet rules, bool remake)
        {
            foreach (var value in ExperiencePresets.Gameplay)
                if (IsCampaignOption(value.Key))
                    rules = WithCampaignOption(rules, value.Key, Mathf.RoundToInt(remake ? value.Remake : value.Original));
            return rules;
        }

        static bool CampaignCombatRule(string rule, string id) =>
            GameHooks.SessionRule != null && GameHooks.SessionRule(rule, out bool on)
                ? on : CampaignOption(Session.GameRules, id) == 1;

        // ---- gameplay ----------------------------------------------------------------------------------------
        public static bool AutoShieldInjection { get => GetBool("autoShieldInjection", true); set => SetBool("autoShieldInjection", value); }
        /// <summary>The launch / arrival camera (LevelScript's start sequence); off = straight to the chase camera.</summary>
        /// <summary>VR flight: the cockpit's grabbable stick and throttle (Vr.VrControls) instead of only the controllers as a gamepad.</summary>
        public static bool VrGrabControls { get => GetBool("vrGrabControls", false); set => SetBool("vrGrabControls", value); }
        /// <summary>Whether the one-time first-flight VR grab hint has been shown.</summary>
        public static bool VrGrabHintShown { get => GetBool("vrGrabHintShown", false); set => SetBool("vrGrabHintShown", value); }
        /// <summary>VR: the ship-fixed aim marker and its scanner / travel status.</summary>
        public static bool VrAimReticle { get => GetBool("vrAimReticle", true); set => SetBool("vrAimReticle", value); }
        /// <summary>The launch / arrival fly-in camera (off in VR: a moving outside camera is a motion-sickness trigger).</summary>
        public static bool LaunchCamera { get => GetBool("launchCamera", true) && !VrFlags.Enabled; set => SetBool("launchCamera", value); }
        /// <summary>Remake: the ship flies into the hangar after docking and out of it when launching (HangarFlight).</summary>
        public static bool HangarFlights { get => GetBool("hangarFlights", false); set => SetBool("hangarFlights", value); }
        /// <summary>Remake: the tutorial popups (the flight hints, the stations' first-visit help, the map and hangar hints;
        /// FlightHints, StationMenu, HangarWindow). Off by default; a new game asks (MainMenu.StartGame). While off, a hint is
        /// not marked as shown, so turning it on later still shows it once.</summary>
        public static bool TutorialHints { get => CampaignRule(R.Tutorials, SavedGameRules.Tutorials); set => SetSavedRule(SavedGameRules.Tutorials, value); }
        /// <summary>Informer missions (#28): false = the remake's rule (once the spy is dead, other deaths in its orbit no
        /// longer spoil the mission); true = the original's (PlayerFighter::update 0xf1c8c: any other ship dying before the
        /// docking fails it, even after the spy). A session rule (NetRules).</summary>
        public static bool InformerOriginalRule { get => Rule(R.InformerOriginalRule, "informerOriginalRule", true); set => SetRule(R.InformerOriginalRule, "informerOriginalRule", value); }
        /// <summary>The ship lock as the original picks it (Radar::draw: the first ship of the list in the box, any faction,
        /// and any completed lock replaces the old one), the default (ExperienceOriginal); off = the remake's smarter lock (CombatRadar).</summary>
        public static bool OriginalTargetLock { get => GetBool("originalTargetLock", true); set => SetBool("originalTargetLock", value); }
        /// <summary>Remake, with the smarter lock: while a hostile ship is locked and alive no neutral or friendly ship becomes
        /// a lock candidate (CombatRadar); on by default, the smarter lock's behaviour before it was its own option. Off: the
        /// priority alone (hostile first, then the nearest), so a neutral ship can be scanned while an enemy is locked.</summary>
        public static bool KeepEnemyLock { get => GetBool("keepEnemyLock", true); set => SetBool("keepEnemyLock", value); }
        /// <summary>Remake mods: how often an NPC fighter flies one of the mods' ships of its race (Modding.ModTraffic): 0 off,
        /// 1 10 %, 2 25 % (default), 3 50 %.</summary>
        /// <summary>Remake (EventRunnerEncounters): how often random encounters come: 0 off, 1 rare, 2 normal, 3 often.</summary>
        /// <summary>Remake (a player's suggestion, Discord 2026-11-14 "New wanted individuals"; WantedHunt): the Most Wanted
        /// criminals get threat tiers, tougher fights, escapes and new faces once a board is cleared. Off = the original's.</summary>
        public static bool WantedRework { get => Modding.ModContent.RemakeFeatureEnabled("disableWantedRework") && CampaignOption(Session.GameRules, "wantedRework") == 1; set => SetBool("wantedRework", value); }
        /// <summary>Remake (Discord "Random NPCs using jumpgates"): ships and convoys come and go through the orbit's jumpgate
        /// (World.TrafficGate). Per game, part of the remake extras (off in a vanilla game); in multiplayer the rules of the
        /// game running the orbit's traffic count.</summary>
        public static bool GateTraffic { get => Modding.ModContent.RemakeFeatureEnabled("disableGateTraffic") && HasSavedRule(SavedGameRules.GateTraffic); set => SetSavedRule(SavedGameRules.GateTraffic, value); }
        static bool NpcActivityDefault => Modding.ModContent.RemakeFeatureValue("npcActivityAmbientTraffic", 0) == 1;
        public static bool NpcActivityEnabled
        {
            get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.NpcActivity, out bool on) ? on : !NetSession.Active && GetBool("npcActivityEnabled", NpcActivityDefault);
            set => SetRule(R.NpcActivity, "npcActivityEnabled", value);
        }
        public static int RandomEncounters { get => CampaignOption(Session.GameRules, "randomEncounters"); set => Set("randomEncounters", Mathf.Clamp(value, 0, 3)); }
        public static int ModShipTraffic { get => Mathf.Clamp(Mathf.RoundToInt(Get("modShipTraffic", 2)), 0, 3); set => Set("modShipTraffic", Mathf.Clamp(value, 0, 3)); }
        public static float ModShipTrafficChance => ModShipTraffic switch { 1 => 0.1f, 2 => 0.25f, 3 => 0.5f, _ => 0f };
        /// <summary>The crate markers on a ship dying with cargo (Radar::draw, the original's; NpcShip.DyingWithCargo). Off
        /// (players' suggestion, for realism): no markers; aimed at, it is still salvage for the tractor beam.</summary>
        public static bool DyingCargoMarkers { get => GetBool("dyingCargoMarkers", true); set => SetBool("dyingCargoMarkers", value); }
        /// <summary>Remake (players' suggestion): NPC ships lose a cloaked target, fly to where they last saw it and go back to
        /// their routes (NpcShip.Pursuable). Off = the original: chased and aimed at, only not fired at. A session rule.</summary>
        public static bool CloakLosesPursuers { get => CampaignCombatRule(R.CloakLosesPursuers, "cloakLosesPursuers"); set => SetRule(R.CloakLosesPursuers, "cloakLosesPursuers", value); }
        /// <summary>Remake (GitHub #6): now and then a free-flight orbit holds a pirate outpost or a pirate boss with escorts
        /// (TrafficPlan.AddPirateEvent), each with a bounty. A session rule.</summary>
        /// <summary>Remake, experimental (OrbitScale, the user's request 2026-11-15): the stations, gates and other structures
        /// of an orbit at 1x..6x their size, the orbit grown around them (1 = the original; single player only). Read when
        /// an orbit is built: a change shows in the next one.</summary>
        /// <summary>Remake, experimental (the user's request, 2026-12-12; World.HyperJump, Data.HyperJumpTimeline): a planet jump
        /// is one flight into the next orbit, at most 8 s, with no load to wait for: "Activating hyperdrive.", the warp, the
        /// next orbit coming out of it. Off = the original's jump. Never into an orbit a script opens (Navigation.ScriptedArrival)
        /// nor in an arena. A presentation option (Cosmetics, on in both Fast and Fancy: ApplyPresentationPreset; a
        /// contributor's review of PR #423, 2026-12-12), each player's own in a session.</summary>
        public static bool SeamlessPlanetJump { get => GetBool("seamlessPlanetJump", true); set => SetBool("seamlessPlanetJump", value); }
        /// <summary>Remake (the user's request, 2026-12-18; World.WormholeView / WormholeRide): the Void's and the events' wormholes as a
        /// ball of bent space with the other region in it, flown through into the next orbit with no load to see. Off = the
        /// original's model and its cut to the next level. A presentation option (Cosmetics), each player's own in a session.</summary>
        public static bool SeamlessWormhole { get => GetBool("seamlessWormhole", true); set => SetBool("seamlessWormhole", value); }
        /// <summary>... and the ship computer's "Activating hyperdrive." (RADIO_0_12, text 1686) as it starts (the user, 2026-12-12;
        /// Sound > Effects, off by default).</summary>
        public static bool SeamlessJumpVoice { get => GetBool("seamlessJumpVoice", false); set => SetBool("seamlessJumpVoice", value); }
        public static float StationScale
        {
            get => Snap(Get("stationScale", 1f));
            set => Set("stationScale", Snap(value));
        }
        static float Snap(float v)
        {
            float best = 1f;
            foreach (var c in World.OrbitScale.Choices) if (Mathf.Abs(c - v) < Mathf.Abs(best - v)) best = c;
            return best;
        }
        public static bool RandomEvents { get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.RandomEvents, out bool on) ? on : HasSavedRule(SavedGameRules.RandomEvents); set => SetSavedRule(SavedGameRules.RandomEvents, value); }
        public static bool PirateOutposts
        {
            get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.PirateOutposts, out bool on)
                ? RandomEvents && !on : SavedGameRules.RandomEventPart(Session.GameRules, SavedGameRules.NoPirateOutposts, RandomEvents);
            // The session rules are opt-outs (nopirateoutposts…): the host turns one on to switch the part off.
            set { SetSavedRule(SavedGameRules.NoPirateOutposts, !value); GameHooks.RuleChangedByHost?.Invoke(R.PirateOutposts, !value); }
        }
        public static bool PirateActivityBoard
        {
            get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.PirateActivityBoard, out bool on)
                ? RandomEvents && !on : SavedGameRules.RandomEventPart(Session.GameRules, SavedGameRules.NoPirateActivityBoard, RandomEvents);
            set { SetSavedRule(SavedGameRules.NoPirateActivityBoard, !value); GameHooks.RuleChangedByHost?.Invoke(R.PirateActivityBoard, !value); }
        }
        public static bool LargeEvents
        {
            get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.LargeEvents, out bool on)
                ? RandomEvents && !on : SavedGameRules.RandomEventPart(Session.GameRules, SavedGameRules.NoLargeEvents, RandomEvents);
            set { SetSavedRule(SavedGameRules.NoLargeEvents, !value); GameHooks.RuleChangedByHost?.Invoke(R.LargeEvents, !value); }
        }
        /// <summary>Remake (players' suggestion): the Kaamo Club mechanics sell their upgrade again, the price doubling per
        /// level (LoungeChat.ModPrice); off = the original's one of each. Levels already fitted stay either way. A session
        /// rule.</summary>
        public static bool KaamoStacking { get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.KaamoStacking, out bool enabled) ? enabled : Session.StackKaamoUpgrades; set => Session.StackKaamoUpgrades = value; }
        /// <summary>Remake: with KaamoStacking, how many times one upgrade can be fitted to a ship (Session.MaxModLevel;
        /// 2..20, default 5). A session rule: the host's or the server's value in multiplayer (-kaamomaxlevel,
        /// "/set kaamomaxlevel").</summary>
        public static int KaamoMaxLevel
        {
            get => GameHooks.SessionKaamoLevel != null && GameHooks.SessionKaamoLevel(out int n) ? R.ClampKaamoLevel(n) : Session.KaamoUpgradeLimit;
            set
            {
                int v = R.ClampKaamoLevel(value);
                Session.KaamoUpgradeLimit = v;
                GameHooks.KaamoLevelChangedByHost?.Invoke(v);
            }
        }
        /// <summary>The player's own Kaamo upgrade limit (a player host's start, NetRules).</summary>
        public static int LocalKaamoLevel() => Session.KaamoUpgradeLimit;
        /// <summary>Remake (players' suggestion): a hull stored in the Kaamo Club keeps the items mounted on it (Hangar). A
        /// session rule.</summary>
        public static bool KaamoKeepsEquipment { get => Rule(R.KaamoKeepsEquipment, "kaamoKeepsEquipment", false); set => SetRule(R.KaamoKeepsEquipment, "kaamoKeepsEquipment", value); }
        /// <summary>Remake (players' suggestion): the Specter (44) and the Scimitar (49) have the U'tool built in
        /// (Ship::hasCloakIntegrated); a cloak mounted on them goes into that bay, replacing it, instead of taking an
        /// equipment slot (Hangar.HasCloakBay). Off = the original: it takes a slot. A session rule.</summary>
        public static bool CloakBay { get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.CloakBay, out bool on) ? on : HasSavedRule(SavedGameRules.CloakBay); set => SetSavedRule(SavedGameRules.CloakBay, value); }
        /// <summary>Remake (players' suggestion): an EMP hit on a cloaked or charging cloak ends it at once (PlayerCloak.Break,
        /// NpcCloak.Break): the player's, a Specter's, another player's. Off = the original: nothing ends a cloak early. A
        /// session rule.</summary>
        public static bool EmpBreaksCloak { get => CampaignCombatRule(R.EmpBreaksCloak, "empBreaksCloak"); set => SetRule(R.EmpBreaksCloak, "empBreaksCloak", value); }
        /// <summary>Remake (players' report, 2026-11-04: bombs going off at launch): a bomb's contact fuse arms only once it
        /// has flown Gun.BombArmingUnits (Gun.BombArmed); a second press still sets it off at once. Off = the original: any
        /// ship's hit cube (a fighter's +-1000 units) ignites it from the launch, so an enemy near the nose blew it up in
        /// front of the player.</summary>
        public static bool BombArming { get => GetBool("bombArming", false); set => SetBool("bombArming", value); }
        /// <summary>Remake (a players' request): the player's own bomb, mine and shock blasts hurt the player's ship on every
        /// difficulty (WeaponSystem.OnIgnited). Off = the original: only on Extreme (BombGun::update's hardcore check).</summary>
        public static bool OwnBlastDamage { get => GetBool("ownBlastDamage", false); set => SetBool("ownBlastDamage", value); }
        /// <summary>Remake option (a Discord request, 2026-12-01: "mount on all hardpoints"): one kind of missile on several
        /// secondary hardpoints, their rounds shared and fired in turn (PR #376's rule, Hangar.DuplicateSecondaryMountAllowed).
        /// Single player only: in a session a mod's "multipleSecondaryMounts" decides, as for everyone.</summary>
        public static bool SpreadSecondaries { get => !NetSession.Active && GetBool("spreadSecondaries", false); set => SetBool("spreadSecondaries", value); }
        /// <summary>A missile may go on several secondary hardpoints: a mod says so, or the option above.</summary>
        public static bool MultipleSecondaryMounts => Modding.ModContent.MultipleSecondaryMountsEnabled || SpreadSecondaries;
        /// <summary>Remake (players' request 2026-11-10, the scanner thread): a mark where the primaries' shots meet the locked
        /// ship (UI.CombatView, TurretTargeting.Intercept). Off = the original: aim by eye.</summary>
        public static bool TargetLead { get => GetBool("targetLead", false); set => SetBool("targetLead", value); }
        /// <summary>Remake (players' report, 2026-10-17: a raider group ignored the patrols beside it and shredded the
        /// player): an NPC fighter takes the nearest hostile target in its box, the player a little likelier, and spreads out
        /// over the targets (NpcShip.UpdateSmartTargeting, NpcTargetRules). Off (default since 2026-10-18, #121: players found
        /// the fights too easy) = the original: the player first. A session rule.</summary>
        public static bool SmarterNpcTargeting { get => Rule(R.SmarterNpcTargeting, "smarterNpcTargeting", false); set => SetRule(R.SmarterNpcTargeting, "smarterNpcTargeting", value); }
        /// <summary>Remake (players' request 2026-10-24): fighters without a secondary of their own carry rockets or missiles
        /// at the difficulty's share (World.NpcShip.NpcMissileShare / NpcMissileItem). Off = the original: only the Wanted
        /// ships and Harval. A session rule.</summary>
        public static bool NpcMissiles { get => CampaignCombatRule(R.NpcMissiles, "npcMissiles"); set => SetRule(R.NpcMissiles, "npcMissiles", value); }
        /// <summary>Remake (players' request 2026-10-20): fighters without a shield of their own get one of a third of their
        /// hull, recharging in 20 s (World.NpcShip.NpcShield). Off = the original: NPCs have hull only. A session rule.</summary>
        public static bool NpcShields { get => CampaignCombatRule(R.NpcShields, "npcShields"); set => SetRule(R.NpcShields, "npcShields", value); }
        /// <summary>Remake (players' request 2026-10-20, "Static NPC ship & Loot scaling"): NPCs in ordinary orbits are as strong
        /// as their system is dangerous, not as the player's level, and Risky / Dangerous systems drop better loot (Flight.NpcTables
        /// .NpcRank / RollLoot). Off = the original: NPCs follow the player's level. A session rule.</summary>
        public static bool SystemScaling { get => CampaignCombatRule(R.SystemScaling, "systemScaling"); set => SetRule(R.SystemScaling, "systemScaling", value); }
        /// <summary>Remake (the multiplayer career, Data.Career): the career's perks and ship mastery change the ships' stats.
        /// Off = renown, ranks and contracts only (even PvP). A session rule.</summary>
        public static bool CareerPerks { get => Rule(R.CareerPerks, "careerPerks", true); set => SetRule(R.CareerPerks, "careerPerks", value); }
        /// <summary>Remake (the multiplayer career): medals are awarded in sessions too, kept in the profile. Off = the
        /// remake's earlier rule, none in sessions. A session rule.</summary>
        public static bool SessionMedals { get => Rule(R.SessionMedals, "sessionMedals", true); set => SetRule(R.SessionMedals, "sessionMedals", value); }
        /// <summary>Remake (multiplayer, Data.FactionBounties): a race posts bounties on pilots who destroyed many of its ships
        /// at enemy standing, paid to the player who destroys them. A session rule.</summary>
        public static bool FactionBounties { get => Rule(R.FactionBounties, "factionBounties", true); set => SetRule(R.FactionBounties, "factionBounties", value); }
        /// <summary>Remake (players' request 2026-11-13, lasers in PvP): the beams' auto-aim (WeaponSystem.BeamTarget) takes
        /// other players' ships too. On = as before (the original has no players); a session rule, set by the host.</summary>
        public static bool BeamAimPlayers { get => Rule(R.BeamAimPlayers, "beamAimPlayers", true); set => SetRule(R.BeamAimPlayers, "beamAimPlayers", value); }
        /// <summary>Remake (players' suggestion): the capital ships fight back (World.CapitalShips): escorts, stronger turrets,
        /// a killable carrier and Vossk battleship with loot, the carrier's Inflicts and its resupply dock. Off = the original.
        /// A session rule.</summary>
        public static bool CapitalShips { get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.CapitalShips, out bool on) ? on : HasSavedRule(SavedGameRules.CapitalShips); set => SetSavedRule(SavedGameRules.CapitalShips, value); }
        /// <summary>Remake (players' report, 2026-10-17: since the mesh collision the fighters were hard to hit): Options >
        /// Gameplay "Ship collision", SessionRules.CollisionExact / Mixed / Original. Exact: every hull on its real shape
        /// (Flight.HullCollision). Mixed (the Remake experience): the ships a player can fly on the original's hit cube and collision
        /// sphere (HullBody.flyableShip), freighters, capital ships, stations, gates, turrets and objects on their real
        /// shape. Original: no mesh collision at all, the original's boxes, spheres and cubes everywhere. A session rule (the
        /// host's or the server's, -shipcollision; two rule bits, SessionRules.CollisionOf). The old toggle's key
        /// (preciseShipCollision, on = Exact) is read until the mode is set. Android's default is Original (2026-10-22: no
        /// hull meshes cooked or synced, HullCollision).</summary>
        public static int ShipCollision
        {
            get
            {
                if (GameHooks.SessionRule != null && GameHooks.SessionRule(R.PreciseShipCollision, out bool precise)
                    && GameHooks.SessionRule(R.OriginalCollision, out bool original))
                    return original ? R.CollisionOriginal : precise ? R.CollisionExact : R.CollisionMixed;
                return LocalCollision;
            }
            set
            {
                int mode = Mathf.Clamp(value, R.CollisionExact, R.CollisionOriginal);
                Set("shipCollision", mode);
                GameHooks.RuleChangedByHost?.Invoke(R.PreciseShipCollision, mode == R.CollisionExact);
                GameHooks.RuleChangedByHost?.Invoke(R.OriginalCollision, mode == R.CollisionOriginal);
            }
        }
        /// <summary>Remake (the GoF3 roadmap's G6): Options > Gameplay "NPC dogfighting", SessionRules.DogfightOriginalMode /
        /// DogfightModHulls (default) / DogfightAll: GoF2's way everywhere, Galaxy on Fire 3's (Flight.Gof3Dogfight: attack runs,
        /// veering off, teasing, chasing, leading shots, evasive rolls) for the mod hulls that ask for it ("traffic": { "ai":
        /// "gof3" }), or for every fighter; since 2026-11-06 also EVERSPACE 2's (Flight.Es2Dogfight: attack runs beside the target,
        /// gaining distance, tailed evasion, fleeing at 20 % hull) for every fighter ("ES2 for all", DogfightEs2All) or the hulls
        /// with "ai": "es2". A session rule (three bits, SessionRules.DogfightOf).</summary>
        public static int NpcDogfight
        {
            get
            {
                if (GameHooks.SessionRule != null && GameHooks.SessionRule(R.DogfightOriginal, out bool original)
                    && GameHooks.SessionRule(R.DogfightEvery, out bool every) && GameHooks.SessionRule(R.DogfightEs2, out bool es2))
                    return original ? R.DogfightOriginalMode : es2 ? R.DogfightEs2All : every ? R.DogfightAll : R.DogfightModHulls;
                return LocalDogfight;
            }
            set
            {
                int mode = Mathf.Clamp(value, R.DogfightOriginalMode, R.DogfightEs2All);
                Set("npcDogfight", mode);
                GameHooks.RuleChangedByHost?.Invoke(R.DogfightOriginal, mode == R.DogfightOriginalMode);
                GameHooks.RuleChangedByHost?.Invoke(R.DogfightEvery, mode == R.DogfightAll);
                GameHooks.RuleChangedByHost?.Invoke(R.DogfightEs2, mode == R.DogfightEs2All);
            }
        }
        static int LocalDogfight => Mathf.Clamp(Mathf.RoundToInt(Get("npcDogfight", R.DefaultDogfight)), R.DogfightOriginalMode, R.DogfightEs2All);
        /// <summary>Remake (2026-11-06): Options > Gameplay "NPC aiming": EVERSPACE 2's (Flight.Es2Aim: NPC fighters lead their
        /// shots, a new aim point every 0.2 s on Normal (Easy 1.3x, Hard 0.5x, Extreme 0.25x as long), a smooth miss of 0.1 deg;
        /// with Flight.Es2Director: of a crowd on one player about 6 shoot at a time) instead of GoF2's (at the centre, no
        /// lead). Off (default) = the original. A session rule, apart from "NPC dogfighting".</summary>
        public static bool Es2Aiming { get => Rule(R.Es2Aiming, "es2Aiming", false); set => SetRule(R.Es2Aiming, "es2Aiming", value); }
        /// <summary>Remake (2026-11-06): Options > Gameplay "EVERSPACE 2 NPC flight": NPC ships fly on EVERSPACE 2's physics
        /// (Flight.Es2NpcFlight: turn rates that ramp up and coast out of turns, a velocity that accelerates, brakes and drifts,
        /// path tests that steer round asteroids, stations and other obstacles) at GoF2's top speed and turn rate, instead of
        /// GoF2's (the heading nudged toward the goal at a constant speed, through asteroids). Off (default) = the original. A
        /// session rule.</summary>
        public static bool Es2NpcFlight { get => Rule(R.Es2NpcFlight, "es2NpcFlight", false); set => SetRule(R.Es2NpcFlight, "es2NpcFlight", value); }


        /// <summary>Native 6DOF combat for eligible fighters. Multiplayer hosts choose this for the session.</summary>
        public static bool SmepFighterAi { get => Rule(R.SmepFighterAi, "smepFighterAi", false); set => SetRule(R.SmepFighterAi, "smepFighterAi", value); }
        static int LocalCollision
        {
            get
            {
                float v = Get("shipCollision", -1f);
                if (v < -0.5f) return GetBool("preciseShipCollision", false) ? R.CollisionExact : R.CollisionOriginal;   // the Original experience (Android's default before it too)
                return Mathf.Clamp(Mathf.RoundToInt(v), R.CollisionExact, R.CollisionOriginal);
            }
        }
        /// <summary>The Gameplay options that change how the game plays are the session's in multiplayer (NetRules), else the
        /// player's own.</summary>
        static bool Rule(string rule, string key, bool fallback) => GameHooks.SessionRule != null && GameHooks.SessionRule(rule, out bool on) ? on : GetBool(key, fallback);
        static void SetRule(string rule, string key, bool value) { SetBool(key, value); GameHooks.RuleChangedByHost?.Invoke(rule, value); }
        /// <summary>The player's own values of the session rules (a player host's start, NetRules).</summary>
        static bool CampaignRule(string rule, RuleSet savedRule)
        {
            if (!NetSession.SessionGame) return HasSavedRule(savedRule);
            return GameHooks.SessionRule != null && GameHooks.SessionRule(rule, out bool on) && on;
        }

        public static bool MountedAmmoCargo
        {
            get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.MountedAmmoCargo, out bool on) ? on : HasSavedRule(SavedGameRules.MountedAmmoCargo);
            set { SetSavedRule(SavedGameRules.MountedAmmoCargo, value); GameHooks.RuleChangedByHost?.Invoke(R.MountedAmmoCargo, value); }
        }

        public static bool HullEmpResistance
        {
            get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.HullEmpResistance, out bool on) ? on : HasSavedRule(SavedGameRules.HullEmpResistance);
            set { SetSavedRule(SavedGameRules.HullEmpResistance, value); GameHooks.RuleChangedByHost?.Invoke(R.HullEmpResistance, value); }
        }

        static bool HasSavedRule(RuleSet rule) => Session.GameRules.HasAny(rule);
        static void SetSavedRule(RuleSet rule, bool on) => Session.GameRules = Session.GameRules.With(rule, on);
        internal static bool LegacyKaamoStacking => GetBool("kaamoStacking", false);
        internal static int LegacyKaamoLimit => R.ClampKaamoLevel(Mathf.RoundToInt(Get("kaamoMaxLevel", R.DefaultKaamoLevel)));
        internal static bool LegacyKaamoCardAvailable => Mathf.RoundToInt(Get("kaamoVip", KaamoVipOff)) != KaamoVipOff;
        internal static RuleSet LegacySaveRules()
        {
            var rules = SavedGameRules.None;
            if (GetBool("pirateEvents", false)) rules |= SavedGameRules.RandomEvents;
            if (GetBool("capitalShips", false)) rules |= SavedGameRules.CapitalShips;
            if (GetBool("derelictWrecks", false)) rules |= SavedGameRules.DerelictWrecks;
            if (GetBool("cloakBay", false)) rules |= SavedGameRules.CloakBay;
            if (GetBool("blueprintAutocomplete", false)) rules |= SavedGameRules.BlueprintAutocomplete;
            if (GetBool("khadorSlipstream", false)) rules |= SavedGameRules.KhadorSlipstream;
            if (GetBool("tutorialHints", false)) rules |= SavedGameRules.Tutorials;
            return rules;
        }
        public static RuleSet LocalRules()
        {
            var m = RuleSet.Empty;
            if (HasSavedRule(SavedGameRules.MountedAmmoCargo)) m |= R.MountedAmmoCargo;
            if (HasSavedRule(SavedGameRules.HullEmpResistance)) m |= R.HullEmpResistance;
            if (GetBool("cloakLosesPursuers", false)) m |= R.CloakLosesPursuers;
            if (HasSavedRule(SavedGameRules.RandomEvents)) m |= R.RandomEvents;
            if (!PirateOutposts && HasSavedRule(SavedGameRules.RandomEvents)) m |= R.PirateOutposts;
            if (!PirateActivityBoard && HasSavedRule(SavedGameRules.RandomEvents)) m |= R.PirateActivityBoard;
            if (!LargeEvents && HasSavedRule(SavedGameRules.RandomEvents)) m |= R.LargeEvents;
            if (HasSavedRule(SavedGameRules.CapitalShips)) m |= R.CapitalShips;
            if (GetBool("informerOriginalRule", true)) m |= R.InformerOriginalRule;
            if (Session.StackKaamoUpgrades) m |= R.KaamoStacking;
            if (GetBool("kaamoKeepsEquipment", false)) m |= R.KaamoKeepsEquipment;
            if (HasSavedRule(SavedGameRules.CloakBay)) m |= R.CloakBay;
            if (GetBool("empBreaksCloak", false)) m |= R.EmpBreaksCloak;
            if (GetBool("smarterNpcTargeting", false)) m |= R.SmarterNpcTargeting;
            if (GetBool("npcMissiles", false)) m |= R.NpcMissiles;
            if (GetBool("npcShields", false)) m |= R.NpcShields;
            if (GetBool("systemScaling", false)) m |= R.SystemScaling;
            if (GetBool("careerPerks", true)) m |= R.CareerPerks;
            if (GetBool("sessionMedals", true)) m |= R.SessionMedals;
            if (GetBool("sessionCrew", true)) m |= R.SessionCrew;
            if (GetBool("sessionFacilities", true)) m |= R.SessionFacilities;
            if (GetBool("factionBounties", true)) m |= R.FactionBounties;
            if (GetBool("beamAimPlayers", true)) m |= R.BeamAimPlayers;
            if (GetBool("es2Aiming", false)) m |= R.Es2Aiming;
            if (GetBool("es2NpcFlight", false)) m |= R.Es2NpcFlight;
            if (GetBool("smepFighterAi", false)) m |= R.SmepFighterAi;
            if (GetBool("npcActivityEnabled", NpcActivityDefault)) m |= R.NpcActivity;
            if (HasSavedRule(SavedGameRules.DerelictWrecks)) m |= R.DerelictWrecks;
            return R.WithDogfight(R.WithCollision(m, LocalCollision), LocalDogfight);
        }
        /// <summary>DialogueWindow::update: with voice, turn the page once the line has ended.</summary>
        public static bool AutoAdvanceDialogue { get => GetBool("autoAdvanceDialogue", true); set => SetBool("autoAdvanceDialogue", value); }
        /// <summary>CLAUDE.md "Blueprints": paid ingredient completion is an explicit opt-in.</summary>
        public static bool BlueprintAutocomplete { get => CampaignRule(R.BlueprintAutocomplete, SavedGameRules.BlueprintAutocomplete); set => SetSavedRule(SavedGameRules.BlueprintAutocomplete, value); }
        /// <summary>Remake: a conversation in flight leaves the game running (Navigation.ConversationRuns: the controls stop,
        /// nothing fires, the story level holds); off = the original's pause (MGame::OnUpdate halts for the dialogue window).</summary>
        public static bool PlayOnInConversations { get => GetBool("playOnInConversations", false); set => SetBool("playOnInConversations", value); }
        /// <summary>Remake: single player's held fast-forward as multiplayer's cruise (Navigation.Cruise: only the player's ship
        /// flies 5x, the world keeps its pace); off = the original's time speedup (the whole game 5x). Multiplayer always cruises.</summary>
        public static bool FastForwardCruise { get => GetBool("fastForwardCruise", false); set => SetBool("fastForwardCruise", value); }
        public static bool HostileAutopilotFastForward { get => GetBool("hostileAutopilotFastForward", false); set => SetBool("hostileAutopilotFastForward", value); }
        /// <summary>Remake (#354's turret aiming, behind a switch 2026-11-19): turrets turn straight onto the target at their
        /// rates, fire within 0.14 deg and lead where it will be when the shot arrives (its measured speed, the nearest point
        /// of its hull; TurretTargeting.LeadPoint); off = the original's (TurretAim.Step's fixed-rate steps and 0.05 dead
        /// zone, the position + heading x 1500 lead; PlayerTurret::handleRotation).</summary>
        public static bool TurretLeadAim { get => GetBool("turretLeadAim", false); set => SetBool("turretLeadAim", value); }
        /// <summary>Remake (#336 / #302, behind a switch 2026-11-19): free look zooms out to 70,000 units (the original's 20,000)
        /// and the lock picks the ship nearest the middle of the view instead of the ship's own crosshair.</summary>
        public static bool RemakeFreeLook { get => GetBool("remakeFreeLook", false); set => SetBool("remakeFreeLook", value); }
        /// <summary>Remake (#340, behind a switch 2026-11-19): the emergency shield's PC version look (EnergyShield.fx: two
        /// energy bands, the screen pushed 250 / 200 px) and the cloak's refraction bent half as far (finer at today's
        /// resolutions); off = the phone original's (150 px, no bands; the cloak's 100 / 75 px). Shader global _GoF2RemasteredFx.</summary>
        public static bool RemasteredEffects { get => GetBool("remasteredEffects", false); set => SetBool("remasteredEffects", value); }
        /// <summary>Remake (Discord, BlackSrarzOP, 2026-11-04: "remove the prompt when auto traveling past a jumpgate"): the
        /// autopilot reaching the gate with a destination set (Session.ProgrammedStation elsewhere) jumps on toward it
        /// (SystemJump.DockToStream); off = the original's "Destination: X / Travel to this station?" (MGame::dockEvent). A
        /// utility, on by default, not in the game experience presets.</summary>
        public static bool AutoJumpgate { get => GetBool("autoJumpgate", true); set => SetBool("autoJumpgate", value); }
        /// <summary>Remake: the base game's Khador Slipstream (gof2:khador_slipstream, Shop.SlipstreamOff); off = the game without
        /// it: Khador doesn't offer its blueprint and a mounted one neither cruises nor leaves the system. Mod drives keep theirs.</summary>
        public static bool KhadorSlipstream { get => CampaignRule(R.KhadorSlipstream, SavedGameRules.KhadorSlipstream); set => SetSavedRule(SavedGameRules.KhadorSlipstream, value); }
        /// <summary>Remake (Data.Recapture): bar visitors offer Recapture missions (with CapitalShips too). Off: the original's freelance roll.</summary>
        public static bool RecaptureMissions { get => Modding.ModContent.RemakeFeatureEnabled("disableRecapture") && HasSavedRule(SavedGameRules.Recapture); set => SetSavedRule(SavedGameRules.Recapture, value); }
        /// <summary>Remake (players' request 2026-10-28, the user's 2026-11-29): the base game's Ka'ruuk stasis cradle
        /// (gof2:karuuk, Shop.CradleOff), Vossk shops' equipment that slows the volatile goods' build-up; off = the game
        /// without it: no shop or loot has it and a mounted one does nothing. Chosen per game, like the Slipstream.</summary>
        public static bool StasisCradle { get => HasSavedRule(SavedGameRules.StasisCradle); set => SetSavedRule(SavedGameRules.StasisCradle, value); }
        /// <summary>Remake (Discord "Conflict zones and invasions", 2026-12): the fleet battles (Capital ships rule) as known
        /// conflict zones, most often on the Terran-Vossk front, marked on the star map (Data.ConflictZones); off = the 3 %
        /// roll per orbit. Per game, part of the remake extras; single player only (a session keeps the roll).</summary>
        public static bool ConflictZones { get => Modding.ModContent.RemakeFeatureEnabled("disableConflictZones") && HasSavedRule(SavedGameRules.ConflictZones); set => SetSavedRule(SavedGameRules.ConflictZones, value); }
        /// <summary>Remake (2026-12-01): the base game's Masquerade cargo spoofers (Data.CargoSpoof); off = the game without
        /// them: no shop or loot has them (CargoSpoof.Off) and a mounted one fools no scan (CargoSpoof.ChanceOf). Per game; in a
        /// session each pilot's own game's rule (it only changes what that pilot's hold shows).</summary>
        public static bool CargoSpoofer { get => Modding.ModContent.RemakeFeatureEnabled("disableCargoSpoofer") && HasSavedRule(SavedGameRules.CargoSpoofer); set => SetSavedRule(SavedGameRules.CargoSpoofer, value); }
        /// <summary>Remake (the user's design 2026-11-29): the crew (Data.Crew): bar pilots kept, equipped and paid by flight
        /// time, who level up and die for good; off = the original's bar wingmen only. Per game; single player only.</summary>
        /// <summary>Remake (the user's request 2026-11-30, crew in multiplayer): in a session the session's rule "crew" (on by
        /// default; the crew fly as the player's wingmen, which every game already sees), else the game's own rule.</summary>
        public static bool CrewRule { get => Modding.ModContent.CrewRules.enabled && (NetSession.Active ? Rule(R.SessionCrew, "sessionCrew", true) : HasSavedRule(SavedGameRules.Crew)); set => SetSavedRule(SavedGameRules.Crew, value); }
        /// <summary>Remake (the user's request 2026-11-30: "behind a setting, so players who want the original still can"):
        /// station facilities (Data.Facilities). Per game, part of the remake extras; in a session the session's rule
        /// "facilities" (on by default). Off: no Facility button; facilities already built stay saved and wait.</summary>
        public static bool FacilitiesRule { get => !Modding.ModContent.StationFacilitiesDisabled && (NetSession.Active ? Rule(R.SessionFacilities, "sessionFacilities", true) : HasSavedRule(SavedGameRules.Facilities)); set => SetSavedRule(SavedGameRules.Facilities, value); }
        /// <summary>Remake (players' wish, Discord 2026-10-18: freighter wrecks that keep turning up): now and then an orbit
        /// holds a derelict freighter to hack for its cargo (TrafficPlan.Build, Traffic.OnHackWon). A session rule (the
        /// orbit's runner rolls the wreck for everyone there); off = the original, whose only wrecks are the five hidden
        /// blueprints'.</summary>
        public static bool DerelictWrecks { get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.DerelictWrecks, out bool on) ? on : HasSavedRule(SavedGameRules.DerelictWrecks); set => SetSavedRule(SavedGameRules.DerelictWrecks, value); }
        /// <summary>'key''s value in 'experience' (ExperienceOriginal..ExperienceRemake).</summary>
        public static float ExperienceValue(int experience, string key) =>
            Experiences[Mathf.Clamp(experience, 0, Experiences.Length - 1)][Array.IndexOf(ExperienceKeys, key)];
        /// <summary>Independent complete policies: 0 Original, 1 Remake, 2 Custom. Tools and save difficulty are separate.</summary>
        public static bool CustomGameplayExperience => GetBool("gameplayExperienceCustom", true);
        public static bool CustomCosmeticExperience => GetBool("cosmeticExperienceCustom", true);
        public static void SelectCustomExperience(bool cosmetics) => SetBool(cosmetics ? "cosmeticExperienceCustom" : "gameplayExperienceCustom", true);
        public static void SelectCustomGameplayExperience() => SelectCustomExperience(false);
        public static int CurrentScopedExperience(bool cosmetics)
        {
            if (cosmetics ? CustomCosmeticExperience : CustomGameplayExperience) return 2;
            for (int choice = 0; choice < 2; choice++)
            {
                bool matches = true;
                foreach (var value in ExperiencePresets.ForScope(cosmetics))
                    if (!Mathf.Approximately(StoredScopedValue(value), value.ForChoice(choice)))
                    { matches = false; break; }
                if (matches) return choice;
            }
            return 2;
        }
        /// <summary>How many gameplay rules differ from the Original experience (the New game page's "n changed").</summary>
        public static int GameplayRulesChanged()
        {
            int n = 0;
            foreach (var value in ExperiencePresets.ForScope(false))
                if (!IsCampaignOption(value.Key) && !Mathf.Approximately(StoredScopedValue(value), value.Original)) n++;
            return n;
        }
        public static int CampaignOptionsChanged(RuleSet rules)
        {
            int n = 0;
            foreach (var value in ExperiencePresets.ForScope(false))
                if (IsCampaignOption(value.Key) && (value.Key != "crewCargoDrop" || rules.HasAny(SavedGameRules.Crew))
                    && !Mathf.Approximately(CampaignOption(rules, value.Key), value.Original)) n++;
            return n;
        }

        static float StoredScopedValue(ExperiencePresets.Value value) => value.Key switch
        {
            "shipCollision" => LocalCollision,
            "npcDogfight" => LocalDogfight,
            "kaamoMaxLevel" => LocalKaamoLevel(),
            _ => Get(value.Key, value.Original),
        };
        public static void ApplyScopedExperience(bool cosmetics, int choice)
        {
            if (choice == 2) { SelectCustomExperience(cosmetics); return; }
            if (choice < 0 || choice > 1) return;
            SetQuiet(cosmetics ? "cosmeticExperienceCustom" : "gameplayExperienceCustom", 0f);
            foreach (var value in ExperiencePresets.ForScope(cosmetics)) SetQuiet(value.Key, value.ForChoice(choice));
            if (!cosmetics) Modding.ModGameOptions.ResetSettings();
            PlayerPrefs.Save();
            if (!cosmetics) NotifyExperienceRules();
            RaiseChanged();
        }
        /// <summary>The welcome screen's combined choice, using the same complete policies as the scoped selectors.
        /// Cosmetic means Remake presentation with Original gameplay. Custom leaves both scopes unchanged.</summary>
        public static void ApplyExperience(int experience)
        {
            if (experience < 0 || experience >= Experiences.Length) return;
            ApplyScopedExperience(true, experience == ExperienceOriginal ? 0 : 1);
            ApplyScopedExperience(false, experience == ExperienceRemake ? 1 : 0);
            ApplyControlExperience(experience == ExperienceRemake ? 1 : 0);
        }

        static void ApplyControlExperience(int choice)
        {
            foreach (var value in ExperiencePresets.Controls) SetQuiet(value.Key, value.ForChoice(choice));
            PlayerPrefs.Save();
            RaiseChanged();
        }

        public static void ResetControlPreferences()
        {
            Reset(ControlsKeys);
            ApplyControlExperience(1);
        }
        static void NotifyExperienceRules()
        {
            var rules = LocalRules();
            foreach (string rule in new[] { R.InformerOriginalRule,
                                            R.KaamoKeepsEquipment, R.SmarterNpcTargeting,
                                            R.Es2Aiming, R.Es2NpcFlight, R.SmepFighterAi, R.DogfightOriginal, R.DogfightEvery, R.DogfightEs2 })
                GameHooks.RuleChangedByHost?.Invoke(rule, rules.Has(rule));
            int collision = LocalCollision;
            GameHooks.RuleChangedByHost?.Invoke(R.PreciseShipCollision, collision == R.CollisionExact);
            GameHooks.RuleChangedByHost?.Invoke(R.OriginalCollision, collision == R.CollisionOriginal);
            GameHooks.KaamoLevelChangedByHost?.Invoke(LocalKaamoLevel());
        }
        /// <summary>The combined explicitly selected policies, or Custom after manual scoped changes.</summary>
        public static int CurrentExperience()
        {
            int cosmetics = CurrentScopedExperience(true), gameplay = CurrentScopedExperience(false);
            if (cosmetics == 0 && gameplay == 0) return ExperienceOriginal;
            if (cosmetics == 1 && gameplay == 0) return ExperienceCosmetic;
            if (cosmetics == 1 && gameplay == 1) return ExperienceRemake;
            return ExperienceCustom;
        }
        /// <summary>An experience option as the player set it (its default when never set; the collision mode as read).</summary>
        static float StoredExperienceValue(string key) => key switch
        {
            "shipCollision" => LocalCollision,

            _ => Get(key, ExperienceValue(ExperienceOriginal, key)),
        };
        /// <summary>Once (Bootstrap, before any option is read): an install that was played before the Original experience
        /// became the default keeps what it played with: every experience option it never set is stored at its old default
        /// (Android's collision stays Original). This PR proposes Remake for both scopes on a fresh install.</summary>
        public static void MigrateExperienceDefaults()
        {
            if (PlayerPrefs.HasKey(Prefix + ExperienceVersionKey))
            {
                if (PlayerPrefs.GetFloat(Prefix + ExperienceVersionKey) >= ExperienceVersion) return;
                KeepPresetForAddedKeys();
                PlayerPrefs.SetFloat(Prefix + ExperienceVersionKey, ExperienceVersion);
                PlayerPrefs.Save();
                return;
            }
            if (PlayedBefore())
            {
                PlayerPrefs.SetFloat(Prefix + PlayedKey, 1f);
                for (int i = 0; i < ExperienceKeys.Length; i++)
                {
                    string key = ExperienceKeys[i];
                    if (PlayerPrefs.HasKey(Prefix + key)) continue;
                    float old = DefaultsBefore[i];
                    if (key == "shipCollision")
                        old = PlayerPrefs.HasKey(Prefix + "preciseShipCollision") && PlayerPrefs.GetFloat(Prefix + "preciseShipCollision") > 0.5f ? R.CollisionExact
                            : AndroidDefaults ? R.CollisionOriginal : old;
                    SetQuiet(key, old);
                }
            }
            else
            {
                ApplyScopedExperience(true, 1);
                ApplyScopedExperience(false, 1);
            }
            PlayerPrefs.SetFloat(Prefix + ExperienceVersionKey, ExperienceVersion);
            PlayerPrefs.Save();
            cache.Clear();
        }
        /// <summary>An install migrated before an experience option was added (AddedExperienceKeys): a player whose other
        /// experience options match a preset gets that preset's value for each new option never set, so the row keeps
        /// showing Remake (or Cosmetic) instead of turning Custom; anything else keeps the new option's default (the
        /// original's).</summary>
        static void KeepPresetForAddedKeys()
        {
            for (int e = 0; e < Experiences.Length; e++)
            {
                bool all = true;
                for (int i = 0; i < ExperienceKeys.Length && all; i++)
                {
                    string key = ExperienceKeys[i];
                    if (Array.IndexOf(AddedExperienceKeys, key) >= 0 && !PlayerPrefs.HasKey(Prefix + key)) continue;
                    all = Mathf.Approximately(StoredExperienceValue(key), Experiences[e][i]);
                }
                if (!all) continue;
                foreach (var key in AddedExperienceKeys)
                    if (!PlayerPrefs.HasKey(Prefix + key)) SetQuiet(key, Experiences[e][Array.IndexOf(ExperienceKeys, key)]);
                return;
            }

            // A profile selected under the complete policy can also need an added preference. Keep historical
            // matching above for old releases; never rewrite their stored rules to match today's policy.
            foreach (bool cosmetics in new[] { true, false })
            {
                if (cosmetics ? CustomCosmeticExperience : CustomGameplayExperience) continue;
                for (int choice = 0; choice < 2; choice++)
                {
                    bool matches = true;
                    foreach (var value in ExperiencePresets.ForScope(cosmetics))
                    {
                        if (Array.IndexOf(AddedExperienceKeys, value.Key) >= 0 && !PlayerPrefs.HasKey(Prefix + value.Key)) continue;
                        if (!Mathf.Approximately(StoredScopedValue(value), value.ForChoice(choice))) { matches = false; break; }
                    }
                    if (!matches) continue;
                    foreach (var value in ExperiencePresets.ForScope(cosmetics))
                        if (Array.IndexOf(AddedExperienceKeys, value.Key) >= 0 && !PlayerPrefs.HasKey(Prefix + value.Key))
                            SetQuiet(value.Key, value.ForChoice(choice));
                    break;
                }
            }
        }
        /// <summary>Any option set or any game saved: the install was played before.</summary>
        static bool PlayedBefore()
        {
            if (PlayerPrefs.HasKey(Prefix + "language")) return true;
            foreach (var group in new[] { SoundKeys, GraphicsKeys, ControlsKeys, GameplayKeys, CosmeticsKeys, ToolsKeys, AccessibilityKeys, LanguageKeys })
                foreach (var key in group)
                    if (PlayerPrefs.HasKey(Prefix + key)) return true;
            for (int i = 0; i < SaveGame.SlotCount; i++)
                if (SaveGame.Exists(i)) return true;
            return false;
        }
        /// <summary>Remake: the welcome screen (MainMenu.ShowWelcome) was seen; it shows once, on the first start.</summary>
        public static bool WelcomeShown { get => GetBool("welcomeShown", false); set => SetBool("welcomeShown", value); }
        /// <summary>The welcome screen's version of the install: false when it was played before (the screen then only points
        /// at the new row, the options kept).</summary>
        public static bool FreshInstall => !PlayerPrefs.HasKey(Prefix + PlayedKey);
        /// <summary>The VIP membership mode controls the upgrade discount only.</summary>
        public static int KaamoVipMode { get => Session.KaamoVipRule; set => Session.KaamoVipRule = value == KaamoVipOff ? KaamoVipOff : KaamoVipCard; }
        /// <summary>Free Kaamo storage tools, enabled by default and independent of membership.</summary>
        public static bool KaamoSpecialUiFeatures { get => GetBool("kaamoSpecialUiFeatures", true); set => SetBool("kaamoSpecialUiFeatures", value); }
        /// <summary>Remake (PR #282): the shop and storage list items by category, then tech level (Hangar.ShopItems); off
        /// (default) by item index, as the original's Item::mixItems.</summary>
        public static bool ShopByCategory { get => GetBool("shopByCategory", false); set => SetBool("shopByCategory", value); }
        /// <summary>Remake: the dialogue and radio text types in with pacing, shouting, actions and tinted names
        /// (TextReveal); off = the original's plain page at once.</summary>
        public static bool AnimatedDialogue { get => GetBool("animatedDialogue", false); set => SetBool("animatedDialogue", value); }
        /// <summary>The keyboard / controller hint rows of the HUDs (the touch controls always show).</summary>
        public static bool InputHints { get => GetBool("inputHints", false); set => SetBool("inputHints", value); }
        /// <summary>Remake (the user's wish 2026-11-29: "less in your face"): the station's "Level N · XP to level N+1" line and
        /// the level-up notices (UI.PlayerLevel); off hides them. The Status window still shows the level.</summary>
        public static bool ShowPlayerLevel { get => GetBool("showPlayerLevel", true); set => SetBool("showPlayerLevel", value); }
        /// <summary>Remake multiplayer (the user's request 2026-11-29: "chat via radio"): in flight, the other players' lines
        /// (this orbit, the squad, the faction, a whisper) also play in the radio box with their face (ChatView).</summary>
        public static bool ChatOnRadio { get => GetBool("chatOnRadio", true); set => SetBool("chatOnRadio", value); }
    }
}
