// Dynamic contracts use the actual freight actor and server-confirmed movement.
using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Modding;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public static partial class AdvancedEconomyLedger
    {
        const int MaxEscortAccounts = 64;

        internal static int EscortSecondsAfterPulse(int prior, bool present, int required) =>
            present ? Math.Min(Math.Max(1, required), Math.Max(0, prior) + 1) : 0;

        static bool EscortsEnabled => LifeActive && ModAdvancedEconomy.LifeEscortReward > 0;

        static void ObserveFreightEscorts(Shipment ship, bool materialized,
            Dictionary<(int orbit, int tag), NetProxy> proxies)
        {
            if (!EscortsEnabled || ship.EscortPaid || !materialized)
            {
                ship.EscortSeconds.Clear();
                return;
            }
            if (!ModRaces.TryResolve(ship.FleetRace, null, out int race)) return;
            var present = new HashSet<string>(StringComparer.Ordinal);
            int required = ModAdvancedEconomy.LifeEscortSeconds;
            float range = ModAdvancedEconomy.LifeEscortRangeKm * 1000f;
            if (LocalActive)
            {
                var orbit = NetOrbit.LocalFreightOrbit;
                if (orbit != null && !Standing.PiracyLocked && !Standing.IsEnemy(race) &&
                    !ship.EscortExcluded.Contains("local") &&
                    orbit.LocalFreightEscort(ship.Orbit, ship.FreightTag, range))
                {
                    present.Add("local");
                    if (ship.EscortInvited.Add("local")) orbit.FreightDistressRadio("Freight escort", EscortOffer(ship), race);
                }
            }
            else if (proxies.TryGetValue((ship.Orbit, ship.FreightTag), out var proxy) &&
                proxy.ScanVisible && !proxy.Status.Has(NetProxyStatus.EmpDisabled) && NetGuard.Position(proxy.WorldPosition))
            {
                foreach (var pilot in NetPlayer.All)
                {
                    if (present.Count >= MaxEscortAccounts) break;
                    if (pilot == null || !pilot.IsSpawned || !pilot.InSpace || pilot.Station != ship.Orbit ||
                        !pilot.ScanVisible || pilot.IsPirate || !NetGuard.Position(pilot.Position) ||
                        (pilot.Position - proxy.WorldPosition).sqrMagnitude > range * range ||
                        Standing.IsEnemyWith(race, pilot.Standing0, pilot.Standing1, pilot.Signature, pilot.ModRaceStandings)) continue;
                    ulong client = pilot.OwnerClientId;
                    if (!NetProfiles.Controls(client)) continue;
                    string account = NetProfiles.AccountOf(client);
                    if (string.IsNullOrEmpty(account) || account.Length > 256 || ship.EscortExcluded.Contains(account) ||
                        !present.Add(account)) continue;
                    if (ship.EscortInvited.Count < MaxEscortAccounts && ship.EscortInvited.Add(account))
                        NetState.Instance?.SendFreightDistress(client, "Freight escort", EscortOffer(ship), race);
                }
            }

            foreach (string account in ship.EscortSeconds.Keys.Where(a => !present.Contains(a)).ToList())
                ship.EscortSeconds.Remove(account);
            foreach (string account in present)
            {
                ship.EscortSeconds.TryGetValue(account, out int prior);
                ship.EscortSeconds[account] = EscortSecondsAfterPulse(prior, true, required);
            }
        }

        static string EscortOffer(Shipment ship) =>
            $"Escort this freighter for at least {ModAdvancedEconomy.LifeEscortSeconds} consecutive seconds within " +
            $"{ModAdvancedEconomy.LifeEscortRangeKm} km, until it safely finishes this leg. " +
            $"Reward: {ModAdvancedEconomy.LifeEscortReward:N0} credits, split among qualifying escorts.";

        // Mark the leg paid before queuing its reward in the same durable economy snapshot.
        // Partial unloads and repeated route pulses cannot settle the same contract twice.
        static void CompleteFreightEscorts(Shipment ship, bool materialized)
        {
            if (!EscortsEnabled || ship.EscortPaid || !materialized || ship.Amount <= 0) return;
            ship.EscortPaid = true;
            var qualified = ship.EscortSeconds.Where(p => p.Value >= ModAdvancedEconomy.LifeEscortSeconds &&
                !ship.EscortExcluded.Contains(p.Key)).Select(p => p.Key);
            var shares = FreightRescueShares(qualified, ModAdvancedEconomy.LifeEscortReward, "split");
            foreach (var entry in shares)
            {
                rescueRewards.TryGetValue(entry.Key, out long prior);
                rescueRewards[entry.Key] = prior > long.MaxValue - entry.Value ? long.MaxValue : prior + entry.Value;
            }
            ship.EscortSeconds.Clear();
            dirty = true;
            if (shares.Count > 0)
                ModScripts.Raise("aLifeFreightEscorted", ship.FreightTag, ship.Orbit, shares.Count);
        }

        static void ResetEscortLeg(Shipment ship)
        {
            ship.EscortPaid = false;
            ship.EscortSeconds.Clear();
            ship.EscortInvited.Clear();
            ship.EscortExcluded.Clear();
        }

        static bool ExcludeFreightEscort(Shipment ship, string account)
        {
            if (!EscortsEnabled || ship.EscortPaid || string.IsNullOrEmpty(account)) return false;
            // An unbounded list of attackers must not enlarge a persisted shipment indefinitely.
            if (ship.EscortExcluded.Count >= MaxEscortAccounts) { ship.EscortPaid = true; return false; }
            return ship.EscortExcluded.Add(account);
        }

        static void ReadEscortState(JObject row, Shipment ship)
        {
            if (row["escortPaid"] != null && row["escortPaid"].Type != JTokenType.Boolean)
                throw new JsonException("Invalid escort settlement state.");
            ship.EscortPaid = (bool?)row["escortPaid"] ?? false;
            if (row["escortExcluded"] == null) return;
            if (!(row["escortExcluded"] is JArray accounts) || accounts.Count > MaxEscortAccounts)
                throw new JsonException("Invalid escort exclusions.");
            foreach (var token in accounts)
            {
                string account = (string)token;
                if (token.Type != JTokenType.String || string.IsNullOrEmpty(account) || account.Length > 256 ||
                    !ship.EscortExcluded.Add(account)) throw new JsonException("Invalid escort account.");
            }
        }
    }
}
