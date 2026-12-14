// MainCampaignLevels.cs
// The main campaign's in-space levels after the tutorial (Level::createCampaignMission 0xc3370 + LevelScript::process
// 0x160d50; Reference/research/campaign_levels_a.md 3.5-3.16, levelscript_cutscenes.md 2). Plain C#, run by CampaignLevel.
// Ships are Level+0xf8 slots in the original's order (the radio triggers and objectives index them); the step number is
// the level-script event (radio trigger 27).
//   14 Kernstal     pirates in a Betty, the Terran navy (2 Inflicts, 2 battleships): the first kill -> EMP'd and arrested
//                   (flash, the ship stops and turns, the cruiser leaves), nextCampaignMission -> docked at Alioth (98)
//   16 Alioth       Void fighters (x10 hull, they ignore the player) raid three parked Terran freighters, Brent's three
//                   Inflicts help; a cutscene on the freighters, then (the freighters dead) the Void flee into the wormhole;
//                   won when the last radio line is over
//   21 Kappa        three Terran scouts on patrol (hostile once hit or once the route is passed), the Hijacker (Ward) at the
//                   second waypoint: disable him with EMP (the last line) - destroying him fails
//   24 Sahi         Void fighters hunt two Nivelian freighters; 3 t of their remains from crates -> the wormhole opens in
//                   front of the player and swallows him (the ride advances to 25)
//   25 / 26 Void    the Void home orbit: three Void fighters; at 26 the wormhole reopens (line 1), the ride back to Sahi,
//                   where 26 is two Void pursuers behind the player (both dead = won)
//   28 Dima         the wormhole at (100000, -50000, -40000), five Void fighters, three Terran freighters: fly in (-> 29)
//   29 Void         lock the Void station: the probe launch (cutscene), then survive 180 s (the HUD counts down)
//   36 B'akka       the kill contest with Errkt (H'Soc, speed 3, on the player's 4-waypoint route): 7 sleeping pirates;
//                   won with more kills than Errkt, failed with as many or fewer
//   38 Dekato       two parked Nivelian freighters, five Midorian fighters: kill them before both freighters die
//   40 invasion     Errkt's freighter (Vossk, 5 * level + 1800) comes out at 40 s and flies (+Z) into the wormhole (which
//                   swallows it: its distance past the hole doubles every frame; then Keith's 2048), the
//                   player's orbit    Terran fighters (Jean Baffour) help, 4 + 4 reserve Void fighters; the wormhole never closes; entering
//                   it after the freighter went through carries its hull into 41
//   41 Void         the escort to the mother ship: seven Void fighters, three more at the freighter near z -100000, its
//                   engine hit (Errkt_CutSeq), it drifts for 15 s, then parked; 15 s later its hull is 100 and the level won
//   42 (41's level) the player finishes the freighter; the mother ship's explosion loop, the wormhole opens at (25000,
//                   20000, -55000); inside it: the explosion cutscene (station gone after 4 s, fade out at 15 s), then the
//                   ride out to the station the player came from
// Floats the decompiler lost (campaign_levels_a.md 4) and the remake picked: the index-24 wormhole 30000 ahead (moved off
// the station when that point is inside it), the
// index-26 pursuers 10000 behind (where the arrival wormhole sits), the cutscene camera offsets of 24 / 29 / 40 / 41.

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Visuals;
using UnityEngine;

namespace GoF2Remake.World
{
    public class MainCampaignLevels
    {
        const float M = 0.05f;

        readonly CampaignLevel c;
        readonly SpaceLevel level;
        readonly CutsceneCamera cam;
        readonly StoryAssets assets;
        int built;
        float stepMs, playerSpeed;   // u/ms while the script flies the ship
        bool loading, won41, objectivesRemoved;
        EmpSparks playerSparks;
        WreckBurn freighterFire, freighterTrail;

        /// <summary>A oneshot FMOD event from a ship: a 3D source on it, linear rolloff from 1 game unit to 'maxUnits', at
        /// the event volume x Sfx.EventGain x the FX volume (paused with the other sound effects).</summary>
        static void PlayFromShip(GameObject ship, AudioClip clip, float eventVolume, float maxUnits)
        {
            if (ship == null || clip == null) return;
            var s = ship.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 0.05f;
            s.maxDistance = maxUnits * 0.05f;
            s.dopplerLevel = 0f;
            s.clip = Modding.ModSounds.Get(clip);
            s.volume = Mathf.Min(1f, eventVolume * Sfx.EventGain) * Settings.SfxVolume;
            s.Play();
            Object.Destroy(s, clip.length + 1f);
        }
        GameObject probe;
        GameObject[] explosion;
        Route friendRoute;

        /// <summary>Level::connectPlayers: ships of this race leave the player out of their enemy list (16 / 24 / 28: Void).</summary>
        public int PlayerExemptRace { get; private set; } = -99;

        public MainCampaignLevels(CampaignLevel campaignLevel, SpaceLevel spaceLevel)
        {
            c = campaignLevel;
            level = spaceLevel;
            assets = StoryAssets.Load();
            cam = new CutsceneCamera(level.mainCamera);
        }

        Transform Player => level.Player.transform;
        ShipController Ship => level.Player;
        Wormhole Hole => level.Wormhole;
        int Step { get => c.Event; set { c.Event = value; stepMs = 0f; } }
        NpcShip S(int i) => i >= 0 && i < c.Ships.Count ? c.Ships[i] : null;
        bool Over(int line) => c.Radio != null && c.Radio.Over(line);
        bool Triggered(int line) => c.Radio != null && c.Radio.Triggered(line);

        static Vector3 ToUnity(Vector3 game) => new Vector3(game.x, game.y, -game.z) * M;
        static Vector3 Dir(Vector3 game) => new Vector3(game.x, game.y, -game.z).normalized;
        // OrbitScale (the station scale): an absolute station-anchored spot to Unity, mapped; ToUnity stays for offsets.
        static Vector3 At(Vector3 game) => OrbitScale.ToUnity(game);
        /// <summary>OrbitScale: a spot on the station's own hull (the Void mother ship's arm): it grows with the hull.</summary>
        static Vector3 OnStation(Vector3 game) => ToUnity(game * OrbitScale.Factor);
        /// <summary>OrbitScale: a spot 'offset' (game units, unmapped) off the player, as the original's coordinates a spawn or
        /// the wormhole takes (their own mapping brings it back to that spot beside the player).</summary>
        Vector3 NearPlayer(Vector3 offset) => OrbitScale.ToGame(Player.position + ToUnity(offset));
        Vector3 PlayerDirGame => new Vector3(Player.forward.x, Player.forward.y, -Player.forward.z);
        static int R(int n) => Random.Range(0, n);

        /// <summary>A freighter / battleship (Level::createShip kind 1, PlayerFixedObject), not moving by default.</summary>
        NpcShip Freighter(int race, int ship, Vector3 at, bool jitter, System.Action<SpawnSpec> setup = null) =>
            c.SpawnShip(race, ship, at, jitter, s => { s.freighter = true; s.stationary = true; s.group = NpcGroup.Special; setup?.Invoke(s); });

