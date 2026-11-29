// ModShipAndStatFieldsTests.cs
// Feature: the players' mod requests of 2026-11-29 (Modding/README.md): decimal stats kept exactly (ItemData.exactAttrs,
// Flight.Gun), ships.json "canMine" / "canHack" / "canDockObjects" / "turretHitpoints", "camera": { "minOrbitDistance",
// "crosshairDistance" } and "collisionBoxes"; the server item ban's list; a turret's side of the hull.

using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Modding;
using GoF2Remake.Multiplayer;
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
            }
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
