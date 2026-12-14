// GameHooks.cs
// What the game's rules (GoF2.Game) need from the layers above them: the squad missions, the shared stock, the faction
// prices, the profile upload, the session rules and the event graphs of GoF2.Net, the live ship, the controls and the
// hangar shadows' cache of GoF2.Space. Those layers fill these in at startup (their hook installers: NetHooksInstaller,
// SpaceHooksInstaller, from RuntimeInitializeOnLoadMethod and, for the Editor, EditorHookInstaller). Unset, each falls
// back to what single player does.

using System;
using System.Collections.Generic;

namespace GoF2Remake.Data
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class GameHooks
    {
        // ---- the player's converted copy (OriginalRefs) ----------------------------------------------------------------
        /// <summary>An original's material or prefab by its project path ("Materials/mat_20099_....mat", "Prefabs/....prefab"),
        /// made from the converted copy (OriginalContent.Resolve, GoF2.Space); unset: none.</summary>
        public static Func<Type, string, object> ResolveOriginal;

        // ---- squad missions (NetMissions) ---------------------------------------------------------------------------

        /// <summary>Why the squad can't take a mission now (the whole squad docked here), null = it can.</summary>
        public static Func<string> SquadAcceptRefusal;
        public static Func<bool> ServerOwnsReputation;
        public static Action<int, int> ReportReputationDelict;
        /// <summary>A mission was accepted: the squad gets it too.</summary>
        public static Action MissionReplaced;
        public static Action<FreelanceMission> MissionAccepted;
        public static Func<int, (int count, int target)> LocalPirateThreat;
        public static Func<int, bool> LocalPirateDefeated;
        public static Func<int, IReadOnlyList<ActivityResponseOffer>> ActivityResponsesAt;
        public static Func<int, int> ActivityResponseProgress;
        public static Action<FreelanceMission, bool> LocalActivityResponseEnded;
        /// <summary>The mission changed (Recovery's return trip): the squad's copies follow.</summary>
        public static Action<FreelanceMission, bool> MissionShared;
        /// <summary>Whether this player can deliver it (the containers / passengers aboard); unset: yes.</summary>
        public static Func<FreelanceMission, bool> CanDeliver;
        /// <summary>This player's share of the pay; unset: all of it.</summary>
        public static Func<FreelanceMission, int, int> SplitReward;
        /// <summary>The mission failed: this player's share of a lost wager; unset: all of it.</summary>
        public static Func<FreelanceMission, int, int> MissionFailed;
        /// <summary>Remake: starts a quest graph by name (single player; EventRunner.StartQuest: the reason it can't, null =
        /// started; 'quiet' = one under way or done is no error): a cruise drive encounter of kind "quest" (CruiseEncounters).</summary>
        public static Func<string, bool, string> StartQuest;

        // ---- event graphs (EventMissions, EventRunner) --------------------------------------------------------------

        /// <summary>Why a player or squad cannot accept an event graph bar mission (mission name, station); null = allowed.</summary>
        public static Func<string, int, string> EventMissionAcceptRefusal;
        /// <summary>The title of the event graph bar mission this player is on, null = none.</summary>
        public static Func<string> ActiveEventMissionTitle;

        public delegate bool ConditionCheck(string expression, out string error);
        /// <summary>An event graph expression on this game's state (EventRunner.Condition); unset: true.</summary>
        public static ConditionCheck Condition;

        public delegate bool NumberCheck(string expression, out double value, out string error);
        /// <summary>An event graph expression's value on this game's state (EventRunner.Number: the mods' medal counters,
        /// Modding.ModMedals); unset: no value (false).</summary>
        public static NumberCheck Number;

        /// <summary>A new game: single player's graph runs end (EventRunner.ResetLocal).</summary>
        public static Action ResetLocalEvents;

        // ---- shared stock, faction prices, profiles, rules, the pirate board (multiplayer) ------------------------------

        /// <summary>Remake (players' request 2026-11-13): the session bans the item (NetGame.ItemBanned, the server setting
        /// "banitems"): no shop, loot or reward has it and a mounted weapon doesn't fire. Null outside a session.</summary>
        public static Func<int, bool> SessionItemBanned;

        /// <summary>The station's stock is the session's shared one (NetStock.Shared).</summary>
        public static Func<int, bool> StockShared;
        /// <summary>Docking: the shared stock replaces the rolled one (NetStock.OnEnterStation).</summary>
        public static Action<StationStock> StockEntered;
        /// <summary>A unit bought / sold at the station: station, item, delta, price (NetStock.ItemChanged).</summary>
        public static Action<int, int, int, int> StockItemChanged;
        public static Func<int, int, bool> AdvancedPricedItem;
        // Host/local ledger queries; the Game assembly must not depend on GoF2.Net.
        public static Func<bool> AdvancedEconomyActive;
        public static Func<int, GoF2Remake.Modding.ModAdvancedEconomy.Rule, int> AdvancedEconomyStockAmount;
        public static Func<int, int, int?> AdvancedBuyQuote;
        public static Func<int, int, int?> AdvancedSellQuote;
        // Station, item (-1 for a hull), base price, buying. Null means vanilla pricing.
        public static Func<int, int, int, bool, int?> NpcMarketPrice;
        /// <summary>A dealer ship swapped: station, removed, added (NetStock.ShipChanged).</summary>
        public static Action<int, int, int> StockShipChanged;
        /// <summary>A faction station's buying / selling price (NetFactionsClient); unset: the price.</summary>
        public static Func<int, int, int> FactionBuyPrice, FactionSellPrice, FactionShipBuyPrice;
        /// <summary>Save point in a session: the profile goes to the server instead (NetProfileClient.Upload).</summary>
        public static Action ProfileUpload;
        public static Action BeforeSave;
        /// <summary>The session's pirate board as JSON (NetState.PirateBoardJson), null = none.</summary>
        public static Func<string> SharedPirateBoard;
        public static Func<bool> LocalPilotIsPirate;

        public const int DefaultPiracyKillThreshold = 30;
        public const int DefaultPiracyWindowSeconds = 4 * 86400;
        /// <summary>Server piracy rules. These hooks only run when the piracy mod option is enabled.</summary>
        public static Func<int> PiracyKillThreshold = () => DefaultPiracyKillThreshold;
        public static Func<int> PiracyWindowSeconds = () => DefaultPiracyWindowSeconds;

        public delegate bool RuleQuery(string rule, out bool on);
        /// <summary>The session's value of a gameplay rule (NetRules.TryGet); false = no session, the player's own option.</summary>
        public static RuleQuery SessionRule;
        /// <summary>A player host changed a rule's option (NetRules.HostChanged).</summary>
        public static Action<string, bool> RuleChangedByHost;
        public delegate bool NumberQuery(out int value);
        /// <summary>The session's Kaamo upgrade limit (NetRules.TryGetKaamoLevel); false = no session, the player's own option.</summary>
        public static NumberQuery SessionKaamoLevel;
        /// <summary>A player host changed the Kaamo upgrade limit (NetRules.HostKaamoLevelChanged).</summary>
        public static Action<int> KaamoLevelChangedByHost;
        /// <summary>The session's flight model (NetRules.TryGetFlight: FlightStyles.Original / Free, SessionRules.PlayerFlight);
        /// false = no session, the player's own option.</summary>
        public static NumberQuery SessionFlightStyle;

        // ---- opt-in mod jump drives and dynamic jumpgate lifecycles -----------------------------------------------

        /// <summary>Whether a listed jumpgate connection is presently usable (EMP, destruction, scrapping).
        /// Null means the game's static galaxy links are operational, preserving vanilla behaviour.
        /// A station/gate lifecycle implementation can supply this per directed system link.</summary>
        public static Func<int, int, bool> JumpgateLinkOperational;

        public readonly struct ModJumpResult
        {
            public readonly int Station, Cells, LostItem, HullLimit;
            public readonly bool Misjump;

            public ModJumpResult(int station, int cells, int lostItem, int hullLimit, bool misjump)
            {
                Station = station;
                Cells = cells;
                LostItem = lostItem;
                HullLimit = hullLimit;
                Misjump = misjump;
            }
        }

        /// <summary>In a session, the server commits the jump before returning its result to the flight controller.</summary>
        public static Func<bool> CanResolveModJump;
        public static bool ModJumpServerReady() => CanResolveModJump?.Invoke() == true;
        public static Func<int, int, int, Action<ModJumpResult?>, bool> ResolveModJump;

        public static Action<Database> ApplyPlayerStations;
        public static Func<int, string> PlayerStationName;
        public static Func<int, bool?> PlayerStationTraffic;
        public static Func<int, bool> IsPlayerStation, StationSceneryPresent, StationClosedByCombat, HasDryDockAtStation;
        public static Func<int, bool> StationConstructionPlaceholder;
        public static Func<int, bool> HasPlayerJumpgate, HasPlayerJumpgateWreck;
        public static Func<int, int> PlayerStationModel, PlayerJumpgateDestination, PlayerJumpgateModelPreset;
        public static Func<int, string> PlayerJumpgateModelReference;
        public static Func<string, Modding.ModWorld.StationModel> ResolvePlayerJumpgateModel;

        // ---- the co-op campaign (NetCoop; CoopCampaign) -------------------------------------------------------------

        /// <summary>The session is a co-op campaign (NetState's flag); unset: no.</summary>
        public static Func<bool> CoopActive;
        /// <summary>This game leads the co-op campaign (the host: its story is the crew's); unset: no.</summary>
        public static Func<bool> CoopLeader;
        /// <summary>The crew's size (the players in the session); unset: 1.</summary>
        public static Func<int> CoopCrewSize;
        /// <summary>A crew member's game found the step won (CoopCampaign.ReportWon): the leader tells the crew.</summary>
        public static Action<int> CoopStepWon;
        /// <summary>A guest's game advanced the story by itself (a level's or a jump's own advance, not a won step): the
        /// leader follows (from index).</summary>
        public static Action<int> CoopAdvanced;
        /// <summary>A guest's progress on the step (CoopCampaign.Progress as JSON) for the leader to merge.</summary>
        public static Action<string> CoopProgress;
        /// <summary>The leader's shared story changed (CoopCampaign.State as JSON): out to the crew.</summary>
        public static Action<string> CoopPublish;
        /// <summary>A crew member finished a freelance mission (its id): it counts toward step 13's three.</summary>
        public static Action<long> CoopFreelanceDone;

        // ---- remake mods: customizable ships and flight styles (PR #87; ModShipKits / ModShipSounds in GoF2.Space) ----------
        /// <summary>A customizable ship's build effect (ModShipKits.BuildEffect), null = not a kit ship.</summary>
        public static Func<int, Modding.KitEffect> KitBuildEffect;
        /// <summary>A kit ship's mounts of a slot type in its build (ModShipKits.BuildMounts), null = not a kit ship.</summary>
        public static Func<int, int, List<WeaponMount>> KitMounts;
        /// <summary>A ships.json entry's "sounds" parsed (ModShipSounds.ParseShip), null without one.</summary>
        public static Func<Newtonsoft.Json.Linq.JObject, Modding.ModInfo, string, object> ParseShipSounds;
        /// <summary>A ships.json "build" object as build text (ModShipKits.Build).</summary>
        public static Func<Newtonsoft.Json.Linq.JObject, string> KitBuildText;
        /// <summary>The flight style an event sets (Events.EventFlight.Forced), -1 = none.</summary>
        public static Func<int> EventFlightStyle;

        // ---- the flight (GoF2.Space) ---------------------------------------------------------------------------------

        /// <summary>Cheats.Repair: the live ship in flight too (hull, armor, shield, gamma).</summary>
        public static Action RepairLiveShip;
        /// <summary>Settings' "default settings": the key bindings too (GameControls.ResetToDefaults).</summary>
        public static Action ResetControls;
        /// <summary>The mods found by a scan (every id, on or off): the caches of the others go (ShipShadowBaker.PruneCache).</summary>
        public static Action<IEnumerable<string>> ModsScanned;
        /// <summary>A line on the flight HUD's message plate (Achievements.Progress, Hud::hudEventMedal); unset: not in flight.</summary>
        public static Action<string> FlightMessage;
        /// <summary>Remake multiplayer career (Data.Career.Note): a deed this game noted, for the session (the squad's share of
        /// a kill, the community goal).</summary>
        public static Action<Deed, long> CareerDeed;
        /// <summary>Remake multiplayer: squadmates flying in the player's orbit (the career's wing bonus); unset = none.</summary>
        public static Func<int> WingmatesNearby;
        /// <summary>Remake multiplayer: the server-wide renown bonus now (0.2 = +20 %, a world event won); unset = none.</summary>
        public static Func<float> RenownBonus;

        // ---- mod scripts (Modding.ModScripts) ------------------------------------------------------------------------

        /// <summary>game.message: a line on screen wherever the player is (the flight HUD's message plate, else a station toast);
        /// false = nothing can show it now (the scene's interface isn't up yet: ModScripts tries again for a moment).</summary>
        public static Func<string, bool> Notice;
        /// <summary>A local mod tutorial popup; false if the interface is not ready or another window is open.</summary>
        public static Func<string, string, bool> TutorialPopup;
        public static Func<string, string, Action, bool> TutorialPopupAcknowledged;
        /// <summary>game.command: a chat / event command line ("spawn pirate 3") run as the server runs it
        /// (NetCommands.RunOnServer); its answer, which says so when this game isn't the server.</summary>
        public static Func<string, string> RunCommand;
        /// <summary>game.send: a script's message (its name, its values as ModScripts packs them) for every player's scripts,
        /// through the host (NetState.ScriptMessageRpc); in single player this game's own (ModScripts.Receive). False = it
        /// couldn't be sent (the session isn't up).</summary>
        public static Func<string, string, bool> ScriptSend;
    }
}