        /// <summary>Level::createShip's hull for kind 1 (the freighters' max HP / n).</summary>
        static int FreighterHull(int ship, int div) => Mathf.Max(1, NpcTables.Hull(1, ship) / div);

        // ---- building (Level::createCampaignMission) ------------------------------------------------------------

        public bool Build(int index)
        {
            built = index;
            switch (index)
            {
                case 14: Build14(); return true;
                case 16: Build16(); return true;
                case 21: Build21(); return true;
                case 24: Build24(); return true;
                case 25: case 29: BuildVoidOrbit(); return true;
                case 26: Build26(); return true;
                case 28: Build28(); return true;
                case 36: Build36(); return true;
                case 38: Build38(); return true;
                case 40: Build40(); return true;
                case 41: Build41(); return true;
                // Only in the Void: 42's 0xa0 mission (the call once out of it) runs a level at the station the ride ends at too,
                // which isn't this one (its arrival stays where the wormhole put it).
                case 42: if (!Session.InVoidOrbit) return false; Build42(); return true;
                default: return false;
            }
        }

        void Build14()
        {
            // Enemy route (40000, 5000, 30000); the player at (40000, 0, 120000) (facing the waypoint, assumed).
            var w = new Vector3(40000, 5000, 30000);
            var route = new Route(false);
            route.points.Add(w);
            var start = new Vector3(40000, 0, 120000);
            level.MovePlayer(At(start), Quaternion.LookRotation((At(w) - At(start)).normalized, Vector3.up));   // OrbitScale: mapped
            for (int i = 0; i < 3; i++) c.SpawnShip(Standing.Pirate, 0, w, true, s => s.route = route);   // pirates in a Betty
            for (int i = 0; i < 2; i++) c.SpawnShip(0, 5, w, true, s => s.route = route);                // Terran Inflicts
            Freighter(0, 14, w + new Vector3(7000, 0, 0), false);                                        // battleships
            Freighter(0, 14, w + new Vector3(-9000, 2000, 7000), false);
            c.WinObjective = null;   // Objective 0x1f: never, the script ends it
        }

        void Build16()
        {
            var w = new Vector3(0, 0, 170000);
            // [0]-[2] Terran freighters, always-friend, parked, max HP / 3 ([0] once more / 6: / 18), no loot.
            Freighter(0, 15, w, false, s => { s.alwaysFriend = true; s.noLoot = true; s.hitpoints = FreighterHull(15, 18); });
            Freighter(0, 15, w + new Vector3(3000, 2000, -3000), false, s => { s.alwaysFriend = true; s.noLoot = true; s.hitpoints = FreighterHull(15, 3); });
            Freighter(0, 15, w + new Vector3(-9000, -8000, -7000), false, s => { s.alwaysFriend = true; s.noLoot = true; s.hitpoints = FreighterHull(15, 3); });
            // [3]-[6] Void fighters, max HP x 10.
            for (int i = 0; i < 4; i++)
                c.SpawnShip(Standing.Void, 8, w + new Vector3(R(20000) - 10000, R(20000) - 10000, 50000), false, s => s.hitpoints = NpcTables.Hull(0, 8) * 10);
            // [7]-[9] Brent's Inflicts beside the player, always-friend, 600 hull.
            for (int i = 0; i < 3; i++)   // OrbitScale: the offsets from the player unmapped
                c.SpawnShip(0, 5, NearPlayer(new Vector3(R(4000) - 2000, R(3400) - 1700, 2000 + R(4000) - 2000)), false, s => { s.alwaysFriend = true; s.hitpoints = 600; });
            if (Hole != null) { Hole.SetPosition(w + new Vector3(0, 0, 40000)); Hole.ResetTimer(false); Hole.SetVisible(true); }
            PlayerExemptRace = Standing.Void;
            // Radar::draw: a fight at campaign 0x10 plays 136 Space_Combat_Void (Traffic.UpdateMusic), not the race's tracks.
            c.WinObjective = () => c.Radio != null && c.Radio.LastOver;   // Objective 0x16
        }

        void Build21()
        {
            var route = new Route(false);
            route.points.Add(new Vector3(40000, -40000, 120000));
            route.points.Add(new Vector3(-10000, 20000, 190000));
            c.SetPlayerRoute(route);
            var a = new Route(true);
            a.points.Add(new Vector3(40000, -40000, 120000));
            var b = new Route(true);
            b.points.Add(new Vector3(-10000, 20000, 190000));
            // [0] the Hijacker (Terran Ward, always-enemy) at the second waypoint, [1]-[3] Terran scouts on patrol; all asleep.
            c.SpawnShip(0, 17, b.points[0] + new Vector3(1000, 0, 2000), false, s => { s.alwaysEnemy = true; s.route = b; s.nameText = 1611; s.asleep = true; });
            for (int i = 0; i < 3; i++) c.SpawnShip(0, 5, a.points[0], true, s => { s.route = a; s.asleep = true; });
            c.WinObjective = () => c.Radio != null && c.Radio.LastOver;   // 0x16: the last line (the Hijacker disabled)
            c.FailObjective = () => c.ShipDestroyed(0);                          // 7 (1): the Hijacker destroyed
        }

        void Build24()
        {
            var route = new Route(false);
            route.points.Add(new Vector3(100000, 0, 0));
            route.points.Add(new Vector3(100000, 0, -30000));
            for (int i = 0; i < 3; i++) c.SpawnShip(Standing.Void, 8, route.points[0], true, s => s.route = route);
            for (int i = 0; i < 2; i++) Freighter(2, 15, route.points[0], true, s => { s.noLoot = true; s.hitpoints = FreighterHull(15, 3); });
            Hole?.SetVisible(false);
            PlayerExemptRace = Standing.Void;
            c.WinObjective = null;   // 0x1f: the wormhole ends it
        }

        /// <summary>Indices 25 / 29 in the alien orbit: three Void fighters at (+-(20000 + rand(80000))) per axis.</summary>
        void BuildVoidOrbit()
        {
            float Sign() => R(2) == 0 ? 1f : -1f;
            for (int i = 0; i < 3; i++)
                c.SpawnShip(Standing.Void, 8, new Vector3(Sign() * (20000 + R(80000)), Sign() * (20000 + R(80000)), Sign() * (20000 + R(80000))), false);
        }

        void Build26()
        {
            // The pursuers out of the wormhole behind the player (player - direction * k +- 700).
            for (int i = 0; i < 2; i++)   // OrbitScale: the offsets from the player unmapped
                c.SpawnShip(Standing.Void, 8, NearPlayer(-PlayerDirGame * 10000f + new Vector3(R(1400) - 700, R(1400) - 700, R(1400) - 700)), false);
            c.WinObjective = () => c.DeadRange(0, 2);   // Objective 7 (2)
        }

        void Build28()
        {
            var w = new Vector3(100000, -50000, -40000);
            if (Hole != null) { Hole.SetPosition(w); Hole.ResetTimer(false); Hole.SetVisible(true); }
            for (int i = 0; i < 5; i++) c.SpawnShip(Standing.Void, 8, w, true);
            for (int i = 0; i < 3; i++) Freighter(0, 15, w, true, s => { s.noLoot = true; s.hitpoints = FreighterHull(15, 4); });
            PlayerExemptRace = Standing.Void;
        }

