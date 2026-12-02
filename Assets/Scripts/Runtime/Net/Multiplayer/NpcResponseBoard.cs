using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.World;
using GoF2Remake.Modding;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    internal sealed class NpcResponseJob
    {
        public ActivityResponseOffer Offer;
        public string Issuer, Site, Destination;
        public long Expires, HoldUntil, Baseline;
        public long Claim;
        public string Account;
        public int Progress, Seconds;
        public bool Finished;
    }

    internal sealed class NpcResponseBoard
    {
        readonly NpcActivity activity;
        internal NpcResponseBoard(NpcActivity activity) => this.activity = activity;
        static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        static string Key(int station) => ModWorld.StationKey(station) ??
            station.ToString(System.Globalization.CultureInfo.InvariantCulture);

        internal IEnumerable<ActivityResponseOffer> Offers(int station)
        {
            if (!Settings.NpcActivityEnabled) yield break;
            foreach (var job in activity.Responses)
                if (Available(job) && Resolve(job) && job.Offer.station == station) yield return job.Offer;
        }

        bool Resolve(NpcResponseJob job)
        {
            if (!ModWorld.TryResolveStation(job.Issuer, out int station) ||
                !ModWorld.TryResolveStation(job.Site, out int site) ||
                !ModWorld.TryResolveStation(job.Destination, out int destination)) return false;
            job.Offer.station = station;
            job.Offer.site = site;
            job.Offer.destination = destination;
            return true;
        }

        static bool Available(NpcResponseJob job) => !job.Finished && job.Claim == 0 && job.Expires > Now;

        internal NpcResponseJob Find(int id) => activity.Responses.Find(j => j.Offer.id == id);

        internal bool Claim(ActivityResponseOffer proposed, int station, long claim, string account)
        {
            if (!Settings.NpcActivityEnabled || proposed == null || claim == 0) return false;
            var job = Find(proposed.id);
            if (job == null || !Resolve(job) || job.Offer.station != station ||
                proposed.site != job.Offer.site || proposed.destination != job.Offer.destination ||
                proposed.kind != job.Offer.kind || proposed.item != job.Offer.item || proposed.amount != job.Offer.amount ||
                proposed.pilotTag != job.Offer.pilotTag || proposed.waypoint != job.Offer.waypoint)
                return false;
            if (job.Claim == claim && job.Account == account && !job.Finished && job.Expires > Now) return true;
            if (!Available(job)) return false;
            job.Claim = claim;
            job.Account = account;
            job.Expires = Now + 1800;
            if (job.Offer.kind == ActivityResponseKind.Scout) job.Expires = job.HoldUntil = Now + 480;
            return true;
        }

        internal int Progress(int id, long claim)
        {
            var job = Find(id);
            return job == null || job.Finished || job.Claim != claim || job.Expires <= Now ? -1 : job.Progress;
        }

        internal bool Observe(int id, long claim, int orbit, Vector3 position, Vector3? escortPosition, int seconds)
        {
            var job = Find(id);
            if (job == null || job.Claim != claim || claim == 0 || !Resolve(job) ||
                job.Finished || job.Expires <= Now || job.Progress != 0 || job.Offer.site != orbit) return false;
            var offer = job.Offer;
            bool escort = offer.kind == ActivityResponseKind.Escort;
            if (escort && !escortPosition.HasValue) return false;
            var target = escort ? escortPosition.Value : offer.waypoint;
            int radius = offer.kind == ActivityResponseKind.Patrol ? 8000 : escort ? 2000 : offer.kind == ActivityResponseKind.Scout ? 1200 : 225;
            if ((position - target).sqrMagnitude > radius * radius) return false;
            job.Seconds = Math.Min(60, job.Seconds + seconds);
            if (offer.kind == ActivityResponseKind.Recovery ||
                (offer.kind == ActivityResponseKind.Patrol && job.Seconds >= 45) || (offer.kind == ActivityResponseKind.Scout && job.Seconds >= 20))
                job.Progress = 2;
            else if (escort && job.Seconds >= 20) job.Progress = 1;
            return true;
        }

        internal bool Finish(int id, long claim, int station)
        {
            var job = Find(id);
            if (Progress(id, claim) != 2 || !Resolve(job) || job.Offer.destination != station) return false;
            job.Finished = true;
            return true;
        }

        internal void Release(int id, long claim)
        {
            var job = Find(id);
            if (job == null || job.Claim != claim || job.Finished) return;
            // Progress from a previous pilot must never be used by another team.
            job.Claim = 0;
            job.Account = null;
            job.Seconds = 0;
            job.Progress = 0;
        }

        NpcResponseJob Post(ActivityResponseKind kind, int issuer, int site, int destination, int item,
            int amount, int pilotTag = 0, string pilot = null, long baseline = 0)
        {
            activity.Responses.RemoveAll(job => job.Finished || job.Expires <= Now);
            if (activity.Responses.Count >= 128 || activity.NextResponseId >= int.MaxValue) return null;
            string siteKey = Key(site), issuerKey = Key(issuer);
            var existing = activity.Responses.Find(job => job.Offer.kind == kind && job.Issuer == issuerKey &&
                (kind == ActivityResponseKind.Patrol || job.Offer.pilotTag == pilotTag && job.Site == siteKey && job.Offer.item == item && job.Offer.pilot == pilot));
            if (existing != null) return existing;
            var layout = OrbitLayout.Build(Database.Shared, site);
            if (layout == null) return null;
            Vector3 point = kind == ActivityResponseKind.Patrol ? layout.Place(layout.hasJumpgate ? layout.jumpgate : layout.hiddenJumpgate) :
                layout.Place(layout.asteroidCentre);
            var job = new NpcResponseJob
            {
                Issuer = issuerKey, Site = siteKey, Destination = Key(destination),
                Expires = Now + (kind == ActivityResponseKind.Escort ? 240 : kind == ActivityResponseKind.Scout ? 180 : 1200), HoldUntil = Now + 180,
                Baseline = baseline,
                Offer = new ActivityResponseOffer
                {
                    id = activity.NextResponseId++, kind = kind, station = issuer, site = site, destination = destination,
                    item = item, amount = amount, pilotTag = pilotTag, pilot = pilot,
                    waypoint = OrbitLayout.ToUnity(point)
                }
            };
            activity.Responses.Add(job);
            return job;
        }

        internal void PatrolReassigned(int station)
        {
            if (Post(ActivityResponseKind.Patrol, station, station, station, -1, 0) != null)
                NetNews.Post(NetNews.Kind.NpcActivity,
                    "The local patrol was reassigned. The Space Lounge is hiring relief pilots.",
                    station, $"alife-patrol-relief:{station}", 600f);
        }

        internal void CargoLost(NpcActivity.Route route, int orbit, int amount)
        {
            if (route.OreItem < 0 || amount <= 0) return;
            Post(ActivityResponseKind.Recovery, route.HomeOrbit, orbit, route.HomeOrbit, route.OreItem, amount,
                pilotTag: activity.NextResponseId);
            Post(ActivityResponseKind.Scout, route.HomeOrbit, orbit, route.HomeOrbit, route.OreItem, 0,
                pilot: route.Faction);
        }

        internal bool ReplacementHolding(NpcActivity.Route route, NpcActivity.Group group)
        {
            if (group.Job != NpcActivity.Task.Recovering || group.Miner.Hull > 0) return false;
            string issuer = Key(route.HomeOrbit);
            return activity.Responses.Exists(job => job.Offer.kind == ActivityResponseKind.Scout &&
                !job.Finished && job.Expires > Now && job.HoldUntil > Now && job.Issuer == issuer &&
                job.Offer.pilot == route.Faction && job.Offer.item == route.OreItem);
        }

        internal bool EscortHolding(NpcActivity.Route route, NpcActivity.Group group)
        {
            if (group.Job != NpcActivity.Task.Returning || !group.Interception || group.Ore <= 0 || group.Miner.Hull == 0)
                return false;
            var job = Post(ActivityResponseKind.Escort, route.MineOrbit, route.MineOrbit, route.HomeOrbit,
                route.OreItem, group.Ore, group.Miner.Tag, group.Miner.Name, group.Delivered);
            return job != null && job.Progress == 0 && job.HoldUntil > Now;
        }

        internal void UpdateEscort(NpcActivity.Group group)
        {
            var job = activity.Responses.Find(j => j.Offer.kind == ActivityResponseKind.Escort && j.Offer.pilotTag == group.Miner.Tag &&
                !j.Finished && j.Expires > Now);
            if (job == null || job.Progress == 2) return;
            if (job.Progress == 0 && group.Job != NpcActivity.Task.Returning)
            {
                job.Finished = true;
                return;
            }
            if (job.Progress == 1 && group.Delivered > job.Baseline)
            {
                job.Progress = 2;
                return;
            }
            if (group.Job == NpcActivity.Task.Recovering || group.Miner.Hull == 0) job.Finished = true;
        }
    }
}
