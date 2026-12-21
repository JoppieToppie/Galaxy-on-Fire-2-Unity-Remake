// NetRules.cs
// Remake: the Gameplay options that change how the game plays are one rule for the whole session. In a session every
// orbit's NPCs, loot and missions run in one player's game (the orbit authority, the mission runner) and the others see
// that game's result, so a rule each player picks for themselves would change with whoever runs the orbit. The host's
// (or a dedicated server's) values go to everyone in NetState (a RuleSet, by name); Settings' getters return the session's value
// while a session runs. A player host picks them with its own Gameplay options (and may change them while hosting, at
// once for everyone); a dedicated server with its command line and server settings (NetServerSettings). The options'
// rows are hidden for the other players. Options that only change what one player sees or how they steer (target lock,
// markers, cameras, dialogue, hints) stay each player's own.

using System.Collections.Generic;
using GoF2Remake.Data;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NetRules
    {
        public const string KhadorSlipstream = SessionRules.KhadorSlipstream;
        public const string BlueprintAutocomplete = SessionRules.BlueprintAutocomplete;
        public const string Tutorials = SessionRules.Tutorials;
        public const string KaamoUpgradesDisabled = SessionRules.KaamoUpgradesDisabled;
        public const string MountedAmmoCargo = SessionRules.MountedAmmoCargo, HullEmpResistance = SessionRules.HullEmpResistance;

        public const string CloakLosesPursuers = SessionRules.CloakLosesPursuers, RandomEvents = SessionRules.RandomEvents,
                         PirateOutposts = SessionRules.PirateOutposts, PirateActivityBoard = SessionRules.PirateActivityBoard,
                         LargeEvents = SessionRules.LargeEvents,
                         CapitalShips = SessionRules.CapitalShips, InformerOriginalRule = SessionRules.InformerOriginalRule,
                         KaamoStacking = SessionRules.KaamoStacking, KaamoKeepsEquipment = SessionRules.KaamoKeepsEquipment,
                         CloakBay = SessionRules.CloakBay, EmpBreaksCloak = SessionRules.EmpBreaksCloak,
                         SmarterNpcTargeting = SessionRules.SmarterNpcTargeting, PreciseShipCollision = SessionRules.PreciseShipCollision,
                         OriginalCollision = SessionRules.OriginalCollision, Es2Aiming = SessionRules.Es2Aiming,
                         Es2NpcFlight = SessionRules.Es2NpcFlight, DerelictWrecks = SessionRules.DerelictWrecks,
                         NpcMissiles = SessionRules.NpcMissiles, NpcShields = SessionRules.NpcShields,
                         BeamAimPlayers = SessionRules.BeamAimPlayers, SystemScaling = SessionRules.SystemScaling,
                         CareerPerks = SessionRules.CareerPerks, SessionMedals = SessionRules.SessionMedals, SessionCrew = SessionRules.SessionCrew,
                         SessionFacilities = SessionRules.SessionFacilities, FactionBounties = SessionRules.FactionBounties, SmepFighterAi = SessionRules.SmepFighterAi;

        /// <summary>One rule: its name (SessionRules; also the server setting's key), the command-line flag that sets it the
        /// other way from its default, the server window's label, and the option's default.</summary>
        public struct Rule
        {
            public string key, flag, label;
            public bool fallback;
        }

        public const string LegacyRandomEventsFlag = "-nopirateevents";

        public static readonly List<Rule> All = new List<Rule>
        {
            new Rule { key = MountedAmmoCargo, flag = "-ammocargo", label = "Mounted ammunition reserves cargo space", fallback = false },
            new Rule { key = HullEmpResistance, flag = "-hullemp", label = "Hull-based EMP resistance", fallback = false },
            new Rule { key = CloakLosesPursuers, flag = "-cloakhides", label = "Cloaked players shake off NPC pursuers", fallback = false },
            new Rule { key = RandomEvents, flag = "-norandomevents", label = "Random events", fallback = true },
            new Rule { key = PirateOutposts, flag = "-nopirateoutposts", label = "Pirate outposts and bosses", fallback = false },
            new Rule { key = PirateActivityBoard, flag = "-nopirateactivityboard", label = "Pirate activity board", fallback = false },
            new Rule { key = LargeEvents, flag = "-nolargeevents", label = "Large random events", fallback = false },
            new Rule { key = CapitalShips, flag = "-capitalships", label = "Capital ship enhancements", fallback = false },
            new Rule { key = InformerOriginalRule, flag = "-informeroriginal", label = "Informer missions: the original's rule", fallback = false },
            new Rule { key = KaamoStacking, flag = "-nokaamostacking", label = "Stackable Kaamo Club upgrades", fallback = true },
            new Rule { key = KaamoKeepsEquipment, flag = "-nokaamoequipment", label = "Stored ships keep their equipment", fallback = true },
            new Rule { key = CloakBay, flag = "-nocloakbay", label = "Cloak bay on cloaking ships", fallback = true },
            new Rule { key = EmpBreaksCloak, flag = "-noempcloak", label = "EMP breaks cloaks", fallback = true },
            new Rule { key = SmarterNpcTargeting, flag = "-smarttargeting", label = "Smarter NPC targeting", fallback = false },
            new Rule { key = Es2Aiming, flag = "-es2aiming", label = "EVERSPACE 2 NPC aiming", fallback = false },
            new Rule { key = Es2NpcFlight, flag = "-es2flight", label = "EVERSPACE 2 NPC flight", fallback = false },
            new Rule { key = DerelictWrecks, flag = "-derelicts", label = "Derelict freighters", fallback = false },
            new Rule { key = NpcMissiles, flag = "-npcmissiles", label = "Enemy fighters fire missiles", fallback = false },
            new Rule { key = NpcShields, flag = "-npcshields", label = "Enemy shields", fallback = false },
            new Rule { key = BeamAimPlayers, flag = "-nobeamaimpvp", label = "Beams auto-aim at players", fallback = true },
            new Rule { key = SystemScaling, flag = "-systemscaling", label = "Enemies by system danger", fallback = false },
            new Rule { key = CareerPerks, flag = "-nocareerperks", label = "Career perks and ship mastery", fallback = true },
            new Rule { key = SessionMedals, flag = "-nomedals", label = "Medals in sessions", fallback = true },
            new Rule { key = SessionCrew, flag = "-nocrew", label = "Crew pilots from the bars", fallback = true },
            new Rule { key = SessionFacilities, flag = "-nofacilities", label = "Station facilities", fallback = true },
            new Rule { key = KhadorSlipstream, flag = "-khadorslipstream", label = "Khador Slipstream", fallback = false },
            new Rule { key = BlueprintAutocomplete, flag = "-blueprintautocomplete", label = "Blueprint autocomplete", fallback = false },
            new Rule { key = Tutorials, flag = "-tutorials", label = "Tutorial popups", fallback = false },
            new Rule { key = KaamoUpgradesDisabled, flag = "-disablekaamoupgrades", label = "Disable Kaamo Club upgrades", fallback = false },
            new Rule { key = FactionBounties, flag = "-nofactionbounties", label = "Faction bounties on players", fallback = true },
            new Rule { key = SessionRules.NpcActivity, flag = "-alife", label = "A-Life and dynamic lounge jobs", fallback = false },
            new Rule { key = SmepFighterAi, flag = "-smepfighterai", label = "SMEP 6DOF fighter AI", fallback = false },
        };

        /// <summary>Every rule at its option's default (a dedicated server's start).</summary>
        public static RuleSet Defaults
        {
            get
            {
                var m = RuleSet.Empty;
                foreach (var r in All) if (r.fallback) m |= r.key;
                return m;
            }
        }

        /// <summary>The server's rules (NetGame.StartHost: the host's options; DedicatedServer.Boot: the defaults and the
        /// command line; NetServerSettings). NetState carries them.</summary>
        public static RuleSet Host { get; set; } = RuleSet.Empty;

        /// <summary>The session's value of a rule; false outside a session or before NetState has arrived (the player's own
        /// option then).</summary>
        public static bool TryGet(string rule, out bool on)
        {
            on = false;
            if (!NetGame.Active) return false;
            if (NetGame.IsServer) { on = Host.Has(rule); return true; }
            var s = NetState.Instance;
            if (s == null || !s.IsSpawned) return false;
            on = s.Rules.Has(rule);
            return true;
        }

        /// <summary>A player host changed its option while hosting: for everyone at once.</summary>
        public static void HostChanged(string rule, bool on)
        {
            if (!NetGame.IsServer) return;
            Set(rule, on);
        }

        /// <summary>Server: one rule on or off (NetServerSettings, HostChanged).</summary>
        public static void Set(string rule, bool on)
        {
            Host = Host.With(rule, on);
            NetState.Instance?.SetRules(Host);
        }

        // ---- the Kaamo upgrade limit: a number beside the rules ----

        public const string KaamoLevelKey = "kaamomaxlevel", KaamoLevelFlag = "-kaamomaxlevel",
                            KaamoLevelLabel = "Kaamo Club upgrade levels per ship";

        /// <summary>The server's Kaamo upgrade limit (Settings.KaamoMaxLevel; NetGame.StartHost: the host's option;
        /// DedicatedServer.Boot: -kaamomaxlevel, else the default). NetState carries it.</summary>
        public static int HostKaamoLevel { get; set; } = SessionRules.DefaultKaamoLevel;

        /// <summary>The session's Kaamo upgrade limit; false outside a session or before NetState has arrived.</summary>
        public static bool TryGetKaamoLevel(out int level)
        {
            level = 0;
            if (!NetGame.Active) return false;
            if (NetGame.IsServer) { level = HostKaamoLevel; return true; }
            var s = NetState.Instance;
            if (s == null || !s.IsSpawned || s.KaamoLevel <= 0) return false;
            level = s.KaamoLevel;
            return true;
        }

        /// <summary>Server: the Kaamo upgrade limit (NetServerSettings, HostKaamoLevelChanged).</summary>
        public static void SetKaamoLevel(int level)
        {
            HostKaamoLevel = SessionRules.ClampKaamoLevel(level);
            NetState.Instance?.SetKaamoLevel(HostKaamoLevel);
        }

        /// <summary>A player host changed its Kaamo upgrade limit while hosting: for everyone at once.</summary>
        public static void HostKaamoLevelChanged(int level)
        {
            if (NetGame.IsServer) SetKaamoLevel(level);
        }

        // ---- the flight model: a number beside the rules ----

        public const string FlightKey = "flightmodel", FlightFlag = "-flightmodel",
                            FlightLabel = "Flight model: gof2 (the game's), es2 (EVERSPACE 2 style) or player (each player's own)";

        /// <summary>The server's flight model (SessionRules.ParseFlight's values; NetGame.StartHost: SessionRules.DefaultFlight,
        /// each player's own; DedicatedServer.Boot: -flightmodel, else the default; an admin's /flightmodel or /set flightmodel). NetState carries
        /// it.</summary>
        public static int HostFlight { get; set; } = SessionRules.DefaultFlight;

        /// <summary>The session's flight model (SessionRules.PlayerFlight = each player's own); false outside a session or
        /// before NetState has arrived.</summary>
        public static bool TryGetFlight(out int style)
        {
            style = SessionRules.PlayerFlight;
            if (!NetGame.Active) return false;
            if (NetGame.IsServer) { style = HostFlight; return true; }
            var s = NetState.Instance;
            if (s == null || !s.IsSpawned || !s.FlightKnown) return false;
            style = s.FlightModel;
            return true;
        }

        /// <summary>Server: the flight model (NetServerSettings).</summary>
        public static void SetFlight(int style)
        {
            HostFlight = FlightStyles.IsFree(style) || style == SessionRules.PlayerFlight ? style : FlightStyles.Original;
            NetState.Instance?.SetFlightModel(HostFlight);
        }

        // ---- the ship collision mode: two rules, set as one setting ----

        public const string CollisionKey = "shipcollision", CollisionFlag = "-shipcollision", LegacyCollisionFlag = "-precisecollision",
                            CollisionLabel = "Ship collision: exact (every hull's real shape), mixed (fighters and players' ships on the original's boxes, the rest exact) or original (the original's boxes everywhere)";

        /// <summary>The server's ship collision mode (SessionRules.CollisionExact / Mixed / Original), in Host's rules
        /// PreciseShipCollision / OriginalCollision.</summary>
        public static int HostCollision => SessionRules.CollisionOf(Host);

        /// <summary>The collision mode requested by this session (false until a client has received NetState).</summary>
        public static bool TryGetCollision(out int mode)
        {
            mode = SessionRules.DefaultCollision;
            if (!NetGame.Active) return false;
            if (NetGame.IsServer) { mode = HostCollision; return true; }
            var s = NetState.Instance;
            if (s == null || !s.IsSpawned) return false;
            mode = SessionRules.CollisionOf(s.Rules);
            return true;
        }

        /// <summary>Server: the ship collision mode (NetServerSettings, DedicatedServer.Boot).</summary>
        public static void SetCollision(int mode)
        {
            Host = SessionRules.WithCollision(Host, mode);
            NetState.Instance?.SetRules(Host);
        }

        /// <summary>The options' rows: hidden for a player in someone else's session (the host decides).</summary>
        public static bool ClientLocked => NetGame.Active && !NetGame.IsServer;

        /// <summary>The rules a game keeps in its save since #383 (SavedGameRules, Session.StackKaamoUpgrades), not in Options.</summary>
        static readonly RuleSet CampaignCombatRules = RuleSet.Of(CloakLosesPursuers, EmpBreaksCloak, NpcMissiles, NpcShields, SystemScaling);

        public static readonly RuleSet SaveRules = RuleSet.Of(RandomEvents, CapitalShips, DerelictWrecks, CloakBay, KaamoStacking,
            KhadorSlipstream, BlueprintAutocomplete, Tutorials, KaamoUpgradesDisabled,
            MountedAmmoCargo, HullEmpResistance);

        /// <summary>A player host's start: its own options, but the save's rules from the co-op campaign's save
        /// ('coopSave'), else (free roam, a new campaign) the dedicated server's defaults; /set changes them in the session.
        /// Settings.LocalRules can't give these: the session start has just reset the game (NetGame.PrepareSession).</summary>
        public static RuleSet FromOptions(SaveData coopSave, out int kaamoLevel)
        {
            var localRules = Settings.LocalRules();
            var rules = localRules - SaveRules - CampaignCombatRules;
            kaamoLevel = SessionRules.DefaultKaamoLevel;
            if (coopSave == null) return rules | (Defaults & SaveRules) | (localRules & CampaignCombatRules);
            var c = SaveGame.ReadCampaignRules(coopSave);
            rules = rules.With(CloakLosesPursuers, Settings.CampaignOption(c.Rules, "cloakLosesPursuers") == 1)
                         .With(EmpBreaksCloak, Settings.CampaignOption(c.Rules, "empBreaksCloak") == 1)
                         .With(NpcMissiles, Settings.CampaignOption(c.Rules, "npcMissiles") == 1)
                         .With(NpcShields, Settings.CampaignOption(c.Rules, "npcShields") == 1)
                         .With(SystemScaling, Settings.CampaignOption(c.Rules, "systemScaling") == 1);
            if (c.Rules.HasAny(SavedGameRules.MountedAmmoCargo)) rules |= MountedAmmoCargo;
            if (c.Rules.HasAny(SavedGameRules.HullEmpResistance)) rules |= HullEmpResistance;
            if (c.Rules.HasAny(SavedGameRules.RandomEvents)) rules |= RandomEvents;
            if (!SavedGameRules.RandomEventPart(c.Rules, SavedGameRules.NoPirateOutposts, c.Rules.HasAny(SavedGameRules.RandomEvents))) rules |= PirateOutposts;
            if (!SavedGameRules.RandomEventPart(c.Rules, SavedGameRules.NoPirateActivityBoard, c.Rules.HasAny(SavedGameRules.RandomEvents))) rules |= PirateActivityBoard;
            if (!SavedGameRules.RandomEventPart(c.Rules, SavedGameRules.NoLargeEvents, c.Rules.HasAny(SavedGameRules.RandomEvents))) rules |= LargeEvents;
            if (c.Rules.HasAny(SavedGameRules.CapitalShips)) rules |= CapitalShips;
            if (c.Rules.HasAny(SavedGameRules.DerelictWrecks)) rules |= DerelictWrecks;
            if (c.Rules.HasAny(SavedGameRules.CloakBay)) rules |= CloakBay;
            if (c.Rules.HasAny(SavedGameRules.KhadorSlipstream)) rules |= KhadorSlipstream;
            if (c.Rules.HasAny(SavedGameRules.BlueprintAutocomplete)) rules |= BlueprintAutocomplete;
            if (c.Rules.HasAny(SavedGameRules.Tutorials)) rules |= Tutorials;
            if (c.UpgradeLimit == 0) rules |= KaamoUpgradesDisabled;
            else if (c.StackUpgrades) { rules |= KaamoStacking; kaamoLevel = SessionRules.ClampKaamoLevel(c.UpgradeLimit); }
            return rules;
        }
    }
}
