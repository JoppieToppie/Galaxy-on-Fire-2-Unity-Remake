// CrewEquipmentFlightTests.cs
// A crew pilot's equipment in a real orbit (docs/notes/bar-and-freelance.md "Their equipment"; the user's request
// 2026-11-30: crew use their equipment "as if the player is using them, also make it visible"): a pilot with a repair and
// a transfusion beam, a shield injector, an emergency system, a cloak, a repair bot, a weapon mod and a turret flies as a
// wingman; the repair beam mends the player's hull and is drawn, the injector refills their empty shield from their hold,
// the transfusion beam takes a hostile ship, the cloak engages from their hold's cells when they are hurt and hunted, the
// emergency system saves them in its bubble. Screenshots go to the project's Temp folder (crew_gear_*.png).

using System.Collections;
using System.IO;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    [Category("Smoke")]
    public class CrewEquipmentFlightTests : PlayModeTest
    {
        bool godBefore;

        [SetUp]
        public void Keep() { godBefore = Cheats.GodMode; }

        [TearDown]
        public void Restore() { Cheats.GodMode = godBefore; }

        /// <summary>A station of a secure system (Augmenta, security 3): no raiders while the test flies.</summary>
        static int QuietStation => Db.Stations.First(s => s.system == 19).index;

        static CrewMember FittedPilot()
        {
            var db = Db;
            var m = Crew.Hire(db, new Agent
            {
                name = "Ada Quell", race = 0, male = false, station = 3, offer = AgentOffer.Crew, portrait = new[] { 10, 1, 2, 3, 0 },
                crewLevel = 5, costs = Crew.HirePrice(5),
            });
            m.paidMs = 3600000f;
            // a ship with a turret mount, so the turret item has a place
            m.ship = db.Ships.First(s => s.index < 40 && db.MountsOf(s.index, 2).Count > 0 && db.MountsOf(s.index, 0).Count > 0).index;
            m.equipment.RemoveAll(e => db.Item(e.item)?.TypeId != 0);   // their guns stay
            foreach (int item in new[] { 51, 208, 223, 227, 185, 96, 188, 186, 180 })   // shield, beams, injector, emergency, cloak, bot, mod, turret
                m.equipment.Add(new ItemStack(item, 1) { slot = db.Item(item).categoryId == 8 ? 2 : 3 });
            m.cargo.Add(new ItemStack(Cloak.EnergyCellItem, 20));
            m.cargo.Add(new ItemStack(202, 120));   // Blue Plasma for the injector
            return m;
        }

        static void Shot(string name)
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp"));
            Directory.CreateDirectory(dir);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "crew_gear_" + name + ".png"));
        }

        /// <summary>The crew ship held in view: ahead of the player and to the side, facing its way.</summary>
        static void InView(NpcShip crew, SpaceLevel space, float ahead = 70f)
        {
            var p = space.Player.transform;
            crew.transform.SetPositionAndRotation(p.position + p.forward * ahead + p.right * 18f + p.up * 4f, p.rotation);
        }

        static bool BeamDrawn(RepairBeam b) => Get<Transform[]>(b, "beams").Any(t => t != null && t.gameObject.activeSelf);

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator ACrewPilotUsesTheirEquipmentAsThePlayerDoes()
        {
            FreePlayAt(QuietStation);
            Session.GameRules |= SavedGameRules.Crew;
            var m = FittedPilot();
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver && Find<SpaceLevel>().Traffic != null, 60f, "the orbit");
            var space = Find<SpaceLevel>();
            Cheats.GodMode = true;
            NpcShip crew = null;
            yield return WaitFor(() => (crew = space.Traffic.LivingWingmen.Find(w => w.CrewPilot == m)) != null, 20f, "the crew ship");
            yield return Run(1f);

            var beams = crew.GetComponents<RepairBeam>();
            Assert.AreEqual(2, beams.Length, "a repair and a transfusion beam, each the player's component");
            Assert.IsNotNull(Get<object>(crew, "crewCloak"), "their cloak by the player's rules");
            Assert.IsTrue(crew.CanCloak, "with the Specters' look");
            var turrets = Get<NpcMountedTurrets>(crew, "mounted");
            Assert.IsNotNull(turrets, "their turret item on their turret mount");
            CollectionAssert.Contains(turrets.Items, 180);

            // the repair beam mends the player's hull, drawn from their ship
            var hp = space.Health.Target.hitpoints;
            hp.hull = hp.maxHull / 2;
            space.Health.Target.hp = hp.hull;
            int before = hp.hull;
            var repair = beams.First(b => !Get<bool>(b, "transfusion"));
            float until = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < until && !(BeamDrawn(repair) && hp.hull > before)) { InView(crew, space); yield return null; }
            Assert.IsTrue(BeamDrawn(repair), "the repair beam is drawn on the player");
            Assert.Greater(hp.hull, before, "the player's hull mended");
            InView(crew, space);
            yield return null;
            Shot("repair");
            yield return Run(0.5f);

            // the shield injector: an empty shield refilled for 30 t Blue Plasma from their hold
            Assert.Greater(crew.Hp.maxShield, 0, "a shield mounted");
            crew.Hp.shield = 0f;
            yield return Run(0.5f);
            Assert.AreEqual(90, Crew.HoldCount(m, 202), "the injector paid from their hold");
            yield return WaitFor(() => crew.Hp.shield >= crew.Hp.maxShield, 10f, "the shield refilled");

            // the transfusion beam takes a hostile ship while their shield isn't full
            var p = space.Player.transform;
            int shipsBefore = space.Traffic.Ships.Count;
            DebugSpawner.SpawnShip(space, Standing.Pirate, crew.Spec.ship, DebugSpawner.Behaviour.Hostile, 1, p.position + p.forward * 160f + p.right * 40f);
            var hostile = space.Traffic.Ships[space.Traffic.Ships.Count - 1];
            Assert.Greater(space.Traffic.Ships.Count, shipsBefore, "a hostile spawned");
            hostile.Hp.hull = hostile.Hp.maxHull = 100000;   // it lasts the test
            hostile.Target.hp = hostile.Target.maxHp = 100000;
            var drain = beams.First(b => Get<bool>(b, "transfusion"));
            until = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < until && !BeamDrawn(drain))
            {
                crew.Hp.shield = crew.Hp.maxShield * 0.3f;   // (the injector refills an empty one only)
                InView(crew, space, 110f);
                yield return null;
            }
            Assert.IsTrue(BeamDrawn(drain), "the transfusion beam is on the hostile ship");
            yield return null;
            Shot("transfusion");

            // hurt and hunted: the cloak engages, paid with their cells, in the Specters' look
            hostile.SetOnlyEnemy(crew.Target);
            crew.Hp.vulnerable = false;   // (its shots don't spend the emergency system before its turn)
            until = Time.realtimeSinceStartup + 12f;
            while (Time.realtimeSinceStartup < until && !(crew.Cloaked && crew.CloakPercent >= 40f))
            {
                crew.Hp.hull = crew.Hp.maxHull * 3 / 10;
                InView(crew, space);
                yield return null;
            }
            Assert.IsTrue(crew.Cloaked, "the cloak engaged");
            Assert.Less(Crew.HoldCount(m, Cloak.EnergyCellItem), 20, "paid with their energy cells");
            Assert.IsTrue(crew.Target.cloaked, "off the locks while cloaked");
            Shot("cloak");
            yield return Run(0.5f);

            // the emergency system saves them once, in the player's bubble
            crew.Hp.vulnerable = true;
            crew.Target.Damage(1e7f, true);
            yield return null;
            Assert.IsTrue(crew.Target.Alive, "saved at 1 hull");
            Assert.Greater(Get<float>(crew, "crewSavedMs"), 0f, "out of harm for the system's time");
            Assert.IsNotNull(Get<EmergencyBubble>(crew, "crewBubble"), "in the bubble");
            Assert.IsFalse(m.equipment.Exists(e => e.item == 185), "used up");
            InView(crew, space);
            yield return Run(0.6f);
            InView(crew, space);
            yield return null;
            Shot("emergency");
            yield return Run(0.5f);
        }
    }
}