        void Build36()
        {
            var route = new Route(false);
            route.points.Add(new Vector3(110000, -10000, -80000));
            route.points.Add(new Vector3(70000, 0, -100000));
            route.points.Add(new Vector3(-100000, 10000, -80000));
            route.points.Add(new Vector3(-130000, -50000, -150000));
            c.SetPlayerRoute(route);
            // [0] Errkt Uggut: Vossk H'Soc beside the player, speed 3, unkillable, on the player's route.
            c.SpawnShip(1, 9, NearPlayer(new Vector3(R(1400) - 700, R(1400) - 700, 1000)), false,   // OrbitScale: the offset unmapped
                        s => { s.speed = 3f; s.hitpoints = 9999999; s.route = route.Clone(); s.alwaysFriend = true; s.nameText = 1604; s.noLoot = true; });
            // [1]-[7] pirates asleep at random waypoints.
            for (int i = 0; i < 7; i++)
                c.SpawnShip(Standing.Pirate, NpcTables.RandomFighter(Standing.Pirate), route.points[R(route.points.Count)], true, s => s.asleep = true);
            c.WinObjective = () => c.DeadRange(1, 8) && c.NpcKills < c.PlayerKills;    // 0x14 (1, 8)
            c.FailObjective = () => c.DeadRange(1, 8) && c.NpcKills >= c.PlayerKills;  // 0x15 (1, 8)
        }

        void Build38()
        {
            var w = new Vector3(90000, 10000, 80000);
            for (int i = 0; i < 2; i++)
                Freighter(2, 15, w + new Vector3(R(20000) - 10000, R(20000) - 10000, R(20000) - 10000), false, s => s.alwaysFriend = true);
            for (int i = 0; i < 5; i++) c.SpawnShip(3, NpcTables.RandomFighter(3), w, true, s => s.alwaysEnemy = true);
            c.WinObjective = () => c.DeadRange(2, 7);    // 0x12 (2, 7)
            c.FailObjective = () => c.DeadRange(0, 2);   // 7 (2): both freighters
        }

        void Build40()
        {
            var e = new Vector3(-20000, -3000, 200000);
            friendRoute = new Route(false);
            friendRoute.points.Add(new Vector3(-20000, -3000, 35000));
            friendRoute.points.Add(e);
            if (Hole != null) { Hole.SetPosition(e); Hole.ResetTimer(false); Hole.SetVisible(true); }
            if (level.StreamOutArrival)
                level.MovePlayer(At(new Vector3(-105000, 0, 80000)), OrbitLayout.RotationToUnity(new Vector3(0f, Mathf.PI / 2f, 0f)));   // OrbitScale: mapped
            int hull = 5 * Session.Rank + 1800;
            // [0] Errkt's freighter (the Vossk freighter), parked far away, hidden and asleep until his call. Created as race 0
            // (createShip(0, 1, 0xd), 0x82270) and turned Vossk only when it appears (event 0): Level::connectPlayers builds the
            // enemy lists from the races at the start, so the Terran fighters never get it as an enemy (#26: as Vossk from the
            // start they hunted it, Terran vs Vossk, and its death failed the level).
            var f = Freighter(0, 13, new Vector3(-9999999, -9999999, -9999999), false,
                              s => { s.alwaysFriend = true; s.nameText = 1604; s.hitpoints = hull; s.inactive = true; s.noLoot = true; });
            f.SetVisible(false);
            // [1]-[4] Terran fighters on the friend route ([2] Jean Baffour), [5]-[8] Void at the wormhole, [9]-[12] in reserve.
            for (int i = 1; i <= 4; i++)
            {
                int k = i;
                c.SpawnShip(0, NpcTables.RandomFighter(0), friendRoute.points[0], true, s => { s.route = friendRoute; s.alwaysFriend = true; s.nameText = k == 2 ? 1605 : -1; });
            }
            for (int i = 0; i < 4; i++) c.SpawnShip(Standing.Void, 8, e, true, s => s.alwaysEnemy = true);
            for (int i = 0; i < 4; i++) c.SpawnShip(Standing.Void, 8, new Vector3(-500000, -500000, -500000), false, s => { s.alwaysEnemy = true; s.inactive = true; });
            c.FailObjective = () => c.ShipDestroyed(0);   // 7 (1): the freighter destroyed
        }

        void Build41()
        {
            level.MovePlayer(At(new Vector3(3000, 2000, -320000)), OrbitLayout.RotationToUnity(Vector3.zero));   // OrbitScale: mapped
            int max = 5 * Session.Rank + 1800;
            int hull = Session.LastFreighterHull > 0 ? Session.LastFreighterHull : (int)(0.7f * max);
            var f = c.SpawnShip(1, 13, new Vector3(0, 0, -300000), false,
                                s => { s.freighter = true; s.group = NpcGroup.Special; s.alwaysFriend = true; s.nameText = 1604; s.hitpoints = max; s.noLoot = true; });
            f.SetHull(hull, false);
            Vector3[] at =
            {
                new Vector3(0, 0, -260000), new Vector3(-10000, 10000, -240000), new Vector3(13000, 2000, -220000), new Vector3(-72000, -4000, -210000),
                new Vector3(60000, -40000, -190000), new Vector3(-18000, 30000, -160000), new Vector3(17000, 40000, -140000),
            };
            foreach (var p in at) c.SpawnShip(Standing.Void, 8, p, false, s => s.alwaysEnemy = true);
            c.WinObjective = () => won41;            // 0x19 (0): the script's flag on the freighter
            c.FailObjective = () => c.ShipDestroyed(0);   // 7 (1)
        }

