// NetPlayerState.cs
// NetPlayer: The synced state the others read (place, orbit runner, missions, mining) and the server's roles, squads, factions, pilot card and name (part of the partial NetPlayer; its fields are in NetPlayer.cs).

using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.UI;
using GoF2Remake.Visuals;
using GoF2Remake.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using GoF2Remake.Events;

namespace GoF2Remake.Multiplayer
{
    public partial class NetPlayer
    {
        public int Station => NetKaamoInstances.Validate(this, station.Value, Where == Place.Space);

        public int PhysicalStation => NetKaamoInstances.Physical(Station);
        /// <summary>The ship's pose in its orbit (Unity space; the owner's ship; elsewhere the pose stream's last, NetPoses),
        /// for NetTeleport, the events, the commands.</summary>
        public Vector3 Position => posePosition;
        public Quaternion Rotation => poseRotation;
        public Place Where => (Place)place.Value;
        int observedOrbit = -1, departedOrbit = -1;
        float departedAt;

        internal void ObservePirateOrbit()
        {
            int now = InSpace ? Station : -1;
            if (now == observedOrbit) return;
            if (observedOrbit >= 0)
            {
                departedOrbit = observedOrbit;
                departedAt = Time.unscaledTime;
            }
            observedOrbit = now;
        }

        internal bool PirateKillIn(int orbit)
        {
            ObservePirateOrbit();
            return observedOrbit == orbit || (departedOrbit == orbit && Time.unscaledTime - departedAt <= 2f);
        }

        public bool InSpace => Where == Place.Space && Station != NetKaamoInstances.Invalid;
        /// <summary>Docked (taking off included).</summary>
        public bool InHangar => Where == Place.Hangar || Where == Place.Departing;
        /// <summary>This player's game says it runs its orbit's traffic (it built it, or was handed it): the server's pick
        /// among the claims is RunsOrbit.</summary>
        public bool OrbitAuthority => authority.Value;
        /// <summary>The orbit the server made this player run (NetState.UpdateOrbitRunners).</summary>
        public int RunsOrbit => runsOrbit.Value;
        /// <summary>Whether the server selected this player as an orbit runner (separate from the orbit id: Void is -1).</summary>
        public bool RunsOrbitActive => runsOrbitActive.Value;
        public int ShipIndex => ship.Value;
        public int SquadId => squad.Value;

        /// <summary>This player's standing axes and signature (their Session): Standing.IsEnemyWith / IsFriendWith.</summary>
        static bool HostileToFriendlyRace(NetPlayer other)
        {
            var local = Local;
            if (local == null || other == null) return false;
            bool Enemy(int race) => Standing.IsFriendWith(race, local.Standing0, local.Standing1, -1, local.ModRaceStandings) &&
                Standing.IsEnemyWith(race, other.Standing0, other.Standing1, -1, other.ModRaceStandings);
            for (int race = 0; race < 4; race++) if (Enemy(race)) return true;
            foreach (var race in Modding.ModRaces.All) if (Enemy(race.race)) return true;
            return false;
        }
        /// <summary>This player's standing axes and signature (their Session): Standing.IsEnemyWith / IsFriendWith.</summary>
        public int Standing0 => standing0.Value;
        public int Standing1 => standing1.Value;
        public int Signature => Standing.Independent && IsPirate ? -1 : signature.Value;

        /// <summary>This player's standings toward mods'races (mod race key -> value): Standing.IsEnemyWith.</summary>
        readonly Dictionary<string, int> lockedRaceStandings = new Dictionary<string, int>(System.StringComparer.Ordinal);
        /// <summary>This player's standings toward mods'races (mod race key -> value): Standing.IsEnemyWith.</summary>
        public IReadOnlyDictionary<string, int> ModRaceStandings
        {
            get
            {
                if (!Standing.Independent || !IsPirate)
                    return IsOwner ? Session.ModRaceStanding : Standing.Independent && serverRaceStandings.Count != 0 ? serverRaceStandings : modRaceStandings;
                lockedRaceStandings.Clear();
                lockedRaceStandings[Standing.PiracyHistoryKey] = 1;
                foreach (int race in Standing.ReputationRaces()) lockedRaceStandings[Standing.ReputationKey(race)] = -100;
                return lockedRaceStandings;
            }
        }
        public float CloakPercent => look.cloak;

