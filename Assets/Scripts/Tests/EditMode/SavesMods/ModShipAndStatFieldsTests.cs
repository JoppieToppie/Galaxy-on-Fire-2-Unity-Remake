// ModShipAndStatFieldsTests.cs
// Feature: the players' mod requests of 2026-11-29 (Modding/README.md): decimal stats kept exactly (ItemData.exactAttrs,
// Flight.Gun), ships.json "canMine" / "canHack" / "canDockObjects" / "turretHitpoints", "camera": { "minOrbitDistance",
// "crosshairDistance" } and "collisionBoxes"; the server item ban's list; a turret's side of the hull; an override's NPC
// weapons on the game's own hulls, a hardpoint's "accepts" (Hangar.SlotAccepts); the system danger levels (NpcTables,
// GalaxyMap.SystemLevel); the player's level line and level-up notice (UI.PlayerLevel).

using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Modding;
using GoF2Remake.Multiplayer;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ModShipAndStatFieldsTests : SavesModsTest
    {
        [Test]
        public void ADecimalStatIsKeptExactly()
        {
            WriteMod("d", "t_dec", "1.0", "", ("items.json", "[ { 'id': 'gun', 'base': 2, 'stats': { 'damage': 2.5, 'loadingTimeMs': 400 } } ]"));
            ScanAndEnable("t_dec");
            var db = Database.Load();
            var it = db.Item(ModContent.ItemIndexOf("t_dec:gun"));
            Assert.AreEqual(2.5f, it.AttrF(9), 1e-5f, "the fraction");
            Assert.AreEqual(400f, it.AttrF(11), "a whole number as before");
            Assert.AreEqual(2.5f, new Gun(it, Vector3.zero, false).damage, 1e-5f, "the gun fires it");
        }

        [Test]
        public void AShipsLimitsCameraAndBoxesAreRead()
        {
            WriteMod("d", "t_big", "1.0", "", ("ships.json",
                "[ { 'override': 1, 'canMine': false, 'canHack': false, 'turretHitpoints': 300, " +
                "'camera': { 'minOrbitDistance': 9000, 'crosshairDistance': 60000 }, " +
                "'collisionBoxes': [ { 'center': [0, 0, 100], 'size': [200, 100, 800] } ] } ]"));
            ScanAndEnable("t_big");
            var s = Database.Load().Ship(1);
            Assert.IsTrue(s.noMining && s.noHacking);
            Assert.IsFalse(s.noObjectDocking, "left out: as before");
            Assert.AreEqual(300, s.turretHitpoints);
            Assert.AreEqual(9000f, s.orbitCameraMin);
            Assert.AreEqual(60000f, s.crosshairDistance);
            Assert.AreEqual(1, s.collisionBoxes.Count);
            Assert.AreEqual(new Vector3(200, 100, 800), s.collisionBoxes[0].size);
        }

        [Test]
        public void TheOriginalShipsHaveNoLimits()
        {
            foreach (var s in Database.Load().Ships)
            {
                if (s == null || s.index >= GameNames.OriginalShips) continue;
                Assert.IsFalse(s.noMining || s.noHacking || s.noObjectDocking, s.name);
                Assert.AreEqual(0, s.turretHitpoints, s.name);
                Assert.IsNull(s.collisionBoxes, s.name);
                Assert.AreEqual(0f, s.crosshairDistance, s.name);
                Assert.IsNull(s.npcPrimaries, s.name);
                Assert.IsNull(s.npcSecondaries, s.name);
            }
        }

        [Test]
        public void AnOverrideArmsTheGamesOwnNpcs()
        {
            WriteMod("d", "t_arm", "1.0", "", ("ships.json",
                "[ { 'override': 1, 'traffic': { 'primaries': [ { 'item': '9', 'factor': 0.5 } ], 'secondaries': [] } } ]"));
            ScanAndEnable("t_arm");
            var s = Database.Load().Ship(1);
            Assert.AreEqual(1, s.npcPrimaries.Length);
            Assert.AreEqual("9", s.npcPrimaries[0].item);
            Assert.AreEqual(0.5f, s.npcPrimaries[0].factor);
            Assert.AreEqual(0, s.npcSecondaries.Length, "[] takes them away");
        }

        [Test]
        public void AHardpointTakesOnlyItsItems()
        {
            WriteMod("d", "t_acc", "1.0", "", ("ships.json",
                "[ { 'override': 1, 'mounts': [ { 'slotType': 1, 'position_engine': [0, 0, 0], 'accepts': [31] }, " +
                "{ 'slotType': 1, 'position_engine': [10, 0, 0] } ] } ]"));
            ScanAndEnable("t_acc");
            var db = Database.Load();
            CollectionAssert.AreEqual(new[] { "31" }, db.MountsOf(1, 1)[0].accepts);
            Assert.IsTrue(Hangar.SlotAccepts(db, 1, null, 1, 0, 31));
            Assert.IsFalse(Hangar.SlotAccepts(db, 1, null, 1, 0, 32), "the first mount refuses it");
            Assert.IsTrue(Hangar.SlotAccepts(db, 1, null, 1, 1, 32), "the second takes anything");
            Assert.IsFalse(Hangar.SlotAccepts(db, 1, null, 1, 2, 32), "a third slot reuses the first mount");
            Assert.IsTrue(Hangar.SlotAccepts(db, 2, null, 1, 0, 32), "an original ship takes anything");
        }

        [Test]
        public void ASystemsLevelFollowsItsDanger()
        {
            Assert.AreEqual(16, NpcTables.RollSystemRank(0, 0.5f), "Dangerous");
            Assert.AreEqual(2, NpcTables.RollSystemRank(3, 0.5f), "Secure");
            Assert.AreEqual(19, NpcTables.RollSystemRank(0, 1f));
            Assert.AreEqual(0, NpcTables.RollSystemRank(3, 0f), "never below 0");
            NpcTables.SystemRank = NpcTables.SystemSecurity = -1;
            Assert.AreEqual(Session.Rank, NpcTables.NpcRank, "off: the player's level");
            Assert.AreEqual(0, NpcTables.LootStep);
            NpcTables.SystemRank = 16; NpcTables.SystemSecurity = 0;
            try
            {
                Assert.AreEqual(16, NpcTables.NpcRank);
                Assert.AreEqual(2, NpcTables.LootStep);
                NpcTables.InCampaignLevel = true;
                Assert.AreEqual(Session.Rank, NpcTables.NpcRank, "a campaign level keeps the player's");
            }
            finally { NpcTables.SystemRank = NpcTables.SystemSecurity = -1; NpcTables.InCampaignLevel = false; }
        }

        [Test]
        public void TheSystemLevelsAndTheirShortcut()
        {
            CollectionAssert.AreEqual(new[] { 16, 11, 6, 2 }, new[] { 0, 1, 2, 3 }.Select(GalaxyMap.SystemLevel).ToArray());
            Assert.AreEqual(GalaxyMap.SystemLevel(1), NpcTables.RollSystemRank(1, 0.5f), "the visit's roll centres on it");
        }

        [Test]
        public void TheLevelLineAndItsNotice()
        {
            Session.ResetNewGame();
            StringAssert.Contains("Level 0", UI.PlayerLevel.Line());
            StringAssert.Contains($"{Session.RankStartXp(1) - Session.Xp} XP to level 1", UI.PlayerLevel.Line());
            Assert.IsNull(UI.PlayerLevel.LevelUp(), "a new game's first look only takes the level");
            Cheats.SetRank(3);
            StringAssert.Contains("3", UI.PlayerLevel.LevelUp());
            Assert.IsNull(UI.PlayerLevel.LevelUp(), "once");
            Cheats.SetRank(1);
            Assert.IsNull(UI.PlayerLevel.LevelUp(), "down: quietly");
            Cheats.SetRank(Session.MaxRank);
            StringAssert.Contains("(max)", UI.PlayerLevel.Line());
        }

        [Test]
        public void ASystemBlocksTheKhadorDrive()
        {
            WriteMod("d", "t_nokh", "1.0", "", ("systems.json", "[ { 'override': 0, 'noKhador': 'drive' } ]"));
            ScanAndEnable("t_nokh");
            Database.Load();
            Assert.IsTrue(ModWorld.KhadorBlocked(0, -1, false), "from it");
            Assert.IsTrue(ModWorld.KhadorBlocked(-1, 0, false), "to it");
            Assert.IsFalse(ModWorld.KhadorBlocked(0, -1, true), "the Slipstream still works");
            Assert.IsFalse(ModWorld.KhadorBlocked(1, 2, false), "other systems");
        }

        [Test]
        public void TheNewGraphicsOptionsStartOff()
        {
            Settings.Reset(new[] { "sharpening", "muzzleLights" });   // (other tests set them)
            Assert.AreEqual(0f, Settings.Sharpening);
            Assert.IsFalse(Settings.MuzzleLights);
        }

        [Test]
        public void TheBanListIsTidied()
        {
            Assert.AreEqual("9,10,mod:gun", NetGame.CleanItemList(" 9, 10 ,,9, mod:gun "));
            Assert.AreEqual("", NetGame.CleanItemList(null));
            Assert.LessOrEqual(NetGame.CleanItemList(string.Join(",", System.Linq.Enumerable.Range(0, 400))).Length, 480, "fits the synced string");
        }

        [Test]
        public void ATurretIsWornByHitsFromItsSide()
        {
            var right = Vector3.right;
            Assert.IsTrue(PlayerTurret.TurretHitWears(Vector3.left, right), "a shot flying left came from the right");
            Assert.IsFalse(PlayerTurret.TurretHitWears(Vector3.right, right), "from the other side");
            Assert.IsFalse(PlayerTurret.TurretHitWears(Vector3.zero, right), "no direction known");
        }
    }
}