        /// <summary>Modified (the mission select, a player's request): 42 on its own, as 41's level leaves it: Errkt's burning
        /// freighter on the mother ship's arm with ~5 % hull and the Void fighters; destroyed, radio 6 and 7 follow
        /// (CampaignLevel.Setup marks 0-5 heard), then Tick42 from its state 5 (the wormhole, the explosion, the ride out).
        /// The original only reaches 42 inside 41's level.</summary>
        void Build42()
        {
            // 8 km (160 000 units) from the mother ship, on 41's line to it, facing it (a player's request).
            var start = new Vector3(3000, 2000, -320000).normalized * 160000f;
            level.MovePlayer(At(start), Quaternion.LookRotation(Dir(-start), Vector3.up));   // OrbitScale: mapped (radial: the same facing)
            // The arrival's wormhole (10 000 units behind the player, PlaceArrivalWormhole) is held open at 42 in the Void
            // (Wormhole: the mission lock) and its pull dragged the player in, where nothing rides out before the script's
            // state 6 (a player's report): hidden until state 5 opens it at the mother ship.
            Hole?.SetVisible(false);
            // Errkt's freighter as 41 leaves it (Tick41 states 1-4): burning on its side on the mother ship's arm, stopped, ~5 %
            // hull for the player to finish (radio 6 when it dies).
            int max = 5 * Session.Rank + 1800;
            var f = c.SpawnShip(1, 13, new Vector3(2006, -31500, -86720), false,
                                s => { s.freighter = true; s.group = NpcGroup.Special; s.alwaysFriend = true; s.nameText = 1604; s.hitpoints = max; s.noLoot = true; });
            if (f != null)
            {
                // OrbitScale: on the grown mother ship's arm.
                f.transform.SetPositionAndRotation(OnStation(new Vector3(2006, -31500, -86720)), OrbitLayout.RotationToUnity(new Vector3(-0.4f, 0f, 1.8f)));
                f.SetMoving(false);
                f.SetEngineSound(false);
                f.SetExhaust(false);
                freighterFire ??= f.StoryBurn(WreckBurn.VosskCargo);   // remake co-op: on the crew's copies too
                freighterTrail ??= f.StoryBurn(WreckBurn.VosskFreighterSmoke);
                f.SetHull(max);
                f.SetHull(100, false);
                f.noFriendlyFire = true;
            }
            Vector3[] at =
            {
                new Vector3(0, 0, -260000), new Vector3(-10000, 10000, -240000), new Vector3(13000, 2000, -220000), new Vector3(-72000, -4000, -210000),
                new Vector3(60000, -40000, -190000), new Vector3(-18000, 30000, -160000), new Vector3(17000, 40000, -140000),
            };
            foreach (var p in at) c.SpawnShip(Standing.Void, 8, p, false, s => s.alwaysEnemy = true);
            Step = 5;
        }

        // ---- cutscene helpers (the "enter" / "leave" sequences, campaign_levels_a.md 1.5) ------------------------------

        /// <summary>'invulnerable' false at 14 / 16: those scripts never call Player::setVulnerable(false).</summary>
        void EnterCutscene(bool keepSpeed = true, bool invulnerable = true)
        {
            c.Cutscene = true;
            c.PlayerInvulnerable = invulnerable;
            playerSpeed = keepSpeed ? Ship.SpeedMetersPerSecond / (1000f * M) : 0f;
            Ship.externalControl = true;
            if (level.Weapons != null) level.Weapons.Blocked = true;
            level.Navigation?.SetAutopilot(null);
        }

        void LeaveCutscene()
        {
            c.Cutscene = false;
            c.PlayerInvulnerable = false;
            Ship.externalControl = false;
            if (level.Weapons != null) level.Weapons.Blocked = false;
            cam.Release();
            if (Camera.main != null && Camera.main.GetComponent<ChaseCamera>() is ChaseCamera ch) ch.constantRumble = 0f;
        }

        void SetPlayerVisible(bool on)
        {
            if (Ship.visualModel != null) Ship.visualModel.gameObject.SetActive(on);
        }

        /// <summary>"Hidden and removed": out of the level (kept in the slot list, like the original's dead entries).</summary>
        static void Remove(NpcShip s)
        {
            if (s == null) return;
            s.SetVisible(false);
            s.Deactivate();
            s.Place(new Vector3(-1e5f, -1e5f, -1e5f), Vector3.forward);
        }

        // ---- per frame (LevelScript::process) --------------------------------------------------------------------

        public void Tick(int index, float dtMs)
        {
            stepMs += dtMs;
            // Only while the level's own cutscene holds the ship: the mining approach and object docking set externalControl
            // too, and this push (at the speed from the last cutscene, a boost's if the player was boosting) flew the ship
            // through the asteroid it was landing on (step 29's Void crystals, a player's report).
            if (c.Cutscene && Ship.externalControl && !level.Health.Dead)
            {
                Player.position += Player.forward * playerSpeed * dtMs * M;
                Ship.ExternalSpeedMetersPerSecond = playerSpeed * 1000f * M;
            }
            if (loading) return;
            // The level's success advanced the index while its last cutscene step was still waiting for a line (16: msg 4
            // over and the win on the same frame): give the controls back; 25 -> 26 and 41 -> 42 keep their scripts.
            bool continues = (built == 25 && index == 26) || (built == 41 && index == 42);
            if (index != built && !continues && c.Cutscene) LeaveCutscene();
            switch (built)
            {
                case 14: if (index == 14) Tick14(dtMs); break;
                case 16: if (index == 16) Tick16(); break;
                case 21: if (index == 21) Tick21(); break;
                case 24: if (index == 24) Tick24(dtMs); break;
                // LevelScript::process: Carla's "it's closing!" (radio 1) -> PlayerWormHole::reset(true): the timer at 59 000, so
                // the hole shrinks a second later and, in the alien orbit, reopens elsewhere ("another one opening", #35).
                case 25: if (index == 26 && Step == 0 && Triggered(1)) { Hole?.ResetTimer(true); Hole?.SetVisible(true); Step = 1; } break;
                case 29: if (index == 29) Tick29(dtMs); break;
                case 40: if (index == 40) Tick40(dtMs); break;
                case 41: if (index == 41) Tick41(dtMs); else if (index == 42) Tick42(dtMs); break;
                case 42: if (index == 42) Tick42(dtMs); break;
            }
        }

        public void LateTick(float dtMs)
        {
            cam.LateTick(dtMs);
            if (explosion != null && cam.Camera != null)
                for (int i = 1; i < explosion.Length; i++)   // the _lookat meshes face the camera
                    if (explosion[i] != null) explosion[i].transform.rotation = Quaternion.LookRotation(cam.Camera.position - explosion[i].transform.position, Vector3.up);
        }

        // 14: the EMP arrest (levelscript_cutscenes.md M14).
        void Tick14(float dtMs)
        {
            switch (Step)
            {
                case 0:
                    if (Triggered(1))   // the first kill
                    {
                        S(0)?.Vanish();   // setHitpoints(0) + setDead: no explosion, no crate
                        // The EMP systems are put on the player's *reference* matrix (AEGeometry+0x84), a copy that
                        // PlayerEgo never refreshes: they sit where the ship was made, away from it, until state 2's
                        // updateReferenceMatrix each frame brings them onto the ship (#85: the original's chase view shows
                        // no lightning, the cutscene does). So the sparks start with the cutscene.
                        // Modified: the hit sound waits for them too (it played at the kill, long before the lightning).
                        Step = 1;
                    }
                    break;
                case 1:
                    if (Over(1))
                    {
                        // Level::flashScreen(3): its colour is black, which Level::update keeps at the system's own
                        // light colour (the larger wins), so no flash; only PlayerEgo::hitCamera, the chase camera's shake,
                        // which the look-at camera taking over at once doesn't show (#85: the remake faded to white here).
                        EnterCutscene(false, false);
                        playerSparks = new EmpSparks(Ship.visualModel != null ? Ship.visualModel : Player);
                        playerSparks.SetEmitting(true);
                        Sfx.PlayAt(assets?.empHit, Player.position);   // Modified: with the lightning
                        cam.LookAtUnity(Player.position + ToUnity(new Vector3(1000, 700, 1000)), Player);
                        foreach (var s in c.Ships) if (s != null && s.Race == Standing.Pirate) s.Vanish();
                        Step = 2;
                    }
                    break;
                case 2:
                    Player.Rotate(0f, dtMs / 10000f * Mathf.Rad2Deg, 0f, Space.Self);
                    cam.SetDolly(new Vector3(0f, 0f, 1f));
                    if (Over(3))
                    {
                        // Taken aboard: the ship gone, the cruiser leaves, the camera follows it.
                        SetPlayerVisible(false);
                        playerSparks?.Clear();
                        var cruiser = S(c.Ships.Count - 1);
                        if (cruiser != null)
                        {
                            cruiser.SetMoving(true);
                            cam.LookAtUnity(cruiser.transform.position + ToUnity(new Vector3(-10000, -200, 5000)), cruiser.transform);
                        }
                        Step = 3;
                    }
                    break;
                case 3:
                    if (Over(4)) Step = 4;
                    break;
                case 4:
                    if (stepMs >= 4000f)
                    {
                        // nextCampaignMission (-> 15), departStation(98 Alioth), the station module.
                        loading = true;
                        Story.Advance(level.Database);
                        Session.StationIndex = 98;
                        level.Dock();
                    }
                    break;
            }
        }