        internal bool ScanVisible => visible.Value && Hull > 0f && CloakPercent < 25f && HasCurrentWreckClaimPose;
        /// <summary>The squad mission (FreelanceMission.netId) this player's level runs here, 0 = none.</summary>
        public long MissionRun => missionRun.Value;
        /// <summary>The squad mission (netId) this player holds, 0 = none (the reward split, NetMissions).</summary>
        public long MissionHeld => missionHeld.Value;
        /// <summary>What this player carries for the mission (NetMissions.PackCargo), handed over if they disconnect.</summary>
        public int MissionCargo => missionCargo.Value;
        /// <summary>Remake: the mounted cargo spoofer's chance. The server derives it from the saved loadout.</summary>
        public int CargoSpoofChance => NetGame.IsServer && NetProfiles.Enabled
            ? CargoSpoof.ChanceOf(NetGame.Db, NetProfiles.CargoScanProfile(OwnerClientId)?.equipment)
            : spoofChance.Value;
        internal long PublicCargoScan => shownCargo.Value;
        static System.Collections.Generic.IReadOnlyList<ItemStack> ShownList(long packed)
        {
            var s = CargoSpoof.Unpack(packed);
            return s != null ? new[] { s } : null;
        }
        public string MissionRoute => missionRoute.Value.ToString();
        public float MissionClock => missionClock.Value;
        public int MissionScore => missionScore.Value;
        /// <summary>This player's level runs the Kaamo siege in its orbit (KaamoSiege's one-per-orbit rule).</summary>
        public bool SiegeRun => siegeRun.Value;
        /// <summary>Docked at an object in space (ObjectDocking.PlayerDocked): NPC hits x0.75, like the local player's.</summary>
        public bool DockedAtObject => atObject.Value;
        /// <summary>The turret item on the ship (-1 = none): shown on its model in space and in the hangar (NetHangar).</summary>
        public int TurretItem
        {
            get
            {
                foreach (int item in TurretItems) if (item >= 0) return item;
                return -1;
            }
        }
        /// <summary>Every turret item on the ship, in mount order (remake: a custom ship can carry two).</summary>
        public int[] TurretItems => UnpackTurrets(turretItem.Value);
        // ---- Roles, squads, factions and the pilot card ----------------------------------------------------------
        /// <summary>Docked and running the hangar's NPC ships for everyone docked there (NetHangar).</summary>
        public bool HangarRun => hangarRun.Value;
        /// <summary>Docked by flying in from the orbit (not a session start, a respawn, a load): the others see it land.</summary>
        public bool ArrivedFlying => arrivedFlying.Value;
        /// <summary>The asteroid this player is drilling (its index in the orbit's seeded field), -1 = none: the ore is split
        /// between everyone drilling the same one (Mining).</summary>
        public int MiningAsteroid => miningAsteroid.Value;
        /// <summary>The asteroid this player's ship is landing on, sits on or drills (-1 = none): its spin stops for everyone
        /// (NetOrbit), like it does for the miner (Mining).</summary>
        public int LandedAsteroid => landedAsteroid.Value;
        public float Hull => WireQuant.Fraction(look.hull);
        /// <summary>Shield / armor fractions, -1 = the ship has none.</summary>
        public float Shield => WireQuant.Fraction(look.shield);
        public float Armor => WireQuant.Fraction(look.armor);
        /// <summary>Made an admin for the session by the host or the server console (the host's own player is one anyway,
        /// NetCommands.IsAdmin).</summary>
        public bool IsAdmin => admin.Value;
        /// <summary>Server: admin rights on / off.</summary>
        public void SetAdmin(bool on) { if (IsServer && admin.Value != on) admin.Value = on; }
        /// <summary>The profile's server role on a dedicated server with profiles (NetModeration: 0 player, 1 op, 2 admin,
        /// 3 master); admins and masters get the admin commands too (NetCommands.IsAdmin).</summary>
        public int StaffRole => staffRole.Value;
        /// <summary>Server: NetModeration's role for this player.</summary>
        public void SetStaffRole(int role) { if (IsServer && staffRole.Value != role) staffRole.Value = (byte)Mathf.Clamp(role, 0, 3); }
        /// <summary>Host: into squad 'id' (0 = none).</summary>
        public void SetSquad(int id) { if (IsServer && squad.Value != id) squad.Value = id; }
        /// <summary>Server: this player runs 'orbit'; active distinguishes the Void's -1 id from no assigned orbit.</summary>
        public void SetRunsOrbit(int orbit, bool active)
        {
            if (!IsServer) return;
            if (runsOrbit.Value != orbit) runsOrbit.Value = orbit;
            if (runsOrbitActive.Value != active) runsOrbitActive.Value = active;
        }
        /// <summary>Another device of this player's profile controls it: this one stays docked (NetProfiles).</summary>
        public bool Observer => observer.Value;
        /// <summary>Server: NetProfiles' role for this device.</summary>
        public void SetObserver(bool on) { if (IsServer && observer.Value != on) observer.Value = on; }

