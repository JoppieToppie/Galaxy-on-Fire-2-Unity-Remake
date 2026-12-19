// SeamlessWormholeTests.cs
// Feature: the spherical wormhole flown through into the next orbit (World.WormholeView / WormholeRide, Options > Cosmetics
// "Wormhole", docs/notes/space-scene.md "Spherical wormhole"), for real: an event's, the story's into the Void (24) and back out of
// it, a ship that comes in boosting and cloaked, the Debug page's wormhole that stays, the arrival read ahead (no hitch at
// the swap), a ship that comes in rolled (the tube lies as it did over the swap), a ride in a hosted session, and the
// original's with the option off.

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Multiplayer;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class SeamlessWormholeTests : PlayModeTest
    {
        bool before;

        [SetUp] public void KeepSetting() => before = Settings.SeamlessWormhole;
        [TearDown] public void SettingBack() => Settings.SeamlessWormhole = before;

        static IEnumerator Flying()
        {
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().Player != null && Find<SpaceLevel>().LaunchCameraOver, 60f, "the orbit");
        }

        static Wormhole OpenAhead(SpaceLevel level, int to, float units)
        {
            var p = level.Player.transform;
            level.OpenEventWormhole(OrbitScale.ToGame(p.position + p.forward * (units * OrbitLayout.MetersPerUnit)), to);
            return level.EventWormhole;
        }

        /// <summary>The story's conversations read (the game is paused under them).</summary>
        static IEnumerator Read(SpaceLevel level)
        {
            for (int i = 0; i < 30; i++)
            {
                if (level.Dialogue) Invoke(UI.DialogueView.Latest, "Close", true);
                yield return null;
            }
            Assert.IsFalse(level.Dialogue, "the conversation is over");
        }

        /// <summary>What the ship trails in the world, its engines' plume, is with the ship: the ride puts the ship elsewhere on
        /// its way in (30 km off, once the passage hides the region), and left behind there the engines were dark for a frame.</summary>
        static void PlumeIsWithTheShip(Transform ship)
        {
            foreach (var ps in ship.GetComponentsInChildren<ParticleSystem>())
            {
                if (ps.main.simulationSpace != ParticleSystemSimulationSpace.World || !ps.isPlaying) continue;
                var plume = new ParticleSystem.Particle[ps.main.maxParticles];
                int n = ps.GetParticles(plume), near = 0;
                for (int i = 0; i < n; i++) if ((plume[i].position - ship.position).sqrMagnitude < 300f * 300f) near++;
                if (n >= 4) Assert.GreaterOrEqual(near * 2, n, $"the plume of {ps.name} is with the ship ({near} of {n} particles)");
            }
        }

        /// <summary>The ride to its end: one swap, no frame with two levels, the ship where the next level put it, flown by the player.</summary>
        static IEnumerator RideOut(SpaceLevel from, int to, int indexInside)
        {
            var ship = from.Player.transform;
            yield return WaitFor(() => from == null || from.WormholeRiding, 20f, "the ride");
            Assert.IsNotNull(Find<WormholeRide>(), "flown through, not cut");
            var seen = Find<WormholeRide>().GetComponentsInChildren<WormholeView>().Concat(Object.FindObjectsByType<WormholeView>()).First(v => v.RemoteLayout != null).RemoteLayout;
            var heading = ship.rotation;
            while (from != null && from.WormholeRiding && Find<SpaceLevel>() == from && !WormholeRide.Carrying)
            {
                Assert.Less(Quaternion.Angle(heading, ship.rotation), 0.5f, "the ship flies on as it flew: nothing sets it straight");
                Assert.AreEqual(indexInside, Story.Index, "the story waits for the middle");
                Assert.IsTrue(from.Health.invulnerable, "nothing hurts the ship in there");
                PlumeIsWithTheShip(ship);
                yield return null;
            }
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>() != from, 10f, "the next orbit");
            var level = Find<SpaceLevel>();
            Assert.AreEqual(to, Session.StationIndex);
            Assert.AreEqual(to == Session.VoidOrbit, level.Layout.alienOrbit);
            CollectionAssert.AreEqual(seen.planets.Select(p => (p.scale, p.pitch, p.yaw)), level.Layout.planets.Select(p => (p.scale, p.pitch, p.yaw)), "the planets seen through it");
            var ride = Find<WormholeRide>();
            Assert.IsNotNull(ride, "out of the other mouth");
            Assert.IsTrue(ride.ComingOut);
            Assert.IsFalse(level.LaunchCameraOver, "all that waits for the arrival camera waits");
            var arrival = Get<Vector3>(ride, "arrivalAt");
            yield return WaitFor(() => Find<WormholeRide>() == null, 12f, "the arrival");
            Assert.IsTrue(level.LaunchCameraOver);
            Assert.Less((level.Player.transform.position - arrival).magnitude, 60f, "at the original's arrival point");
            Assert.IsFalse(level.Player.externalControl && !level.Cutscene, "the player's ship again");
            yield return WaitFor(() => SceneManager.sceneCount == 1, 10f, "the orbit left is gone");
            Assert.IsFalse(WormholeRide.Carrying);
        }

        [UnityTest]
        public IEnumerator AnEventsWormholeIsFlownThroughIntoTheNextOrbit()
        {
            Settings.SeamlessWormhole = true;
            if (!WormholeView.Wanted) Assert.Ignore("The effect isn't supported on this device");
            FreePlayAt(78);
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return Flying();
            var level = Find<SpaceLevel>();
            int to = Db.Systems.First(s => s.index != level.Layout.systemIndex && s.stations.Count > 1).stations[0];
            var hole = OpenAhead(level, to, 24000f);
            Assert.IsNotNull(hole.View, "the ball of bent space");
            Assert.IsNull(Get<GameObject>(hole, "model"), "not the original's model");
            yield return WaitFor(() => hole.View.Remote != null && hole.View.Remote.Ready && hole.View.Local.Ready, 20f, "both regions drawn ahead");
            Assert.IsTrue(hole.View.Sky != null && hole.View.Sky.Ready, "this region's own sky: what the ball shows, before the other end's is drawn");
            Assert.AreEqual(to, hole.View.RemoteLayout.stationIndex);
            int hull = level.Health.Target.hitpoints.hull;
            yield return RideOut(level, to, Story.Index);
            var there = Find<SpaceLevel>();
            Assert.AreEqual(hull, there.Health.Target.hitpoints.hull, "the hull it came with");
            yield return WaitFor(() => there.GetComponentInChildren<Wormhole>() == null && Object.FindObjectsByType<Wormhole>().All(w => !w.Visible), 10f, "closed behind it");
        }

        // What the swap builds is read ahead while the hole is in sight (the user's play test, 2026-12-19: "there is a clear
        // hitch in the crossing, it isn't smooth; it must be the preloading"): the arrival's station, its collision hull
        // cooked; the picture left behind gives the arrival's its texture (none made or let go in the swap's frame); the
        // arrival's ships come once their models are read; the ride's line in the log says how long its frames really took.
        [UnityTest]
        public IEnumerator TheArrivalIsReadAheadAndTheRideLogsItsFrames()
        {
            // (Mixed, the Remake experience: under Original no hull is built, and none cooked)
            using var collision = new SettingsScope<int>(() => Settings.ShipCollision, v => Settings.ShipCollision = v);
            Settings.ShipCollision = SessionRules.CollisionMixed;
            Settings.SeamlessWormhole = true;
            if (!WormholeView.Wanted) Assert.Ignore("The effect isn't supported on this device");
            FreePlayAt(78);
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return Flying();
            var level = Find<SpaceLevel>();
            int to = Db.Systems.First(s => s.index != level.Layout.systemIndex && s.stations.Count > 1).stations[0];
            var hole = OpenAhead(level, to, 24000f);
            yield return WaitFor(() => hole.View.Remote != null && hole.View.Remote.Ready && hole.View.Local.Ready && !Visuals.ModelWarmup.Busy, 30f, "the arrival read ahead");
            string model = OrbitBuilder.StationAssembly(level.Database, hole.View.RemoteLayout);
            Assert.IsNotNull(model, "the arrival has a station");
            var station = level.Database.AssemblyByName(model);
            Assert.IsTrue(Visuals.ModelWarmup.Request(station), "asked for when the hole came into sight, and read by now");
            Assert.AreEqual(SessionRules.CollisionMixed, HullCollision.Mode);
            var cooked = (HashSet<Mesh>)typeof(HullCollision).GetField("baked", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            var hull = Visuals.AssembledObject.LoadPrefab(station).GetComponentsInChildren<MeshFilter>(true);
            Assert.IsTrue(hull.Any(mf => cooked.Contains(mf.sharedMesh)), "its collision hull is cooked before the ride, not in the swap's frame");
            var left = hole.View.Local.Texture;
            LogAssert.Expect(LogType.Log, new Regex(@"^WormholeRide: out\. Frames \(real ms\): in worst \d+ \(at \d+\), the swap \d+ then \d+, out worst \d+"));
            var ship = level.Player.transform;
            level.WarpPlayer(hole.transform.position - ship.forward * 900f, ship.rotation);
            yield return WaitFor(() => level == null || level.WormholeRiding, 20f, "the ride");
            RenderTexture around = null;
            yield return WaitFor(() =>
            {
                var mouth = Object.FindObjectsByType<WormholeView>().FirstOrDefault(v => v != null && v.Around != null);
                if (mouth != null) around = mouth.Around.Texture;
                return around != null;
            }, 20f, "the arrival's picture of its own region");
            Assert.AreSame(left, around, "drawn into the texture of the picture left behind");
            Assert.IsTrue(around.IsCreated());
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>() != level && Find<WormholeRide>() == null && Find<SpaceLevel>().LaunchCameraOver, 20f, "the arrival");
            var there = Find<SpaceLevel>();
            Assert.AreEqual(to, there.Layout.stationIndex);
            yield return WaitFor(() => there.Traffic != null && Get<ICollection>(there.Traffic, "waiting").Count == 0, 20f, "the arrival's ships, each once its model is read");
        }

        // The passage is one picture over the swap however the ship lay as it came in (the user's play test, 2026-12-19,
        // with two stills at the swap: "the transition doesn't join: this second the wormhole still lies this way, the next
        // it has suddenly become that"). The tube's bends were laid by each region's own level: a ship that came in rolled
        // or on its back comes out upright in the next region, and the tube ahead lay to the other side from one frame to
        // the next. To the eye, the way down the tube and what its bends are laid by stay where they were.
        [UnityTest]
        public IEnumerator TheTubeLiesAsItDidOverTheSwapForAShipThatCameInRolled()
        {
            Settings.SeamlessWormhole = true;
            if (!WormholeView.Wanted) Assert.Ignore("The effect isn't supported on this device");
            FreePlayAt(78);
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return Flying();
            var level = Find<SpaceLevel>();
            int to = Db.Systems.First(s => s.index != level.Layout.systemIndex && s.stations.Count > 1).stations[0];
            var hole = OpenAhead(level, to, 24000f);
            yield return WaitFor(() => hole.View.Remote != null && hole.View.Remote.Ready && hole.View.Local.Ready, 30f, "both regions drawn ahead");
            // pitched, turned, and all but on its back
            var lying = level.Player.transform.rotation * Quaternion.Euler(-20f, 25f, 160f);
            LogAssert.Expect(LogType.Log, new Regex(@"^WormholeRide: in, .* pitched -?\d+ rolled -?1[56]\d deg$"));
            level.WarpPlayer(hole.transform.position - lying * Vector3.forward * 900f, lying);
            yield return WaitFor(() => level == null || level.WormholeRiding, 20f, "the ride");
            Vector3 wayIn = default, asideIn = default;
            bool wentIn = false, cameOut = false;
            float runIn = 0f;
            for (float until = Time.realtimeSinceStartup + 30f; Time.realtimeSinceStartup < until && !cameOut;)
            {
                var ride = Find<WormholeRide>();
                var view = Object.FindObjectsByType<WormholeView>().FirstOrDefault(v => v != null && v.Ridden);
                var eye = Camera.main != null ? Camera.main.transform : null;
                if (ride != null && view != null && eye != null)
                {
                    view.TubeFrame(eye.position, out var way, out var aside);
                    var toEye = Quaternion.Inverse(eye.rotation);
                    var look = Get<WormholeTimeline.Look>(view, "rideLook");
                    float run = Get<float>(view, "flowed") + look.run;
                    if (ride.GoingIn) { wayIn = toEye * way; asideIn = toEye * aside; runIn = run; wentIn = true; }
                    else if (ride.ComingOut && wentIn)
                    {
                        cameOut = true;
                        Assert.AreEqual(to, Find<SpaceLevel>().Layout.stationIndex);
                        Assert.Greater(Vector3.Angle(aside, Vector3.Cross(Vector3.up, way)), 100f, "the ship came in on its back: this region's level is not what the bends lay by");
                        Assert.Less(Vector3.Angle(wayIn, toEye * way), 0.5f, "the way down the tube, to the eye");
                        Assert.Less(Vector3.Angle(asideIn, toEye * aside), 0.5f, "what the tube's bends are laid by, to the eye: the tube ahead lies where it lay");
                        Assert.AreEqual(1f, look.bent, 1e-3f, "bent as before");
                        // (the walls run on from where they were: a frame's worth at most, never back)
                        Assert.That(run - runIn, Is.InRange(-1e-3f, 0.25f), "how far the walls have run");
                    }
                }
                yield return null;
            }
            Assert.IsTrue(cameOut, "the ride came out");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>() != level && Find<WormholeRide>() == null && Find<SpaceLevel>().LaunchCameraOver, 20f, "the arrival");
        }

        [UnityTest]
        public IEnumerator TheStorysWormholeLeadsIntoTheVoidAndBackOut()
        {
            Settings.SeamlessWormhole = true;
            if (!WormholeView.Wanted) Assert.Ignore("The effect isn't supported on this device");
            Session.ResetNewGame();
            string scene = Story.StartAtMission(Database.Load(), 24);
            if (scene == "Station") { Session.LaunchedFromStation = true; scene = "Space"; }
            yield return Load(scene);
            yield return Flying();
            var level = Find<SpaceLevel>();
            Assert.AreEqual(24, Story.Index);
            Assert.IsNotNull(level.Wormhole, "the story's wormhole");
            int station = level.Layout.stationIndex;
            yield return Read(level);
            // (the script opens it ahead of the player some kills in: here it opens at once)
            level.Wormhole.SetPosition(OrbitScale.ToGame(level.Player.transform.position + level.Player.transform.forward * 900f));
            level.Wormhole.SetVisible(true);
            level.Wormhole.Open();
            yield return RideOut(level, Session.VoidOrbit, 24);
            Assert.AreEqual(25, Story.Index, "the story's step at the swap");
            Assert.AreEqual(station, Session.VoidReturnStation);

            // and out again, through the one that opens there
            var voidLevel = Find<SpaceLevel>();
            yield return WaitFor(() => voidLevel.Wormhole.Size <= 0f || !voidLevel.Wormhole.Shrinking, 15f, "the one behind closed");
            yield return Read(voidLevel);
            int index = Story.Index;
            voidLevel.Wormhole.SetPosition(OrbitScale.ToGame(voidLevel.Player.transform.position + voidLevel.Player.transform.forward * 900f));
            voidLevel.Wormhole.SetVisible(true);
            voidLevel.Wormhole.ResetTimer(false);
            yield return RideOut(voidLevel, station, index);
            Assert.GreaterOrEqual(Story.Index, index);
        }

        // The user's first play test (2026-12-19): a cloaked ship kept its cloak on in the passage ("it has to drop the cloak
        // itself, as the seamless jump does"), and one that flew in boosting sat far ahead in the view all the way through, the
        // boost's look and sound still on. The ride settles the ship as it goes in: by the swap it flies at its own speed,
        // the camera at its usual place behind it and no wider than usual, the boost and the cloak over.
        [UnityTest]
        public IEnumerator AShipThatComesInBoostingAndCloakedSettlesOnItsWayIn()
        {
            Settings.SeamlessWormhole = true;
            if (!WormholeView.Wanted) Assert.Ignore("The effect isn't supported on this device");
            FreePlayAt(78);
            Session.LaunchedFromStation = true;
            // (the cloak that lasts longest, 40 s: still on when the ship gets there)
            Session.Equipment.Add(new ItemStack(Db.Items.Where(i => Shop.KindOf(i) == 21).OrderByDescending(i => i.Attr(35)).First().index, 1));
            bool free = Cheats.FreeJumps;
            yield return Load("Space");
            yield return Flying();
            var level = Find<SpaceLevel>();
            var ship = level.Player;
            var nav = level.Navigation;
            Assert.IsNotNull(level.Cloak, "the cloak is mounted");
            Assert.IsTrue(level.Cloak.Rules.TryStart(int.MaxValue));
            yield return WaitFor(() => level.Cloak.Rules.Cloaked && level.Cloak.Rules.Percentage >= 100f, 20f, "cloaked");
            Assert.IsTrue(level.Health.Target.cloaked);
            int to = Db.Systems.First(s => s.index != level.Layout.systemIndex && s.stations.Count > 1).stations[0];
            var hole = OpenAhead(level, to, 24000f);
            yield return WaitFor(() => hole.View.Remote != null && hole.View.Remote.Ready && hole.View.Local.Ready, 20f, "both regions drawn ahead");
            // the afterburner lit on the last stretch
            const float M = OrbitLayout.MetersPerUnit;
            yield return WaitFor(() =>
            {
                if (!level.WormholeRiding && (hole.transform.position - ship.transform.position).magnitude < 400f && !ship.Model.IsBoosting)
                {
                    ship.Model.FreeFlight = false;   // (the original's boost, whatever flight style the settings have)
                    ship.Model.Boost();
                }
                return level.WormholeRiding;
            }, 60f, "the ride");
            var ride = Find<WormholeRide>();
            float own = ship.Model.TopSpeed * M * 1000f, came = Get<float>(ride, "cameAt") * 1000f;
            if (came < own * 1.2f) Assert.Ignore($"The ship wasn't boosting as it went in ({came:F0} m/s against its own {own:F0}): no booster?");
            Assert.IsTrue(nav.RideHeld, "the passage holds the navigation");
            Assert.IsFalse(nav.CanFastForward, "no fast-forward in there");
            Assert.IsTrue(level.Cloak.Rules.Cloaked && level.Cloak.Rules.Percentage < 100f || !level.Cloak.Rules.Cloaked, "the cloak is coming off");
            var chase = level.MainCamera.GetComponent<ChaseCamera>();
            float rest = Visuals.Aspect.VerticalFov(chase.baseFov, level.MainCamera.aspect);
            bool boosting = true, cloaked = true;
            float speed = 0f, fov = 0f, off = 0f, ms = 0f;
            while (level != null && level.WormholeRiding && Find<SpaceLevel>() == level && !WormholeRide.Carrying)
            {
                boosting = ship.Model.LooksBoosting || ship.Model.BoostVisualPercent > 0f;
                cloaked = level.Health.Target.cloaked || level.Cloak.Rules.Cloaked;
                speed = ship.SpeedMetersPerSecond;
                fov = level.MainCamera.fieldOfView;
                // where the chase camera settles behind this ship at its own speed
                chase.SteadyPose(ship.transform.forward * (Mathf.Min(own, came) / 1000f), 16.7f, out var usual, out _);
                off = (level.MainCamera.transform.position - usual).magnitude;
                ms = Get<float>(ride, "ms");
                yield return null;
            }
            Assert.Greater(ms, 2500f, "seen to the swap");
            Assert.IsFalse(boosting, "the afterburner is out, and its look");
            Assert.IsFalse(cloaked, "the cloak is off before the next orbit");
            Assert.LessOrEqual(speed, own * 1.01f, $"at its own speed ({speed:F0} m/s, it came in at {came:F0})");
            Assert.AreEqual(rest, fov, 0.05f, "the view no wider than it is without a boost");
            Assert.Less(off, 1f, "the camera at its usual place behind the ship");
            // out of the other mouth: no cloak in the passage (the key does nothing there)
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>() != level && Find<WormholeRide>() != null && Find<WormholeRide>().ComingOut, 10f, "the next orbit");
            var there = Find<SpaceLevel>();
            Assert.IsTrue(there.Navigation.RideHeld);
            Assert.IsFalse(there.Health.Target.cloaked);
            Cheats.FreeJumps = true;
            try
            {
                Assert.IsNotNull(there.Cloak);
                there.Cloak.Use();
                Assert.IsTrue(there.Cloak.Rules.Available, "the cloak can't be started in the passage");
            }
            finally { Cheats.FreeJumps = free; }
            yield return WaitFor(() => Find<WormholeRide>() == null, 12f, "the arrival");
            Assert.AreEqual(to, Session.StationIndex);
            Assert.IsFalse(there.Navigation.RideHeld, "the navigation is free again");
            Assert.IsFalse(there.Player.externalControl, "the player's ship again");
        }

        // The user (2026-12-19): "a debug scene that just opens a wormhole that never closes, to test the crossing between two
        // places". The Debug page's wormhole test: one opens before the ship and stays; out of the other mouth, one leading back
        // opens there; ending the test closes it.
        [UnityTest]
        public IEnumerator TheDebugPagesWormholeStaysAndOneLeadsBack()
        {
            Settings.SeamlessWormhole = true;
            if (!WormholeView.Wanted) Assert.Ignore("The effect isn't supported on this device");
            FreePlayAt(78);
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return Flying();
            var level = Find<SpaceLevel>();
            Assert.IsNull(level.EventWormhole);
            int to = Db.Systems.First(s => s.index != level.Layout.systemIndex && s.stations.Count > 1).stations[0];
            Session.StartWormholeTest(78, to);
            yield return WaitFor(() => level.EventWormhole != null && level.EventWormhole.Visible, 5f, "the test's wormhole");
            Assert.IsTrue(level.WormholeDestination(level.EventWormhole, out int leads));
            Assert.AreEqual(to, leads);
            Assert.IsTrue(level.EventWormhole.held, "it stays open");
            var ship = level.Player.transform;
            Assert.AreEqual(SpaceLevel.WormholeTestAheadUnits * OrbitLayout.MetersPerUnit, (level.EventWormhole.transform.position - ship.position).magnitude, 150f, "before the ship");
            // (up to it at once: the wormholes are the test's concern, not the 2.5 km)
            level.WarpPlayer(level.EventWormhole.transform.position - ship.forward * 900f, ship.rotation);
            yield return RideOut(level, to, Story.Index);
            var there = Find<SpaceLevel>();
            Assert.IsTrue(there.EventWormhole == null || !there.EventWormhole.Visible, "the mouth behind closes first: its pictures' textures are the next one's");
            yield return WaitFor(() => there.EventWormhole != null && there.EventWormhole.Visible, 15f, "the one leading back");
            Assert.IsTrue(there.WormholeDestination(there.EventWormhole, out int back));
            Assert.AreEqual(78, back);
            Assert.IsTrue(there.EventWormhole.held);
            Session.EndWormholeTest();
            yield return WaitFor(() => there.EventWormhole == null || !there.EventWormhole.Visible, 20f, "closed with the test");
        }

        // ... and from where the player orders it: the pause menu's Debug page, Actions, the "Wormhole test" card.
        [UnityTest]
        public IEnumerator TheDebugPageOrdersTheWormholeTest()
        {
            using var unlocked = new SettingsScope<bool>(() => Cheats.Unlocked, v => Cheats.Unlocked = v);
            Cheats.Unlocked = true;
            Settings.SeamlessWormhole = true;
            FreePlayAt(78);
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return Flying();
            var level = Find<SpaceLevel>();
            var pause = Get<UI.PauseMenu>(Find<UI.FlightHud>(), "pauseMenu");
            pause.Open(level);
            typeof(UI.PauseMenu).GetField("debugTab", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(pause, 1);   // Actions
            Invoke(pause, "Show", System.Enum.Parse(typeof(UI.PauseMenu).GetNestedType("Page", BindingFlags.NonPublic), "Debug"));
            var rows = Get<System.Collections.Generic.Dictionary<UnityEngine.UIElements.VisualElement, UI.OptionControl>>(pause, "optionRows").Values.ToList();
            var leads = rows.FirstOrDefault(r => r.def.id == "debugWormholeTo");
            var open = rows.FirstOrDefault(r => r.def.id == "debugWormholeOpen");
            var close = rows.FirstOrDefault(r => r.def.id == "debugWormholeClose");
            Assert.IsTrue(leads != null && open != null && close != null, "the card's rows");
            string[] places = leads.def.choices();
            Assert.Greater(places.Length, 5, "the other systems, and the Void");
            Assert.AreEqual(Localization.Extra("debugWormholeVoid", "The Void"), places[places.Length - 1]);
            Assert.IsFalse(Session.WormholeTest);
            open.def.action();
            Assert.IsTrue(Session.WormholeTest);
            Assert.AreEqual(78, Session.WormholeTestA);
            int to = Session.WormholeTestB;
            Assert.AreEqual(Db.Systems.First(s => s.name == places[leads.def.getIndex()]).stations[0], to, "the system picked, its first station");
            StringAssert.Contains(places[leads.def.getIndex()], Get<string>(pause, "debugStatus"), "the result line names it");
            pause.Close();
            yield return WaitFor(() => level.EventWormhole != null && level.EventWormhole.Visible, 5f, "the wormhole, once the game runs on");
            Assert.IsTrue(level.WormholeDestination(level.EventWormhole, out int there) && there == to);
            close.def.action();
            Assert.IsFalse(Session.WormholeTest);
            yield return WaitFor(() => !level.EventWormhole.Visible, 20f, "closed");
        }

        // In a multiplayer session too (the user, 2026-12-13, of the seamless planet jump: it is for multiplayer as well). A
        // hosted session's player flies through an event's wormhole: the same ride and swap, and the next orbit is the
        // session's (the player's orbit there, run by them as the first one there, the session told where they are).
        [UnityTest]
        public IEnumerator AWormholeIsFlownThroughInASessionIntoTheSessionsOrbit()
        {
            string savedName = PlayerPrefs.GetString("mp_name", "");
            PlayerPrefs.SetString("mp_name", "Tester");
            try
            {
                Settings.SeamlessWormhole = true;
                if (!WormholeView.Wanted) Assert.Ignore("The effect isn't supported on this device");
                yield return Load("MainMenu");
                Assert.IsTrue(NetGame.CanHost(), "the port is free");
                Assert.IsTrue(NetGame.StartHost(), NetGame.Status);
                yield return WaitFor(() => Find<StationLevel>() != null, 60f, "docked at the session's station");
                yield return Run(2f);
                Find<StationLevel>().Launch();
                yield return Flying();
                yield return Run(3f);   // the traffic out, its proxies spawned
                var level = Find<SpaceLevel>();
                Assert.IsTrue(level.NetAuthority, "the only player runs the orbit");
                int to = Db.Systems.First(s => s.index != level.Layout.systemIndex && s.stations.Count > 1).stations[0];
                var hole = OpenAhead(level, to, 24000f);
                Assert.IsNotNull(hole.View, "the ball of bent space, in a session as well");
                yield return WaitFor(() => hole.View.Remote != null && hole.View.Remote.Ready && hole.View.Local.Ready, 30f, "both regions drawn ahead");
                yield return RideOut(level, to, Story.Index);
                var arrived = Find<SpaceLevel>();
                Assert.AreEqual(to, arrived.NetOrbitId);
                Assert.IsTrue(arrived.NetAuthority, "the first player there runs the orbit");
                yield return WaitFor(() => NetPlayer.Local != null && NetPlayer.Local.Station == to, 3f, "the session told the player is there");
                yield return WaitFor(() => Find<WormholeRide>() == null && arrived.LaunchCameraOver, 20f, "the arrival");
                yield return Run(2f);   // the next orbit's traffic out under the session
            }
            finally { PlayerPrefs.SetString("mp_name", savedName); }
        }

        [UnityTest]
        public IEnumerator TheOriginalsStaysWithTheOptionOff()
        {
            Settings.SeamlessWormhole = false;
            FreePlayAt(78);
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return Flying();
            var level = Find<SpaceLevel>();
            var hole = OpenAhead(level, 70, 16000f);
            Assert.IsNull(hole.View);
            Assert.IsNotNull(Get<GameObject>(hole, "model"), "the original's model");
            if (WormholeView.Wanted || SystemInfo.graphicsShaderLevel >= 35)
            {
                Settings.SeamlessWormhole = true;
                yield return null;
                Assert.IsTrue(hole.View != null && Get<GameObject>(hole, "model") == null, "switched in flight");
                Settings.SeamlessWormhole = false;
                yield return null;
                Assert.IsTrue(hole.View == null && Get<GameObject>(hole, "model") != null, "and back");
            }
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>() != level, 30f, "the load");
            Assert.IsNull(Find<WormholeRide>(), "a cut, as in the original");
            Assert.AreEqual(70, Session.StationIndex);
        }
    }
}