        // 16: the first Void contact (M16).
        void Tick16()
        {
            switch (Step)
            {
                case 0:
                    if (Triggered(0) && S(0) != null)
                    {
                        EnterCutscene(true, false);
                        var f = S(0).transform;
                        cam.LookAtUnity(f.position + ToUnity(new Vector3(6000, 4000, 47500)), f);
                        cam.SetDolly(new Vector3(-1f, 0f, -3f));
                        Step = 1;
                    }
                    break;
                case 1:
                    // Modified: the wormhole the Void came through closes as this cutscene ends (Keith's "interesting way
                    // to say hi"); it stayed open until they fled through it, and the player could fly into it meanwhile.
                    if (Over(1)) { LeaveCutscene(); Hole?.ResetTimer(true); Step = 2; }
                    break;
                case 2:
                    // Modified: no reset to a further 60 s here: the wormhole is closed now and reopens at step 3.
                    if (c.MissionMs >= 20000f) Step = 3;
                    break;
                case 3:
                    if (Triggered(2) && Hole != null)
                    {
                        // They flee: the wormhole opens, every Void fighter gets a route through it and drops its targets.
                        Hole.SetVisible(true);
                        Hole.Open();
                        // Modified: the player's ship stops for the cutscene (it flew on, and could pass through the
                        // wormhole while the camera looked away); LeaveCutscene hands its own speed back.
                        EnterCutscene(false, false);
                        cam.LookAtUnity(Hole.transform.position + ToUnity(new Vector3(-9000, -4000, -30000)), Hole.transform);
                        cam.SetDolly(new Vector3(0.5f, 0f, 0.2f));
                        // OrbitScale: the spots are offsets from the wormhole (unmapped); the route point in the original's
                        // coordinates (the route maps it back there).
                        var w = Hole.transform.position;
                        var flee = new Route(false);
                        flee.points.Add(OrbitScale.ToGame(w + ToUnity(new Vector3(0, 0, 30000))));
                        foreach (var s in c.Ships)
                        {
                            if (s == null || s.Race != Standing.Void || !s.Target.Alive) continue;
                            var off = new Vector3(R(4000) - 2000, R(4000) - 2000, -(13000 + R(4000)));
                            s.Place(w + ToUnity(off), Dir(-off));
                            s.SetOnlyEnemy(null);
                            s.SetRoute(flee);
                        }
                        Step = 4;
                    }
                    break;
                case 4:
                    if (Over(3))
                    {
                        foreach (var s in c.Ships) if (s != null && s.Race == Standing.Void) Remove(s);
                        Hole?.ResetTimer(true);   // reset(closing): shrinks away after a second
                        Step = 5;
                    }
                    break;
                case 5:
                    if (Over(4)) { LeaveCutscene(); Step = 6; }
                    break;
            }
        }

        // 21: the scouts turn hostile once one of them was hit or the player passed the first waypoint (line 2).
        void Tick21()
        {
            if (Step != 0) return;
            bool turned = Triggered(2);
            for (int i = 1; i <= 3; i++) if (S(i) != null && S(i).turnedEnemy) turned = true;
            if (!turned) return;
            for (int i = 1; i <= 3; i++) if (S(i) != null) S(i).alwaysEnemy = true;
            Step = 1;
        }

        // 24: the wormhole takes Keith (M24).
        void Tick24(float dtMs)
        {
            switch (Step)
            {
                case 0:
                    if (Triggered(3))
                    {
                        EnterCutscene();
                        var side = Player.right * 3000f + Player.up * 1500f - Player.forward * 6000f;
                        cam.LookAtUnity(Player.position + side * M, Player);
                        if (Hole != null)
                        {
                            // Ahead of the player, inside PlayerEgo::calcCollision's 40000 pull radius whatever the ship does
                            // meanwhile (the original's distance k is lost); the remake keeps it clear of the station by moving
                            // it above the ship at the same distance instead (adding 30000 upward left it 42000 away from a ship
                            // parked near the station: never pulled, and gone after a minute).
                            // OrbitScale: 20000 off the player unmapped; the station test in the original's coordinates.
                            var ahead = NearPlayer(PlayerDirGame * 20000f);
                            if (level.Station != null && ahead.magnitude < 30000f)
                                ahead = NearPlayer(new Vector3(Player.up.x, Player.up.y, -Player.up.z) * 20000f);
                            Hole.SetPosition(ahead);
                        }
                        foreach (var s in c.Ships) s?.SetOnlyEnemy(null);
                        Step = 1;
                    }
                    break;
                case 1:
                    if (Triggered(4) && Hole != null)
                    {
                        Hole.SetVisible(true);
                        Hole.ResetTimer(false);
                        Hole.Open();
                        Sfx.PlayAt(assets?.wormholeSound, cam.Camera != null ? cam.Camera.position : Player.position);
                        Step = 2;
                    }
                    break;
                case 2:
                    cam.Rumble = 0.5f;
                    Player.Rotate(0f, 0f, dtMs / 5000f * Mathf.Rad2Deg, Space.Self);   // the ride itself is SpaceLevel's
                    break;
            }
        }

        // 29: the probe (M29), then 180 s of survival.
        void Tick29(float dtMs)
        {
            switch (Step)
            {
                case 0:
                    if (Triggered(0))
                    {
                        EnterCutscene();
                        // The probe outruns the ship (3 u/ms against the base 2): the original's computer-controlled ship flies
                        // at 0xb8, whose boost runs out, but the remake holds the speed at the scene's start for the whole
                        // scene, so a boosting player (x3.5) kept up with or passed the probe instead of watching it rush
                        // ahead (#224). Carry at most the unboosted top speed.
                        playerSpeed = Mathf.Min(playerSpeed, Ship.Model.TopSpeed);
                        if (assets != null && assets.scannerProbe != null)
                        {
                            probe = Object.Instantiate(assets.scannerProbe, Player.position + Player.forward * 300f * M, Player.rotation);
                            GunRig.StripForFx(probe);
                        }
                        var at = Player.position + (Player.forward * 2000f + Player.right * 1500f + Player.up * 800f) * M;
                        cam.LookAtUnity(at, probe != null ? probe.transform : Player);
                        Sfx.PlayAt(assets?.probeLaunch, Player.position);
                        Step = 1;
                    }
                    break;
                case 1:
                    if (probe != null) probe.transform.position += probe.transform.forward * 3f * dtMs * M;
                    if (Over(2))
                    {
                        LeaveCutscene();
                        if (probe != null) Object.Destroy(probe);
                        probe = null;
                        c.ResetClock();
                        c.TimeLimitMs = 180000f;
                        c.WinObjective = () => c.MissionMs > 180000f;   // Objective 3 (180000): survival
                        Step = 2;
                    }
                    break;
            }
        }

