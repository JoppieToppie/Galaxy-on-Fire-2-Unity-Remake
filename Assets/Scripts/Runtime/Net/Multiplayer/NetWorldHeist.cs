// NetWorldHeist.cs
// NetWorld: the hot cargo heist, a world event of kind "heist" (the user's request 2026-11-30 "cool multiplayer features":
// Sea of Thieves' treasure that has to be carried home while everyone else can take it; part of the partial NetWorld).
// Once it begins, the cargo is a pickup orb ("Hot cargo", NetAdmin.Pickup) 2.5 km from the first pilot in space at the
// station. A pilot flying within 150 m grabs it: the server holds who carries it (the orb goes). The carrier's orbit is
// published (WorldEventPublic.carrierStation), so its hunters, pirates, keep coming there (NetOrbitWorld); on a -freepvp
// server the other pilots may shoot the carrier down too. Destroyed or gone from the session: the cargo floats free again
// where the carrier was last seen. Docked at any other station: delivered, the event won (the carrier 20 points, their
// squadmates in space 5 each, paid by EndEvent with the alliance bonus). Not delivered in time: lost.

using GoF2Remake.Events;
using GoF2Remake.World;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetWorld
    {
        const float GrabRadius = 150f, CargoOffset = 2500f;
        const double HeistNewsSeconds = 120;

        static string CargoName => X("heistCargo", "Hot cargo");

        /// <summary>The carrier's orbit (where its hunters come), the last one seen.</summary>
        static int CarrierStation(WorldEventState e) => e.cargoStation;

        static void RunHeist(WorldEventState e, WorldEventDef def, double now)
        {
            if (now >= e.end)
            {
                RemoveCargo();
                EndEvent(e, def, false, now);
                return;
            }
            if (e.carrier.Length == 0)
            {
                if (e.cargoStation == -2)
                {
                    // Not placed yet: beside the first pilot who comes.
                    foreach (var p in NetPlayer.All)
                    {
                        if (p == null || !p.IsSpawned || p.Observer || !p.InSpace || p.Hull <= 0f || p.Station != e.station) continue;
                        var at = OrbitScale.ToGame(p.Position);
                        float a = (float)(rng.NextDouble() * Mathf.PI * 2);
                        DropCargo(e, e.station, at + new Vector3(Mathf.Cos(a), 0.1f, Mathf.Sin(a)) * CargoOffset);
                        Announce(string.Format(X("heistLoose", "{0} floats free at {1}! Grab it and dock at any other station."), CargoName, Place(e.station)), e.station);
                        return;
                    }
                    return;
                }
                var cargo = new Vector3(e.cargoX, e.cargoY, e.cargoZ);
                foreach (var p in NetPlayer.All)
                {
                    if (p == null || !p.IsSpawned || p.Observer || !p.InSpace || p.Hull <= 0f || p.Station != e.cargoStation) continue;
                    if ((OrbitScale.ToGame(p.Position) - cargo).magnitude > GrabRadius) continue;
                    e.carrier = KeyOf(p);
                    e.carrierName = p.DisplayName;
                    e.points[Entry(e, p)] += 2;
                    e.nextHeistNews = now + HeistNewsSeconds;
                    RemoveCargo();
                    dirty = true;
                    Announce(string.Format(X("heistGrabbed", "{0} grabbed the hot cargo at {1}! Stop them before they dock elsewhere."), NetNews.Safe(p.DisplayName), Place(e.cargoStation)), e.cargoStation);
                    return;
                }
                return;
            }
            var c = Online(e.carrier);
            var last = new Vector3(e.cargoX, e.cargoY, e.cargoZ);
            if (c == null)
            {
                DropCargo(e, e.cargoStation, last);
                Announce(string.Format(X("heistLeft", "{0} vanished: the hot cargo floats free at {1}!"), NetNews.Safe(e.carrierName), Place(e.cargoStation)), e.cargoStation);
                return;
            }
            if (c.InHangar && c.Station != e.station && NetGuard.Station(c.Station))
            {
                e.points[Entry(e, c)] += 20;
                foreach (var p in NetPlayer.All)
                    if (p != null && p != c && p.IsSpawned && !p.Observer && c.SquadId > 0 && p.SquadId == c.SquadId && p.InSpace && p.Station == c.Station) e.points[Entry(e, p)] += 5;
                Announce(string.Format(X("heistDelivered", "{0} delivered the hot cargo to {1}!"), NetNews.Safe(c.DisplayName), Place(c.Station)), c.Station);
                EndEvent(e, def, true, now);
                return;
            }
            if (c.InSpace && c.Hull <= 0f)
            {
                DropCargo(e, e.cargoStation, last);
                Announce(string.Format(X("heistLost", "{0} lost the hot cargo at {1}! It floats free."), NetNews.Safe(c.DisplayName), Place(e.cargoStation)), e.cargoStation);
                return;
            }
            if (c.InSpace && NetGuard.Station(c.Station))
            {
                var at = OrbitScale.ToGame(c.Position);
                if (c.Station != e.cargoStation) dirty = true;
                e.cargoStation = c.Station; e.cargoX = at.x; e.cargoY = at.y; e.cargoZ = at.z;
            }
            if (now >= e.nextHeistNews)
            {
                e.nextHeistNews = now + HeistNewsSeconds;
                Announce(string.Format(X("heistCarried", "{0} carries the hot cargo at {1}."), NetNews.Safe(c.DisplayName), Place(e.cargoStation)), e.cargoStation);
            }
        }

        static void DropCargo(WorldEventState e, int station, Vector3 at)
        {
            e.carrier = ""; e.carrierName = "";
            e.cargoStation = station; e.cargoX = at.x; e.cargoY = at.y; e.cargoZ = at.z;
            dirty = true;
            NetAdmin.Pickup(string.Format(System.Globalization.CultureInfo.InvariantCulture, "@a {0} {1:0} {2:0} {3:0} named {4}", station, at.x, at.y, at.z, CargoName), null);
        }

        static void RemoveCargo() => NetAdmin.Pickup("@a remove " + CargoName, null);
    }
}
