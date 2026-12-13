// Recapture.cs
// Remake (a Discord suggestion, "Capture missions", 2026-12): the freelance mission type 16 Recapture. Pirates have hijacked
// a capital ship and hold it in the target orbit with escorts; the player shoots down every one of its turrets and the crew
// takes it back. Destroying the hull fails it, so does leaving the orbit before the turrets are down. Plain rules here (who
// offers it, which ship, the reward, the outcome); the orbit is FreelanceOrbit's (TrafficPlan.AddHijackedCapitalShip).
// See CLAUDE.md "Recapture missions" (docs/notes/bar-and-freelance.md).

using System;

namespace GoF2Remake.Data
{
    public static class Recapture
    {
        /// <summary>The ship held (FreelanceMission.good): SpawnSpec.CapitalBattleship / Carrier / Vossk (GoF2.Space's numbers).</summary>
        public const int Battleship = 1, Carrier = 2, Vossk = 3;

        /// <summary>Offered from the campaign step of the original's big battle (TrafficPlan: campaign > 0x1f), when capital
        /// ships are a sight the player knows.</summary>
        public const int MinCampaign = 0x20;
        /// <summary>TrafficPlan.AddCapitalShip's own steps: the carrier past 0x67, the Vossk battleship past 0x8c.</summary>
        public const int CarrierCampaign = 0x67, VosskCampaign = 0x8c;
        /// <summary>The player's level the bigger ships need on top.</summary>
        public const int CarrierRank = 6, VosskRank = 12;
        /// <summary>Of the missions a bar visitor offers, this many in a hundred are a recapture once it is offered.</summary>
        public const int OfferPercent = 10;
        /// <summary>The Discord suggestion's "about 60 000 credits per recaptured ship" (the battleship); the generator adds the
        /// level's 10 x level^3 like every other mission.</summary>
        public const int BaseReward = 60000;

        /// <summary>A bar visitor may offer it: its own per-game rule (SavedGameRules.Recapture, Settings.RecaptureMissions;
        /// off = the original's freelance roll, not one draw more) and the Capital ships rule (its turrets and escorts), single
        /// player (the hijacked ship isn't a squad's mission ship), from MinCampaign.</summary>
        public static bool Offered(bool rule, bool capitalShips, bool session, int campaign) => rule && capitalShips && !session && campaign >= MinCampaign;

        public static bool Offered() => Offered(Settings.RecaptureMissions, Settings.CapitalShips, NetSession.Active, Session.CampaignMission);

        /// <summary>The ship held: the Terran battleship; the carrier from CarrierCampaign and CarrierRank, the Vossk battleship
        /// from VosskCampaign and VosskRank, each of those allowed equally likely. 'roll(n)' = 0..n-1.</summary>
        public static int Kind(int campaign, int rank, Func<int, int> roll)
        {
            int n = 1;
            if (campaign > CarrierCampaign && rank >= CarrierRank) n++;
            if (campaign > VosskCampaign && rank >= VosskRank) n++;
            int pick = roll(n);
            return pick == 0 ? Battleship : pick == 1 ? Carrier : Vossk;
        }

        /// <summary>The mission's difficulty (the risk line 808 + difficulty / 2): the bigger the ship, the riskier.</summary>
        public static int Difficulty(int kind) => kind == Vossk ? 10 : kind == Carrier ? 9 : 8;

        /// <summary>The reward before the level's 10 x level^3: BaseReward, x1.25 the carrier (8 turrets, launches), x1.5 the
        /// Vossk battleship (its turrets x1.6).</summary>
        public static float Reward(int kind) => Modding.ModContent.RemakeFeatureValue("recaptureBaseReward", BaseReward) * (kind == Vossk ? 1.5f : kind == Carrier ? 1.25f : 1f);

        public enum State { Running, Won, Failed }

        /// <summary>The hull destroyed or the orbit left first: failed; every turret down with the hull standing: won.</summary>
        public static State Check(int turretsLeft, bool hullStands, bool leftOrbit)
        {
            if (!hullStands || leftOrbit) return State.Failed;
            return turretsLeft <= 0 ? State.Won : State.Running;
        }

        public static string ShipName(int kind) => kind == Vossk ? Localization.Extra("recaptureVossk", "Vossk battleship")
            : kind == Carrier ? Localization.Extra("recaptureCarrier", "Terran carrier") : Localization.Extra("recaptureBattleship", "Terran battleship");

        public static string Name => Localization.Extra("missionRecapture", "Recapture");

        /// <summary>The offer (LoungeChat.MissionText, in place of 786 + type); #S the station.</summary>
        public static string OfferText(int kind) => string.Format(Localization.Extra("recaptureOffer",
            "Pirates have hijacked a {0} and are holding it near #S. Shoot down every one of its turrets and its crew can take the ship back. Don't destroy it: a wreck is worth nothing to anyone, and leaving before the job is done costs you the contract."),
            ShipName(kind));

        public static string Briefing(int kind) => string.Format(Localization.Extra("recaptureBriefing",
            "There it is: the {0}, with its pirate escorts. Take out its turrets, all of them, and keep your fire off the hull."), ShipName(kind));

        /// <summary>The ship's crew on the radio once the last turret is down.</summary>
        public static string RadioLine(int kind) => string.Format(Localization.Extra("recaptureRadio",
            "This is the {0}. The pirates have given up, we have the bridge again. Thanks for the help, pilot!"), ShipName(kind));

        /// <summary>Debug page: take a recapture mission in this station's orbit (launch to fly it); the result text.</summary>
        public static string DebugTake(int station, int kind)
        {
            var m = new FreelanceMission
            {
                type = MissionType.Recapture, target = station, clientStation = station, good = kind, difficulty = Difficulty(kind),
                clientName = "Debug", clientRace = 0, reward = AgentGenerator.Round50(Reward(kind)), promisedBonus = 0,
            };
            if (Freelance.Active) Freelance.Discard();
            Session.FreelanceMission = m;
            return string.Format(Localization.Extra("debugRecaptureTaken", "Recapture mission taken: the {0} in this orbit. Launch to fly it."), ShipName(kind));
        }
    }
}