        // 40: Errkt's freighter through the wormhole (M40).
        void Tick40(float dtMs)
        {
            var f = S(0);
            if (f == null) return;
            float z = OrbitScale.ToGame(f.transform.position).z;   // OrbitScale: the original's z (as the thresholds are)
            switch (Step)
            {
                case 0:
                    if (Triggered(3))
                    {
                        f.Place(At(friendRoute.points[0]), Dir(new Vector3(0, 0, 1)));   // OrbitScale: mapped
                        f.SetRace(1);
                        f.SetVisible(true);
                        f.Wake();
                        f.SetMoving(true);
                        // Remake: the player holds still meanwhile (the original keeps its speed): a player already at the
                        // wormhole flew into it during the scene (SpaceLevel.WormholeHeld keeps it from pulling).
                        EnterCutscene(keepSpeed: false);
                        cam.LookAtUnity(f.transform.position + ToUnity(new Vector3(-9000, 3000, -14000)), f.transform);
                        cam.SetDolly(new Vector3(0f, 0f, -2f));
                        Step = 1;
                    }
                    break;
                case 1:
                    if (Over(4)) { LeaveCutscene(); Step = 2; }
                    break;
                case 2:
                    if (z >= 90000f && Hole != null)
                    {
                        // The reserve Void fighters come out of the wormhole.
                        // OrbitScale: offsets from the wormhole, unmapped.
                        var w = Hole.transform.position;
                        for (int i = 9; i <= 12; i++)
                        {
                            var s = S(i);
                            if (s == null) continue;
                            var at = w + ToUnity(new Vector3(R(20000) - 10000, R(20000) - 10000, R(20000) - 10000));
                            s.Place(at, (Player.position - at).normalized);
                            s.Wake();
                        }
                        Step = 3;
                    }
                    break;
                case 3:
                    // OrbitScale: the hole's z in the original's coordinates, as z is.
                    if (Hole != null && z >= OrbitScale.ToGame(Hole.transform.position).z) { holeZ = OrbitScale.ToGame(Hole.transform.position).z; Step = 4; }
                    break;
                case 4:
                {
                    // LevelScript 0x28 event 4 (0x1676e0): moveForward((z - 200000) - dt) on top of PlayerFixedObject's
                    // own moveForward(dt): each original frame it advances by its distance past the wormhole, which doubles
                    // it, so the hole swallows the freighter in about half a second (here per real time, not per frame).
                    float past = Mathf.Max(1f, z - holeZ);
                    float extra = past * (Mathf.Pow(2f, dtMs / OriginalFrame.Ms) - 1f);
                    f.transform.position += f.transform.forward * (extra * M);
                    z = OrbitScale.ToGame(f.transform.position).z;
                    if (z > 500000f)
                    {
                        // Inactive, not dead: radio trigger 0x18 then gives Keith's 2048 (Errkt went through).
                        f.Place(At(new Vector3(0, 0, -200000)), Dir(new Vector3(0, 0, 1)));
                        f.Deactivate();
                        f.SetVisible(false);
                        Step = 5;
                    }
                    break;
                }
            }
        }

        float holeZ;

        // 41: Errkt's last flight (M41).
        void Tick41(float dtMs)
        {
            var f = S(0);
            if (f == null) return;
            switch (Step)
            {
                case 0:
                    if (Triggered(4))
                    {
                        EnterCutscene();
                        Vector3[] at = { new Vector3(-40000, 500, -30000), new Vector3(-41000, -200, -31000), new Vector3(-42000, 100, -32000) };
                        // LevelScript 0x29 (0x16c776): revive, put on the freighter (vtable +0x44 with its position), then
                        // moved BY the offset (vtable +0x20, the translate the drift uses below): the three come in from
                        // its side, inside the fighters' attack box. Placed at the offsets as absolute positions they were
                        // ~70 000 units off, never fired at it, and took on the player instead (#46).
                        for (int i = 1; i <= 3; i++)
                        {
                            var s = S(i);
                            if (s == null) continue;
                            var spot = f.transform.position + ToUnity(at[i - 1]);
                            if (!s.Target.Alive || s.Gone) s.Revive(spot);
                            s.Place(spot, (f.transform.position - spot).normalized);
                            s.Wake();
                            s.SetOnlyEnemy(f.Target);
                        }
                        // The camera (0x166618-0x16664e): setTarget(freighter), setPosition(its position), translate(-38000,
                        // 0, -30200): among the three Void ships (a couple of thousand units nearer Errkt), which fly
                        // past it at him and open fire. (The remake had guessed (-7000, 2500, -9000).)
                        cam.LookAtUnity(f.transform.position + ToUnity(new Vector3(-38000, 0, -30200)), f.transform);
                        Step = 1;
                    }
                    break;
                case 1:
                    if (Triggered(5))
                    {
                        // The engine hit: fire and smoke, unkillable, stopped, Errkt's music.
                        // Records 40 / 41 on enemy 0 (LevelScript 0x29 at msg 5): the burning freighter (#46: the fighters'
                        // damage smoke stood in, a small puff at its centre).
                        freighterFire ??= f.StoryBurn(WreckBurn.VosskCargo);   // remake co-op: on the crew's copies too
                        freighterTrail ??= f.StoryBurn(WreckBurn.VosskFreighterSmoke);
                        // setRotationAroundTarget(false), then (0x163cc8-0x163d02) the camera on the freighter again:
                        // setPosition(its position), translate(-3000, -2000, 12000): ahead of it and below, as it drifts past
                        // and sinks.
                        cam.LookAtUnity(f.transform.position + ToUnity(new Vector3(-3000, -2000, 12000)), f.transform);
                        f.SetHull(9999999);   // Player::setHitpoints only: the bar shows full meanwhile
                        f.SetMoving(false);
                        f.SetEngineSound(false);
                        // 0x9b Errkt_CutSeq_01 (FModSound::play 0x163d1a): the broken ship's sound effects, an sfx event over
                        // the orbit's music (not stopped). The original plays it without a position; remake: from the freighter,
                        // with the event's linear rolloff (1..40000 units) and volume 0.54325 (#46).
                        PlayFromShip(f.gameObject, assets?.errktCutscene, 0.54325f, 40000f);
                        Step = 2;
                    }
                    break;
                case 2:
                    // It drifts (0, -dt, 2dt) and rolls dt * 3e-5 for 15 s.
                    f.transform.position += ToUnity(new Vector3(0f, -1f, 2f)) * dtMs;
                    // AEGeometry::rotate(0, 0, dt * 3e-5) (disassembly 0x166df4): a roll only (game z = the hull's own axis;
                    // the mirror flips its sign).
                    f.transform.Rotate(0f, 0f, -dtMs * 3e-5f * Mathf.Rad2Deg, Space.Self);
                    if (stepMs >= 15000f) Step = 3;
                    break;
                case 3:
                    // LevelScript 0x29 step 3 (0x16c676): setPosition(2006, -31500, -86720), then the absolute
                    // setRotation(-0.4, 0, 1.8): on its side on the mother ship's arm (keeping the drift's heading with a
                    // level roll put it in nose first, like a dart); the wreck takes this pose when it dies.
                    // OrbitScale: on the grown mother ship's arm.
                    f.transform.SetPositionAndRotation(OnStation(new Vector3(2006, -31500, -86720)), OrbitLayout.RotationToUnity(new Vector3(-0.4f, 0f, 1.8f)));
                    f.SetExhaust(false);
                    // The camera at the freighter + (3000, 1000, 2000), world up (useTargetsUpVector(false)).
                    cam.LookAtUnity(f.transform.position + ToUnity(new Vector3(3000, 1000, 2000)), f.transform);
                    for (int i = 1; i < c.Ships.Count; i++) S(i)?.SetOnlyEnemy(level.Health.Target);
                    Step = 4;
                    break;
                case 4:
                    cam.SetDolly(new Vector3(1f, 1f, -2f));   // translate(dt, dt, -2 dt) per frame (0x16c578)
                    if (stepMs >= 15000f)
                    {
                        // Player::setHitpoints(100) keeps the maximum: the bar shows the ~5 % he has left (#46: the 9 999 999
                        // had become the maximum and SetHull(100) made 100 the maximum, so it read 100 %).
                        f.SetHull(5 * Session.Rank + 1800);
                        f.SetHull(100, false);   // the player has to finish him
                        f.noFriendlyFire = true;
                        won41 = true;
                        LeaveCutscene();
                        Step = 5;
                    }
                    break;
            }
        }

