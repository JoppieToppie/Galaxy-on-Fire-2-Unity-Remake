// TurretFriendlyFireTests.cs
// Feature: CLAUDE.md "Auto turrets and friendly fire" (docs/notes/weapons.md).
// Expected behaviour (the remake defines it, Discord suggestions 2026-12-01): the player's auto turret holds its fire while a
// ship that isn't hostile is between its gun and its aim point (PlayerTurret.FriendInLine); a turret's homing missiles keep
// the target they were fired at (TurretCore.Fire's 'homing'), every shot of a salvo, instead of the turret's current pick.

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class TurretFriendlyFireTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void CleanUp()
        {
            foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
            made.Clear();
        }

        Target Ship(Vector3 at, bool hostile, float radius = 10f)
        {
            var go = new GameObject("ship");
            made.Add(go);
            go.transform.position = at;
            var t = go.AddComponent<Target>();
            t.isShip = true;
            t.hostileToPlayer = hostile;
            t.radius = radius;
            return t;
        }

        [Test]
        public void AnAutoTurretHoldsFireWhileANonHostileShipIsInTheLine()
        {
            var gun = Vector3.zero;
            var aim = new Vector3(0f, 0f, 500f);
            var enemy = Ship(aim, true);
            var neutral = Ship(new Vector3(5f, 0f, 250f), false);
            var all = new List<Target> { enemy, neutral };
            Assert.IsTrue(PlayerTurret.FriendInLine(gun, aim, enemy, null, all), "a neutral 5 m off the line, halfway");

            neutral.transform.position = new Vector3(40f, 0f, 250f);
            Assert.IsFalse(PlayerTurret.FriendInLine(gun, aim, enemy, null, all), "40 m off the line: clear");

            neutral.transform.position = new Vector3(0f, 0f, 800f);
            Assert.IsFalse(PlayerTurret.FriendInLine(gun, aim, enemy, null, all), "behind the aim point: not in the way");

            neutral.transform.position = new Vector3(0f, 0f, 250f);
            neutral.hostileToPlayer = true;
            Assert.IsFalse(PlayerTurret.FriendInLine(gun, aim, enemy, null, all), "another enemy in the way may be hit");

            neutral.hostileToPlayer = false;
            neutral.playerProof = true;
            Assert.IsFalse(PlayerTurret.FriendInLine(gun, aim, enemy, null, all), "a squadmate: the shots pass through");
        }

        [Test]
        public void ATurretsMissilesKeepTheTargetTheyWereFiredAt()
        {
            var root = new GameObject("turret").transform;
            made.Add(root.gameObject);
            var pivot = new GameObject("pivot").transform;
            pivot.SetParent(root, false);
            var gunNode = new GameObject("turret_002_gun").transform;
            gunNode.SetParent(pivot, false);
            var core = TurretCore.Wrap(root, pivot, gunNode, TurretCore.StaticAim(pivot, gunNode), TurretCore.ShotFrom.AheadOfBarrel);
            var gun = new Gun(new ItemData { index = 0, categoryId = 0, lookIndex = 0 }, 10f, 100f, 15, 2000f, 20f, missiles: true);
            core.SetGun(gun, null);

            var first = Ship(new Vector3(0f, 0f, 500f), true);
            int b = core.Fire(first);
            Assert.GreaterOrEqual(b, 0);
            Assert.AreSame(first, gun.bullets[b].target, "the missile keeps its target when the turret picks another");

            gun.reloadAcc = 1e6f;
            int c = core.Fire();
            Assert.GreaterOrEqual(c, 0);
            Assert.IsNull(gun.bullets[c].target, "no target given: it follows the turret's lock as before");

            var next = Ship(new Vector3(150f, 0f, 500f), true);
            first.transform.position = new Vector3(-150f, 0f, 500f);
            gun.reloadAcc = 1e6f;
            int d = core.Fire(next);
            Assert.GreaterOrEqual(d, 0);
            Assert.AreSame(next, gun.bullets[d].target);
            Assert.AreSame(first, gun.bullets[b].target);
            gun.Update(16f, new[] { first, next }, next);
            Assert.Less(gun.bullets[b].velocity.x, 0f);
            Assert.Greater(gun.bullets[c].velocity.x, 0f);
        }
    }
}
