// Agent.cs
// Bar agents and freelance missions as plain data (Reference/research/freelance_missions.md 1-2):
//   Agent             Agent (game/Agent.c, 0x88 bytes): a bar visitor, generic (Generator::createAgent) or a story
//                         agent from agents.json, with its offer (AgentOffer) and, for offer 0 / 5, its mission
//   FreelanceMission  Mission (game/Mission.c, 100 bytes): type 0..15, client, target station, difficulty, the
//                         "production good" and amount, reward and standing bonus; type -1 = Mission::empty
//   AgentData         what the agents are made of: names.json (Globals::getRandomName), agents.json (story agents),
//                         the portrait part counts of ImageFactory::createChar
// Agents live on the station entry of the 3-station stack (StationStock.agents) like the original's Station
// objects, so they persist while the station stays among the last 3 visited. Serialised with the save game.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace GoF2Remake.Data
{
    /// <summary>Agent+0x54 offer codes.</summary>
    public static class AgentOffer
    {
        public const int Mission = 0, SmallTalk = 1, SellItem = 2, SellBlueprint = 3, SellSystem = 4, Purchase = 5,
                         Wingmen = 6, Diplomat = 7, SellMod = 8, KaamoSpecial = 9, ShipDealer = 10,
                         EventMission = 11,   // remake multiplayer: an event graph's bar mission (EventMissions)
                         SellShip = 12,       // remake: a custom ship's lounge seller (custom_ships.json "lounge"), sold on
                                              // trade-in. Was 11 before the multiplayer event missions took it: SaveGame
                                              // turns a saved 11 with a ship on offer back into 12.
                         Crew = 13;           // remake (SavedGameRules.Crew): a pilot who joins the crew (Data.Crew)
    }

    /// <summary>Mission types (Mission::getName = text 354 + type).</summary>
    public static class MissionType
    {
        public const int Empty = -1, Courier = 0, Defense = 1, Protection = 2, Recovery = 3, PirateHunting = 4, Salvage = 5,
                         Wanted = 6, JunkRemoval = 7, Purchase = 8, Escort = 9, Intercept = 10, Passenger = 11, Challenge = 12,
                         Informer = 13, StolenGoods = 14, OreMining = 15,
                         ActivityResponse = 17, Recapture = 16;   // remake (Data.Recapture): free a hijacked capital ship by shooting its turrets

        public static string Name(int type) => type == Recapture ? GoF2Remake.Data.Recapture.Name : type >= 0 && type <= 15 ? Localization.Get(354 + type) : "";
    }

    public enum ActivityResponseKind { Patrol = 1, Recovery, Escort, Scout, FreightInspection, LaneClearance, EmergencySupply }

    [Serializable]
    public sealed class ActivityResponseOffer
    {
        public int id, station, site, destination, item, amount, pilotTag;
        public ActivityResponseKind kind;
        public float x, y, z;
        [Newtonsoft.Json.JsonIgnore]
        public UnityEngine.Vector3 waypoint
        {
            get => new UnityEngine.Vector3(x, y, z);
            set { x = value.x; y = value.y; z = value.z; }
        }
        public string pilot;

        [Newtonsoft.Json.JsonIgnore]
        public int Reward => kind switch
        {
            ActivityResponseKind.Patrol => 6000,
            ActivityResponseKind.Recovery => 8500,
            ActivityResponseKind.Scout => 5000,
            ActivityResponseKind.FreightInspection => 7000,
            ActivityResponseKind.LaneClearance => 12000,
            ActivityResponseKind.EmergencySupply => 1250 + 40 * Math.Clamp(amount, 0, 30),
            _ => 10000
        };

        [Newtonsoft.Json.JsonIgnore]
        public bool TracksShip => kind == ActivityResponseKind.Escort || kind == ActivityResponseKind.FreightInspection ||
            kind == ActivityResponseKind.LaneClearance;

        [Newtonsoft.Json.JsonIgnore]
        public string Title => kind switch
        {
            ActivityResponseKind.Patrol => Localization.Extra("alifePatrolCover", "Patrol relief"),
            ActivityResponseKind.Recovery => Localization.Extra("alifeRecoverOre", "Recover lost shipment"),
            ActivityResponseKind.Scout => Localization.Extra("alifeScout", "Scout a replacement route"),
            ActivityResponseKind.FreightInspection => Localization.Extra("alifeFreightInspection", "Inspect inbound freighter"),
            ActivityResponseKind.LaneClearance => Localization.Extra("alifeLaneClearance", "Clear the shipping lane"),
            ActivityResponseKind.EmergencySupply => Localization.Extra("alifeEmergencySupply", "Emergency supply request"),
            _ => Localization.Extra("alifeEscort", "Escort mining ship")
        };

        public string Briefing(Database db)
        {
            string at = db.Stations.Find(s => s.index == site)?.name ?? "?";
            string home = db.Stations.Find(s => s.index == destination)?.name ?? "?";
            return kind switch
            {
                ActivityResponseKind.Patrol => $"Our patrol was reassigned. Cover the marked area in {at} orbit for 45 seconds.",
                ActivityResponseKind.Recovery => $"Recover {amount} t of {GameNames.Item(item)} from the marked debris in {at} orbit, then return to {home}.",
                ActivityResponseKind.Scout => $"Survey the marked part of {at} orbit for 20 seconds, then report back to {home} so a replacement miner can depart.",
                ActivityResponseKind.FreightInspection => $"An inbound freighter carrying {amount} t of {GameNames.Item(item)} needs a condition report. Stay within 1 km of the marked ship in {at} orbit for 15 seconds, then report to {home}.",
                ActivityResponseKind.LaneClearance => $"{home} is short on {GameNames.Item(item)}. A raider named {pilot} is threatening the shipping lane in {at} orbit. Take down the marked raider and report to {home}.",
                ActivityResponseKind.EmergencySupply => $"Our suppliers can't get {GameNames.Item(item)} to {home} in time. Sell {amount} t to our station market after accepting this request. You'll receive the market price plus the contract bonus.",
                _ => $"Stay close to {pilot} in {at} orbit until the miner is ready to depart. Meet the shipment at {home} to confirm delivery."
            };
        }
    }

    [Serializable]
    public class FreelanceMission
    {
        public int type = MissionType.Empty;
        public bool won, failed;
        public string clientName = "";
        public int clientRace;
        public string commissioningFaction;
        public int CommissioningRace => !string.IsNullOrEmpty(commissioningFaction) &&
            Modding.ModRaces.TryResolve(commissioningFaction, null, out int race) ? race : clientRace;
        public bool clientMale = true;
        public int[] clientPortrait = new int[5];
        /// <summary>The agent's station (where it was offered; Recovery / Salvage return there, Challenge flies there).</summary>
        public int clientStation = -1;
        public int target = -1;
        public int difficulty = 1;
        /// <summary>Mission+0x54 / +0x58: the "production good" (Courier cargo description 813 + good, Purchase item,
        /// Recovery / Salvage container item) and its amount (containers, ships, passengers, items).</summary>
        public int good, amount;
        public bool dynamicPurchase;
        public int activityPirate;
        public ActivityResponseOffer activityResponse;
        public int reward, bonus, costs;
        /// <summary>Mission+0x14: the Wanted type's target name.</summary>
        public string targetName = "";
        /// <summary>Mission+0x5c status value (-1 once Recovery / Salvage turned into the return trip).</summary>
        public int status;
        /// <summary>The offer text as the agent said it (text ids, rebuilt with the current values by LoungeChat).</summary>
        public List<int> textIds = new List<int>();
        /// <summary>Multiplayer (NetMissions): the squad's id for this mission, the same for every member (0 = single player /
        /// not shared).</summary>
        public long netId;

        public bool IsEmpty => type < 0;
        public string Name => activityResponse?.Title ?? MissionType.Name(type);
        public FreelanceMission Clone() => (FreelanceMission)MemberwiseClone();

        /// <summary>Mission::getReward + the standing bonus, recomputed with the current standing like SpaceLounge::startChat
        /// (types 8 and 12 get none).</summary>
        public int CurrentBonus
        {
            get
            {
                if (type == MissionType.Purchase || type == MissionType.Challenge) return 0;
                return AgentGenerator.Round50(reward * AgentGenerator.MissionBonus(clientRace));
            }
        }
        /// <summary>Remake (a player's report): the bonus promised when the mission was taken (Freelance.Accept); the original pays the
        /// bonus its chat set (SpaceLounge's Mission::setBonus, kept on the accepted mission and saved), not one recomputed
        /// with the standing at the payout. -1 = an offer not taken yet, or a mission from an older save (recomputed then).</summary>
        public int promisedBonus = -1;
        public int Total => reward + (promisedBonus >= 0 ? promisedBonus : CurrentBonus);
    }

    [Serializable]
    public class Agent
    {
        public string name = "";
        public string character;
        public int race, station = -1;
        public string commissioningFaction;
        public bool male = true;
        /// <summary>Agent+0x38: agents.json index of a story agent, -1 = generic.</summary>
        public int storyIndex = -1;
        /// <summary>Remake: Cornelius Tenner in the rebuilt Valkyrie's lounge (Valkyrie.SeatCorny): he speaks only Void.</summary>
        public bool corny;
        public int offer;
        /// <summary>Agent+0x4c &gt; 0: talked to before (isKnown).</summary>
        public bool known;
        /// <summary>Agent+0x74.</summary>
        public bool accepted;
        public int[] portrait = new int[5];
        /// <summary>Agent+0x2c..0x34: item / quantity / price of a seller (offer 2, 9), the story seller's price.</summary>
        public int sellItem = -1, sellQuantity, sellPrice;
        /// <summary>Agent+0x5c / +0x60 / +0x84: a story agent's system coordinates / blueprint / mod for sale.</summary>
        public int sellSystem = -1, sellBlueprint = -1, sellMod = -1;
        /// <summary>Offer 10 (agent 26, the Kaamo Club's dealer) and 11 (a custom ship's seller): the ship on offer (-1 = none
        /// left); its price in sellPrice.</summary>
        public int sellShip = -1;
        /// <summary>Agent+0x58: wingmen / diplomat price (remake: a crew pilot's, Crew.HirePrice).</summary>
        public int costs;
        /// <summary>Remake (AgentOffer.Crew): the pilot's level (Crew.FromAgent builds the rest from the agent) and a mod
        /// crew's ship they start in (wingmen.json "crewChance"; -1 = a cheap hull of the game's).</summary>
        public int crewLevel, crewShip = -1;
        /// <summary>Remake mods: a diplomat's mod race (ModRaces; -1: a game race's, 'race'). 'race' is then the mod race's
        /// look, which the visitor's face and name follow.</summary>
        [UnityEngine.Serialization.FormerlySerializedAs("faction")] public int modRace = -1;
        /// <summary>The side a diplomat speaks for: its mod race, else its race.</summary>
        public int Side => modRace >= 0 ? modRace : race;
        /// <summary>Agent+0x08..0x10: the wingman friends' names.</summary>
        public List<string> wingmen = new List<string>();
        /// <summary>Remake mods (Modding.ModWingmen): a mod crew's ships, the agent's first, then the friends'; empty = the game's.</summary>
        public List<int> wingmanShips = new List<int>();
        public FreelanceMission mission = new FreelanceMission();
        /// <summary>Agent+0x20 / +0x24 and the stored mission string: the text ids of the offer as first said.</summary>
        public List<int> textIds = new List<int>();
        /// <summary>Remake (Freelance.RecordChallenge): how this rival's Challenge ended, ChallengeNone / PlayerWon / RivalWon;
        /// the bar chat says a line about it instead of 859.</summary>
        public int challengeResult;
        public const int ChallengeNone = 0, PlayerWon = 1, RivalWon = 2;

        public bool IsStory => storyIndex >= 0;
        public bool HasMission => mission != null && !mission.IsEmpty;
    }

    /// <summary>A story agent row of agents.json.</summary>
    [Serializable]
    public class StoryAgentData
    {
        public int index;
        public string name;
        public int station, system, race;
        public bool male;
        public int sellItemSystem = -1, sellBlueprint = -1, sellMod = -1, sellItemPrice;
        public int[] portraitParts = new int[5];
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class AgentData
    {
        static Dictionary<string, List<string>> names;
        static List<StoryAgentData> story;

        [Serializable] class StoryWrapper { public List<StoryAgentData> list; }

        /// <summary>names.json: list name -> names (bobolan_0, terran_0_m, terran_1 ...).</summary>
        public static Dictionary<string, List<string>> Names
        {
            get
            {
                if (names != null) return names;
                names = new Dictionary<string, List<string>>();
                var ta = GoF2Remake.Data.GameContent.Text("GoF2Data/names");
                if (ta == null) return names;
                // A flat { "key": ["a", "b"] } file; JsonUtility can't read dictionaries.
                foreach (Match m in Regex.Matches(ta, "\"([a-z0-9_]+)\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline))
                {
                    var list = new List<string>();
                    foreach (Match s in Regex.Matches(m.Groups[2].Value, "\"((?:[^\"\\\\]|\\\\.)*)\"")) list.Add(Regex.Unescape(s.Groups[1].Value));
                    names[m.Groups[1].Value] = list;
                }
                return names;
            }
        }

        public static List<StoryAgentData> StoryAgents
        {
            get
            {
                if (story != null) return story;
                var ta = GoF2Remake.Data.GameContent.Text("GoF2Data/agents");
                story = ta != null ? JsonUtility.FromJson<StoryWrapper>("{\"list\":" + ta + "}").list : new List<StoryAgentData>();
                return story ?? (story = new List<StoryAgentData>());
            }
        }

        /// <summary>ImageFactory::createChar 0x14173c part counts per set (0x258320): parts[1..4] = nextInt(count).</summary>
        public static readonly int[][] PortraitPartCounts =
        {
            new[] { 11, 11, 11, 11 }, new[] { 4, 5, 6, 9 }, new[] { 5, 5, 5, 5 }, new[] { 1, 1, 1, 1 }, new[] { 3, 3, 5, 4 },
            new[] { 1, 1, 1, 1 }, new[] { 2, 3, 5, 0 }, new[] { 2, 2, 3, 2 }, new[] { 1, 1, 1, 1 }, new[] { 1, 1, 1, 1 },
            new[] { 4, 4, 5, 7 },
        };
    }
}