        // 42 on 41's level: the mother ship's end and the escape (M42).
        CycleSound mothership;
        /// <summary>Modified: the explosion camera's drift (game units per ms), straight away from what it looks at; that point
        /// and the camera's first distance to it (the shake grows with the distance).</summary>
        Vector3 explosionDolly, explosionLook;
        float explosionLookDistance = 1f;

        void Tick42(float dtMs)
        {
            mothership?.Update(dtMs);
            if (!objectivesRemoved) { objectivesRemoved = true; c.RemoveObjectives(); }   // MGame::OnTouchEnd, new index 0x2a
            var chase = Camera.main != null ? Camera.main.GetComponent<ChaseCamera>() : null;
            switch (Step)
            {
                case 5:
                    if (Over(7) && Hole != null)
                    {
                        if (mothership == null && assets != null)
                            mothership = CycleSound.Mothership(level.gameObject, assets.mothershipLoops, assets.mothershipAdds1, assets.mothershipAdds2);
                        mothership?.Play();   // 153 (its "time" parameter 0.5: state 6)
                        c.ResetClock();
                        Hole.SetPosition(new Vector3(25000, 20000, -55000));
                        Hole.SetVisible(true);
                        Hole.ResetTimer(false);
                        Hole.Open();
                        Step = 6;
                    }
                    break;
                case 6:
                    if (chase != null) chase.constantRumble = 0.5f;
                    if (level.Collision != null && level.Collision.InWormhole)
                    {
                        // Through the wormhole: the camera looks back at the mother ship as it explodes.
                        EnterCutscene(false);
                        SetPlayerVisible(false);
                        var station = level.Station != null ? level.Station.transform.position : Vector3.zero;
                        var look = station + Player.position.normalized * (5000f * M * OrbitScale.Factor);   // OrbitScale: off the grown hull's centre
                        cam.LookAtUnity(Player.position, null, look);
                        // Modified: the camera only backs away from the mother ship, straight along its line of sight (a
                        // player's comparison with the original): the dolly along game x carried it sideways round the
                        // point it looks at, so the station seemed to turn before the camera drew off.
                        var away = (Player.position - look).normalized;
                        // OrbitScale: backing away from the grown station and its grown blast at the same rate relative to them.
                        explosionDolly = new Vector3(away.x, away.y, -away.z) * (18f * OrbitScale.Factor);
                        explosionLook = look;
                        explosionLookDistance = Mathf.Max(1f, (Player.position - look).magnitude);
                        Hole?.FreeMissionLock();
                        // Remake (#46): it closes behind the player (reset(true): shrinking after 1 s); reset(false) opened
                        // it for another minute, still there as the mother ship blew up.
                        Hole?.ResetTimer(true);
                        if (Hole != null) Hole.closeForGood = true;   // Modified: no other one opens after it (Relocate)
                        Sfx.PlayAt(assets?.mothershipCutscene, Player.position);   // 154
                        SpawnExplosion(station);
                        c.SendFx(CampaignLevel.CoopFx.VoidStationExplosion, station);   // remake co-op: the crew sees it too
                        Step = 7;
                    }
                    break;
                case 7:
                    // Modified: the shake lasts as long as the explosion's animation (a player's request; it went on to the fade).
                    cam.Rumble = stepMs < explosionMs ? 1f : 0f;
                    // The jitter moves the point looked at (50 units): as the camera backs away it shrank to nothing on screen
                    // (a player's report); grown with the distance it shakes the same throughout.
                    if (cam.Camera != null)
                        cam.RumbleAmplitude = Mathf.RoundToInt(50f * Mathf.Max(1f, (cam.Camera.position - explosionLook).magnitude / explosionLookDistance));
                    cam.SetDolly(explosionDolly);
                    // The second and third explosion meshes (+0xb0 / +0xb4) face the camera's direction every frame.
                    if (explosion != null && cam.Camera != null)
                        for (int i = 1; i < explosion.Length && i <= 2; i++)
                            if (explosion[i] != null) explosion[i].transform.rotation = Quaternion.LookRotation(cam.Camera.forward, Vector3.up);
                    // Modified (a player's request): the mother ship, Errkt's freighter (or its wreck), any wreck left there and the
                    // asteroid field shrink into the blast with its white ball (explosion_void_station_add_lookat: 195x at 4.5 s,
                    // nothing at 6 s), and every ship still flying explodes as it starts; the original hides the station at 4 s.
                    if (stepMs >= ShrinkFromMs && shrinking == null) BeginShrink();
                    if (shrinking != null && shrinkLeft) UpdateShrink(Mathf.InverseLerp(ShrinkFromMs, ShrinkToMs, stepMs));
                    if (stepMs >= 15000f)
                    {
                        // this+0xa8 cleared: the explosion meshes stop animating (frozen) and the fade starts.
                        if (explosion != null)
                            foreach (var e in explosion)
                                if (e != null) foreach (var a in e.GetComponentsInChildren<PartAnimation>(true)) a.Pause();
                        c.Fade(false, Color.black, 4000f);
                        Step = 8;
                    }
                    break;
                case 8:
                    if (c.FadeDone || stepMs >= 10000f)
                    {
                        loading = true;
                        mothership?.Stop();
                        level.RideWormhole();   // hull / shield / armor kept, station Status+0x84, comingFromAlienWorld
                    }
                    break;
            }
        }

