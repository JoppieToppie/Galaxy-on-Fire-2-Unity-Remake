// CareerContracts.cs
// Remake (docs/notes/multiplayer-progression.md "Contracts", "Quartermaster"): three daily and three weekly contracts per
// pilot, drawn from the pilot's seed and the session's UTC day / week (Career.Day / Week), paid the moment they are done
// (renown, merit tokens, credits). Guild Wars 2's lesson: the weekly ones carry most of the reward, so a missed day costs
// little. One daily may be swapped for another once a day. Kills count the squad's kills in the orbit and assists, so
// flying together finishes them sooner. Merit tokens buy from the quartermaster: six rare items a week, the same for
// every pilot (drawn from the week alone).

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GoF2Remake.Data
{
    public enum ContractKind
    {
        Kills, PirateKills, Assists, Ore, Cores, Missions, Profit, Stations, Wingtime,
        ArenaWins, Distress, SquadMissions, Bounties,
    }

    [Serializable]
    public class CareerContract
    {
        public int kind, target, progress;
        public bool weekly, done;
        public List<int> stations = new List<int>();
        public ContractKind Kind => (ContractKind)kind;
    }

    public static partial class Career
    {
        public const int DailyCount = 3, WeeklyCount = 3;

        struct Template { public ContractKind kind; public int min, max, round; public bool daily, weekly; }

        static readonly Template[] Templates =
        {
            new Template { kind = ContractKind.Kills, min = 12, max = 25, daily = true, weekly = true },
            new Template { kind = ContractKind.PirateKills, min = 6, max = 12, daily = true, weekly = true },
            new Template { kind = ContractKind.Assists, min = 4, max = 8, daily = true },
            new Template { kind = ContractKind.Ore, min = 15, max = 35, daily = true, weekly = true },
            new Template { kind = ContractKind.Cores, min = 2, max = 4, daily = true },
            new Template { kind = ContractKind.Missions, min = 2, max = 3, daily = true, weekly = true },
            new Template { kind = ContractKind.Profit, min = 30, max = 90, round = 1000, daily = true, weekly = true },
            new Template { kind = ContractKind.Stations, min = 3, max = 5, daily = true, weekly = true },
            new Template { kind = ContractKind.Wingtime, min = 10, max = 20, daily = true, weekly = true },
            new Template { kind = ContractKind.ArenaWins, min = 1, max = 1, weekly = true },
            new Template { kind = ContractKind.Distress, min = 1, max = 1, weekly = true },
            new Template { kind = ContractKind.SquadMissions, min = 1, max = 1, weekly = true },
            new Template { kind = ContractKind.Bounties, min = 1, max = 1, weekly = true },
        };

        /// <summary>A weekly contract's amount: the daily range x 5 (the one-off kinds 2..4).</summary>
        static int Amount(Template t, bool weekly, System.Random rng)
        {
            int min = t.min, max = t.max;
            if (weekly) { if (t.max == 1) { min = 2; max = 4; } else { min *= 5; max *= 5; } }
            int v = rng.Next(min, max + 1);
            return t.round > 0 ? v * t.round : v;
        }

        /// <summary>The kinds a deed advances (the squad's kills and assists count as kills).</summary>
        static bool Counts(ContractKind k, Deed d) => k switch
        {
            ContractKind.Kills => d == Deed.Kill || d == Deed.SquadKill || d == Deed.Assist,
            ContractKind.PirateKills => d == Deed.PirateKill,
            ContractKind.Assists => d == Deed.Assist,
            ContractKind.Ore => d == Deed.Ore,
            ContractKind.Cores => d == Deed.Core,
            ContractKind.Missions => d == Deed.Mission || d == Deed.SquadMission,
            ContractKind.Profit => d == Deed.TradeProfit,
            ContractKind.Stations => d == Deed.Dock,
            ContractKind.Wingtime => d == Deed.Wingtime,
            ContractKind.ArenaWins => d == Deed.ArenaWin,
            ContractKind.Distress => d == Deed.Distress,
            ContractKind.SquadMissions => d == Deed.SquadMission || (d == Deed.Mission && (GameHooks.WingmatesNearby?.Invoke() ?? 0) > 0),
            ContractKind.Bounties => d == Deed.Bounty,
            _ => false,
        };

        /// <summary>New contracts when the day or the week turned (also the first time).</summary>
        public static void Refresh()
        {
            if (!Active) return;
            int day = Day, week = Week;
            if (State.week != week)
            {
                State.contracts.RemoveAll(c => c.weekly);
                State.contracts.AddRange(Roll(State.seed, week, true, WeeklyCount, null));
                State.week = week;
            }
            if (State.day != day)
            {
                State.contracts.RemoveAll(c => !c.weekly);
                State.contracts.AddRange(Roll(State.seed, day, false, DailyCount, null));
                State.day = day;
            }
        }

        /// <summary>'count' contracts of different kinds from the pilot's seed and the day (or week), none of 'except'.</summary>
        public static List<CareerContract> Roll(int seed, int period, bool weekly, int count, ICollection<ContractKind> except)
        {
            var rng = new System.Random(unchecked(seed * 31 + period * 7919 + (weekly ? 104729 : 0)));
            var pool = new List<Template>();
            foreach (var t in Templates) if ((weekly ? t.weekly : t.daily) && (except == null || !except.Contains(t.kind))) pool.Add(t);
            var list = new List<CareerContract>();
            while (list.Count < count && pool.Count > 0)
            {
                int i = rng.Next(pool.Count);
                var t = pool[i];
                pool.RemoveAt(i);
                list.Add(new CareerContract { kind = (int)t.kind, target = Amount(t, weekly, rng), weekly = weekly });
            }
            return list;
        }

        /// <summary>Today's dailies then the week's, in the order they were drawn.</summary>
        public static List<CareerContract> Contracts { get { Refresh(); return State.contracts; } }

        static void Advance(Deed deed, long amount)
        {
            foreach (var c in State.contracts.ToArray())
            {
                if (c.done || !Counts(c.Kind, deed)) continue;
                if (c.Kind == ContractKind.Stations)
                {
                    c.stations ??= new List<int>();
                    if (State.lastDock < 0 || c.stations.Contains(State.lastDock)) continue;
                    c.stations.Add(State.lastDock);
                }
                c.progress = (int)Math.Min(c.target, c.progress + amount);
                if (c.progress >= c.target) Complete(c);
            }
        }

        static void Complete(CareerContract c)
        {
            c.done = true;
            State.contractsDone++;
            int renown = ContractRenown(c), tokens = ContractTokens(c);
            long credits = ContractCredits(c);
            State.tokens += tokens;
            Session.Credits += credits;
            AddRenown(renown, false);
            GameHooks.CareerDeed?.Invoke(Deed.Contract, 1);
            GameHooks.Notice?.Invoke(string.Format(Localization.Extra("contractDone", "Contract done: {0} (+{1} renown, +{2} merits, +{3} cr)"),
                ContractText(c), renown, tokens, credits.ToString("N0")));
        }

        public static int ContractRenown(CareerContract c) => c.weekly ? 800 : 150;
        public static int ContractTokens(CareerContract c) => c.weekly ? 15 : 3;
        /// <summary>Credits grow with the rank (to rank 40).</summary>
        public static long ContractCredits(CareerContract c)
        {
            int r = Math.Min(40, Rank);
            return c.weekly ? 50000 + 4000L * r : 8000 + 800L * r;
        }

        /// <summary>"Destroy 15 hostile ships", "Make 60 000 cr of trade profit".</summary>
        public static string ContractText(CareerContract c)
        {
            string n = c.target.ToString("N0");
            return c.Kind switch
            {
                ContractKind.Kills => string.Format(Localization.Extra("contractKills", "Destroy {0} hostile ships (your squad's count)"), n),
                ContractKind.PirateKills => string.Format(Localization.Extra("contractPirates", "Destroy {0} pirates"), n),
                ContractKind.Assists => string.Format(Localization.Extra("contractAssists", "Help another pilot destroy {0} ships"), n),
                ContractKind.Ore => string.Format(Localization.Extra("contractOre", "Mine {0} t of ore"), n),
                ContractKind.Cores => string.Format(Localization.Extra("contractCores", "Mine {0} asteroid cores"), n),
                ContractKind.Missions => string.Format(Localization.Extra("contractMissions", "Complete {0} freelance missions"), n),
                ContractKind.Profit => string.Format(Localization.Extra("contractProfit", "Make {0} cr of trade profit"), n),
                ContractKind.Stations => string.Format(Localization.Extra("contractStations", "Dock at {0} different stations"), n),
                ContractKind.Wingtime => string.Format(Localization.Extra("contractWingtime", "Fly {0} minutes with a squadmate in the orbit"), n),
                ContractKind.ArenaWins => string.Format(Localization.Extra("contractArena", "Win {0} arena matches"), n),
                ContractKind.Distress => string.Format(Localization.Extra("contractDistress", "Answer {0} distress calls"), n),
                ContractKind.SquadMissions => string.Format(Localization.Extra("contractSquadMissions", "Complete {0} missions with your squad"), n),
                ContractKind.Bounties => string.Format(Localization.Extra("contractBounties", "Collect {0} pirate board bounties"), n),
                _ => "",
            };
        }

        /// <summary>A daily may be swapped once a day (not a done one).</summary>
        public static bool CanReroll(CareerContract c) => Active && c != null && !c.weekly && !c.done && State.rerollDay != Day;

        public static bool Reroll(CareerContract c)
        {
            Refresh();
            if (!CanReroll(c) || !State.contracts.Contains(c)) return false;
            var have = new HashSet<ContractKind>();
            foreach (var o in State.contracts) if (!o.weekly) have.Add(o.Kind);
            var fresh = Roll(State.seed ^ 0x5bd1e995, Day, false, 1, have);
            if (fresh.Count == 0) return false;
            int i = State.contracts.IndexOf(c);
            State.contracts[i] = fresh[0];
            State.rerollDay = Day;
            return true;
        }

        // ---- The quartermaster (merit tokens)

        public const int ShopSize = 6;

        /// <summary>The week's six items: rare equipment and weapons (tech 5 and up, worth 20 000 cr or more), drawn from
        /// the week alone so every pilot sees the same.</summary>
        public static List<int> ShopItems(Database db, int week)
        {
            var pool = new List<int>();
            foreach (var it in db.Items)
            {
                if (it == null || it.modded || it.type == "commodity" || it.techLevel < 5 || it.maxPrice < 20000) continue;
                if (!Hangar.IsSaleable(it.index) || (GameHooks.SessionItemBanned?.Invoke(it.index) ?? false)) continue;
                pool.Add(it.index);
            }
            var rng = new System.Random(week * 2654435 + 17);
            var list = new List<int>();
            while (list.Count < ShopSize && pool.Count > 0) { int i = rng.Next(pool.Count); list.Add(pool[i]); pool.RemoveAt(i); }
            return list;
        }

        /// <summary>Merit tokens for an item: its top price / 12 000, 4..60.</summary>
        public static int ShopPrice(ItemData it) => it == null ? 0 : Mathf.Clamp(Mathf.RoundToInt(it.maxPrice / 12000f), 4, 60);

        static string BoughtKey(int item) => Week.ToString(CultureInfo.InvariantCulture) + "|" + item.ToString(CultureInfo.InvariantCulture);

        /// <summary>One of each item a week.</summary>
        public static bool ShopBought(int item) => State.shopBought.Contains(BoughtKey(item));

        public enum ShopResult { Ok, NoTokens, HoldFull, Bought, NotOffered }

        public static ShopResult Buy(Database db, int item)
        {
            if (!ShopItems(db, Week).Contains(item)) return ShopResult.NotOffered;
            if (ShopBought(item)) return ShopResult.Bought;
            var it = db.Item(item);
            int price = ShopPrice(it);
            if (State.tokens < price) return ShopResult.NoTokens;
            if (Shop.FreeCargo(db) < 1) return ShopResult.HoldFull;
            State.tokens -= price;
            Shop.AddToCargo(item, 1);
            State.shopBought.RemoveAll(k => !k.StartsWith(Week.ToString(CultureInfo.InvariantCulture) + "|", StringComparison.Ordinal));
            State.shopBought.Add(BoughtKey(item));
            Session.SeenItems.Add(item);
            return ShopResult.Ok;
        }
    }
}
