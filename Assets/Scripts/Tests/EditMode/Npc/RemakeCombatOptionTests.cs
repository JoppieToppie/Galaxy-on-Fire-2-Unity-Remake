// RemakeCombatOptionTests.cs
// Feature: the players' suggestions of 2026-11-29 (docs/notes/npcs-and-combat.md "NPC rockets", weapons.md "Primary
// weapon groups", flight-model.md volatile goods, shop.md "Last seen for sale"): which fighters carry missiles and which,
// the "Enemy shields" size, the primary groups' rule, the volatile damping stat, the stock record of visited stations.

using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class RemakeCombatOptionTests : EconomyTest
    {
        [Test]
        public void MissileShareGrowsWithTheDifficultyAndEasyHasNone()
        {
            Assert.AreEqual(0f, NpcShip.NpcMissileShare(0f));
            Assert.AreEqual(0.25f, NpcShip.NpcMissileShare(0.5f), 1e-5f);
            Assert.AreEqual(0.5f, NpcShip.NpcMissileShare(1f), 1e-5f);
            Assert.AreEqual(0.75f, NpcShip.NpcMissileShare(1.5f), 1e-5f);
        }

        [Test]
        public void MissileIsARocketOrMissileWithinTheRanksTechLevel()
        {
            for (int rank = 0; rank <= 20; rank += 4)
            {
                int item = NpcShip.NpcMissileItem(Db, rank, 0.5f);
                Assert.GreaterOrEqual(item, 0, $"rank {rank}");
                var it = Db.Item(item);
                Assert.That(it.categoryId == 4 || it.categoryId == 5, $"{it.name} is no rocket / missile");
                Assert.LessOrEqual(it.techLevel, Mathf.Clamp(1 + rank / 2, 1, 10));
            }
            Assert.Greater(Db.Item(NpcShip.NpcMissileItem(Db, 20, 0f)).techLevel, Db.Item(NpcShip.NpcMissileItem(Db, 0, 0f)).techLevel);
        }

        [Test]
        public void EnemyShieldIsAThirdOfTheHull()
        {
            Assert.AreEqual(100, NpcShip.NpcShield(300));
            Assert.AreEqual(1, NpcShip.NpcShield(1));
        }

        [Test]
        public void PrimaryGroupsSplitDamageAndEmpGuns()
        {
            var laser = new Gun(Db.Item(0), 10f, 400f, 4, 2000f, 16f);
            var emp = new Gun(Db.Item(0), 0f, 400f, 4, 2000f, 16f) { emp = 20f };
            Assert.IsFalse(WeaponSystem.IsEmpGun(laser));
            Assert.IsTrue(WeaponSystem.IsEmpGun(emp));
            Assert.IsTrue(WeaponSystem.InGroup(0, laser) && WeaponSystem.InGroup(0, emp), "all");
            Assert.IsTrue(WeaponSystem.InGroup(1, laser) && !WeaponSystem.InGroup(1, emp), "damage guns");
            Assert.IsTrue(!WeaponSystem.InGroup(2, laser) && WeaponSystem.InGroup(2, emp), "EMP guns");
        }

        [Test]
        public void NoOriginalItemDampsVolatileGoods()
        {
            Session.Equipment.Clear();
            Session.Equipment.Add(new ItemStack(55, 1));
            Assert.AreEqual(1f, VolatileCargo.DampingOf(Db), "the original's build-up");
            foreach (var it in Db.Items) if (it != null && !it.modded) Assert.AreEqual(0, it.Attr(VolatileCargo.DampingAttr), it.name);
        }

        [Test]
        public void StockIsRecordedOnlyAtVisitedStations()
        {
            Session.StockSeen.Clear();
            Session.VisitedStations.Remove(70);
            new Hangar(Db, Stock(70, 55, 3));
            Assert.AreEqual(-1, Session.StockSeenAt(55), "not visited");
            Session.VisitedStations.Add(70);
            new Hangar(Db, Stock(70, 55, 3));
            Assert.AreEqual(70, Session.StockSeenAt(55));
        }
    }
}
