using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using UnityEngine;
using Unity.Netcode;
using Newtonsoft.Json;

namespace GoF2Remake.Multiplayer
{
    public partial class NetState
    {
        int activityOffersStation = -1;
        List<ActivityResponseOffer> activityOffers = new List<ActivityResponseOffer>();
        readonly Dictionary<int, int> activityProgress = new Dictionary<int, int>();
        float nextResponseUpdate;
        float nextFreightResponseUpdate;

        internal IReadOnlyList<ActivityResponseOffer> ActivityResponsesAt(int station)
        {
            if (!Settings.NpcActivityEnabled) return null;
            if (IsServer && npcResponseBoard != null)
                return new List<ActivityResponseOffer>(npcResponseBoard.Offers(station));
            return station == activityOffersStation ? activityOffers : null;
        }
        internal int ActivityProgress(int id)
        {
            if (!Settings.NpcActivityEnabled) return -1;
            if (IsServer) return npcResponseBoard?.Progress(id, Session.FreelanceMission?.netId ?? 0) ?? -1;
            if (activityProgress.TryGetValue(id, out int progress)) return progress;
            var mission = Session.FreelanceMission;
            if (mission?.activityResponse?.id == id && mission.netId != 0)
            {
                activityProgress[id] = 0;
                RequestNpcResponseProgressRpc(id, mission.netId);
            }
            return 0;
        }

        void RefreshNpcResponseOffers()
        {
            foreach (var pilot in NetPlayer.All)
                if (pilot != null && pilot.IsSpawned && pilot.InHangar) SendNpcResponseOffers(pilot.OwnerClientId, pilot.Station);
        }

