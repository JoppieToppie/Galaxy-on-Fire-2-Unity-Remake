// MovieModeFlightTests.cs
// Feature: docs/notes/event-graphs.md "Movie mode": in flight, Movie mode holds the world while a scene is set up; Play
// runs the timeline as one event run with the world going (a spawn cue's ship appears, the camera flies the keys), Stop
// holds it again, and the next take clears the last take's ships first so it starts on the same scene.
// Expected values: the rules in UI.MovieMode / Events.MovieTimeline.

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.UI;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class MovieModeFlightTests : PlayModeTest
    {
        /// <summary>A station of a secure system (Augmenta, security 3): no raiders in the take.</summary>
        static int QuietStation => Db.Stations.First(s => s.system == 19).index;

        static List<NpcShip> TakeShips() =>
            Find<Traffic>().Ships.FindAll(s => s != null && !s.Gone && s.Spec != null && s.Spec.eventTag != 0);

        static string Coords(Vector3 game) => $"{Mathf.RoundToInt(game.x)} {Mathf.RoundToInt(game.y)} {Mathf.RoundToInt(game.z)}";

        [UnityTest]
        public IEnumerator ATakeSpawnsItsShipFliesTheKeysAndTheNextTakeStartsClean()
        {
            FreePlayAt(QuietStation);
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver && Find<SpaceLevel>().Navigation != null, 60f, "the orbit");
            var level = Find<SpaceLevel>();
            var movie = Get<MovieMode>(Find<FlightHud>(), "movie");
            var cam = Camera.main;

            Assert.IsTrue(MovieMode.Available(level));
            movie.Enter(level);
            Assert.IsTrue(movie.Active);
            Assert.AreEqual(0f, Time.timeScale, "the world holds while the scene is set up");

            var ship = level.Player.transform;
            var timeline = new MovieTimeline { name = "test", length = 4f };
            timeline.keys.Add(new MovieCameraKey { time = 0f, position = OrbitScale.ToGame(ship.position + ship.right * 80f), rotation = ship.rotation, fov = 50f });
            timeline.keys.Add(new MovieCameraKey { time = 4f, position = OrbitScale.ToGame(ship.position - ship.right * 80f), rotation = ship.rotation, fov = 30f });
            timeline.cues.Add(new MovieCue { time = 0.2f, command = $"spawn @a {Session.ShipIndex} neutral named Extra1 at {Coords(OrbitScale.ToGame(ship.position + ship.forward * 400f))}" });
            typeof(MovieMode).GetField("movie", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, timeline);

            Invoke(movie, "Play");
            Assert.IsTrue(movie.Playing);
            Assert.AreEqual(1f, Time.timeScale, "the world runs in a take");
            yield return WaitFor(() => TakeShips().Count == 1, 10f, "the cue's ship");
            var first = TakeShips()[0];
            Assert.AreEqual("Extra1", first.Target.displayName);

            // The batch runner rejects WaitForEndOfFrame. Advance a frame, then run the actual late-camera hook.
            yield return null;
            movie.LateTick();
            timeline.CameraAt(Get<float>(movie, "clock"), out var p, out _, out float fov);
            Assert.Less(Vector3.Distance(cam.transform.position, OrbitScale.ToUnity(p)), 0.5f, "the camera on its keys");
            Assert.AreEqual(fov, cam.fieldOfView, 0.01f);

            Invoke(movie, "StopTake");
            Assert.IsFalse(movie.Playing);
            Assert.AreEqual(0f, Time.timeScale, "held again after the take");

            Invoke(movie, "Play");
            Assert.IsTrue(first.Gone, "the last take's ship cleared");
            yield return WaitFor(() => TakeShips().Count == 1 && TakeShips()[0] != first, 10f, "the new take's ship");

            movie.Exit();
            Assert.IsFalse(movie.Active);
            Assert.IsFalse(EventRunner.IsRunning("movie"), "leaving ends the take");
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator APlayingTakeClosesEvenIfItsCameraWasDestroyedFirst()
        {
            FreePlayAt(QuietStation);
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver,
                60f, "the movie orbit");
            var hud = Find<FlightHud>();
            var movie = Get<MovieMode>(hud, "movie");
            typeof(MovieMode).GetField("movie", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null,
                new MovieTimeline { name = "teardown", length = 60f });
            movie.Enter(Find<SpaceLevel>());
            Invoke(movie, "Play");
            Assert.IsTrue(movie.Playing);
            Object.DestroyImmediate(Camera.main.gameObject); // force the teardown order that the full-suite scene unload exposed
            Assert.DoesNotThrow(() => hud.enabled = false);
            Assert.IsFalse(movie.Active);
            Assert.IsFalse(movie.Playing);
            Assert.IsFalse(FpsCounter.Suppressed);
            yield return Load("MainMenu");
            Assert.IsNotNull(Find<MainMenu>());
            Assert.DoesNotThrow(() => Invoke(Find<MainMenu>(), "LoadLanguage", Settings.Language));
        }

        /// <summary>The menu's "No ship": the level's ship is out of the picture (unseen, held, not a target), a take without
        /// camera keys keeps the free camera instead of chasing it, and leaving goes back to the menu.</summary>
        [UnityTest]
        public IEnumerator AMovieWithoutAShipKeepsThePlayersShipOutOfThePicture()
        {
            FreePlayAt(QuietStation);
            Session.LaunchedFromStation = true;
            Session.MovieStudio = true;   // (as the main menu's Start sets it)
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver && Find<SpaceLevel>().Navigation != null, 60f, "the orbit");
            var level = Find<SpaceLevel>();
            for (int i = 0; i < 30; i++) yield return null;
            Assert.IsEmpty(level.Traffic.Ships, "the menu's Movie mode orbit has no traffic: only the movie's own ships");
            var movie = Get<MovieMode>(Find<FlightHud>(), "movie");
            bool left = false;
            movie.Enter(level, true, () => left = true);
            Assert.IsTrue(movie.Active);
            var ship = level.Player;
            Assert.IsFalse(ship.visualModel.gameObject.activeSelf, "unseen");
            Assert.IsTrue(ship.externalControl, "held where it is");
            Assert.IsFalse(level.Health.Target.Targetable, "nothing targets it");

            typeof(MovieMode).GetField("movie", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, new MovieTimeline { name = "test", length = 3f });
            var at = ship.transform.position;
            Invoke(movie, "Play");
            Assert.IsTrue(movie.Playing);
            for (int i = 0; i < 10; i++) yield return null;
            var chase = Camera.main.GetComponent<GoF2Remake.Flight.ChaseCamera>();
            Assert.IsFalse(chase != null && chase.enabled, "no chase camera on a ship that isn't in the film");
            Assert.Less(Vector3.Distance(at, ship.transform.position), 0.01f, "the ship stays");
            Assert.IsFalse(ship.visualModel.gameObject.activeSelf, "still unseen in the take");

            Invoke(movie, "StopTake");
            Invoke(movie, "Leave");
            Assert.IsFalse(movie.Active);
            Assert.IsTrue(left, "back to the menu: there is no flight to return to");
        }

        /// <summary>The /npc orders a cue gives on the spot (EventShipOrders, NpcShipCues): a ship fires its gun, launches a
        /// missile that is the newest in flight (what a camera key's "missile of <ship>" rides), cloaks and shows again;
        /// "player" is the player's own ship.</summary>
        [UnityTest]
        public IEnumerator OnCueAShipFiresLaunchesAMissileAndCloaks()
        {
            FreePlayAt(QuietStation);
            Session.LaunchedFromStation = false;   // (as the menu's Movie mode starts: no fly-in)
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().Navigation != null && Find<Traffic>() != null, 60f, "the orbit");
            var level = Find<SpaceLevel>();
            Assert.IsTrue(level.LaunchCameraOver, "no launch camera");
            var ship = level.Player.transform;
            GoF2Remake.Multiplayer.NetCommands.RunOnServer("spawn", $"@a {Session.ShipIndex} neutral named Cue1 at {Coords(OrbitScale.ToGame(ship.position + ship.forward * 400f))}", null);
            NpcShip npc = null;
            yield return WaitFor(() => (npc = Find<Traffic>().Ships.Find(s => s != null && !s.Gone && s.Target != null && s.Target.displayName == "Cue1")) != null, 10f, "the ship");

            Assert.AreEqual(1, EventShipOrders.Apply("Cue1 fire for 2"));
            yield return WaitFor(() => npc.Guns.Any(g => Enumerable.Range(0, g.bullets.Length).Any(g.IsActive)), 5f, "its shots");

            Assert.IsNull(GoF2Remake.Flight.MissileWatch.Newest(npc.Target));
            Assert.AreEqual(1, EventShipOrders.Apply("Cue1 missile at player"));
            yield return WaitFor(() => GoF2Remake.Flight.MissileWatch.Newest(npc.Target) != null, 5f, "its missile");
            Assert.AreSame(GoF2Remake.Flight.MissileWatch.Newest(npc.Target), GoF2Remake.Flight.MissileWatch.Newest(), "the newest of all");

            Assert.IsFalse(npc.Cloaked);
            EventShipOrders.Apply("Cue1 cloak on");
            Assert.IsTrue(npc.Cloaked, "any ship cloaks on cue");
            yield return new WaitForSeconds(3f);
            Assert.IsTrue(npc.Target.cloaked, "faded out");
            EventShipOrders.Apply("Cue1 cloak off");
            yield return WaitFor(() => !npc.Cloaked, 6f, "shown again");

            Assert.AreEqual(1, EventShipOrders.Apply("player boost"), "the player's own ship");
            Assert.AreEqual(0, EventShipOrders.Apply("Nobody fire"));
        }
    }
}
