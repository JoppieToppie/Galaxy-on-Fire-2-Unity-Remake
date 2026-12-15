using System.Collections;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class CrewTurretAudioTests : PlayModeTest
    {
        [UnityTest]
        public IEnumerator RepeatedTurretFireUsesOneOwnedLoop([Values(47, 48, 181)] int item)
        {
            // OriginalRefs defers prefab restoration until a real game scene has an Entities World.
            yield return Load("MainMenu");
            yield return WaitFor(() => Modding.ModWeapons.Ready, 30f, "base weapon effects");
            var ship = new GameObject("crew turret audio regression");
            var enemy = new GameObject("turret practice target");
            try
            {
                var npc = ship.AddComponent<NpcShip>();
                npc.enabled = false; // the test drives only the real mounted turret, without a flight AI
                var self = ship.AddComponent<Target>();
                self.isShip = true; self.hp = self.maxHp = 10000;
                typeof(NpcShip).GetProperty("Target").SetValue(npc, self);
                typeof(NpcShip).GetProperty("IsWingman").SetValue(npc, true);
                typeof(NpcShip).GetProperty("Spec").SetValue(npc,
                    new SpawnSpec { ship = 28, race = 0, group = NpcGroup.Wingman });
                var fx = WeaponFx.Load(item);
                Assert.IsTrue(fx.shotLoops, "this weapon's sound is authored as a firing loop");
                var mounted = NpcMountedTurrets.Build(npc, Db, 28, new[] { item }, ship.transform, ship.transform,
                    (_, _, _, _, _) => { });
                Assert.IsNotNull(mounted);
                var core = mounted[0];
                Assert.IsTrue(core.Valid, "the real turret has an aimable barrel");
                var target = enemy.AddComponent<Target>();
                target.hp = target.maxHp = 100000; target.isShip = true; target.hostileToPlayer = true;
                enemy.transform.position = core.GunPosition + core.BarrelForward * 120f;
                enemy.transform.rotation = Quaternion.LookRotation(core.BarrelForward, core.BarrelUp);
                var targets = new[] { target };
                AudioSource[] Loops() => core.Root.GetComponentsInChildren<AudioSource>(true)
                    .Where(a => a.loop && a.clip == Modding.ModSounds.Get(fx.shot)).ToArray();
                var sources = Loops();
                Assert.AreEqual(1, sources.Length, "a looping turret must own one loop, not stack a full clip per shot");
                var loop = sources[0];
                // NPC turrets intentionally wait three seconds before their first target pick.
                mounted.Update(TurretTargeting.PickMs + 1f, targets, targets, true);
                for (int shot = 0; shot < 12; shot++)
                {
                    core.Gun.reloadAcc = core.Gun.WaitMs + 1f;
                    mounted.Update(20f, targets, targets, true);
                    Assert.Less(core.SinceShotMs, 1f, "the aligned turret actually fired");
                    yield return null;
                }
                Assert.AreSame(loop, Loops().Single());
                Assert.IsTrue(loop.isPlaying, "the loop plays throughout the burst");
                mounted.Update(600f, targets, targets, false);
                Assert.IsFalse(loop.isPlaying, "holding fire stops its sound");
                core.Gun.reloadAcc = core.Gun.WaitMs + 1f;
                mounted.Update(20f, targets, targets, true);
                yield return null;
                Assert.AreSame(loop, Loops().Single());
                Assert.IsTrue(loop.isPlaying);
                mounted.HideAll();
                Assert.IsFalse(loop.isPlaying, "death or despawning stops its sound too");
                Object.Destroy(ship);
                yield return null;
                yield return null;
                Assert.IsTrue(loop == null, "the turret owns and releases its audio source");
            }
            finally
            {
                if (ship != null) Object.Destroy(ship);
                Object.Destroy(enemy);
            }
        }
    }
}
