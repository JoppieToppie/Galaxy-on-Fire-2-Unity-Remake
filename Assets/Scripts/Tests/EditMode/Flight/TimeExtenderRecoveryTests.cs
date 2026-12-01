// TimeExtenderRecoveryTests.cs
// Feature: CLAUDE.md "Time extender" (docs/notes/combat-equipment.md), issue #377: under the time extender
// PlayerEgo::update (shield regen, repair bot) gets the player's dt (MGame::OnUpdate 0x1acb60: MGame+0x44 = 0.7 dt), not the
// world's 0.3 dt that Time.deltaTime carries.
// Expected values: two runs compared (3030 ms of world time under the extender = 7070 ms of player time), so career
// bonuses and difficulty don't matter.

using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class TimeExtenderRecoveryTests : SandboxTest
    {
        static (float shield, int hull) Recover(float worldMs, bool extender)
        {
            var active = typeof(TimeExtender).GetProperty(nameof(TimeExtender.Active));
            var go = new GameObject("Player");
            try
            {
                var health = go.AddComponent<PlayerHealth>();
                health.Setup(Database.Shared, go.AddComponent<ShipController>(), null, null);
                health.Hp.shield = 0f;
                health.Hp.hull = health.Hp.maxHull - 30;
                int hull0 = health.Hp.hull;
                active.SetValue(null, extender);
                health.Tick(worldMs);
                return (health.Hp.shield, health.Hp.hull - hull0);
            }
            finally { active.SetValue(null, false); Object.DestroyImmediate(go); }
        }

        [Test]
        public void ShieldAndRepairBotRunOnThePlayersClock()
        {
            Session.Equipment.RemoveAll(e => e.item == 50 || e.item == 75);
            Session.Equipment.Add(new ItemStack(50, 1));   // Targe
            Session.Equipment.Add(new ItemStack(75, 1));   // Ketar Repair Bot: hull +1 per 600 ms

            var slowed = Recover(3030f, extender: true);
            var player = Recover(7070f, extender: false);
            Assert.Greater(slowed.shield, 0f, "a shield is mounted");
            Assert.Greater(slowed.hull, 0, "a repair bot is mounted");
            Assert.AreEqual(player.shield, slowed.shield, 1e-3f, "shield regen on the player's clock");
            Assert.AreEqual(player.hull, slowed.hull, "repair bot on the player's clock");
            Assert.Greater(slowed.shield, Recover(3030f, extender: false).shield, "not the world's 0.3");
        }
    }
}
