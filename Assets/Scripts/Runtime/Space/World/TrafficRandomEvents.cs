// TrafficRandomEvents.cs
// Traffic: remake: the orbit's random event as it runs (Data.RandomEvents, built by TrafficPlanRandomEvents;
// docs/notes/random-events.md). Found among the orbit's ships (SpawnSpec.randomEvent, untagged: a world event's are the
// server's), so a debug spawn and a multiplayer takeover start it the same way. Only the game running the orbit's NPCs
// runs it (another player's game has their copies, NetProxy).
//   call      6 s in (or at once for a debug spawn): its radio call, the HUD line, a HUD marker on its middle ("⚔ title"),
//             the star map's (RandomEvents.Seen); multiplayer: the server tells everyone (NetState.RandomEventSpottedRpc)
//   join      a pilot within RandomEvents.JoinM of the middle, or a hit on one of its ships: its hostiles turn on the
//             players (alwaysNeutral off, alwaysEnemy on); the ghost freighter's wreck hacked: its ambush comes
//   waves     the Void rift's next waves as each falls; the Deep Science team's Void every WaveSeconds while it holds
//   end       won: the hostiles (and the boss) gone, or held kind.holdSeconds; lost: every protected ship gone, or the
//             thief away. Won after joining: RandomEvents.Pay (x0.5..1 by the protected ships left), a crate of loot
//             rolls; multiplayer: the server pays every pilot who was within ShareM (NetState.RandomEventDoneRpc, +10 %
//             a pilot more, at most +50 %). Not joined: nobody's pay, the radio's thanks.

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using UnityEngine;

namespace GoF2Remake.World
{
    public partial class Traffic
    {
        RandomEvents.Kind rEvent;
        Vector3 rCentre;                 // Unity
        Vector3 rCentreGame;
        float rMs, rCheckMs, rJoinMs = -1f, rWaveMs;
        bool rCalled, rJoined, rOver, rTriggered;
        int rWavesLeft, rProtectTotal, rBossTotal;
        Navigation.Target rMarker;
        readonly HashSet<ulong> rPilots = new HashSet<ulong>();

        /// <summary>The random event's area for its ships' target picks (NpcShipTargeting: the nearest race-hostile ship
        /// within it, so they fight each other there, not the station's patrols).</summary>
        public bool RandomEventArea(out Vector3 centre, out float reach)
        {
            centre = rCentre;
            reach = RandomEvents.ShareM;
            return rEvent != null && !rOver;
        }

        static bool EventShip(NpcShip s) => s != null && s.Spec != null && s.Spec.randomEvent != 0 && s.Spec.eventTag == 0;
        /// <summary>One of the running event's ships (a debug spawn's next event may share the orbit with an earlier one's).</summary>
        bool Mine(NpcShip s) => EventShip(s) && rEvent != null && s.Spec.randomEvent == rEvent.id;
        static bool Up(NpcShip s) => s != null && !s.Gone && s.Target != null && s.Target.Alive;
        static bool Fights(NpcShip s) => s.Spec.eventSide == RandomEvents.Hostile || s.Spec.eventSide == RandomEvents.Boss;

