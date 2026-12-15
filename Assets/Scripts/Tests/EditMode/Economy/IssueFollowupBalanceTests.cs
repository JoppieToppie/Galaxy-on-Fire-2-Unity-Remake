using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Multiplayer;
using GoF2Remake.UI;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class IssueFollowupBalanceTests : EconomyTest
    {
        [Test]
        public void SecondaryStacksReserveRoundedSpaceAcrossSlots()
        {
            var missile = Db.Items.First(item => item.TypeId == 1);
            var gear = new List<ItemStack> { new ItemStack(missile.index, 100), new ItemStack(missile.index, 101) };
            Assert.AreEqual(3, Shop.MountedAmmoLoad(Db, gear));
            Settings.MountedAmmoCargo = false;
            int original = Shop.ShipCargo(Db, Session.ShipIndex, 0, gear);
            Settings.MountedAmmoCargo = true;
            Assert.AreEqual(System.Math.Max(0, original - 3), Shop.ShipCargo(Db, Session.ShipIndex, 0, gear));
            Assert.AreEqual(201, gear.Sum(stack => stack.amount));
        }

        [Test]
        public void RepeatedAmmunitionCapacityReadsDoNotAllocate()
        {
            var db = Db;
            var missile = db.Items.First(item => item.TypeId == 1);
            var gear = new List<ItemStack> { new ItemStack(missile.index, 200) };
            Shop.MountedAmmoLoad(db, gear);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            int total = 0;
            for (int i = 0; i < 1000; i++) total += Shop.MountedAmmoLoad(db, gear);
            long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(2000, total);
            Assert.AreEqual(0, allocated, "the HUD can read capacity without boxing a collection enumerator");
        }

        [Test]
        public void FullHoldRefusesFurtherPurchasesWithAmmunitionRule()
        {
            Settings.MountedAmmoCargo = true;
            Session.Cargo.Clear();
            Session.Cargo.Add(new ItemStack(118, Shop.MaxLoad(Db)));
            Session.Credits = 1000000;
            var hangar = new Hangar(Db, Stock(70, 118, 1));
            Assert.AreEqual(Hangar.Result.HoldFull, hangar.Buy(118, out _));
            Assert.AreEqual(1, hangar.StockOf(118));
        }

        [Test]
        public void StrongHullTakesMoreEmpAndRecoversFaster()
        {
            var light = new Hitpoints(100);
            var heavy = new Hitpoints(10000, 0, 1000);
            light.ConfigureEmp(100, 15000f, 0f, true);
            heavy.ConfigureEmp(100, 15000f, 0f, true);
            Assert.AreEqual(100, light.maxEmp);
            Assert.AreEqual(3300, heavy.maxEmp);
            Assert.Less(heavy.empRecoveryMs, light.empRecoveryMs);
            Assert.IsFalse(heavy.DamageEmp(100));
            heavy.DamageEmp(heavy.maxEmp);
            heavy.Update(heavy.empRecoveryMs * 1.01f);
            Assert.IsFalse(heavy.empDisabled);
        }

        [Test]
        public void AuthoredEmpResistanceAndLegacyImmunityArePreserved()
        {
            var ship = new Hitpoints(10000);
            ship.ConfigureEmp(100, 15000f, 0.5f, false);
            Assert.AreEqual(200, ship.maxEmp);
            Assert.AreEqual(7500f, ship.empRecoveryMs);
            ship.ConfigureEmp(0, 15000f, 0.5f, true);
            Assert.AreEqual(0, ship.maxEmp);
            Assert.IsFalse(ship.DamageEmp(10000));
        }

        [Test]
        public void SavedRulesAndContinuedCoopOverrideInstallationPreferences()
        {
            var on = new SaveData { savedGameRules = 1, gameRules = "mountedAmmoCargo,hullEmpResistance" };
            var off = new SaveData { savedGameRules = 1, gameRules = "tutorials" };
            Settings.MountedAmmoCargo = Settings.HullEmpResistance = true;
            var rules = NetRules.FromOptions(off, out _);
            Assert.IsFalse(rules.Has(SessionRules.MountedAmmoCargo));
            Assert.IsFalse(rules.Has(SessionRules.HullEmpResistance));
            rules = NetRules.FromOptions(on, out _);
            Assert.IsTrue(rules.Has(SessionRules.MountedAmmoCargo));
            Assert.IsTrue(rules.Has(SessionRules.HullEmpResistance));
            Assert.IsFalse(SavedGameRules.FromLegacyMask(int.MaxValue).HasAny(SavedGameRules.MountedAmmoCargo));
        }

        [Test]
        public void FlightModesAndPersonalOptionsStayAvailableOnTheirScreens()
        {
            var options = OptionsCatalog.All();
            Assert.AreEqual(OptionPage.Controls, options.Single(option => option.id == "flightStyle").page);
            Assert.AreEqual(OptionPage.Controls, options.Single(option => option.id == "remakeFreeLook").page);
            Assert.AreEqual(OptionPage.Cosmetics, options.Single(option => option.id == "kaamoKeepsEquipment").page);
            Assert.AreEqual(OptionPage.Tools, options.Single(option => option.id == "speedrunTimer").page);
            Assert.IsNotNull(options.Single(option => option.id == "es2Aiming"));
            Assert.IsNotNull(options.Single(option => option.id == "es2NpcFlight"));
        }
    }
}
