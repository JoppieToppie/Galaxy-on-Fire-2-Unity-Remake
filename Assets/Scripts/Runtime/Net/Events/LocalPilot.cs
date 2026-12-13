// LocalPilot.cs
// The single player's pilot for the event system (EventHost.Pilots without a session): id 0, the pilot name
// (the story's hero, speaker 0: Keith T. Maxwell), read from the scene the game is in: in space (SpaceLevel, its ship
// and health) or docked (StationLevel, not while taking off), the current station.

using GoF2Remake.Data;
using UnityEngine;
using GoF2Remake.Multiplayer;

namespace GoF2Remake.Events
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class LocalPilot : IPilot
    {
        public static readonly LocalPilot Instance = new LocalPilot();

        World.SpaceLevel space;
        World.StationLevel station;
        int foundFrame = -1;

        void Find()
        {
            if (foundFrame == Time.frameCount) return;
            foundFrame = Time.frameCount;
            if (space == null) space = Object.FindAnyObjectByType<World.SpaceLevel>();
            if (station == null) station = Object.FindAnyObjectByType<World.StationLevel>();
        }

        /// <summary>Incidental encounters wait until this pilot can safely receive their opening dialogue.</summary>
        internal bool ReadyForEncounter
        {
            get
            {
                Find();
                if (Flight.Navigation.InputHalted) return false;
                if (space == null) return station != null && !station.PlayerDeparting;
                if (space.Player == null || !space.LaunchCameraOver || space.Cutscene || space.WarpHolds
                    || (space.Navigation != null && space.Navigation.Jumping)
                    || (space.Docking != null && space.Docking.Busy)
                    || (space.Mining != null && space.Mining.State != Flight.Mining.Phase.Idle)) return false;
                if (space.Traffic == null) return false;
                // HostileCount is a scanner/UI counter. Safety also matters without a scanner and before its next tick.
                foreach (var ship in space.Traffic.Ships)
                    if (ship != null && !ship.Gone && !ship.Inactive && !ship.Asleep
                        && ship.Current != World.NpcShip.State.Dying && ship.Current != World.NpcShip.State.Dead
                        && ship.Target != null && ship.Target.Alive && ship.Target.hostileToPlayer) return false;
                return true;
            }
        }

        public ulong OwnerClientId => 0;

        /// <summary>The story's hero (speaker 0, Keith T. Maxwell): single player's %player%.</summary>
        public string DisplayName
        {
            get
            {
                // A selected role-playing identity may use the configured pilot name;
                // an ordinary campaign keeps its original hero.
                if (PlayerIdentity.IsComplete(Session.PlayerIdentityRace, Session.PlayerIdentityPortrait))
                {
                    string pilot = NetGame.Clean(NetGame.PlayerName);
                    if (!string.IsNullOrEmpty(pilot)) return pilot;
                }
                string n = StoryTable.SpeakerName(0);
                return string.IsNullOrEmpty(n) ? "Keith" : n;
            }
        }

        public bool InSpace { get { Find(); return space != null && space.Player != null; } }

        public bool InHangar { get { Find(); return station != null && !station.PlayerDeparting; } }

        /// <summary>The hull left, 0..1 like NetPlayer's (0 = destroyed).</summary>
        public float Hull
        {
            get
            {
                Find();
                if (space == null || space.Health == null) return 1f;
                if (space.Health.Dead) return 0f;
                var t = space.Health.Target;
                return t != null && t.maxHp > 0 ? Mathf.Clamp01((float)space.Health.Hp.hull / t.maxHp) : 1f;
            }
        }

        public int Station => Session.StationIndex;

        public int CargoSpoofChance => CargoSpoof.ChanceOf(NetGame.Db, Session.Equipment);

        public Vector3 Position { get { Find(); return space != null && space.Player != null ? space.Player.transform.position : Vector3.zero; } }

        public NetPlayer.Place Where => InSpace ? NetPlayer.Place.Space : InHangar ? NetPlayer.Place.Hangar
                                      : station != null ? NetPlayer.Place.Departing : NetPlayer.Place.None;

        public Quaternion Rotation { get { Find(); return space != null && space.Player != null ? space.Player.transform.rotation : Quaternion.identity; } }

        public int ShipIndex => Session.ShipIndex;
        public bool IsOwner => true;
        public bool IsSpawned => true;
        public bool IsAdmin => true;   // the single player runs every command
        public int SquadId => 0;
    }
}
