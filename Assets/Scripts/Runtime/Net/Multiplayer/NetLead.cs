// NetLead.cs
// Remake-only (the user's request 2026-11-29: "a way to travel together, 1 leads and the rest follows, for all ways of
// travel"; docs/notes/multiplayer-progression.md "Travelling together"): a squad's travel leader. One pilot turns Lead on
// (the Pilots tab, the squad's row, "/lead"); every squadmate's game then follows them without asking (NetFollow: each
// orbit they turn up in, by a planet jump, a jumpgate, the Khador Drive, a wormhole, a launch from another station, the
// fastest way the ship has, arriving beside them), and here what NetFollow leaves alone:
// - the leader docks in this orbit: the follower's autopilot takes it to the station and docks it too;
// - the leader launches (or turns up elsewhere) while the follower is docked: the follower launches after a 5 s count.
// Stop following (any of NetFollow's ways, or a destination of one's own) leaves the formation until the leader changes
// or leads again; Lead off, the leader leaving the squad or the game ends it for everyone. Two leaders in a squad: the
// lowest client id leads. Not in the co-op campaign (the crew follows the story) nor in arena matches (NetFollow's rules).

using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NetLead
    {
        const float CheckSeconds = 0.5f, LaunchSeconds = 5f;
        static ulong autoFollowed = NetFollow.None, optedOut = NetFollow.None;
        static float nextCheck, launchAt = -1f;
        static bool dockSet;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Clear();

        public static void Clear() { autoFollowed = optedOut = NetFollow.None; nextCheck = 0f; launchAt = -1f; dockSet = false; }

        /// <summary>The squad's travel leader for 'me' (a squadmate leading; the lowest client id of two), null = none.</summary>
        public static NetPlayer LeaderOf(NetPlayer me)
        {
            if (me == null || me.SquadId == 0) return null;
            NetPlayer best = null;
            foreach (var p in NetPlayer.All)
                if (p != null && p.IsSpawned && p.Leading && p.SquadId == me.SquadId && (best == null || p.OwnerClientId < best.OwnerClientId)) best = p;
            return best;
        }

        /// <summary>This pilot travels with the leader now (not opted out).</summary>
        public static bool InFormation => autoFollowed != NetFollow.None && NetFollow.Following == autoFollowed;

        /// <summary>Lead on / off (the buttons, /lead): the message.</summary>
        public static string Toggle()
        {
            var me = NetPlayer.Local;
            if (me == null) return null;
            if (CoopCampaign.Active) return X("mpLeadCoop", "In the co-op campaign the crew follows the leader's story already.");
            if (me.Leading) { me.SetLeading(false); return X("mpLeadOff", "You no longer lead the squad's travel."); }
            if (NetGunner.AboardRefusal() is string aboard) return aboard;
            if (me.SquadId == 0) return X("mpLeadSquad", "Form a squad first: then your squadmates can travel with you.");
            var other = LeaderOf(me);
            if (other != null && other != me) return string.Format(X("mpLeadTaken", "{0} leads the squad's travel already."), other.DisplayName);
            NetFollow.Stop();
            me.SetLeading(true);
            return X("mpLeadOn", "You lead the squad: your squadmates travel with you, jumps, gates, docking and launches.");
        }

        /// <summary>Back into the formation after leaving it (the Pilots tab's "Travel with them").</summary>
        public static void Rejoin() { optedOut = NetFollow.None; autoFollowed = NetFollow.None; }

        /// <summary>NetPlayer (the owner, every frame).</summary>
        public static void Tick(NetPlayer me)
        {
            if (me == null || !NetGame.Active) return;
            if ((nextCheck -= Time.unscaledDeltaTime) > 0f) return;
            nextCheck = CheckSeconds;
            if (me.Leading && (me.SquadId == 0 || CoopCampaign.Active)) me.SetLeading(false);   // a squad of one leads nobody
            var leader = me.Leading || CoopCampaign.Active ? null : LeaderOf(me);
            ulong id = leader != null ? leader.OwnerClientId : NetFollow.None;
            if (optedOut != id) optedOut = NetFollow.None;
            // The leader changed or stopped leading: out of the old formation.
            if (autoFollowed != NetFollow.None && autoFollowed != id)
            {
                if (NetFollow.Following == autoFollowed) NetFollow.Stop();
                autoFollowed = NetFollow.None;
                launchAt = -1f;
                dockSet = false;
                if (leader == null) NetChat.Notice(X("mpLeadEnded", "The squad has no travel leader any more."));
            }
            if (leader == null) { optedOut = NetFollow.None; return; }
            // Stop following (or a destination of one's own) while in the formation: out of it until the leader changes.
            if (autoFollowed == id && NetFollow.Following != id)
            {
                optedOut = id;
                launchAt = -1f;
                dockSet = false;
                autoFollowed = NetFollow.None;
                NetChat.Notice(string.Format(X("mpLeadLeft", "You fly your own way: {0} leads the others. The Pilots tab's Travel with them takes you back."), leader.DisplayName));
            }
            if (optedOut == id) return;
            if (autoFollowed == NetFollow.None)
            {
                if (!NetFollow.IsFollowing(leader)) NetFollow.Toggle(leader);
                if (!NetFollow.IsFollowing(leader)) return;
                autoFollowed = id;
                NetChat.Notice(string.Format(X("mpLeadJoined", "{0} leads the squad: you travel with them (Stop following to fly your own way)."), leader.DisplayName));
            }
            // Docking with the leader: the autopilot to this orbit's station.
            if (me.InSpace && leader.InHangar && leader.Station == me.Station)
            {
                if (!dockSet) dockSet = DockHere(leader);
            }
            else dockSet = false;
            // Launching with the leader: they launched from here, or are elsewhere (NetFollow then takes this ship to them).
            if (me.InHangar && !NetArena.IsArenaOrbit(leader.Station) && (leader.InSpace || (leader.InHangar && leader.Station != me.Station)))
            {
                if (launchAt < 0f)
                {
                    launchAt = Time.unscaledTime + LaunchSeconds;
                    NetChat.Notice(string.Format(X("mpLeadLaunch", "{0} is on the move: you launch in {1} s."), leader.DisplayName, (int)LaunchSeconds));
                }
                else if (Time.unscaledTime >= launchAt)
                {
                    launchAt = -1f;
                    Object.FindAnyObjectByType<StationLevel>()?.Launch();
                }
            }
            else launchAt = -1f;
        }

        /// <summary>The autopilot to the orbit's station (it docks on arrival); false when it can't now.</summary>
        static bool DockHere(NetPlayer leader)
        {
            var level = Object.FindAnyObjectByType<SpaceLevel>();
            var nav = level != null ? level.Navigation : null;
            if (nav == null || level.Player == null || !level.LaunchCameraOver || level.DockingBlocked || level.Leaving || nav.Jumping) return false;
            var station = nav.Targets.Find(t => t != null && t.kind == Navigation.Kind.Station && t.transform == null && !t.hidden && t.station == level.Layout.stationIndex);
            if (station == null) return false;
            nav.SetAutopilot(station);
            NetChat.Notice(string.Format(X("mpLeadDock", "{0} docked: your autopilot takes you in."), leader.DisplayName));
            return true;
        }

        static string X(string key, string english) => Localization.Extra(key, english);
    }
}
