// SeamlessPlanetJumpTests.cs
// Feature: the seamless planet jump (Options > Gameplay "Seamless planet travel", HyperJump; docs/notes/navigation.md
// "Seamless planet travel") in a real orbit: the jump flies into the next orbit with no loading screen, the music plays on on
// the same source (not a new start), a cloak drops as the drive engages, and the ship stops facing the planet it flew at.
// The frames' times on the way are logged (the slowest with their place in the jump).

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using GoF2Remake.Flight;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    [Category("Smoke")]
    public class SeamlessPlanetJumpTests : PlayModeTest
    {
        bool seamlessBefore, voiceBefore;

        [SetUp]
        public void KeepSettings() { seamlessBefore = Settings.SeamlessPlanetJump; voiceBefore = Settings.SeamlessJumpVoice; }

        [TearDown]
        public void SettingsBack() { Settings.SeamlessPlanetJump = seamlessBefore; Settings.SeamlessJumpVoice = voiceBefore; }

        [UnityTest]
        public IEnumerator APlanetJumpFliesIntoTheNextOrbitWithTheMusicPlayingOn()
        {
            var system = Db.Systems.First(s => s.index == 19);   // Augmenta, security 3: a quiet orbit
            int from = system.stations[0], to = system.stations[1];
            FreePlayAt(from);
            Session.LaunchedFromStation = true;
            Settings.SeamlessPlanetJump = true;
            Settings.SeamlessJumpVoice = true;
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver && Find<SpaceLevel>().Navigation != null, 60f, "the orbit");
            yield return Run(2f);
            var level = Find<SpaceLevel>();
            var nav = level.Navigation;
            var music = Get<AudioSource>(level.Traffic, "music");
            bool playingBefore = music != null && music.isPlaying;
            var planet = nav.Targets.First(t => t.kind == Navigation.Kind.Planet && t.station == to);
            bool seen = level.Backdrop.PlanetLook(planet.transform, out _, out var rotHere, out _, out bool mirrorHere, out _);
            var litHere = Camera.main.transform.InverseTransformDirection(rotHere * (mirrorHere ? Vector3.left : Vector3.right));
            Invoke(nav, "StartJump", planet);
            var jump = Find<HyperJump>();
            if (jump == null) Assert.Ignore("No seamless jump here (HyperJumpPossible: the warp shader unsupported on this device?)");
            var frames = new List<(float at, float ms)>();
            float start = Time.realtimeSinceStartup, last = start;
            while (Time.realtimeSinceStartup - start < 15f)
            {
                yield return null;
                float now = Time.realtimeSinceStartup;
                frames.Add(((last - start) * 1000f, (now - last) * 1000f));
                last = now;
                var here = Find<SpaceLevel>();
                if (here != level && here != null && Find<HyperJump>() == null) break;
            }
            var arrived = Find<SpaceLevel>();
            Assert.AreNotSame(level, arrived, "a new orbit");
            Assert.AreEqual(to, Session.StationIndex);
            Assert.IsNull(Find<HyperJump>(), "the jump ended within 15 s");
            var slow = frames.OrderByDescending(f => f.ms).Take(10).Select(f => $"{f.ms:F0} ms at {f.at:F0}");
            Debug.Log($"SeamlessPlanetJump: {frames.Count} frames, mean {frames.Average(f => f.ms):F1} ms; slowest: {string.Join(", ", slow)}");
            var musicThere = Get<AudioSource>(arrived.Traffic, "music");
            if (playingBefore)
            {
                Assert.IsTrue(music != null, "the playing source survived");
                Assert.AreSame(music, musicThere, "the same source plays on");
                Assert.IsTrue(musicThere.isPlaying);
            }
            // facing the planet it flew at, its own planet now
            Assert.IsTrue(arrived.Backdrop.OrbitPlanetPose(out var ownDir, out _));
            Assert.Less(Vector3.Angle(arrived.Player.transform.forward, ownDir), 1f, "the planet straight ahead");
            // lit on the side of the screen it was seen lit on (the ship arrives rolled to suit, the planet its own)
            if (seen)
            {
                Assert.IsTrue(arrived.Backdrop.PlanetLook(arrived.Backdrop.PlanetTargets.First(p => p.orbitPlanet).transform, out _, out var rotThere, out _, out bool mirrorThere, out _));
                var litThere = Camera.main.transform.InverseTransformDirection(rotThere * (mirrorThere ? Vector3.left : Vector3.right));
                // (the side, left or right: the chase camera's bank at the stop isn't the view's at the start, measured 47 deg off once)
                if (Mathf.Abs(litHere.x) > 0.3f) Assert.AreEqual(Mathf.Sign(litHere.x), Mathf.Sign(litThere.x), "the lit side where it was");
            }
        }

        // The user (2026-12-13): a jump started while boosting dropped the ship's speed at once with the drive's boost look on.
        // The afterburner winds down first, the autopilot brings the nose onto the planet, and then the jump starts.
        [UnityTest]
        public IEnumerator ABoostingShipSettlesAndLinesUpBeforeTheJump()
        {
            var system = Db.Systems.First(s => s.index == 19);
            int from = system.stations[0], to = system.stations[1];
            FreePlayAt(from);
            Session.LaunchedFromStation = true;
            Settings.SeamlessPlanetJump = true;
            Settings.SeamlessJumpVoice = false;
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver && Find<SpaceLevel>().Navigation != null, 60f, "the orbit");
            yield return Run(2f);
            var level = Find<SpaceLevel>();
            var nav = level.Navigation;
            var ship = level.Player;
            ship.Model.FreeFlight = false;
            ship.Model.Boost();
            yield return null;
            if (!ship.Model.IsBoosting) Assert.Ignore("This ship has no booster");
            var planet = nav.Targets.First(t => t.kind == Navigation.Kind.Planet && t.station == to);
            Invoke(nav, "StartJump", planet);
            if (nav.HyperSettling == null && Find<HyperJump>() == null) Assert.Ignore("No seamless jump here (HyperJumpPossible)");
            Assert.AreSame(planet, nav.HyperSettling, "it settles first");
            Assert.IsNull(Find<HyperJump>(), "not jumping yet");
            yield return WaitFor(() => Find<HyperJump>() != null, 8f, "the jump after the settle");
            Assert.IsNull(nav.HyperSettling);
            Assert.IsFalse(ship.Model.IsBoosting, "the afterburner is out");
            Assert.AreEqual(0f, ship.Model.BoostVisualPercent, "and its look");
            var way = planet.Position - Camera.main.transform.position;
            Assert.Less(Vector3.Angle(ship.transform.forward, way), 3f, "lined up on the planet");
            yield return WaitFor(() => Find<SpaceLevel>() != level && Find<SpaceLevel>() != null && Find<HyperJump>() == null, 15f, "the arrival");
            Assert.AreEqual(to, Session.StationIndex);
        }

        // The user (2026-12-13): the jump is for multiplayer too. A hosted session launches at its station and jumps to another
        // planet of the system: the orbit's ships fly on past 30 km (the runner shows them to the others until it leaves, the
        // server hands them on), off this game's radar; the next orbit is the session's (the player's orbit there, its
        // traffic run by them as the first one there, the music source carried).
        [UnityTest]
        public IEnumerator AJumpInASessionKeepsTheOrbitsShipsFlyingAndArrivesInTheSessionsOrbit()
        {
            bool hadName = PlayerPrefs.HasKey("mp_name");
            string savedName = PlayerPrefs.GetString("mp_name", "");
            PlayerPrefs.SetString("mp_name", "Tester");
            try
            {
                Settings.SeamlessPlanetJump = true;
                Settings.SeamlessJumpVoice = false;
                yield return Load("MainMenu");
                Assert.IsTrue(NetGame.CanHost(), "the port is free");
                Assert.IsTrue(NetGame.StartHost(), NetGame.Status);
                yield return WaitFor(() => Find<StationLevel>() != null, 60f, "docked at the session's station");
                yield return Run(2f);
                Find<StationLevel>().Launch();
                yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().Player != null && Find<SpaceLevel>().LaunchCameraOver, 60f, "the orbit");
                yield return Run(3f);   // the traffic out, its proxies spawned (NetOrbit's scan)
                var level = Find<SpaceLevel>();
                var nav = level.Navigation;
                Assert.IsTrue(level.NetAuthority, "the only player runs the orbit");
                var planet = nav.Targets.FirstOrDefault(t => t.kind == Navigation.Kind.Planet && t.station >= 0 && t.station != Session.StationIndex
                                                             && !Navigation.ScriptedArrival(t.station));
                if (planet == null) Assert.Ignore("No other planet in the session's system");
                int to = planet.station;
                var ships = level.Traffic.Ships.Where(s => s != null && !s.Gone).ToList();
                Assert.IsNotEmpty(ships, "ships to follow");
                Invoke(nav, "StartJump", planet);
                yield return WaitFor(() => Find<HyperJump>() != null || nav.HyperSettling == null && !nav.Jumping, 8f, "the jump");
                var jump = Find<HyperJump>();
                if (jump == null) Assert.Ignore("No seamless jump here (HyperJumpPossible: the warp shader unsupported on this device?)");
                yield return WaitFor(() => jump == null || Get<bool>(jump, "cleared"), 8f, "30 km out");
                Assert.IsTrue(jump != null, "the jump reached the clearing milestone");
                Assert.AreSame(level, Find<SpaceLevel>());
                Assert.IsTrue(level.Traffic.enabled, "the orbit's traffic runs on");
                int survivors = 0;
                foreach (var s in ships)
                {
                    Assert.IsTrue(s != null, "the jump did not destroy a captured ship");
                    // UpdateJumpOut calls SetDead with a live hull. Vanish zeroes it, and disabling a flying
                    // object directly does not set State.Dead. Both kinds of jump cleanup must still fail.
                    if (s.Gone && s.Current == NpcShip.State.Dead && s.Hp != null && s.Hp.hull > 0) continue;
                    Assert.IsFalse(s.Gone, "a captured ship survived");
                    survivors++;
                    Assert.IsTrue(s.gameObject.activeSelf, "its ships fly on for the others");
                    Assert.IsTrue(s.RadarHidden, "off this game's radar");
                }
                Assert.Greater(survivors, 0, "at least one captured ship remained for the radar check");
                yield return WaitFor(() => Find<SpaceLevel>() != level && Find<SpaceLevel>() != null && Find<HyperJump>() == null, 15f, "the arrival");
                var arrived = Find<SpaceLevel>();
                Assert.AreEqual(to, Session.StationIndex);
                Assert.AreEqual(to, arrived.NetOrbitId);
                Assert.IsTrue(arrived.NetAuthority, "the first player there runs the orbit");
                yield return WaitFor(() => NetPlayer.Local != null && NetPlayer.Local.Station == to, 3f, "the session told the player is there");
                Assert.IsTrue(arrived.Backdrop.OrbitPlanetPose(out var ownDir, out _));
                Assert.Less(Vector3.Angle(arrived.Player.transform.forward, ownDir), 1f, "the planet straight ahead");
                yield return Run(2f);   // the next orbit's traffic out under the session
            }
            finally
            {
                if (hadName) PlayerPrefs.SetString("mp_name", savedName);
                else PlayerPrefs.DeleteKey("mp_name");
            }
        }
    }
}