        void SendNpcResponseOffers(ulong client, int station)
        {
            if (!NetGuard.DockedAt(client, station)) return;
            var offers = npcResponseBoard == null ? new List<ActivityResponseOffer>() :
                new List<ActivityResponseOffer>(npcResponseBoard.Offers(station));
            if (offers.Count > 8) offers.RemoveRange(8, offers.Count - 8);
            NpcResponseOffersRpc(station, JsonConvert.SerializeObject(offers), RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void NpcResponseOffersRpc(int station, string payload, RpcParams rpc = default)
        {
            activityOffersStation = station;
            activityOffers = JsonConvert.DeserializeObject<List<ActivityResponseOffer>>(payload) ?? new List<ActivityResponseOffer>();
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void NpcResponseProgressRpc(int id, int progress, RpcParams rpc = default)
        {
            if (activityProgress.Count >= 128 && !activityProgress.ContainsKey(id)) activityProgress.Clear();
            activityProgress[id] = progress;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void RequestNpcResponseProgressRpc(int id, long claim, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Request)) return;
            var pilot = NetSquad.Find(client);
            if (pilot == null) return;
            var record = RecordOf(claim, client) ??
                (pilot.MissionHeld == claim ? RestoreResponseRecord(pilot) : null);
            int progress = record != null && record.activityResponse == id
                ? npcResponseBoard?.Progress(id, claim) ?? -1 : -1;
            NpcResponseProgressRpc(id, progress, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        void TickNpcResponses()
        {
            if (npcResponseBoard == null || Time.unscaledTime < nextResponseUpdate) return;
            nextResponseUpdate = Time.unscaledTime + 1f;
            if (Settings.NpcActivityEnabled && Time.unscaledTime >= nextFreightResponseUpdate && Database.Shared is Database db)
            {
                nextFreightResponseUpdate = Time.unscaledTime + 5f;
                bool changed = npcResponseBoard.RefreshFreight(db, npcAmbientWorld);
                var docked = new HashSet<int>();
                foreach (var pilot in NetPlayer.All)
                    if (pilot != null && pilot.IsSpawned && pilot.InHangar && NetProfiles.Controls(pilot.OwnerClientId))
                        docked.Add(pilot.Station);
                changed |= NetStock.RefreshEmergencySupply(npcResponseBoard, db, docked.Contains);
                if (changed)
                {
                    npcActivityDirty = true;
                    RefreshNpcResponseOffers();
                }
            }
            var observed = new HashSet<long>();
            foreach (var pilot in NetPlayer.All)
            {
                if (pilot == null || !pilot.IsSpawned || pilot.MissionHeld == 0) continue;
                var record = RecordOf(pilot.MissionHeld, pilot.OwnerClientId) ?? RestoreResponseRecord(pilot);
                if (record == null || record.ended || record.activityResponse == 0) continue;
                var job = npcResponseBoard.Find(record.activityResponse);
                int before = Settings.NpcActivityEnabled ? npcResponseBoard.Progress(record.activityResponse, pilot.MissionHeld) : -1;
                if (before == 0 && job != null && pilot.InSpace && pilot.Hull > 0 &&
                    !observed.Contains(pilot.MissionHeld))
                {
                    Vector3 position = pilot.Position;
                    bool positioned = !pilot.IsOwner || NetOrbit.Current?.TryActivityPlayerPosition(out position) == true;
                    Vector3? escortPosition = null;
                    if (job.Offer.kind == ActivityResponseKind.Escort || job.Offer.kind == ActivityResponseKind.FreightInspection)
                    {
                        bool freight = job.Offer.kind == ActivityResponseKind.FreightInspection;
                        ulong? authority = freight ? RunnerOf(pilot.Station)?.OwnerClientId : null;
                        var proxy = NetProxy.Live.Find(p => p != null && p.IsSpawned && p.IsFlying &&
                            p.Station == pilot.Station && p.EventTag == job.Offer.pilotTag &&
                            (!freight || (p.OwnerClientId == authority && p.Spec?.spec?.freighter == true &&
                                ModAdvancedEconomy.IsFreightTag(p.EventTag))));
                        if (proxy != null) escortPosition = proxy.WorldPosition;
                    }
                    if (positioned && npcResponseBoard.Observe(job.Offer.id, pilot.MissionHeld, pilot.Station, position, escortPosition, 1))
                    {
                        observed.Add(pilot.MissionHeld);
                        npcActivityDirty = true;
                    }
                }
                int progress = Settings.NpcActivityEnabled ? npcResponseBoard.Progress(record.activityResponse, pilot.MissionHeld) : -1;
                NpcResponseProgressRpc(record.activityResponse, progress, RpcTarget.Single(pilot.OwnerClientId, RpcTargetUse.Temp));
            }
        }

        void ResolveShippingRaider(NetProxy raider, ulong killer)
        {
            if (!Settings.NpcActivityEnabled || npcResponseBoard == null || killer == ulong.MaxValue ||
                !NetGuard.InOrbit(killer, raider.Station)) return;
            if (killer != raider.OwnerClientId && !HitRecently(raider.NetworkObjectId, killer, 15f)) return;
            var pilot = NetSquad.Find(killer);
            if (pilot == null || pilot.MissionHeld == 0) return;
            var record = RecordOf(pilot.MissionHeld, killer) ?? RestoreResponseRecord(pilot);
            if (record == null || record.ended || record.activityResponse == 0) return;
            if (npcResponseBoard.RaiderDefeated(record.activityResponse, raider.Station, raider.EventTag, pilot.MissionHeld))
                npcActivityDirty = true;
        }

        void RecordSupplyTrade(ulong client, int station, int item, int sold)
        {
            if (npcResponseBoard == null || !Settings.NpcActivityEnabled) return;
            var pilot = NetSquad.Find(client);
            if (pilot == null || pilot.MissionHeld == 0) return;
            var record = RecordOf(pilot.MissionHeld, client) ?? RestoreResponseRecord(pilot);
            if (record == null || record.ended || record.activityResponse == 0) return;
            if (npcResponseBoard.RecordSupplyTrade(record.activityResponse, pilot.MissionHeld, station, item, sold))
            {
                npcActivityDirty = true;
                FlushNpcActivity();
            }
        }

        MissionRecord RestoreResponseRecord(NetPlayer pilot)
        {
            if (npcResponseBoard == null || !NetProfiles.Controls(pilot.OwnerClientId)) return null;
            string account = NetProfiles.AccountOf(pilot.OwnerClientId);
            var job = npcActivity.Responses.Find(entry => entry.Claim == pilot.MissionHeld && entry.Account == account);
            if (job == null || npcResponseBoard.Progress(job.Offer.id, pilot.MissionHeld) < 0) return null;
            if (!missions.TryGetValue(pilot.MissionHeld, out var list))
                missions[pilot.MissionHeld] = list = new List<MissionRecord>();
            var record = new MissionRecord { activityResponse = job.Offer.id, reward = job.Offer.Reward, clientRace = -1 };
            record.members.Add(pilot.OwnerClientId);
            list.Add(record);
            return record;
        }

        bool FinishNpcResponse(MissionRecord record, NetPlayer from, long claim, int result)
        {
            if (record.activityResponse == 0) return true;
            if (npcResponseBoard == null) return false;
            if (result != NetMissions.Success)
            {
                npcResponseBoard.Release(record.activityResponse, claim);
                npcActivityDirty = true;
                RefreshNpcResponseOffers();
                return true;
            }
            if (!Settings.NpcActivityEnabled || !from.InHangar || !npcResponseBoard.Finish(record.activityResponse, claim, from.Station)) return false;
            var offer = npcResponseBoard.Find(record.activityResponse).Offer;
            if (offer.kind == ActivityResponseKind.Patrol)
            {
                npcAmbientWorld.SendRelief(Database.Shared, npcActivity, offer.destination);
                BuildNpcActivityRoster();
            }
            if (offer.kind == ActivityResponseKind.Recovery && NetStock.Shared(offer.destination))
            {
                NetStock.HostItem(offer.destination, offer.item, offer.amount, out _);
                dirtyStock.Add(offer.destination);
                NetStock.AddSystemMarketRefreshes(dirtyStock);
            }
            npcActivityDirty = true;
            FlushNpcActivity();
            RefreshNpcResponseOffers();
            return true;
        }
    }
}