        void UpdateRandomEvent(float dtMs)
        {
            if (MenuBackdrop || rOver || NetSession.Active && IsStoryOrbit) return;
            if (rEvent == null)
            {
                if ((rCheckMs -= dtMs) > 0f || waiting.Count > 0) return;   // (all its ships in first: its middle, its count)
                rCheckMs = 1000f;
                StartRandomEvent();
                return;
            }
            rMs += dtMs;
            if (!rCalled && rMs >= 6000f) CallRandomEvent();
            if ((rCheckMs -= dtMs) > 0f) return;
            rCheckMs = 500f;

            int hostiles = 0, protect = 0, bosses = 0;
            NpcShip trigger = null, protectedShip = null;
            foreach (var s in Ships)
            {
                if (!Mine(s)) continue;
                if (s.Spec.eventSide == RandomEvents.Trigger) trigger = s;
                if (!Up(s)) continue;
                if (Fights(s)) hostiles++;
                if (s.Spec.eventSide == RandomEvents.Boss) bosses++;
                if (s.Spec.eventSide == RandomEvents.Protect) { protect++; protectedShip = s; }
            }
            if (!rJoined && (PilotNear(RandomEvents.JoinM) || HitByPlayer())) JoinRandomEvent();
            NotePilots();
            // The ghost freighter: its wreck hacked (Traffic.OnHackWon cleared its docking): the ambush.
            if (rEvent.template == "ghost" && !rTriggered && trigger != null && trigger.DockingType == 0)
            {
                rTriggered = true;
                int race = Session.CompletedWorld || Session.CampaignMission > 0x64 ? Standing.Specter : Standing.Void;
                int n = 4 + Mathf.Min(Session.Rank, 20) / 4;
                for (int i = 0; i < n; i++)
                    EventSpawn(race, race == Standing.Specter ? 44 : NpcTables.RandomFighter(race),
                               trigger.Spec.position + new Vector3(Random.Range(-20000f, 20000f), Random.Range(-8000f, 8000f), Random.Range(-20000f, 20000f)));
                ConnectPlayers();
                JoinRandomEvent();
                return;
            }
            // The waves: the rift's next as each falls; the survey ship's Void while it holds.
            if (hostiles == 0 && rWavesLeft > 0)
            {
                rWavesLeft--;
                SpawnWave(5 + Mathf.Min(Session.Rank, 20) / 4);
                Warn(Localization.Extra("encounterWave", "More hostiles inbound"));
                return;
            }
            if (rEvent.template == "science" && rJoined && (rWaveMs += 500f) >= RandomEvents.WaveSeconds * 1000f) { rWaveMs = 0f; SpawnWave(2 + Mathf.Min(Session.Rank, 20) / 8); }

            float held = rJoined ? (rMs - rJoinMs) / 1000f : 0f;
            float saved = rProtectTotal > 0 ? 0.5f + 0.5f * protect / rProtectTotal : 1f;
            if (rProtectTotal > 0 && protect == 0) { EndRandomEvent(false, 0f); return; }
            if (rEvent.holdSeconds > 0f && rJoined && held >= rEvent.holdSeconds)
            {
                if (rEvent.escape)
                {
                    // The runners still flying jump away: all of them, lost; else paid for the share stopped.
                    if (bosses == 0) { EndRandomEvent(true, 1f); return; }
                    foreach (var s in Ships.ToArray()) if (Mine(s) && Up(s) && s.Spec.eventSide == RandomEvents.Boss) JumpAway(s);
                    EndRandomEvent(bosses < rBossTotal, rBossTotal > 0 ? (rBossTotal - bosses) / (float)rBossTotal : 0f);
                    return;
                }
                if (rEvent.template == "crippled" && protectedShip != null) JumpAway(protectedShip);
                EndRandomEvent(true, saved);
                return;
            }
            bool killToWin = rEvent.holdSeconds <= 0f || rEvent.escape;
            if (killToWin && hostiles == 0 && rWavesLeft == 0 && (rEvent.template != "ghost" || rTriggered)) EndRandomEvent(true, saved);
        }

        void StartRandomEvent()
        {
            var ships = Ships.FindAll(s => EventShip(s) && !s.Gone);
            if (ships.Count == 0) return;
            int id = ships[ships.Count - 1].Spec.randomEvent;   // (the newest: a debug spawn's)
            ships = ships.FindAll(x => x.Spec.randomEvent == id);
            rEvent = RandomEvents.Get(id);
            if (rEvent == null) { rOver = true; return; }
            var sum = Vector3.zero;
            var sumGame = Vector3.zero;
            foreach (var s in ships) { sum += s.transform.position; sumGame += s.Spec.position; }
            rCentre = sum / ships.Count;
            rCentreGame = sumGame / ships.Count;
            rProtectTotal = ships.FindAll(s => s.Spec.eventSide == RandomEvents.Protect).Count;
            rBossTotal = ships.FindAll(s => s.Spec.eventSide == RandomEvents.Boss).Count;
            rWavesLeft = rEvent.waves;
            rMs = 0f;
            Debug.Log($"Traffic: random event {rEvent.key} ({ships.Count} ships) at {rCentre}");
            // The salvage's loose crates, among the wrecks.
            if (rEvent.template == "salvage")
                for (int i = 0, n = Random.Range(4, 8); i < n; i++)
                {
                    var cargo = NpcTables.RollLoot(db, true);
                    if (cargo.Count > 0) Crate.Spawn(rCentre + Random.insideUnitSphere * 600f, cargo, Standing.Pirate, Crate.LookJunk).keep = true;
                }
        }

