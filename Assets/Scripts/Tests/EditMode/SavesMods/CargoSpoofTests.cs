// The cargo spoofer (Data.CargoSpoof, base content gof2:cargo_spoofer / gof2:cargo_spoofer_mk2): the chance a customs scan is
// fooled (the events' `spoofed`), what other players' scanners read, and where shops sell it.

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.Modding;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class CargoSpoofTests : SavesModsTest
    {
        const string MkI = "gof2:cargo_spoofer", MkII = "gof2:cargo_spoofer_mk2";

        // (a game rule, SavedGameRules.CargoSpoofer: on for each test here, put back after)
        bool ruleWas;
        [SetUp] public void RuleOn() { ruleWas = Settings.CargoSpoofer; Settings.CargoSpoofer = true; }
        [TearDown] public void RuleBack() { Settings.CargoSpoofer = ruleWas; }

        [Test]
        public void TheRemakeExtrasTurnTheSpoofersOn()
        {
            Assert.AreEqual(SavedGameRules.CargoSpoofer, SavedGameRules.RemakeContent & SavedGameRules.CargoSpoofer);
        }

        [Test]
        public void WithTheRuleOffTheGamePlaysAsTheOriginal()
        {
            var db = Database.Load();
            int mk1 = ModContent.ItemIndexOf(MkI), mk2 = ModContent.ItemIndexOf(MkII);
            var saved = Session.Equipment;
            try
            {
                Session.Equipment = new List<ItemStack> { new ItemStack(mk2, 1) };
                Assert.IsTrue(ModUnlocks.ItemAvailable(mk1));
                Settings.CargoSpoofer = false;
                Assert.IsFalse(ModUnlocks.ItemAvailable(mk1), "no shop, loot or agent has the Mk I");
                Assert.IsFalse(ModUnlocks.ItemAvailable(mk2), "nor the Mk II");
                Assert.IsTrue(ModUnlocks.ItemAvailable(91), "only the Masquerades");
                Assert.AreEqual(0, CargoSpoof.ChanceOf(db, Session.Equipment), "a mounted one does nothing");
                for (int i = 0; i < 100; i++) Assert.AreEqual(0, Spoofed(), "no customs scan is fooled");
                var dangerous = db.Stations.Find(s => db.Systems.Find(x => x.index == s.system)?.securityLevel == 0 && s.techLevel >= 8);
                Assert.IsNotNull(dangerous);
                for (int i = 0; i < 40; i++)
                    Assert.IsFalse(Shop.GenerateItems(db, dangerous.index).Exists(s => s.item == mk1 || s.item == mk2), "not stocked");
            }
            finally { Session.Equipment = saved; }
        }

        [Test]
        public void TheMasqueradesAreSpoofersOfTheirOwnKind()
        {
            var db = Database.Load();
            var mk1 = db.Item(ModContent.ItemIndexOf(MkI));
            var mk2 = db.Item(ModContent.ItemIndexOf(MkII));
            Assert.IsNotNull(mk1); Assert.IsNotNull(mk2);
            Assert.AreEqual("Masquerade Mk I", GameNames.Item(mk1.index));
            Assert.AreEqual(3, mk1.TypeId, "equipment: one equipment slot");
            Assert.AreEqual(0, mk1.Attr(34), "a seatless cabin: no passengers");
            Assert.AreEqual(Shop.SpooferKind, Shop.KindOf(mk1));
            Assert.AreEqual(Shop.SpooferKind, Shop.KindOf(mk2));
            Assert.IsFalse(Shop.CanInstallMultiple(Shop.SpooferKind), "one per ship");
            Assert.IsTrue(Shop.Replaces(mk2, mk1), "the Mk II replaces a mounted Mk I");
            Assert.AreEqual(85, mk1.Attr(CargoSpoof.ChanceAttr));
            Assert.Greater(mk2.Attr(CargoSpoof.ChanceAttr), mk1.Attr(CargoSpoof.ChanceAttr), "the higher tier fools more often");
            Assert.Less(mk2.Attr(CargoSpoof.ChanceAttr), 100, "never certain");
            Assert.AreEqual(CargoSpoof.ChanceAttr, ItemStats.IdOf("cargoSpoof"));
        }

        [Test]
        public void TheBestMountedSpooferCounts()
        {
            var db = Database.Load();
            int mk1 = ModContent.ItemIndexOf(MkI), mk2 = ModContent.ItemIndexOf(MkII);
            Assert.AreEqual(0, CargoSpoof.ChanceOf(db, new List<ItemStack> { new ItemStack(91, 1) }), "a cabin isn't one");
            Assert.AreEqual(85, CargoSpoof.ChanceOf(db, new List<ItemStack> { new ItemStack(mk1, 1) }));
            Assert.AreEqual(95, CargoSpoof.ChanceOf(db, new List<ItemStack> { new ItemStack(mk1, 1), new ItemStack(mk2, 1) }));
            Assert.IsTrue(CargoSpoof.Fools(85, 84));
            Assert.IsFalse(CargoSpoof.Fools(85, 85));
            Assert.IsFalse(CargoSpoof.Fools(0, 0), "no spoofer fools nobody");
        }

        [Test]
        public void OtherPilotsReadTheCoverLoad()
        {
            var hold = new List<ItemStack> { new ItemStack(103, 0), new ItemStack(103, 8), new ItemStack(107, 4) };
            var real = CargoSpoof.Shown(hold, 0);
            Assert.AreEqual(103, real.item, "without a spoofer: the first entry held");
            Assert.AreEqual(8, real.amount);
            var cover = CargoSpoof.Shown(hold, 85);
            Assert.AreEqual(CargoSpoof.CoverGood, cover.item, "with one: Basic Food");
            Assert.AreEqual(12, cover.amount, "the whole hold's tonnage");
            Assert.IsNull(CargoSpoof.Shown(new List<ItemStack> { new ItemStack(103, 0) }, 85), "an empty hold reads empty");
            Assert.IsNull(CargoSpoof.Shown(null, 0));

            var back = CargoSpoof.Unpack(CargoSpoof.Pack(cover));
            Assert.AreEqual(cover.item, back.item);
            Assert.AreEqual(cover.amount, back.amount);
            Assert.AreEqual(0, CargoSpoof.Pack(null));
            Assert.IsNull(CargoSpoof.Unpack(0));
            Assert.AreEqual(5, CargoSpoof.Unpack(CargoSpoof.Pack(new ItemStack(5, 70000))).item, "big holds and item numbers survive");
        }

        [Test]
        public void PlayerCoverVariesButKeepsTonnageAndDoesNotChangeOnRelock()
        {
            var hold = new[] { new ItemStack(103, 8), new ItemStack(107, 4) };
            var goods = new HashSet<int>();
            bool emptyCover = false;
            for (int seed = 0; seed < 16; seed++)
            {
                long packed = CargoSpoof.ShownPacked(hold, 95, seed);
                var cover = CargoSpoof.Unpack(packed);
                Assert.AreEqual(packed, CargoSpoof.ShownPacked(hold, 95, seed));
                if (cover == null) { emptyCover = true; continue; }
                Assert.AreEqual(12, cover.amount);
                goods.Add(cover.item);
            }
            Assert.Greater(goods.Count, 1);
            Assert.IsTrue(emptyCover, "a loaded hold can present an empty cover manifest");
            Assert.IsFalse(goods.Contains(103) || goods.Contains(107));
        }

        [Test]
        public void ADetectedSpoofRevealsTheHighestUnitValueItem()
        {
            var db = Database.Load();
            var hold = new[] { new ItemStack(97, 200), new ItemStack(125, 1), new ItemStack(108, 0) };
            var detected = CargoSpoof.HighestValue(db, hold);
            Assert.AreEqual(125, detected.item);
            Assert.AreEqual(1, detected.amount);
            Assert.IsNull(CargoSpoof.HighestValue(db, new[] { new ItemStack(108, 0) }));
        }

        [Test]
        public void ModsCanSetPenetrationPerCargoScanner()
        {
            WriteMod("scanners", "custom_scanners", "1.0", "", ("text/remake_features.json", Q(@"{
                'cargoSpoofScanners': { '81': 100, '83': 25, '84': 50 }
            }")));
            ScanAndEnable("custom_scanners");
            var db = Database.Load();
            Assert.AreEqual(0, CargoSpoof.PenetrationOf(db.Item(81)), "no cargo readout");
            Assert.AreEqual(0, CargoSpoof.PenetrationOf(db.Item(82)), "no configured penetration");
            Assert.AreEqual(25, CargoSpoof.PenetrationOf(db.Item(83)));
            Assert.AreEqual(50, CargoSpoof.PenetrationOf(db.Item(84)));
        }

        [Test]
        public void ShopsSellItOnlyInDangerousSystems()
        {
            Assert.IsTrue(CargoSpoof.SoldAt(0));
            for (int security = 1; security <= 3; security++) Assert.IsFalse(CargoSpoof.SoldAt(security));
            var db = Database.Load();
            int mk1 = ModContent.ItemIndexOf(MkI);
            var secure = db.Stations.Find(s => db.Systems.Find(x => x.index == s.system)?.securityLevel == 3 && s.techLevel >= 8);
            Assert.IsNotNull(secure);
            for (int i = 0; i < 40; i++)
                Assert.IsFalse(Shop.GenerateItems(db, secure.index).Exists(s => s.item == mk1), "never at a Secure system's station");
        }

        [Test]
        public void CustomsScansAreFooledAtTheSpoofersChance()
        {
            var saved = Session.Equipment;
            try
            {
                Session.Equipment = new List<ItemStack>();
                for (int i = 0; i < 50; i++) Assert.AreEqual(0, Spoofed(), "no spoofer: never fooled");
                Session.Equipment = new List<ItemStack> { new ItemStack(ModContent.ItemIndexOf(MkII), 1) };
                Assert.AreEqual(95, LocalPilot.Instance.CargoSpoofChance);
                int fooled = 0;
                for (int i = 0; i < 400; i++) fooled += (int)Spoofed();
                Assert.That(fooled, Is.InRange(340, 399), "about 95 %, never certain");
            }
            finally { Session.Equipment = saved; }
        }

        static double Spoofed()
        {
            Assert.IsTrue(EventRunner.Number("spoofed", out double v, out string error), error);
            return v;
        }
    }
}
