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
            Assert.IsFalse(NetWorld.Settle(host, account, Gold, -6, 0), "more than aboard");
            Assert.IsTrue(NetWorld.Settle(host, account, Gold, -5, 0));
            Assert.AreEqual(0, Shop.CargoOf(Gold));
            Assert.IsFalse(NetWorld.Settle(host, account, Gold, 5, -501), "more than the wallet");
            Assert.AreEqual(0, Shop.CargoOf(Gold), "nothing for nothing");
            Assert.IsTrue(NetWorld.Settle(host, account, Gold, 5, -400));
            Assert.AreEqual(5, Shop.CargoOf(Gold));
            Assert.AreEqual(100, Session.Credits);
            Session.Unsaleable.Add(Gold);
            Assert.IsFalse(NetWorld.Settle(host, account, Gold, -1, 0), "a story item");
            NetGame.ShutdownNow();
            yield return Run(1f);
        }
    }
}