        /// <summary>The debug spawner's next event (DebugSpawner.SpawnRandomEvent): whatever ran here is forgotten, the new one
        /// found and called at once.</summary>
        public void RestartRandomEvent()
        {
            ResetRandomEvent();
            StartRandomEvent();
            if (rEvent != null) CallRandomEvent();
        }

        void ResetRandomEvent()
        {
            if (rMarker != null) Player?.GetComponent<Navigation>()?.Targets.Remove(rMarker);
            rEvent = null; rMarker = null;
            rOver = rCalled = rJoined = rTriggered = false;
            rJoinMs = -1f; rWaveMs = rCheckMs = 0f;
            rPilots.Clear();
        }

        void CallRandomEvent()
        {
            rCalled = true;
            string title = RandomEvents.Title(rEvent);
            int race = rEvent.callRace >= 0 ? rEvent.callRace : SystemRace;
            if (!storyOrbit) RaceRadio(RandomEvents.Text(rEvent, "Call", rEvent.call), race);
            Warn("⚔ " + title);
            var nav = Player != null ? Player.GetComponent<Navigation>() : null;
            if (nav != null)
            {
                rMarker = new Navigation.Target { kind = Navigation.Kind.Marker, fixedPosition = rCentre, name = "⚔ " + title };
                nav.Targets.Add(rMarker);
            }
            RandomEvents.Seen(StationIndex, systemIndex, rEvent.id);
            if (NetSession.Active) SpaceHooks.RandomEventSpotted?.Invoke(StationIndex, rEvent.id);
        }

        void JoinRandomEvent()
        {
            if (rJoined) return;
            rJoined = true;
            rJoinMs = rMs;
            if (!rCalled) CallRandomEvent();
            foreach (var s in Ships)
            {
                if (!Mine(s) || !Fights(s)) continue;
                s.alwaysNeutral = false;
                s.alwaysEnemy = true;
                if (s.Asleep) s.Wake();
            }
            Warn(RandomEvents.Text(rEvent, "Joined", rEvent.joined));
        }

        /// <summary>A pilot (this one, or in multiplayer another one here) within 'metres' of the event's middle.</summary>
        bool PilotNear(float metres)
        {
            float r2 = metres * metres;
            if (Player != null && Player.Alive && (Player.transform.position - rCentre).sqrMagnitude < r2) return true;
            var remote = NpcShip.RemotePlayers;
            if (remote != null)
                foreach (var t in remote)
                    if (t != null && t.Alive && (t.transform.position - rCentre).sqrMagnitude < r2) return true;
            return false;
        }

        /// <summary>Any of its ships hit by a player (this one's or another's shot: Target.lastPlayerWeapon).</summary>
        bool HitByPlayer()
        {
            foreach (var s in Ships) if (Mine(s) && s.Target != null && s.Target.lastPlayerWeapon >= 0) return true;
            return false;
        }

        /// <summary>While it runs, joined: the pilots within ShareM of it (this game's own as 0 in single player).</summary>
        void NotePilots()
        {
            if (!rJoined) return;
            float r2 = RandomEvents.ShareM * RandomEvents.ShareM;
            if (Player != null && Player.Alive && (Player.transform.position - rCentre).sqrMagnitude < r2) rPilots.Add(NetSession.LocalId);
            var remote = NpcShip.RemotePlayers;
            if (remote == null) return;
            foreach (var t in remote)
            {
                if (t == null || !t.Alive || (t.transform.position - rCentre).sqrMagnitude >= r2) continue;
                if (t.GetComponent<IOrbitPeer>() is IOrbitPeer peer) rPilots.Add(peer.OwnerClientId);
            }
        }

        NpcShip EventSpawn(int race, int ship, Vector3 gameAt) =>
            SpawnShip(new SpawnSpec
            {
                group = NpcGroup.Special, race = race, ship = ship, position = gameAt, randomEvent = rEvent.id, eventSide = RandomEvents.Hostile,
                alwaysNeutral = !rJoined, alwaysEnemy = rJoined,
            });

