using System;
using System.Collections.Generic;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class ModStoryRaceTests : SavesModsTest
    {
        int vossk, terran;

        [SetUp]
        public void LoadTwoModHulls()
        {
            string dir = WriteMod("race", "t_story_race", "1.0", "", ("ships.json", @"[
                { 'id':'vossk', 'name':'Vossk regression hull', 'model':'hull.glb', 'race':1, 'armor':200, 'cargo':100, 'price':100000,
                  'slots': { 'primary':2, 'secondary':1, 'turret':0, 'equipment':8 } },
                { 'id':'terran', 'name':'Terran regression hull', 'model':'hull.glb', 'race':0, 'armor':200, 'cargo':100, 'price':100000,
                  'slots': { 'primary':2, 'secondary':1, 'turret':0, 'equipment':8 } }
            ]"));
            // This fixture reads stats only; no model is instantiated.
            WriteFile(dir, "hull.glb", new byte[] { 0x67, 0x6c, 0x54, 0x46 });
            ScanAndEnable("t_story_race");
            vossk = ModContent.ShipIndexOf("t_story_race:vossk");
            terran = ModContent.ShipIndexOf("t_story_race:terran");
            Assert.GreaterOrEqual(vossk, Shop.ShipRace.Length);
            Assert.GreaterOrEqual(terran, Shop.ShipRace.Length);
            Assert.AreEqual(1, Shop.RaceOfShip(vossk));
            Assert.AreEqual(0, Shop.RaceOfShip(terran));
            Session.Campaign = Campaign.Supernova;
        }

        [TestCase(true, true, -1)]
        [TestCase(true, false, 3215)]
        [TestCase(false, true, 3215)]
        [TestCase(false, false, 3215)]
        public void Step139UsesTheModHullsRaceAndStillRequiresItsSignature(bool vosskHull, bool signature, int refusal)
        {
            Story.StartNewGame(139);
            Session.ShipIndex = vosskHull ? vossk : terran;
            Session.Equipment.RemoveAll(e => e.item == 190);
            if (signature) Session.Equipment.Add(new ItemStack(190, 1));
            Assert.AreEqual(refusal, Story.RequirementRefusal(Database.Load(), 131),
                "a mod Vossk hull with its signature must pass the same campaign gate as an original Vossk hull");
        }

        [Test]
        public void TheOriginalVolNoorStillNeedsNoSignature()
        {
            Story.StartNewGame(139);
            Session.ShipIndex = 42;
            Session.Equipment.RemoveAll(e => e.item == 190);
            Assert.AreEqual(-1, Story.RequirementRefusal(Database.Load(), 131));
        }

        [Test]
        public void DebugRequirementsKeepTheModVosskHull()
        {
            Story.StartNewGame(139);
            Session.ShipIndex = vossk;
            typeof(Story).GetMethod("GiveStepRequirements", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { Database.Load() });
            Assert.AreEqual(vossk, Session.ShipIndex, "debug requirements must retain a qualifying mod Vossk hull");
            Assert.IsTrue(Session.Equipment.Exists(e => e.item == 190));
        }

        [Test]
        public void NewGamePlusKeepsTheModShipsRace()
        {
            var old = new SaveData { campaign = (int)Campaign.Supernova, campaignMission = 162, ship = vossk,
                kaamoShips = new List<StoredShip>() };
            NewGamePlus.Apply(old);
            var stored = Session.KaamoShips.Find(s => s.ship == vossk);
            Assert.IsNotNull(stored);
            Assert.AreEqual(1, stored.race, "New Game+ must preserve the mod hull's maker race");
        }

        [Test]
        public void TheExistingPriceRuleAlreadyUsesTheModRace()
        {
            var db = Database.Load();
            int station = db.Stations.Find(s => Shop.RaceOfSystem(db, s.system) == 1).index;
            Assert.AreEqual(99000, Shop.ShipPrice(db, vossk, station));
        }
    }
}
