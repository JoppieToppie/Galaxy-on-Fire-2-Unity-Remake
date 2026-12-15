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
        public string Issuer, Site, Destination, Item;
        public long Expires, HoldUntil, Baseline;
        public long Claim;
        public string Account;
        public int Progress, Seconds, SupplySold;
        public bool Finished;
    }

    internal sealed class NpcResponseBoard
    {
        readonly NpcActivity activity;
        Dictionary<(int station, int item), float> supplyShortSince = new Dictionary<(int, int), float>();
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
            if (!string.IsNullOrEmpty(job.Item))
            {
                if (!ModContent.TryResolveItem(job.Item, out int item)) return false;
                job.Offer.item = item;
            }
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
            if (!Available(job) || activity.Responses.Exists(other => other.Claim != 0 && other.Account == account &&
                !other.Finished && other.Expires > Now)) return false;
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
            if (offer.kind == ActivityResponseKind.LaneClearance || offer.kind == ActivityResponseKind.EmergencySupply) return false;
            bool escort = offer.kind == ActivityResponseKind.Escort;
            bool inspection = offer.kind == ActivityResponseKind.FreightInspection;
            if ((escort || inspection) && !escortPosition.HasValue) return false;
            var target = escort || inspection ? escortPosition.Value : offer.waypoint;
            int radius = offer.kind switch
            {
                ActivityResponseKind.Patrol => 8000,
                ActivityResponseKind.Escort => 2000,
                ActivityResponseKind.Scout => 1200,
                ActivityResponseKind.FreightInspection => 1000,
                _ => 225
            };
            if ((position - target).sqrMagnitude > radius * radius) return false;
            job.Seconds = Math.Min(60, job.Seconds + seconds);
            if (offer.kind == ActivityResponseKind.Recovery ||
                (offer.kind == ActivityResponseKind.Patrol && job.Seconds >= 45) || (offer.kind == ActivityResponseKind.Scout && job.Seconds >= 20) ||
                (inspection && job.Seconds >= 15))
                job.Progress = 2;
            else if (escort && job.Seconds >= 20) job.Progress = 1;
            return true;
        }

        internal bool Finish(int id, long claim, int station)
        {
            var job = Find(id);
            if (Progress(id, claim) != 2 || !Resolve(job) || job.Offer.destination != station) return false;
            job.Finished = true;
            if (job.Offer.kind == ActivityResponseKind.EmergencySupply) job.Expires = Now + 600;
            if (IsFreightResponse(job))
            {
                job.Expires = Now + 1800;
                if (job.Offer.kind == ActivityResponseKind.FreightInspection)
                    NetNews.Post(NetNews.Kind.NpcActivity,
                        $"An inspection report was filed for an inbound shipment of {GameNames.Item(job.Offer.item)} from {NetNews.Place(job.Offer.site)} orbit.",
                        station, $"alife-freight-report:{id}", 600f);
            }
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
            job.SupplySold = 0;
        }

        NpcResponseJob Post(ActivityResponseKind kind, int issuer, int site, int destination, int item,
            int amount, int pilotTag = 0, string pilot = null, long baseline = 0)
        {
            activity.Responses.RemoveAll(job => job.Expires <= Now || (job.Finished && !IsFreightResponse(job) &&
                job.Offer.kind != ActivityResponseKind.EmergencySupply));
            string siteKey = Key(site), issuerKey = Key(issuer);
            var existing = activity.Responses.Find(job => job.Offer.kind == kind && job.Issuer == issuerKey &&
                (kind == ActivityResponseKind.Patrol || job.Offer.pilotTag == pilotTag && job.Site == siteKey && job.Offer.item == item && job.Offer.pilot == pilot));
            if (existing != null) return existing.Finished ? null : existing;
            if (activity.Responses.Count >= 128 || activity.NextResponseId >= int.MaxValue) return null;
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

        static bool IsFreightResponse(NpcResponseJob job) => job.Offer.kind == ActivityResponseKind.FreightInspection ||
            job.Offer.kind == ActivityResponseKind.LaneClearance;

        internal bool RefreshSupply(Database db, float now, int waitSeconds, Func<int, bool> market, Func<int, bool> docked,
            Dictionary<(int station, int item), int> timelyIncoming)
        {
            var previous = supplyShortSince;
            supplyShortSince = new Dictionary<(int, int), float>();
            var ready = new Dictionary<(int station, int item), int>();
            foreach (int station in ModAdvancedEconomy.Stations)
            {
                if (!market(station)) continue;
                foreach (var rule in ModAdvancedEconomy.At(station).Values)
                {
                    if (!ModAdvancedEconomy.Eligible(db, rule.Item)) continue;
                    var key = (station, rule.Item);
                    int stock = AdvancedEconomyLedger.Get(station, rule).Amount;
                    timelyIncoming.TryGetValue(key, out int soon);
                    long projected = (long)stock + soon;
                    if (projected * 2 >= rule.Target) continue;
                    if (!previous.TryGetValue(key, out float since)) since = now;
                    supplyShortSince[key] = since;
                    if (now - since >= waitSeconds) ready[key] = (int)(rule.Target - projected);
                }
            }

            bool changed = false;
            var posted = new HashSet<int>();
            var completed = new HashSet<(int, int)>();
            foreach (var job in activity.Responses)
            {
                if (job.Offer.kind != ActivityResponseKind.EmergencySupply || job.Expires <= Now || !Resolve(job)) continue;
                var key = (job.Offer.station, job.Offer.item);
                if (job.Finished) { completed.Add(key); continue; }
                if (job.Claim != 0 || (ready.TryGetValue(key, out int needed) && needed >= job.Offer.amount))
                    posted.Add(key.station);
                else { job.Expires = Now; changed = true; }
            }

            var best = new Dictionary<int, (int item, int needed)>();
            foreach (var pair in ready)
            {
                int station = pair.Key.station, item = pair.Key.item;
                if (posted.Contains(station) || completed.Contains(pair.Key) || !docked(station)) continue;
                if (!best.TryGetValue(station, out var last) || pair.Value > last.needed || (pair.Value == last.needed && item < last.item))
                    best[station] = (item, pair.Value);
            }
            foreach (var pair in best)
            {
                int station = pair.Key, item = pair.Value.item;
                var job = Post(ActivityResponseKind.EmergencySupply, station, station, station, item, Math.Min(30, pair.Value.needed));
                if (job == null) continue;
                job.Item = Session.ItemRef(item);
                changed = true;
            }
            return changed;
        }

        // Count only committed trades. Purchases at the issuing market offset sales by the same mission team.
        internal bool RecordSupplyTrade(int id, long claim, int station, int item, int sold)
        {
            if (!Settings.NpcActivityEnabled || claim == 0 || sold == 0 || Progress(id, claim) < 0) return false;
            var job = Find(id);
            if (job.Offer.kind != ActivityResponseKind.EmergencySupply || !Resolve(job) ||
                job.Offer.station != station || job.Offer.item != item) return false;
            job.SupplySold = (int)Math.Clamp((long)job.SupplySold + sold, -int.MaxValue, int.MaxValue);
            job.Progress = job.SupplySold >= job.Offer.amount ? 2 : 0;
            return true;
        }

        internal bool RefreshFreight(Database db, NpcAmbientWorld world)
        {
            var targets = new List<(int orbit, int destination, int tag, int item, int amount, int shortage, bool inspect)>(
                AdvancedEconomyLedger.FreightResponseTargets(db));
            bool changed = false;
            foreach (var job in activity.Responses)
            {
                if (!IsFreightResponse(job) || job.Finished || job.Expires <= Now || job.Progress == 2) continue;
                var offer = job.Offer;
                bool inspection = offer.kind == ActivityResponseKind.FreightInspection;
                bool valid = Resolve(job) && (inspection
                    ? targets.Exists(t => t.tag == offer.pilotTag && t.orbit == offer.site && t.destination == offer.destination && (job.Claim != 0 || t.inspect))
                    : world.ShippingRaider(offer.site, offer.pilotTag) != null && (job.Claim != 0 ||
                        targets.Exists(t => t.orbit == offer.site && t.destination == offer.destination && t.item == offer.item && t.shortage > 0)));
                if (valid) continue;
                job.Expires = Now;
                changed = true;
            }

            if (targets.Count == 0) return changed;
            var reachable = AdvancedEconomyRoutes.Cached(db);
            foreach (var target in targets)
            {
                int from = Shop.SystemOf(db, target.destination), to = Shop.SystemOf(db, target.orbit);
                if (from < 0 || to < 0 || reachable.Distance(from, to) < 0 || reachable.Distance(to, from) < 0) continue;
                if (target.inspect)
                    changed |= PostFreight(ActivityResponseKind.FreightInspection, target.orbit, target.destination,
                        target.item, target.amount, target.tag);
                if (target.shortage > 0 && world.ShippingRaider(target.orbit) is NpcActivity.Pilot raider)
                    changed |= PostFreight(ActivityResponseKind.LaneClearance, target.orbit, target.destination,
                        target.item, target.shortage, raider.Tag, raider.Name);
            }
            return changed;
        }

        bool PostFreight(ActivityResponseKind kind, int orbit, int destination, int item, int amount, int tag, string pilot = null)
        {
            string issuer = Key(destination);
            if (activity.Responses.Exists(job => job.Offer.kind == kind && job.Expires > Now &&
                (job.Offer.pilotTag == tag || (!job.Finished && job.Issuer == issuer)))) return false;
            var job = Post(kind, destination, orbit, destination, item, amount, tag, pilot);
            if (job == null) return false;
            job.Item = Session.ItemRef(item);
            return true;
        }

        internal bool RaiderDefeated(int id, int orbit, int tag, long claim)
        {
            if (claim == 0 || Progress(id, claim) != 0) return false;
            var job = Find(id);
            if (job.Offer.kind != ActivityResponseKind.LaneClearance || tag != job.Offer.pilotTag ||
                !Resolve(job) || job.Offer.site != orbit) return false;
            job.Progress = 2;
            return true;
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