        /// <summary>The player's faction tag (NetFactions), "" = no faction.</summary>
        readonly NetworkVariable<bool> piratePilot = new NetworkVariable<bool>();

        readonly NetworkVariable<bool> wantedPilot = new NetworkVariable<bool>();


        public bool IsPirate => piratePilot.Value;

        public bool IsWanted => wantedPilot.Value;


        internal void SetPiracyFlags(bool pirate, bool wanted)
        {
            if (!IsServer) return;
            if (piratePilot.Value != pirate) piratePilot.Value = pirate;
            if (wantedPilot.Value != wanted) wantedPilot.Value = wanted;
        }
        /// <summary>The player's faction tag (NetFactions), "" = no faction.</summary>
        public string FactionTag => factionTag.Value.ToString();

        /// <summary>Profile identity visible only to this player and the server, for owner-bound station infrastructure.</summary>
        public string ProfileAccount => profileAccount.Value.ToString();

        /// <summary>Server-replicated faction identity used to enforce faction-owned infrastructure access.</summary>
        public string FactionId => factionId.Value.ToString();
        /// <summary>Server: NetFactions' tag for this player.</summary>
        public void SetFactionTag(string tag)
        {
            if (!IsServer) return;
            if (factionTag.Value.ToString() != (tag ?? "")) factionTag.Value = tag ?? "";
            string account = NetProfiles.AccountOf(OwnerClientId);
            string id = NetFactions.Of(account)?.id ?? "";
            if (factionId.Value.ToString() != id) factionId.Value = id;
        }
        /// <summary>This pilot calls their squad for help (NetDistress).</summary>
        public bool Distress => distress.Value;
        /// <summary>The pilot's card (Data.Career.CardText; PilotCard.Parse reads it), "" before it arrived.</summary>
        public string Card => card.Value.ToString();
        /// <summary>The career rank on the card (the first field), 0 before it arrived.</summary>
        public int CareerRank
        {
            get
            {
                string c = Card;
                int bar = c.IndexOf('|');
                return bar > 0 && int.TryParse(c.Substring(0, bar), out int r) ? r : 0;
            }
        }
        /// <summary>The pilot wants wingmen: anyone may join their squad from anywhere.</summary>
        public bool LookingForWing => lookingForWing.Value;
        public void SetCard(string text)
        {
            if (!IsOwner || text == null) return;
            while (System.Text.Encoding.UTF8.GetByteCount(text) > 480) text = text.Substring(0, text.Length - 8);
            if (card.Value.ToString() != text) card.Value = text;
        }
        public void SetLookingForWing(bool on) { if (IsOwner && lookingForWing.Value != on) lookingForWing.Value = on; }
        /// <summary>The pilot leads the squad's travel: the squadmates follow them (NetLead).</summary>
        public bool Leading => leading.Value;
        public void SetLeading(bool on) { if (IsOwner && leading.Value != on) leading.Value = on; }
        /// <summary>Where this pilot paid the toll for the current visit (-1 = none): a held station's defence spares them.</summary>
        public int TollStation => tollStation.Value;
        /// <summary>The faction's home station (NetFactions; a destroyed member respawns there), -1 = none.</summary>
        public int FactionHome => factionHome.Value;
        /// <summary>Server: NetFactions' home for this player.</summary>
        public void SetFactionHome(int station) { if (IsServer && factionHome.Value != station) factionHome.Value = station; }
        /// <summary>The name with the faction's tag before it ("[TAG] Name"): the lock plate and the chat.</summary>
        public string TaggedName => (IsPirate ? "[Pirate] " : IsWanted ? "[Wanted] " : "") +
            (FactionTag.Length > 0 ? $"[{FactionTag}] {DisplayName}" : DisplayName);
        public string DisplayName
        {
            get
            {
                string n = NetGame.Clean(pilot.Value.ToString());
                return n.Length > 0 ? n : string.Format(Localization.Extra("mpPlayerName", "Player {0}"),
                    OwnerClientId + (NetState.Instance != null && NetState.Instance.Dedicated ? 0ul : 1ul));   // a server's players start at 1
            }
        }
        /// <summary>A remote player in the local player's orbit: their ship is shown here.</summary>
        public bool SharesOrbit => !IsOwner && Local != null && Local.InSpace && InSpace && Station == Local.Station;
    }
}