        /// <summary>Modified: when the blast's white ball shrinks (explosion_void_station_add_lookat part 0's keys).</summary>
        const float ShrinkFromMs = 4500f, ShrinkToMs = 6000f;
        /// <summary>Modified: what shrinks into the blast, with its pose at the start; the blast's centre; still shrinking.</summary>
        List<(Transform t, Vector3 position, Vector3 scale)> shrinking;
        Vector3 shrinkCentre;
        bool shrinkLeft;
        /// <summary>Modified: the explosion meshes' longest animation (ms): the camera shakes until it ends.</summary>
        float explosionMs = 15000f;

        void BeginShrink()
        {
            shrinking = new List<(Transform, Vector3, Vector3)>();
            shrinkLeft = true;
            shrinkCentre = level.Station != null ? level.Station.transform.position : Vector3.zero;
            // Into the white ball itself (explosion_void_station_add_lookat, its part off the mesh's origin): the station's
            // pivot drew them beside it (a player's report).
            if (explosion != null && explosion.Length > 1 && explosion[1] != null)
            {
                bool any = false;
                var b = new Bounds();
                foreach (var r in explosion[1].GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                if (any) shrinkCentre = b.center;
            }
            void Add(Transform t) { if (t != null && t.gameObject.activeInHierarchy) shrinking.Add((t, t.position, t.localScale)); }
            if (level.Station != null) Add(level.Station.transform);
            if (level.Asteroids != null) Add(level.Asteroids);
            if (c.Follower) return;   // remake co-op: the leader's ships are the leader's (their copies die with them)
            var errkt = S(0);
            if (errkt != null) { errkt.Deactivate(); Add(errkt.transform); }
            foreach (var npc in Object.FindObjectsByType<NpcShip>())
            {
                if (npc == null || npc == errkt || npc.Gone) continue;
                if (npc.Target != null && npc.Target.Alive) npc.Target.Damage(9999999f, true, Vector3.zero);
                else if (npc.IsFreighter || npc.IsFixed) { npc.Deactivate(); Add(npc.transform); }   // a wreck left there
            }
        }

        // ---- remake co-op: a follower plays the leader's blast -------------------------------------------------------

        float followMs = -1f;

        /// <summary>A co-op follower (CampaignLevel.OnLeaderFx): the leader's mother ship blew up at 'at' (Tick42's state 6):
        /// its sound, the explosion meshes and the shrink into the blast, here too. The camera is the leader's
        /// (CoopCameraMirror), the fade the leader's state, the ride out the leader's move.</summary>
        public void FollowBlast(Vector3 at)
        {
            if (followMs >= 0f) return;
            Sfx.PlayAt(assets?.mothershipCutscene, Player.position);   // 154
            SpawnExplosion(at);
            shrinking = null;
            followMs = 0f;
        }

        /// <summary>Tick42's state 7 for a follower's blast: the _lookat meshes face the camera, the station and the asteroids
        /// shrink into it, the meshes stop at 15 s.</summary>
        public void FollowTick(float dtMs)
        {
            if (followMs < 0f || followMs == float.MaxValue) return;
            followMs += dtMs;
            var camera = Camera.main;
            if (camera != null && explosion != null)
                for (int i = 1; i < explosion.Length && i <= 2; i++)
                    if (explosion[i] != null) explosion[i].transform.rotation = Quaternion.LookRotation(camera.transform.forward, Vector3.up);
            if (followMs >= ShrinkFromMs && shrinking == null) BeginShrink();
            if (shrinking != null && shrinkLeft) UpdateShrink(Mathf.InverseLerp(ShrinkFromMs, ShrinkToMs, followMs));
            if (followMs >= 15000f)
            {
                if (explosion != null)
                    foreach (var e in explosion)
                        if (e != null) foreach (var a in e.GetComponentsInChildren<PartAnimation>(true)) a.Pause();
                followMs = float.MaxValue;   // over (and never again in this level)
            }
        }

        /// <summary>'k' 0..1: each one drawn into the blast's centre and shrunk with it; gone at the end.</summary>
        void UpdateShrink(float k)
        {
            float f = 1f - Mathf.Clamp01(k);
            foreach (var (t, position, scale) in shrinking)
            {
                if (t == null) continue;
                if (f <= 0f) { t.gameObject.SetActive(false); continue; }
                t.position = shrinkCentre + (position - shrinkCentre) * f;
                t.localScale = scale * f;
            }
            if (f <= 0f) shrinkLeft = false;
        }

        /// <summary>Modified (a player's request): the blast's white ball (explosion_void_station_add_lookat) drawn over
        /// everything (GoF2/AdditiveOnTop: ZTest Always), even what stands between it and the camera; its look kept.</summary>
        static void DrawOnTop(GameObject root)
        {
            var shader = Resources.Load<Shader>("GoF2Emissive/AdditiveOnTop");
            if (shader == null) return;
            int tex = Shader.PropertyToID("_MainTex"), col = Shader.PropertyToID("_Color"), glow = Shader.PropertyToID("_Glow"),
                vc = Shader.PropertyToID("_UseVertexColor");
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    var top = new Material(shader) { name = m.name + " (on top)" };
                    if (m.HasProperty(tex))
                    {
                        top.SetTexture(tex, m.GetTexture(tex));
                        top.SetTextureScale(tex, m.GetTextureScale(tex));
                        top.SetTextureOffset(tex, m.GetTextureOffset(tex));
                    }
                    if (m.HasProperty(col)) top.SetColor(col, m.GetColor(col));
                    if (m.HasProperty(glow)) top.SetFloat(glow, m.GetFloat(glow));
                    if (m.HasProperty(vc)) top.SetFloat(vc, m.GetFloat(vc));
                    mats[i] = top;
                }
                r.sharedMaterials = mats;
            }
        }

        void SpawnExplosion(Vector3 at)
        {
            if (assets == null || assets.voidStationExplosion == null) return;
            explosionMs = 0f;
            explosion = new GameObject[assets.voidStationExplosion.Length];
            for (int i = 0; i < explosion.Length; i++)
            {
                var prefab = assets.voidStationExplosion[i];
                if (prefab == null) continue;
                explosion[i] = Object.Instantiate(prefab, at, Quaternion.identity);
                OrbitScale.Structure(explosion[i].transform);   // OrbitScale: the station's own blast, grown with it
                GunRig.StripForFx(explosion[i]);
                GunRig.EnableFades(explosion[i]);   // the parts' `extra` fade-out
                if (i == 1) DrawOnTop(explosion[i]);
                explosionMs = Mathf.Max(explosionMs, PartAnimation.PlayOnce(explosion[i]));
            }
            if (explosionMs <= 0f) explosionMs = 15000f;
        }
    }
}
