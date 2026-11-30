// CareerTests.cs
// Feature: docs/notes/multiplayer-progression.md (the multiplayer pilot career, Data.Career): renown only in a session, the
// rank curve (200 + 60 r to the next) and titles, the wing bonus (+10 % a squadmate in the orbit, 3 at most) and the
// server's victory bonus, trade profit over what an item cost, ship mastery (400 / 1200 / 3000 / 6000 / 10000), perks (a
// point every second rank, 3 levels, off with the "careerperks" rule), contracts (3 daily and 3 weekly of different kinds,
// the same for the same pilot and day, paid when done, one swap a day), the merit quartermaster (six items a week, one of
// each), the pilot card's text and the save.

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class CareerTests : SandboxTest
    {
        Func<bool> active;
        Func<int> mates;
        Func<float> bonus;

        [SetUp]
        public void InSession()
        {
            active = NetSession.ActiveProvider;
            mates = GameHooks.WingmatesNearby;
            bonus = GameHooks.RenownBonus;
            NetSession.ActiveProvider = () => true;
            GameHooks.WingmatesNearby = () => 0;
            GameHooks.RenownBonus = () => 0f;
            Career.Reset();
        }

        [TearDown]
        public void OutOfSession()
        {
            NetSession.ActiveProvider = active;
            GameHooks.WingmatesNearby = mates;
            GameHooks.RenownBonus = bonus;
            Career.Reset();
        }

        [Test]
        public void RenownOnlyInASession()
        {
            NetSession.ActiveProvider = () => false;
            Career.Note(Deed.Kill);
            Assert.AreEqual(0, Career.State.renown);
            NetSession.ActiveProvider = () => true;
            Career.Note(Deed.Kill);
            Assert.AreEqual(Career.RenownOf(Deed.Kill), Career.State.renown);
        }

        [Test]
        public void TheRankCurveAndTitles()
        {
            Assert.AreEqual(0, Career.RankStart(0));
            Assert.AreEqual(200, Career.RankStart(1));
            Assert.AreEqual(200 + 260, Career.RankStart(2));
            for (int r = 1; r < 200; r++)
            {
                Assert.AreEqual(Career.RankStart(r - 1) + Career.RankCost(r - 1), Career.RankStart(r));
                Assert.AreEqual(r, Career.RankOf(Career.RankStart(r)));
                Assert.AreEqual(r - 1, Career.RankOf(Career.RankStart(r) - 1));
            }
            Assert.AreEqual("Recruit", Career.Title(0));
            Assert.AreEqual("Commander", Career.Title(20));
            Assert.AreEqual("Admiral", Career.Title(59));
            Assert.AreEqual("Legend 1", Career.Title(60));
            Assert.AreEqual("Legend 3", Career.Title(70));
        }

        [Test]
        public void ARankPaysMeritTokensAndTheNoticeComesOnce()
        {
            Assert.IsNull(Career.RankUp(), "the first look takes the rank quietly");
            Career.AddRenown(Career.RankStart(5));
            Assert.AreEqual(5 * Career.TokensPerRank, Career.State.tokens);
            StringAssert.Contains("Promoted to rank 5", Career.RankUp());
            Assert.IsNull(Career.RankUp());
        }

        [Test]
        public void TheWingBonusAndTheServersVictoryBonus()
        {
            GameHooks.WingmatesNearby = () => 5;   // three count
            Career.Note(Deed.Mission);
            Assert.AreEqual(Mathf.RoundToInt(60 * 1.3f), Career.State.renown);
            Career.Reset();
            GameHooks.WingmatesNearby = () => 0;
            GameHooks.RenownBonus = () => 0.5f;
            Career.Note(Deed.Mission);
            Assert.AreEqual(90, Career.State.renown);
            Career.Reset();
            Career.Note(Deed.Contract, 1, 150);
            Assert.AreEqual(150, Career.State.renown, "a contract's renown takes no bonus");
        }

        [Test]
        public void TradeProfitOverWhatTheItemCost()
        {
            Career.Sold(7, 5000);
            Assert.AreEqual(0, Career.State.tradeProfit, "nothing recorded as bought: no trade profit (mined or looted)");
            Career.Bought(7, 1000);
            Career.Bought(7, 2000);
            Career.Sold(7, 4500);   // 3000 over the average 1500
            Assert.AreEqual(3000, Career.State.tradeProfit);
            Assert.AreEqual(3000 / Career.ProfitPerRenown, Career.State.renown);
            Career.Sold(7, 1000);   // a loss: nothing
            Assert.AreEqual(3000, Career.State.tradeProfit);
            Career.Sold(7, 9000);   // none left at that cost
            Assert.AreEqual(3000, Career.State.tradeProfit);
        }

        [Test]
        public void ShipMasteryFollowsTheHullFlown()
        {
            Session.ShipIndex = 3;
            Career.AddRenown(1300);
            Assert.AreEqual(2, Career.Mastery(3));
            Assert.AreEqual(0, Career.Mastery(4));
            Career.AddRenown(500, false);
            Assert.AreEqual(1300, Career.MasteryXp(3), "a server's reward doesn't master the hull");
            Assert.AreEqual(Career.MaxMastery, Career.MasteryLevel(10000));
            Assert.AreEqual(-1, Career.MasteryNext(10000));
            Assert.AreEqual(3000, Career.MasteryNext(1200));
        }

        [Test]
        public void PerksTakePointsAndTheRuleTurnsThemOff()
        {
            Assert.IsFalse(Career.Raise(Perk.Gunnery), "no points at rank 0");
            Career.AddRenown(Career.RankStart(8));   // 4 points
            Assert.AreEqual(4, Career.PerkPointsFree);
            for (int i = 0; i < 3; i++) Assert.IsTrue(Career.Raise(Perk.Gunnery));
            Assert.IsFalse(Career.Raise(Perk.Gunnery), "3 levels at most");
            Assert.IsTrue(Career.Raise(Perk.CargoExpert));
            Assert.AreEqual(0, Career.PerkPointsFree);
            using (new SettingsScope<bool>(() => Settings.CareerPerks, v => Settings.CareerPerks = v))
            {
                Settings.CareerPerks = true;
                Assert.AreEqual(1.12f, Career.More(Perk.Gunnery), 1e-4f);
                Assert.AreEqual(1f, Career.Less(Perk.RapidLoader), "a perk not learnt");
                Assert.AreEqual(3, Career.JumpCells(3));
                Settings.CareerPerks = false;
                Assert.AreEqual(1f, Career.More(Perk.Gunnery));
                Assert.AreEqual(100, Career.HullPoints(100));
            }
            Career.ResetPerks();
            Assert.AreEqual(4, Career.PerkPointsFree);
        }

        [Test]
        public void TheNavigatorNeverMakesAJumpFree()
        {
            Career.AddRenown(Career.RankStart(6));
            for (int i = 0; i < 3; i++) Career.Raise(Perk.Navigator);
            using (new SettingsScope<bool>(() => Settings.CareerPerks, v => Settings.CareerPerks = v))
            {
                Settings.CareerPerks = true;
                Assert.AreEqual(1, Career.JumpCells(1));
                Assert.AreEqual(3, Career.JumpCells(4));   // 4 x 0.7 = 2.8 -> 3
                Assert.AreEqual(0, Career.JumpCells(0));
            }
        }

        [Test]
        public void ContractsAreThreeDailyAndThreeWeeklyOfDifferentKinds()
        {
            var list = Career.Contracts;
            Assert.AreEqual(Career.DailyCount, list.Count(c => !c.weekly));
            Assert.AreEqual(Career.WeeklyCount, list.Count(c => c.weekly));
            Assert.AreEqual(Career.DailyCount, list.Where(c => !c.weekly).Select(c => c.kind).Distinct().Count());
            Assert.AreEqual(Career.WeeklyCount, list.Where(c => c.weekly).Select(c => c.kind).Distinct().Count());
            foreach (var c in list) Assert.IsNotEmpty(Career.ContractText(c));
            // The same pilot and day: the same contracts; another day: others (most of the time).
            var a = Career.Roll(1234, 20000, false, 3, null).Select(c => (c.kind, c.target)).ToList();
            var b = Career.Roll(1234, 20000, false, 3, null).Select(c => (c.kind, c.target)).ToList();
            CollectionAssert.AreEqual(a, b);
            // The one-off kinds are weekly only.
            for (int day = 0; day < 50; day++)
                foreach (var c in Career.Roll(99, day, false, 3, null))
                    Assert.IsFalse(c.Kind == ContractKind.ArenaWins || c.Kind == ContractKind.Distress || c.Kind == ContractKind.Bounties);
        }

        [Test]
        public void AContractPaysWhenDone()
        {
            var c = new CareerContract { kind = (int)ContractKind.Ore, target = 10 };
            Career.Refresh();
            Career.State.contracts.Clear();
            Career.State.contracts.Add(c);
            long credits = Session.Credits;
            Career.Note(Deed.Ore, 4);
            Assert.AreEqual(4, c.progress);
            Assert.IsFalse(c.done);
            Career.Note(Deed.Ore, 20);
            Assert.IsTrue(c.done);
            Assert.AreEqual(10, c.progress);
            Assert.AreEqual(Career.ContractTokens(c), Career.State.tokens);
            Assert.AreEqual(credits + Career.ContractCredits(c), Session.Credits);
            Assert.AreEqual(1, Career.State.contractsDone);
            Assert.AreEqual(24 + Career.ContractRenown(c), Career.State.renown);
        }

        [Test]
        public void SquadKillsAndAssistsCountTowardKills()
        {
            Career.Refresh();
            Career.State.contracts.Clear();
            var c = new CareerContract { kind = (int)ContractKind.Kills, target = 5 };
            Career.State.contracts.Add(c);
            Career.Note(Deed.Kill);
            Career.Note(Deed.SquadKill);
            Career.Note(Deed.Assist);
            Assert.AreEqual(3, c.progress);
            Assert.AreEqual(1, Career.State.squadKills);
            Assert.AreEqual(1, Career.State.assists);
        }

        [Test]
        public void OneSwapADay()
        {
            var daily = Career.Contracts.First(c => !c.weekly);
            var weekly = Career.Contracts.First(c => c.weekly);
            Assert.IsFalse(Career.CanReroll(weekly));
            Assert.IsTrue(Career.Reroll(daily));
            Assert.AreEqual(Career.DailyCount, Career.State.contracts.Count(c => !c.weekly));
            Assert.AreEqual(Career.DailyCount, Career.State.contracts.Where(c => !c.weekly).Select(c => c.kind).Distinct().Count());
            Assert.IsFalse(Career.Reroll(Career.State.contracts.First(c => !c.weekly)), "one a day");
        }

        [Test]
        public void TheQuartermaster()
        {
            var items = Career.ShopItems(Db, 3000);
            Assert.AreEqual(Career.ShopSize, items.Count);
            CollectionAssert.AreEqual(items, Career.ShopItems(Db, 3000), "the same for everyone that week");
            foreach (int i in items)
            {
                var it = Db.Item(i);
                Assert.AreNotEqual("commodity", it.type);
                Assert.GreaterOrEqual(it.techLevel, 5);
                Assert.That(Career.ShopPrice(it), Is.InRange(4, 60));
            }
            int item = Career.ShopItems(Db, Career.Week)[0];
            Assert.AreEqual(Career.ShopResult.NoTokens, Career.Buy(Db, item));
            Career.State.tokens = 100;
            Assert.AreEqual(Career.ShopResult.Ok, Career.Buy(Db, item));
            Assert.AreEqual(100 - Career.ShopPrice(Db.Item(item)), Career.State.tokens);
            Assert.AreEqual(1, Shop.CargoOf(item));
            Assert.AreEqual(Career.ShopResult.Bought, Career.Buy(Db, item), "one of each a week");
        }

        [Test]
        public void TheCardReadsBack()
        {
            Career.AddRenown(Career.RankStart(12));
            Career.State.motto = "Fly | free";
            Career.State.assists = 7;
            var card = PilotCard.Parse(Career.CardText(), 0);
            Assert.AreEqual(12, card.rank);
            Assert.AreEqual(7, card.assists);
            Assert.AreEqual("Fly / free", card.motto, "no bars inside a field");
            CollectionAssert.AreEqual(Career.Face(), card.face);
            Assert.AreEqual(5, PilotCard.Parse("", 42).face.Length, "an empty card: a face from the seed");
        }

        [Test]
        public void TheCareerIsSaved()
        {
            Career.AddRenown(5000);
            Career.State.tokens = 33;
            Career.Bought(5, 700);
            var json = JsonUtility.ToJson(new SaveData { career = Career.State });
            Career.Reset();
            Career.Load(JsonUtility.FromJson<SaveData>(json).career);
            Assert.AreEqual(5000, Career.State.renown);
            Assert.AreEqual(33, Career.State.tokens);
            Assert.AreEqual(new List<int> { 5 }, Career.State.costItems);
            Career.Load(null);
            Assert.AreEqual(0, Career.State.renown, "an older save: a new career");
            Assert.AreNotEqual(0, Career.State.seed);
        }
    }
}
