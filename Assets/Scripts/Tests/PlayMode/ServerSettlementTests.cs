// ServerSettlementTests.cs
// Feature: docs/notes/multiplayer-social.md "Trades between players", docs/notes/multiplayer-progression.md "Market orders":
// a server that keeps profiles moves the goods and credits between the saved games itself, all of it or nothing, and only
// what they hold. A persistent world hosted here (its own pilot, and saved games of pilots who aren't online, made by hand).

using System.Collections;
using System.Collections.Generic;
using System.IO;
using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class ServerSettlementTests : PlayModeTest
    {
        const int Gold = 85, Other = 90;
        const string Ann = "testpilotann", Bob = "testpilotbob";
        string savedName;
        bool hadName, wantedPersistent;

        [SetUp]
        public void HostSettings()
        {
            hadName = PlayerPrefs.HasKey("mp_name");
            savedName = PlayerPrefs.GetString("mp_name", "");
            PlayerPrefs.SetString("mp_name", "Tester");
            wantedPersistent = NetGame.HostWantsPersistent;
        }

        [TearDown]
        public void RestoreSettings()
        {
            NetGame.HostWantsPersistent = wantedPersistent;
            if (hadName) PlayerPrefs.SetString("mp_name", savedName);
            else PlayerPrefs.DeleteKey("mp_name");
        }

        IEnumerator Host()
        {
            yield return Load("MainMenu");
            NetGame.HostWantsPersistent = true;   // (the menu sets it from the Host card as it opens)
            Assert.IsTrue(NetGame.StartHost(), NetGame.Status);
            yield return WaitFor(() => Find<StationLevel>() != null, 60f, "docked at the session's station");
            yield return Run(1f);
            Assert.IsTrue(NetProfiles.Enabled, "the world keeps profiles");
        }

        static void Pilot(string id, long credits, params ItemStack[] cargo) =>
            File.WriteAllText(Path.Combine(NetProfiles.Folder, id + ".json"),
                              JsonUtility.ToJson(new SaveData { credits = credits, cargo = new List<ItemStack>(cargo) }));

        static void Holds(string id, long credits, int gold, int other)
        {
            Assert.AreEqual(credits, NetProfiles.CreditAmount(id), id + "'s credits");
            Assert.AreEqual(gold, NetProfiles.CargoAmount(id, Gold), id + "'s gold");
            Assert.AreEqual(other, NetProfiles.CargoAmount(id, Other), id + "'s other goods");
        }

        static NetTrade.Offer Offer(long credits, params ItemStack[] items)
        {
            var o = new NetTrade.Offer { credits = credits };
            o.items.AddRange(items);
            return o;
        }

        [UnityTest]
        public IEnumerator TradesMoveBothSidesOrNeither()
        {
            yield return Host();
            Pilot(Ann, 1000, new ItemStack(Gold, 10));
            Pilot(Bob, 200, new ItemStack(Gold, 1), new ItemStack(Other, 4));

            Assert.IsTrue(NetTrade.Settle(Ann, Offer(300, new ItemStack(Gold, 6)), Bob, Offer(50, new ItemStack(Gold, 1), new ItemStack(Other, 4))));
            Holds(Ann, 750, 5, 4);
            Holds(Bob, 450, 6, 0);

            Assert.IsFalse(NetTrade.Settle(Ann, Offer(10), Bob, Offer(0, new ItemStack(Other, 1))), "goods Bob hasn't");
            Assert.IsFalse(NetTrade.Settle(Ann, Offer(751), Bob, Offer(0, new ItemStack(Gold, 1))), "credits Ann hasn't");
            Assert.IsFalse(NetTrade.Settle(Ann, Offer(1), null, Offer(0)), "no profile");
            Holds(Ann, 750, 5, 4);
            Holds(Bob, 450, 6, 0);
            NetGame.ShutdownNow();
            yield return Run(1f);
        }

        /// <summary>The hosting player's goods are the running game's: the commit moves them there, the trade's payment and
        /// delivery add nothing.</summary>
        [UnityTest]
        public IEnumerator TheHostsOwnGameMovesOnce()
        {
            yield return Host();
            string host = NetProfiles.AccountOf(NetGame.LocalId);
            Assert.IsNotNull(host);
            Assert.IsTrue(NetProfiles.ServerMovesOwnGoods);
            Session.Cargo.Clear();
            Shop.AddToCargo(Gold, 8);
            Session.Credits = 500;
            Pilot(Bob, 200, new ItemStack(Other, 4));
            var mine = Offer(100, new ItemStack(Gold, 3));
            var theirs = Offer(0, new ItemStack(Other, 4));

            NetTradeClient.OnPay(1, mine.Pack());
            Assert.AreEqual(8, Shop.CargoOf(Gold), "paying takes nothing yet");
            Assert.IsTrue(NetTrade.Settle(host, mine, Bob, theirs));
            NetTradeClient.OnDeliver(1, theirs.Pack(), false, "Bob");
            Assert.AreEqual(5, Shop.CargoOf(Gold));
            Assert.AreEqual(4, Shop.CargoOf(Other));
            Assert.AreEqual(400, Session.Credits);
            Holds(Bob, 300, 3, 0);
            NetGame.ShutdownNow();
            yield return Run(1f);
        }

        [UnityTest]
        public IEnumerator MarketOrdersComeOutOfTheSavedGame()
        {
            yield return Host();
            ulong host = NetGame.LocalId;
            string account = NetProfiles.AccountOf(host);
            Session.Cargo.Clear();
            Shop.AddToCargo(Gold, 5);
            Session.Credits = 500;
            var order = new MarketOrder { station = 78, item = Gold, amount = 6, price = 100, key = account, name = "Tester" };
            Assert.IsFalse(NetWorld.ListOrder(host, account, order), "more than aboard");
            Assert.AreEqual(0, NetWorld.Market.Count);
            order.amount = 5;
            Session.Unsaleable.Add(Gold);
            Assert.IsFalse(NetWorld.ListOrder(host, account, order), "a story item");
            Session.Unsaleable.Remove(Gold);
            Assert.IsFalse(NetWorld.ListOrder(host, Bob, order), "a profile this connection doesn't play");
            Assert.IsTrue(NetWorld.ListOrder(host, account, order));
            Assert.AreEqual(0, Shop.CargoOf(Gold));
            Assert.AreEqual(1, SavedWorld().market.Count, "listed on disk with the goods");
            Assert.IsTrue(NetWorld.TakeBack(host, account, order));
            Assert.AreEqual(5, Shop.CargoOf(Gold));
            Assert.AreEqual(0, SavedWorld().market.Count);
            NetGame.ShutdownNow();
            yield return Run(1f);
        }

        static WorldSave SavedWorld() => JsonUtility.FromJson<WorldSave>(File.ReadAllText(Path.Combine(NetProfiles.Folder, "world.json")));

        /// <summary>A purchase: the goods, the price, the rest of the order and the seller's pay in one commit.</summary>
        [UnityTest]
        public IEnumerator APurchasePaysTheSellerInTheSameCommit()
        {
            yield return Host();
            ulong host = NetGame.LocalId;
            string account = NetProfiles.AccountOf(host);
            Session.Cargo.Clear();
            Session.Credits = 1000;
            Pilot(Bob, 200);
            NetWorld.ApplyMarket(new MarketTarget
            {
                commits = 1, serial = 7,
                orders = { new MarketOrder { id = 7, station = 78, item = Gold, amount = 5, price = 100, key = Bob, name = "Bob" } },
            });
            var order = NetWorld.Market[0];
            Assert.IsFalse(NetWorld.Buy(host, account, order, 5, 1001, out _), "more than the wallet");
            Holds(Bob, 200, 0, 0);
            Assert.IsTrue(NetWorld.Buy(host, account, order, 2, 200, out bool paid));
            Assert.IsTrue(paid);
            Holds(Bob, 390, 0, 0);
            Assert.AreEqual(2, Shop.CargoOf(Gold));
            Assert.AreEqual(800, Session.Credits);
            Assert.AreSame(order, NetWorld.Market[0], "payments under way hold on to it");
            Assert.AreEqual(3, order.amount);
            Assert.AreEqual(3, SavedWorld().market[0].amount);
            Assert.IsTrue(NetWorld.Buy(host, account, order, 3, 300, out _));
            Assert.AreEqual(0, NetWorld.Market.Count);
            NetGame.ShutdownNow();
            yield return Run(1f);
        }

        /// <summary>The commit stands but a file can't be written yet: the host's running game has moved, what it does until
        /// the retry stays, and the retry finishes the rest.</summary>
        [UnityTest]
        public IEnumerator APendingCommitKeepsWhatTheHostDidSince()
        {
            yield return Host();
            ulong host = NetGame.LocalId;
            string account = NetProfiles.AccountOf(host);
            Session.Cargo.Clear();
            Shop.AddToCargo(Gold, 5);
            Session.Credits = 500;
            string world = Path.Combine(NetProfiles.Folder, "world.json");
            if (File.Exists(world)) File.Delete(world);
            Directory.CreateDirectory(world);   // no file can take its place
            LogAssert.ignoreFailingMessages = true;
            Assert.IsTrue(NetWorld.ListOrder(host, account, new MarketOrder { station = 78, item = Gold, amount = 4, price = 100, key = account, name = "Tester" }));
            Assert.IsTrue(NetPlayerStations.ProfileWritesBlocked, "the journal waits");
            Assert.AreEqual(1, Shop.CargoOf(Gold), "the running game moved with the commit");
            Assert.AreEqual(1, NetWorld.Market.Count);

            Session.Credits -= 120;   // played on
            Shop.RemoveFromCargo(Gold, 1);
            Directory.Delete(world);
            yield return WaitFor(() => !NetPlayerStations.ProfileWritesBlocked, 20f, "the retry");
            LogAssert.ignoreFailingMessages = false;
            Assert.AreEqual(380, Session.Credits);
            Assert.AreEqual(0, Shop.CargoOf(Gold));
            Assert.AreEqual(1, SavedWorld().market.Count);
            NetGame.ShutdownNow();
            yield return Run(1f);
        }

        /// <summary>A journal found after a crash brings world.json up to its commit, and never back behind a later one.</summary>
        [UnityTest]
        public IEnumerator AReplayedMarketCommitCountsOnce()
        {
            yield return Host();
            NetGame.ShutdownNow();
            yield return Run(1f);
            string file = Path.Combine(NetProfiles.Folder, "world.json");
            File.WriteAllText(file, JsonUtility.ToJson(new WorldSave { warChest = 42, marketCommits = 3 }));
            var target = new MarketTarget { commits = 4, serial = 9, orders = { new MarketOrder { id = 9, station = 78, item = Gold, amount = 5, price = 1, key = Bob } } };
            Assert.IsTrue(NetWorld.ApplyMarket(target));
            var world = SavedWorld();
            Assert.AreEqual(1, world.market.Count);
            Assert.AreEqual(9, world.marketSerial);
            Assert.AreEqual(42, world.warChest, "the rest of the world stays");
            world.market.Clear();
            world.marketCommits = 5;
            File.WriteAllText(file, JsonUtility.ToJson(world));
            Assert.IsTrue(NetWorld.ApplyMarket(target));
            Assert.AreEqual(0, SavedWorld().market.Count);
        }

        /// <summary>Like for like: accepted, and nothing moves.</summary>
        [UnityTest]
        public IEnumerator AnEqualTradeWritesNothing()
        {
            yield return Host();
            Pilot(Ann, 1000);
            Pilot(Bob, 200);
            Assert.IsTrue(NetTrade.Settle(Ann, Offer(100), Bob, Offer(100)));
            Holds(Ann, 1000, 0, 0);
            Holds(Bob, 200, 0, 0);
            NetGame.ShutdownNow();
            yield return Run(1f);
        }
    }
}