        /// <summary>Void fighters from beyond the event (the rift's middle, the survey ship's far side).</summary>
        void SpawnWave(int n)
        {
            var from = rCentreGame + (rEvent.template == "science" ? new Vector3(0f, 0f, 30000f) : Vector3.zero);
            for (int i = 0; i < n; i++)
                EventSpawn(Standing.Void, NpcTables.RandomFighter(Standing.Void),
                           from + new Vector3(Random.Range(-10000f, 10000f), Random.Range(-5000f, 5000f), Random.Range(-10000f, 10000f)));
            ConnectPlayers();
        }

        /// <summary>A ship jumps away (the crippled capital ship saved, the thief escaped): the Khador Drive's flash ahead of
        /// it, its sound, and it is gone with its parts (CapitalRetreat's jump, at once).</summary>
        void JumpAway(NpcShip ship)
        {
            var assets = GoF2Remake.UI.StarMapAssets.Load();
            var t = ship.transform;
            var at = t.position + t.forward * 150f;
            var fx = SystemJump.SpawnKhadorFx(assets, at, Quaternion.LookRotation(t.forward, t.up), out float fxMs);
            if (fx != null) Destroy(fx, fxMs / 1000f + 0.5f);
            if (assets != null) Sfx.PlayAt(assets.khadorDrive, at);
            ship.Target.killedByNpc = true;   // nobody's kill: no crate, no standing
            ship.GetComponent<CapitalSubsystems>()?.LeaveWithHost();
            ship.Vanish();
        }

        /// <summary>'share': of the pay (the protected ships left, the runners stopped).</summary>
        void EndRandomEvent(bool won, float share)
        {
            rOver = true;
            if (rMarker != null) Player?.GetComponent<Navigation>()?.Targets.Remove(rMarker);
            RandomEvents.Done(StationIndex);
            string text = won ? RandomEvents.Text(rEvent, "Won", rEvent.won) : RandomEvents.Text(rEvent, "Lost", rEvent.lost);
            Debug.Log($"Traffic: random event {rEvent.key} {(won ? "won" : "lost")} (joined {rJoined}, {rPilots.Count} pilots)");
            if (!won) { if (!string.IsNullOrEmpty(text)) Warn(text); return; }
            // The rest of its hostiles (a wave's stragglers, the brawl's pirates) are no longer anyone's business.
            foreach (var s in Ships) if (Mine(s) && Fights(s) && Up(s)) { s.alwaysEnemy = false; s.alwaysNeutral = false; }
            if (!rJoined) { RaceRadio(Localization.Extra("re_overUnjoined", "It's over out there. No thanks to anyone passing by."), SystemRace); return; }
            int pay = Mathf.Max(0, (int)(RandomEvents.Pay(rEvent, Session.Rank) * share) / 50 * 50);
            var cargo = new List<ItemStack>();
            int rolls = Random.Range(3, 7);
            for (int k = 0; k < rolls; k++)
                foreach (var s in NpcTables.RollLoot(db, true))
                {
                    var have = cargo.Find(x => x.item == s.item);
                    if (have != null) have.amount += s.amount; else cargo.Add(new ItemStack(s.item, s.amount));
                }
            if (rEvent.template == "science" || rEvent.template == "rift") cargo.Add(new ItemStack(164, Random.Range(3, 9)));   // Void Crystals
            if (rEvent.template == "claim") cargo.Add(new ItemStack(Random.Range(154, 165), Random.Range(8, 21)));   // the miners' ore (154-164)
            if (cargo.Count > 0) Crate.Spawn(rCentre, cargo, SystemRace, Crate.LookJunk);
            Warn(text);
            if (NetSession.Active && SpaceHooks.RandomEventDone != null)
            {
                // Multiplayer: the server pays everyone who was in it (this game's own pilot too).
                if (rPilots.Count == 0) return;
                SpaceHooks.RandomEventDone(StationIndex, rEvent.id, pay, new List<ulong>(rPilots).ToArray());
                return;
            }
            Career.Note(Deed.Bounty);
            PayBounty(pay);
        }
    }
}
