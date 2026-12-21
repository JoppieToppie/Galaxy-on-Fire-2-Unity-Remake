// SessionRules.cs
// The gameplay rules a multiplayer session decides for everyone (NetRules, GoF2.Net): their names (a session's rules are a
// RuleSet of them, sent as text; they were bits of one int until 2026-12-01), here so the options (Settings) can ask for
// the session's value through GameHooks.SessionRule. Each name is also the rule's server setting key (NetRules.All).

namespace GoF2Remake.Data
{
    public static class SessionRules
    {
        public const string KhadorSlipstream = "khadorslipstream";
        public const string BlueprintAutocomplete = "blueprintautocomplete";
        public const string Tutorials = "tutorials";
        public const string KaamoUpgradesDisabled = "disablekaamoupgrades";
        public const string MountedAmmoCargo = "ammocargo", HullEmpResistance = "hullemp";

        public const string CloakLosesPursuers = "cloakhides", RandomEvents = "randomevents", PirateOutposts = "nopirateoutposts",
                            PirateActivityBoard = "nopirateactivityboard", LargeEvents = "nolargeevents", CapitalShips = "capitalships",
                            InformerOriginalRule = "informeroriginal", KaamoStacking = "kaamostacking", KaamoKeepsEquipment = "kaamoequipment",
                            CloakBay = "cloakbay", EmpBreaksCloak = "empcloak", SmarterNpcTargeting = "smarttargeting",
                            PreciseShipCollision = "precisecollision", OriginalCollision = "originalcollision",
                            DogfightOriginal = "dogfightoriginal", DogfightEvery = "dogfightevery", Es2Aiming = "es2aiming",
                            DogfightEs2 = "dogfightes2", Es2NpcFlight = "es2flight", DerelictWrecks = "derelicts", NpcMissiles = "npcmissiles",
                            NpcShields = "npcshields", BeamAimPlayers = "beamaimpvp", SystemScaling = "systemscaling", CareerPerks = "careerperks",
                            SessionMedals = "medals", SessionCrew = "crew", SessionFacilities = "facilities", FactionBounties = "factionbounties", SmepFighterAi = "smepfighterai", NpcActivity = "alife";

        /// <summary>Remake (the GoF3 roadmap's G6; ES2's added 2026-11-06): how NPC fighters fight (Settings.NpcDogfight,
        /// Flight.Gof3Dogfight / Es2Dogfight), three rules: DogfightOriginal = GoF2's everywhere, DogfightEvery = GoF3's for every
        /// fighter, DogfightEs2 = EVERSPACE 2's for every fighter, none = the hulls' own (ships.json "traffic": { "ai": "gof3" /
        /// "es2" }; the default, so a session without the bits has it).</summary>
        public const int DogfightOriginalMode = 0, DogfightModHulls = 1, DogfightAll = 2, DogfightEs2All = 3, DefaultDogfight = DogfightModHulls;

        public static int DogfightOf(RuleSet rules) =>
            rules.Has(DogfightOriginal) ? DogfightOriginalMode : rules.Has(DogfightEs2) ? DogfightEs2All
            : rules.Has(DogfightEvery) ? DogfightAll : DogfightModHulls;

        public static RuleSet WithDogfight(RuleSet rules, int mode)
        {
            rules = rules.Without(DogfightOriginal).Without(DogfightEvery).Without(DogfightEs2);
            if (mode == DogfightOriginalMode) rules |= DogfightOriginal;
            else if (mode == DogfightAll) rules |= DogfightEvery;
            else if (mode == DogfightEs2All) rules |= DogfightEs2;
            return rules;
        }

        /// <summary>Remake: the ship collision mode (Settings.ShipCollision), carried in sessions by two rules:
        /// PreciseShipCollision = Exact, OriginalCollision = Original (it wins), neither = Mixed.
        /// Exact: every hull on its real shape (Flight.HullCollision). Mixed (default since 2026-10-17): the ships a player
        /// can fly on the original's hit cube and sphere, everything else on its real shape. Original: no mesh collision,
        /// every object on the original's boxes, spheres and cubes.</summary>
        public const int CollisionExact = 0, CollisionMixed = 1, CollisionOriginal = 2, DefaultCollision = CollisionMixed;

        public static int CollisionOf(RuleSet rules) =>
            rules.Has(OriginalCollision) ? CollisionOriginal : rules.Has(PreciseShipCollision) ? CollisionExact : CollisionMixed;

        public static RuleSet WithCollision(RuleSet rules, int mode)
        {
            rules = rules.Without(PreciseShipCollision).Without(OriginalCollision);
            if (mode == CollisionExact) rules |= PreciseShipCollision;
            else if (mode == CollisionOriginal) rules |= OriginalCollision;
            return rules;
        }

        /// <summary>A collision mode's name ("exact" / "precise", "mixed", "original" / "gof2"), -1 = none of them.</summary>
        public static int ParseCollision(string text)
        {
            switch ((text ?? "").Trim().ToLowerInvariant())
            {
                case "exact": case "precise": case "mesh": case "0": return CollisionExact;
                case "mixed": case "1": return CollisionMixed;
                case "original": case "gof2": case "2": return CollisionOriginal;
                default: return -1;
            }
        }

        public static string CollisionText(int mode) => mode == CollisionExact ? "exact" : mode == CollisionOriginal ? "original" : "mixed";

        /// <summary>Remake: the highest level of one Kaamo Club upgrade on a ship while stacking is on (Settings.KaamoMaxLevel,
        /// Session.MaxModLevel); a number, so the session carries it beside the bits (NetRules.HostKaamoLevel). 5 by default; 10 was the
        /// players' feedback of 2026-10 (45 equipment slots on a Cronus uncapped); 1 would be stacking off.</summary>
        public const int DefaultKaamoLevel = 5, MinKaamoLevel = 2, MaxKaamoLevel = 20;

        public static int ClampKaamoLevel(int level) => level < MinKaamoLevel ? MinKaamoLevel : level > MaxKaamoLevel ? MaxKaamoLevel : level;

        /// <summary>Remake: the flight model a session flies (NetRules.HostFlight): FlightStyles.Original ("gof2", the game's;
        /// one model for everyone keeps PvP fair: players flying the other one had other turn rates, strafing and drift),
        /// FlightStyles.Free ("es2", EVERSPACE 2 style) for everyone, or PlayerFlight ("player" / "any" / "unrestricted") =
        /// each player's own option, the default since 2026-10-17 (the user: the players choose the flight model they want;
        /// it was gof2).</summary>
        public const int PlayerFlight = -1, DefaultFlight = PlayerFlight;

        /// <summary>A flight model's name ("gof2" / "original", "es2" / "free", "chorus", "player" / "any" / "choice" / "unrestricted"),
        /// -2 = none of them.</summary>
        public static int ParseFlight(string text)
        {
            switch ((text ?? "").Trim().ToLowerInvariant())
            {
                case "gof2": case "original": case "0": return FlightStyles.Original;
                case "free": case "es2": case "everspace": case "1": return FlightStyles.Free;
                case "chorus": case "2": return FlightStyles.Chorus;   // remake, 2026-11-11
                case "viewaim": case "view": case "3": return FlightStyles.ViewAim;   // remake, view aim
                case "player": case "any": case "choice": case "unrestricted": case "-1": return PlayerFlight;
                default: return -2;
            }
        }

        public static string FlightText(int style) => style == FlightStyles.Free ? "es2" : style == FlightStyles.Chorus ? "chorus"
                                                    : style == FlightStyles.ViewAim ? "viewaim"
                                                    : style == PlayerFlight ? "player" : "gof2";
    }
}
