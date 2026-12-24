// NetSaleLedgerTests.cs
// Feature: docs/notes/multiplayer-sync.md "Shared shop stock" > what a pilot really had (NetSaleLedger): on a server with
// profiles only goods of the saved game, bought here or moved in by the server count as sold, each once per visit.
// Expected values: hand-made saved games and sales.

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class NetSaleLedgerTests : SandboxTest
    {
        const int Gold = 85, Other = 90;

        static SaveData Saved(params ItemStack[] cargo) => new SaveData { cargo = new List<ItemStack>(cargo) };

        static void Check(NetSaleLedger.Visit visit, int item, int units, int known, int brought)
        {
            Assert.AreEqual(known, visit.Sell(item, units, out int delivered), "units it had");
            Assert.AreEqual(brought, delivered, "units it brought");
        }

        [Test]
        public void GoodsAboardSellOnce()
        {
            var visit = new NetSaleLedger.Visit(Saved(new ItemStack(Gold, 30), new ItemStack(Gold, 10)));
            Check(visit, Gold, 25, 25, 25);
            Check(visit, Gold, 25, 15, 15);
            Check(visit, Gold, 25, 0, 0);
        }

        [Test]
        public void GoodsItNeverHadDontCount()
        {
            var visit = new NetSaleLedger.Visit(Saved(new ItemStack(Gold, 5)));
            Check(visit, Other, 1000, 0, 0);
            Check(new NetSaleLedger.Visit(null), Gold, 1, 0, 0);
            Check(visit, Gold, -5, 0, 0);
        }

        [Test]
        public void GoodsBoughtHereAreNoDelivery()
        {
            var visit = new NetSaleLedger.Visit(Saved(new ItemStack(Gold, 5)));
            visit.Buy(Gold, 20);
            Check(visit, Gold, 12, 12, 5);
            Check(visit, Gold, 100, 13, 0);
        }

        [Test]
        public void MountedEquipmentSellsButNotBuiltIn()
        {
            var save = Saved();
            save.equipment = new List<ItemStack> { new ItemStack(Gold, 1), new ItemStack(Other, 1) { builtIn = true }, null };
            var visit = new NetSaleLedger.Visit(save);
            Check(visit, Gold, 2, 1, 1);
            Check(visit, Other, 1, 0, 0);
        }

        [Test]
        public void TheServersOwnMovesCount()
        {
            var visit = new NetSaleLedger.Visit(Saved(new ItemStack(Gold, 10)));
            visit.Move(Gold, -4);    // traded away
            visit.Move(Other, 7);    // traded in
            Check(visit, Gold, 10, 6, 6);
            Check(visit, Other, 10, 7, 7);
            visit.Buy(Gold, 5);
            visit.Move(Gold, -100);  // never below nothing
            Check(visit, Gold, 10, 0, 0);
        }

        [Test]
        public void WithoutProfilesEverySaleStands()
        {
            Assert.IsFalse(NetProfiles.Enabled);
            Assert.AreEqual(40, NetSaleLedger.Sold(7, Gold, 40, out int delivered));
            Assert.AreEqual(40, delivered);
        }
    }
}
