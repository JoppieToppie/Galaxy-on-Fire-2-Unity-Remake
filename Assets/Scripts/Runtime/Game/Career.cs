// Career.cs
// Remake (the user's request 2026-11-29, "multiplayer progression rework"; docs/notes/multiplayer-progression.md): the
// pilot career of a multiplayer session. Renown is earned for what a pilot does (kills, assists, the squad's kills,
// missions, ore, trade profit, new stations, arena, sieges, distress calls, contracts, the community goal), more when
// flying with squadmates in the same orbit (the wing bonus); it never caps. Ranks give a title every 5 ranks, perk points
// (CareerPerks.cs), merit tokens (the quartermaster, CareerContracts.cs) and ship mastery for the hull flown. Saved in the
// game (SaveData.career), so a server profile keeps it; earned only while a session runs: single player is the original.

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GoF2Remake.Data
{
    /// <summary>What a pilot did, for the career (Career.Note): the amount is one kill, one ton, the credits of profit...</summary>
    public enum Deed
    {
        Kill, PirateKill, Assist, SquadKill, Ore, Core, Mission, SquadMission, TradeProfit, Visit, Dock,
        ArenaWin, ArenaMatch, Siege, Distress, Bounty, Wingtime, Contract, Goal,
    }

    /// <summary>The career as saved (SaveData.career). Lists side by side where JsonUtility can't store a dictionary.</summary>
    [Serializable]
    public class CareerSave
    {
        public long renown;
        public int tokens;
        /// <summary>The pilot's own seed: contracts and the default face.</summary>
        public int seed;
        /// <summary>Perk levels by Perk, 0..CareerPerks.MaxLevel.</summary>
        public List<int> perks = new List<int>();
        /// <summary>Ship mastery: the hull's reference (Session.ShipRef) and the renown earned flying it.</summary>
        public List<string> masteryShips = new List<string>();
        public List<long> masteryXp = new List<long>();
        public List<CareerContract> contracts = new List<CareerContract>();
        /// <summary>The UTC day / week (Career.Day / Week) the contracts were made for; the day of the last reroll.</summary>
        public int day = -1, week = -1, rerollDay = -1;
        /// <summary>Renown earned in 'renownWeek' (the leaderboards' weekly column).</summary>
        public int renownWeek = -1;
        public long weekRenown;
        /// <summary>The rank the player was last told about (Career.RankUp), -1 = not yet.</summary>
        public int rankSeen = -1;
        /// <summary>Profit below one renown's worth, kept for the next sale.</summary>
        public long profitCarry;
        /// <summary>What each traded item cost on average (Career.Bought / Sold): the profit of a sale.</summary>
        public List<int> costItems = new List<int>(), costAvg = new List<int>(), costUnits = new List<int>();
        /// <summary>Statistics the profile card shows.</summary>
        public int assists, squadKills, arenaWins, distressAnswered, sieges, contractsDone, wingMinutes;
        public long tradeProfit;
        /// <summary>The pilot's face (Portrait.Show: body, four parts), empty = made from the seed; the race it was made for.</summary>
        public List<int> portrait = new List<int>();
        public int portraitRace;
        public string motto = "";
        /// <summary>The station docked at last (Deed.Dock counts a different one).</summary>
        public int lastDock = -1;
        /// <summary>The merit shop items bought this week ("week|item").</summary>
        public List<string> shopBought = new List<string>();
        /// <summary>Money sinks: the day each contact was last invested in ("contact|day"), the simulator's day and count.</summary>
        public List<string> investDays = new List<string>();
        public int trainDay = -1, trainCount;
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class Career
    {
        public static CareerSave State = new CareerSave();

        /// <summary>A rank's title every 5 ranks; after the last one "Legend N".</summary>
        public const int RanksPerTitle = 5, TokensPerRank = 5;

        static readonly string[] TitleKeys =
        {
            "careerTitle0", "careerTitle1", "careerTitle2", "careerTitle3", "careerTitle4", "careerTitle5",
            "careerTitle6", "careerTitle7", "careerTitle8", "careerTitle9", "careerTitle10", "careerTitle11",
        };
        static readonly string[] TitleNames =
        {
            "Recruit", "Pilot", "Flight Officer", "Lieutenant", "Commander", "Captain",
            "Major", "Colonel", "Commodore", "Rear Admiral", "Vice Admiral", "Admiral",
        };

        /// <summary>The career counts: a multiplayer session runs.</summary>
        public static bool Active => NetSession.Active;

        public static void Reset() => State = NewState();

        public static CareerSave NewState() => new CareerSave { seed = new System.Random().Next(1, int.MaxValue) };

        /// <summary>A loaded game's career (older saves have none: a new one).</summary>
        public static void Load(CareerSave s)
        {
            State = s ?? NewState();
            if (State.seed == 0) State.seed = new System.Random().Next(1, int.MaxValue);
            State.perks ??= new List<int>();
            State.masteryShips ??= new List<string>();
            State.masteryXp ??= new List<long>();
            State.contracts ??= new List<CareerContract>();
            State.contracts.RemoveAll(c => c == null);
            State.costItems ??= new List<int>(); State.costAvg ??= new List<int>(); State.costUnits ??= new List<int>();
            if (State.costAvg.Count != State.costItems.Count || State.costUnits.Count != State.costItems.Count)
            { State.costItems.Clear(); State.costAvg.Clear(); State.costUnits.Clear(); }
            if (State.masteryXp.Count != State.masteryShips.Count) { State.masteryShips.Clear(); State.masteryXp.Clear(); }
            State.portrait ??= new List<int>();
            State.motto ??= "";
            State.shopBought ??= new List<string>();
            State.investDays ??= new List<string>();
        }

        // ---- Ranks

        /// <summary>Renown from rank r to r + 1: 200 + 60 r.</summary>
        public static long RankCost(int rank) => 200 + 60L * Math.Max(0, rank);

        /// <summary>The renown rank 'rank' starts at: the sum of RankCost below it.</summary>
        public static long RankStart(int rank)
        {
            rank = Math.Max(0, rank);
            return 200L * rank + 30L * rank * (rank - 1);
        }

        public static int RankOf(long renown)
        {
            if (renown <= 0) return 0;
            // RankStart(r) = r * (30r + 170). Divide before comparing to avoid overflowing at the next rank.
            int low = 0, high = (int)Math.Sqrt(renown / 30.0) + 1;
            while (low + 1 < high)
            {
                int mid = low + (high - low) / 2;
                if (mid <= renown / (30L * mid + 170)) low = mid;
                else high = mid;
            }
            return low;
        }

        public static int Rank => RankOf(State.renown);

        /// <summary>The rank's title ("Commander", "Legend 2").</summary>
        public static string Title(int rank)
        {
            int t = Math.Max(0, rank) / RanksPerTitle;
            if (t < TitleKeys.Length) return Localization.Extra(TitleKeys[t], TitleNames[t]);
            return string.Format(Localization.Extra("careerLegend", "Legend {0}"), t - TitleKeys.Length + 1);
        }

        /// <summary>"Rank 12 · Commander".</summary>
        public static string RankLine(int rank) => string.Format(Localization.Extra("careerRankLine", "Rank {0} · {1}"), rank, Title(rank));

        /// <summary>"1 240 / 1 900 renown to rank 13".</summary>
        public static string NextLine()
        {
            int r = Rank;
            long into = State.renown - RankStart(r), need = RankCost(r);
            return string.Format(Localization.Extra("careerNext", "{0} / {1} renown to rank {2}"), into.ToString("N0"), need.ToString("N0"), r + 1);
        }

        /// <summary>The share of the way to the next rank, 0..1.</summary>
        public static float RankProgress => Mathf.Clamp01((State.renown - RankStart(Rank)) / (float)RankCost(Rank));

        /// <summary>The rank-up notice once (the HUD's message plate, the station's toast; UI.PlayerLevel's way); a new game or
        /// a loaded one takes the rank quietly.</summary>
        public static string RankUp()
        {
            if (!Active) return null;
            int r = Rank;
            if (State.rankSeen < 0 || r < State.rankSeen) { State.rankSeen = r; return null; }
            if (r == State.rankSeen) return null;
            bool newTitle = r / RanksPerTitle != State.rankSeen / RanksPerTitle;
            State.rankSeen = r;
            return newTitle
                ? string.Format(Localization.Extra("careerRankUpTitle", "Promoted to rank {0}: {1}!"), r, Title(r))
                : string.Format(Localization.Extra("careerRankUp", "Rank {0} reached"), r);
        }

        // ---- Renown

        /// <summary>The renown a deed is worth (per unit; trade profit per credit is handled by Note).</summary>
        public static int RenownOf(Deed d) => d switch
        {
            Deed.Kill => 10, Deed.Assist => 5, Deed.SquadKill => 3, Deed.Ore => 1, Deed.Core => 6, Deed.Mission => 60,
            Deed.SquadMission => 30, Deed.Visit => 20, Deed.ArenaWin => 80, Deed.ArenaMatch => 20, Deed.Siege => 100,
            Deed.Distress => 40, Deed.Bounty => 50, Deed.Wingtime => 4, _ => 0,
        };

        /// <summary>Credits of profit per renown.</summary>
        public const int ProfitPerRenown = 1500;

        /// <summary>The wing bonus: +10 % per squadmate in the same orbit (3 at most), the Wingman perk +5 % a level.</summary>
        public static float WingFactor()
        {
            int mates = Math.Min(3, Math.Max(0, GameHooks.WingmatesNearby?.Invoke() ?? 0));
            if (mates == 0) return 1f;
            return 1f + 0.1f * mates + (PerksOn ? 0.05f * PerkLevel(Perk.Wingman) : 0f);
        }

        /// <summary>A deed done: renown (with the wing bonus; 'renown' >= 0 sets the base), ship mastery, the contracts.
        /// Nothing outside a session.</summary>
        public static void Note(Deed deed, long amount = 1, int renown = -1)
        {
            if (!Active || amount <= 0) return;
            Refresh();
            long gain;
            if (renown >= 0) gain = renown;
            else if (deed == Deed.TradeProfit)
            {
                long total = State.profitCarry + amount;
                gain = total / ProfitPerRenown;
                State.profitCarry = total % ProfitPerRenown;
                State.tradeProfit += amount;
            }
            else gain = RenownOf(deed) * amount;
            switch (deed)
            {
                case Deed.Assist: State.assists += (int)amount; break;
                case Deed.SquadKill: State.squadKills += (int)amount; break;
                case Deed.ArenaWin: State.arenaWins += (int)amount; break;
                case Deed.Distress: State.distressAnswered += (int)amount; break;
                case Deed.Siege: State.sieges += (int)amount; break;
                case Deed.Wingtime: State.wingMinutes += (int)amount; break;
            }
            bool bonus = deed != Deed.Contract && deed != Deed.Goal && deed != Deed.Wingtime;
            if (bonus && gain > 0) gain = (long)Math.Round(gain * WingFactor() * (1f + Mathf.Max(0f, GameHooks.RenownBonus?.Invoke() ?? 0f)));
            if (gain > 0) AddRenown(gain, deed != Deed.Contract && deed != Deed.Goal);
            Advance(deed, amount);
            GameHooks.CareerDeed?.Invoke(deed, amount);
        }

        /// <summary>Renown in (a server's reward too): the week's column, the hull's mastery when 'mastery'.</summary>
        public static void AddRenown(long gain, bool mastery = true)
        {
            if (gain <= 0) return;
            int before = Rank;
            State.renown += gain;
            int w = Week;
            if (State.renownWeek != w) { State.renownWeek = w; State.weekRenown = 0; }
            State.weekRenown += gain;
            if (mastery) AddMastery(Session.ShipIndex, gain);
            int after = Rank;
            if (after > before) State.tokens += (after - before) * TokensPerRank;
        }

        /// <summary>The renown earned this week (0 when the column is an older week's).</summary>
        public static long WeekRenown => State.renownWeek == Week ? State.weekRenown : 0;

        // ---- Ship mastery

        static readonly long[] MasteryAt = { 0, 400, 1200, 3000, 6000, 10000 };
        public const int MaxMastery = 5;

        public static long MasteryXp(int ship)
        {
            int i = State.masteryShips.IndexOf(Session.ShipRef(ship));
            return i >= 0 ? State.masteryXp[i] : 0;
        }

        public static int MasteryLevel(long xp)
        {
            int l = 0;
            for (int i = 1; i < MasteryAt.Length; i++) if (xp >= MasteryAt[i]) l = i;
            return l;
        }

        public static int Mastery(int ship) => MasteryLevel(MasteryXp(ship));

        /// <summary>The mastery xp the next level needs, -1 at the last.</summary>
        public static long MasteryNext(long xp) { int l = MasteryLevel(xp); return l >= MaxMastery ? -1 : MasteryAt[l + 1]; }

        static void AddMastery(int ship, long xp)
        {
            if (ship < 0) return;
            string key = Session.ShipRef(ship);
            int i = State.masteryShips.IndexOf(key);
            if (i < 0) { State.masteryShips.Add(key); State.masteryXp.Add(0); i = State.masteryShips.Count - 1; }
            int before = MasteryLevel(State.masteryXp[i]);
            State.masteryXp[i] += xp;
            int after = MasteryLevel(State.masteryXp[i]);
            if (after > before)
                GameHooks.Notice?.Invoke(string.Format(Localization.Extra("careerMasteryUp", "Ship mastery {0}: {1}"), after, GameNames.Ship(ship)));
        }

        /// <summary>The hulls flown, the most mastered first: (ship index, xp).</summary>
        public static List<(int ship, long xp)> MasteryList(Database db)
        {
            var list = new List<(int, long)>();
            for (int i = 0; i < State.masteryShips.Count; i++)
            {
                string key = State.masteryShips[i];
                int ship = int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : Modding.ModContent.ShipIndexOf(key);
                if (ship >= 0 && db.Ship(ship) != null) list.Add((ship, State.masteryXp[i]));
            }
            list.Sort((a, b) => b.Item2.CompareTo(a.Item2));
            return list;
        }

        // ---- Money sinks (the user's request 2026-11-30: "large money sinks to keep players investing")

        /// <summary>Simulator training: credits into the hull's mastery. 75 000 cr x (mastery level + 1) for 250 mastery,
        /// five sessions a day.</summary>
        public const int TrainingMastery = 250, TrainingPerDay = 5;
        public static long TrainingCost(int ship) => 75000L * (Mastery(ship) + 1);
        public static int TrainingLeft => State.trainDay == Day ? Math.Max(0, TrainingPerDay - State.trainCount) : TrainingPerDay;

        public static bool Train(int ship)
        {
            long cost = TrainingCost(ship);
            if (!Active || TrainingLeft <= 0 || Mastery(ship) >= MaxMastery || Session.Credits < cost) return false;
            if (State.trainDay != Day) { State.trainDay = Day; State.trainCount = 0; }
            State.trainCount++;
            Session.Credits -= cost;
            AddMastery(ship, TrainingMastery);
            return true;
        }

        /// <summary>Investing in a contact's business: 250 000 cr x (reputation level + 1) for 60 reputation, once a day each.</summary>
        public const int InvestRep = 60;
        public static long InvestCost(string contact) => 250000L * (Contacts.Level(contact) + 1);
        public static bool InvestedToday(string contact) => State.investDays.Contains(contact.ToLowerInvariant() + "|" + Day.ToString(CultureInfo.InvariantCulture));

        public static bool Invest(string contact)
        {
            long cost = InvestCost(contact);
            if (string.IsNullOrEmpty(contact) || InvestedToday(contact) || Contacts.Level(contact) >= Contacts.MaxLevel || Session.Credits < cost) return false;
            Session.Credits -= cost;
            State.investDays.RemoveAll(l => l.StartsWith(contact.ToLowerInvariant() + "|", StringComparison.Ordinal));
            State.investDays.Add(contact.ToLowerInvariant() + "|" + Day.ToString(CultureInfo.InvariantCulture));
            Contacts.Add(contact, InvestRep);
            return true;
        }

        // ---- Trade profit

        /// <summary>A unit bought for 'price': the item's average cost.</summary>
        public static void Bought(int item, int price) => AddCost(item, price, 1);

        static void AddCost(int item, int price, int units)
        {
            if (!Active || price <= 0 || units <= 0) return;
            int i = State.costItems.IndexOf(item);
            if (i < 0) { State.costItems.Add(item); State.costAvg.Add(price); State.costUnits.Add(units); return; }
            int n = State.costUnits[i];
            State.costAvg[i] = (int)((State.costAvg[i] * (long)n + (long)price * units) / (n + (long)units));
            State.costUnits[i] = (int)Math.Min(n + (long)units, 100000);
        }

        public static void StoreCost(ItemStack destination, int units)
        {
            if (!Active || units <= 0) return;
            int i = State.costItems.IndexOf(destination.item);
            if (i < 0) return;
            int moved = Math.Min(units, State.costUnits[i]);
            if (moved <= 0) return;
            long n = destination.purchasedUnits;
            destination.purchasePrice = (int)((destination.purchasePrice * n + (long)State.costAvg[i] * moved) / (n + moved));
            destination.purchasedUnits += moved;
            Removed(destination.item, moved);
        }

        public static void RecoverCost(ItemStack source, int units)
        {
            if (!Active || units <= 0) return;
            int moved = Math.Min(units, source.purchasedUnits);
            if (moved <= 0) return;
            AddCost(source.item, source.purchasePrice, moved);
            source.purchasedUnits -= moved;
            if (source.purchasedUnits == 0) source.purchasePrice = 0;
        }

        public static void Removed(int item, int units)
        {
            if (!Active || units <= 0) return;
            int i = State.costItems.IndexOf(item);
            if (i < 0) return;
            if ((State.costUnits[i] -= units) > 0) return;
            State.costItems.RemoveAt(i);
            State.costAvg.RemoveAt(i);
            State.costUnits.RemoveAt(i);
        }

        /// <summary>A unit sold for 'price': the profit over what it cost counts (Deed.TradeProfit). Ore mined or loot has no
        /// cost recorded and earns nothing here (mining has its own renown).</summary>
        public static void Sold(int item, int price)
        {
            if (!Active) return;
            int i = State.costItems.IndexOf(item);
            if (i < 0) return;
            int profit = price - State.costAvg[i];
            Removed(item, 1);
            if (profit > 0) Note(Deed.TradeProfit, profit);
        }

        // ---- Docking

        /// <summary>Docked at a station: a new one is a Visit (the caller knows), a different one from the last a Dock.</summary>
        public static void Docked(int station, bool firstVisit)
        {
            if (!Active || station < 0) return;
            if (firstVisit) Note(Deed.Visit);
            if (station != State.lastDock) { State.lastDock = station; Note(Deed.Dock); }
        }

        // ---- Time (the session's UTC clock, NetSession.UtcSeconds)

        /// <summary>Days since 1970-01-01 UTC.</summary>
        public static int Day => (int)Math.Floor(NetSession.UtcSeconds / 86400.0);
        /// <summary>Weeks starting on Mondays (1970-01-01 was a Thursday).</summary>
        public static int Week => WeekOfDay(Day);
        public static int WeekOfDay(int day) => (int)Math.Floor((day + 3) / 7.0);
        /// <summary>Seconds until the next UTC day / Monday.</summary>
        public static double SecondsToDay => (Day + 1) * 86400.0 - NetSession.UtcSeconds;
        public static double SecondsToWeek => ((Week + 1) * 7 - 3) * 86400.0 - NetSession.UtcSeconds;

        /// <summary>"5 h 12 min", "2 d 4 h".</summary>
        public static string Duration(double seconds)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
            if (t.TotalDays >= 1) return string.Format(CultureInfo.InvariantCulture, Localization.Extra("careerDaysHours", "{0} d {1} h"), (int)t.TotalDays, t.Hours);
            if (t.TotalHours >= 1) return string.Format(CultureInfo.InvariantCulture, Localization.Extra("careerHoursMinutes", "{0} h {1} min"), (int)t.TotalHours, t.Minutes);
            return string.Format(CultureInfo.InvariantCulture, Localization.Extra("careerMinutes", "{0} min"), Math.Max(1, t.Minutes));
        }

        // ---- The profile card

        /// <summary>The face shown for the pilot (Portrait.Show's descriptor): the one chosen with the pilot name, else an
        /// older save's own, else made from the seed.</summary>
        public static int[] Face()
        {
            var chosen = ChosenFace(out _);
            if (chosen != null) return chosen;
            if (State.portrait != null && State.portrait.Count == 5) return State.portrait.ToArray();
            return FaceFromSeed(State.seed);
        }

        /// <summary>The face picked with the pilot name (the main menu's pilot prompt, Mastery &amp; card), per machine like
        /// NetGame.PlayerName: PlayerPrefs "mp_face", "race|body,a,b,c,d". Null = none picked yet.</summary>
        public static int[] ChosenFace(out int race)
        {
            race = 0;
            string[] s = PlayerPrefs.GetString("mp_face", "").Split('|');
            if (s.Length != 2 || !int.TryParse(s[0], out race)) return null;
            string[] parts = s[1].Split(',');
            if (parts.Length != 5) return null;
            var f = new int[5];
            for (int i = 0; i < 5; i++) if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out f[i])) return null;
            return f;
        }

        /// <summary>False for MakeFace's female Terran set (10).</summary>
        public static bool IsMaleFace(int[] face) => face == null || face[0] != 10;

        public static void SetChosenFace(int[] face, int race) =>
            PlayerPrefs.SetString("mp_face", race.ToString(CultureInfo.InvariantCulture) + "|" + string.Join(",", face));

        /// <summary>A Terran face made from a number (another pilot's game without a face of its own).</summary>
        public static int[] FaceFromSeed(int seed) => MakeFace(new System.Random(seed), 0, (seed & 1) == 0);

        /// <summary>A face of 'race' (AgentGenerator.CreatePortrait's sets: Midorian 75 % Nivelian / 25 % Terran, Cyborg
        /// Terran, a female Terran set 10), its parts drawn from 'rng'.</summary>
        public static int[] MakeFace(System.Random rng, int race, bool male)
        {
            race = Flight.Standing.Look(race);
            int set = race;
            if (race == 3) set = rng.Next(100) < 75 ? 2 : 0;
            else if (race == 5) set = 0;
            if (race == 0 && !male) set = 10;
            var p = new int[5];
            p[0] = set;
            var counts = AgentData.PortraitPartCounts[Math.Min(set, AgentData.PortraitPartCounts.Length - 1)];
            for (int k = 0; k < 4; k++) p[k + 1] = rng.Next(Math.Max(1, counts[k]));
            return p;
        }

        /// <summary>What another player's game shows on the pilot's card (NetPlayer's card): rank|face|kills|missions|medals|
        /// renown this week|ship mastery|assists|squad kills|arena wins|contracts|motto. Bars are taken out of the motto.</summary>
        public static string CardText()
        {
            var f = Face();
            var (medals, _) = Achievements.Earned();
            string motto = (State.motto ?? "").Replace('|', '/');
            if (motto.Length > 48) motto = motto.Substring(0, 48);
            return string.Join("|", Rank.ToString(CultureInfo.InvariantCulture), string.Join(",", f),
                Session.Kills.ToString(CultureInfo.InvariantCulture), Session.FreelanceCompleted.ToString(CultureInfo.InvariantCulture),
                medals.ToString(CultureInfo.InvariantCulture), WeekRenown.ToString(CultureInfo.InvariantCulture),
                Mastery(Session.ShipIndex).ToString(CultureInfo.InvariantCulture), State.assists.ToString(CultureInfo.InvariantCulture),
                State.squadKills.ToString(CultureInfo.InvariantCulture), State.arenaWins.ToString(CultureInfo.InvariantCulture),
                State.contractsDone.ToString(CultureInfo.InvariantCulture), motto);
        }
    }

    /// <summary>A pilot's card as another game reads it (Career.CardText).</summary>
    public sealed class PilotCard
    {
        public int rank, kills, missions, medals, mastery, assists, squadKills, arenaWins, contracts;
        public long weekRenown;
        public int[] face;
        public string motto = "";

        public static PilotCard Parse(string text, int fallbackSeed)
        {
            var c = new PilotCard();
            var p = (text ?? "").Split('|');
            int I(int k) => k < p.Length && int.TryParse(p[k], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
            c.rank = I(0);
            if (p.Length > 1)
            {
                var parts = p[1].Split(',');
                if (parts.Length == 5)
                {
                    c.face = new int[5];
                    for (int i = 0; i < 5; i++) int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out c.face[i]);
                }
            }
            c.face ??= Career.FaceFromSeed(fallbackSeed);
            c.kills = I(2); c.missions = I(3); c.medals = I(4);
            c.weekRenown = p.Length > 5 && long.TryParse(p[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out long w) ? w : 0;
            c.mastery = I(6); c.assists = I(7); c.squadKills = I(8); c.arenaWins = I(9); c.contracts = I(10);
            c.motto = p.Length > 11 ? p[11] : "";
            return c;
        }
    }
}
