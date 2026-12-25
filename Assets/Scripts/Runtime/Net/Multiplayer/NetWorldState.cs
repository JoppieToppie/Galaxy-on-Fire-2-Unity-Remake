// NetWorldState.cs
// Remake (docs/notes/multiplayer-progression.md): the world director's state (NetWorld): what the server keeps in
// world.json beside the profiles, and what it publishes to every game (NetState's world, JSON under 4000 bytes).

using System;
using System.Collections.Generic;

namespace GoF2Remake.Multiplayer
{
    /// <summary>One world event as the server runs it.</summary>
    [Serializable]
    public class WorldEventState
    {
        public int id, station;
        public string key = "";
        public double start, end;
        /// <summary>0 announced, 1 running, 2 won, 3 lost.</summary>
        public int state;
        public int killed, budget, maxPresent;
        public bool bossSeen, alliesSeen, enemyCapitalSeen, allyCapitalSeen, graphStarted, climax;
        [NonSerialized] public bool interrupted;
        public List<string> keys = new List<string>(), names = new List<string>();
        public List<int> points = new List<int>();
        public List<float> presence = new List<float>();
        public List<long> counted = new List<long>();
        /// <summary>Each entry's squad (0: none), for the alliance bonus (NetWorld.EndEvent).</summary>
        public List<int> squads = new List<int>();
        /// <summary>A nemesis (NetWorldNemesis): its own title and boss name, its rank, hull / gun factors and bounty.</summary>
        public string title = "", bossName = "";
        public int rank;
        public float hull = 1f, guns = 1f;
        public long bounty;
        public bool bossDown;
        /// <summary>A heist (NetWorldHeist): the carrier's key and name (none: the cargo floats at cargoStation / cargoAt, game
        /// coordinates; not placed yet while cargoStation is -2).</summary>
        public string carrier = "", carrierName = "";
        public int cargoStation = -2;
        public float cargoX, cargoY, cargoZ;
        public double nextHeistNews;
    }

    /// <summary>The running operation.</summary>
    [Serializable]
    public class WorldOpState
    {
        public string key = "";
        public WorldOperationDef definition;   // the active phase keeps its original rules through reloads
        public int phase, station, item = -1;
        public long total, target;
        public double phaseEnds, nextAt;
        /// <summary>0 a goal phase, 1 its climax battle, 2 over (resting until nextAt).</summary>
        public int state;
        public int climaxEvent = -1;
        public bool won;
        public List<string> keys = new List<string>(), names = new List<string>();
        public List<long> amounts = new List<long>();
    }

    /// <summary>A reward waiting for a pilot who was offline when it was paid.</summary>
    [Serializable]
    public class WorldPending
    {
        public string key = "", text = "";
        public long credits;
        public int renown, tokens;
    }

    [Serializable]
    public class WorldSave
    {
        public WorldOpState op;
        public bool hasOp;
        public List<WorldEventState> events = new List<WorldEventState>();
        public int eventSerial, opSerial;
        public string lastOp = "";
        public double nextSkirmish, nextOp;
        /// <summary>Hours between skirmishes (0 = none) and the operations' goal size (x their targets).</summary>
        public float skirmishHours = 2f, goalScale = 1f;
        public bool operationsOff;
        public List<WorldPending> pending = new List<WorldPending>();
        /// <summary>The week's renown board: "key|name|renown", and last week's top three ("name|renown").</summary>
        public int boardWeek = -1;
        public List<string> board = new List<string>(), lastBoard = new List<string>();
        public float bonus;
        public double bonusUntil;
        public List<string> history = new List<string>();
        public int opsWon, opsLost, eventsWon, eventsLost;
        /// <summary>The war chest (NetWorldChest): every credit ever donated, the pool toward the next sponsored boost, and
        /// the week's donors ("key|name|credits|renown paid").</summary>
        public long warChest, sponsorPool;
        public int donationWeek = -1;
        public List<string> donations = new List<string>();
        /// <summary>The records boards (NetWorldRecords): "board|key|name|value|mode", one best per pilot.</summary>
        public List<string> records = new List<string>();
        /// <summary>Market orders (NetMarket).</summary>
        public List<MarketOrder> market = new List<MarketOrder>();
        public int marketSerial;
        /// <summary>Counts the market's commits (MarketTarget): a journal replayed after a crash is applied once.</summary>
        public long marketCommits;
    }

    /// <summary>The player market after an order was listed, bought from or taken back: in the same journal as the saved games'
    /// goods and credits (NetPlayerStations.CommitTransfer), so a crash can't leave one without the other.</summary>
    [Serializable]
    public class MarketTarget
    {
        public long commits;
        public int serial;
        public List<MarketOrder> orders = new List<MarketOrder>();
    }

    /// <summary>A sell order at a station (NetMarket): the goods are the server's until bought or cancelled.</summary>
    [Serializable]
    public class MarketOrder
    {
        public int id, station, item, amount;
        public long price;
        public string key = "", name = "";
        public double posted;
    }

    // ---- published to every game

    [Serializable]
    public class WorldPublic
    {
        public bool hasOp;
        public WorldOpPublic op = new WorldOpPublic();
        public List<WorldEventPublic> events = new List<WorldEventPublic>();
        public float bonus;
        public double bonusUntil;
        public List<string> board = new List<string>(), lastBoard = new List<string>();
        public List<string> history = new List<string>();
        public int opsWon, eventsWon;
        /// <summary>The war chest's total, the pool toward the next boost, and the week's patrons ("name|credits").</summary>
        public long warChest, sponsorPool;
        public List<string> patrons = new List<string>();
        /// <summary>The faction bounties on players ("name|race|credits|end", NetWorldBounties).</summary>
        public List<string> wanted = new List<string>();
    }

    [Serializable]
    public class WorldOpPublic
    {
        public string title = "", text = "", phaseTitle = "", phaseText = "", goal = "", climax = "";
        public int phase, phases, station, item = -1, state, climaxEvent = -1;
        public long total, target;
        public double phaseEnds, nextAt;
        public bool won;
    }

    [Serializable]
    public class WorldEventPublic
    {
        public int id, station, state, killed, budget, race, alive, alivePerPlayer, maxAlive, allyRace, allies, tag;
        public string key = "", title = "", text = "", kind = "", boss = "", bossName = "";
        /// <summary>Kind "random": its random event's key (WorldEventDef.scenario).</summary>
        public string scenario = "";
        public List<int> ships = new List<int>();
        public float hull = 1f, guns = 1f;
        public double start, end;
        public bool bossSeen, alliesSeen, enemyCapitalSeen, allyCapitalSeen, climax;
        /// <summary>A heist: where the hot cargo is (its carrier's orbit, -1 none), who carries it.</summary>
        public int carrierStation = -1;
        public string carrierName = "";

        /// <summary>The batch tags (SpawnSpec.eventTag): enemies, the enemy boss / capital ship, allies, the allied capital ship.</summary>
        public int EnemyTag => tag;
        public int BossTag => tag + 1;
        public int AllyTag => tag + 2;
        public int AllyCapitalTag => tag + 3;
        public bool Running => state == 1;
        public bool Over => state >= 2;
    }
}
