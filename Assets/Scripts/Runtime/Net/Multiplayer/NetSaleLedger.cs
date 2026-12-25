// NetSaleLedger.cs
// Remake-only, multiplayer, a server that keeps profiles: which of the goods a pilot reports sold at a station the server
// knows it had. An ordinary sale is the seller's own game's (Hangar.Sell: its credits, its hold); the server only hears
// "sold 40 x item 85" (NetState.StockItemRpc), so a changed game could fill a station's shared stock, or complete an
// operation's delivery goal alone, with goods it never had.
// The ledger holds each profile to its saved game (the last accepted upload; docking sends one): from the first trade of a
// visit on, the goods aboard then, the units bought here, and what the server itself moved in or out of the profile
// (trades, market, station storage: OnServerMove). Sales come out of that, once. An upload during the visit doesn't fill it
// again (sell, upload the old hold, sell again); the first upload accepted after taking off starts afresh. Kept by
// profile, so signing in again changes nothing. Goods a game got at the station itself since its upload (a facility's
// output, a blueprint) aren't known here: the pilot is paid for them, they just don't reach the shared stock.

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class NetSaleLedger
    {
        internal sealed class Visit
        {
            readonly Dictionary<int, long> aboard = new Dictionary<int, long>(), bought = new Dictionary<int, long>();

            /// <summary>The pilot was told that some of what it sells doesn't count (TellOnce).</summary>
            internal bool told;

            internal Visit(SaveData save)
            {
                if (save?.cargo != null)
                    foreach (var s in save.cargo) if (s != null && s.amount > 0 && !s.builtIn) Add(aboard, s.item, s.amount);
                // Mounted equipment is sold through the hold: unmounted, then sold.
                if (save?.equipment != null)
                    foreach (var s in save.equipment) if (s != null && !s.builtIn) Add(aboard, s.item, Math.Max(1, s.amount));
            }

            internal void Buy(int item, int units) { if (units > 0) Add(bought, item, units); }

            /// <summary>The server moved goods in or out of the profile itself.</summary>
            internal void Move(int item, long delta)
            {
                if (delta >= 0) Add(aboard, item, delta);
                else Take(bought, item, -delta - Take(aboard, item, -delta));
            }

            /// <summary>'units' reported sold: how many the pilot had. 'delivered' = those that came here with the ship (an
            /// operation's delivery goal: not a unit bought here and sold back).</summary>
            internal int Sell(int item, int units, out int delivered)
            {
                delivered = (int)Take(aboard, item, Math.Max(0, units));
                return delivered + (int)Take(bought, item, Math.Max(0, units) - delivered);
            }

            static void Add(Dictionary<int, long> of, int item, long units)
            {
                of.TryGetValue(item, out long have);
                of[item] = have + units;
            }

            static long Take(Dictionary<int, long> of, int item, long units)
            {
                if (units <= 0 || !of.TryGetValue(item, out long have)) return 0;
                long taken = Math.Min(have, units);
                of[item] = have - taken;
                return taken;
            }
        }

        static readonly Dictionary<string, Visit> visits = new Dictionary<string, Visit>(StringComparer.Ordinal);
        /// <summary>Profiles that flew since their last upload while docked: their next one starts the ledger afresh.</summary>
        static readonly HashSet<string> flown = new HashSet<string>(StringComparer.Ordinal);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void Reset() { visits.Clear(); flown.Clear(); }

        static Visit Of(string account)
        {
            if (visits.TryGetValue(account, out var visit)) return visit;
            var save = NetProfiles.SavedGame(account);
            if (save == null) flown.Add(account);   // a new pilot's first upload is still to come
            return visits[account] = new Visit(save);
        }

        /// <summary>Server: 'client' bought 'units' from the shared stock.</summary>
        internal static void Bought(ulong client, int item, int units)
        {
            if (units <= 0 || !NetProfiles.Enabled || NetProfiles.IsHostClient(client)) return;
            string account = NetProfiles.AccountOf(client);
            if (account != null) Of(account).Buy(item, units);
        }

        /// <summary>Server: 'client' reports 'units' sold: how many of them it had, and how many of those it brought.
        /// Without profiles there is nothing to check against, and the hosting player's own game is the server's: all.</summary>
        internal static int Sold(ulong client, int item, int units, out int delivered)
        {
            delivered = units;
            if (!NetProfiles.Enabled || NetProfiles.IsHostClient(client)) return units;
            delivered = 0;
            string account = NetProfiles.Controls(client) ? NetProfiles.AccountOf(client) : null;
            return account == null ? 0 : Of(account).Sell(item, units, out delivered);
        }

        /// <summary>Whether to tell the pilot that not all it sells counts: once a visit (a shop sells unit by unit).</summary>
        internal static bool TellOnce(ulong client)
        {
            string account = NetProfiles.AccountOf(client);
            if (account == null) return false;
            var visit = Of(account);
            bool first = !visit.told;
            visit.told = true;
            return first;
        }

        /// <summary>The server changed the profile's saved cargo itself (a visit without a trade yet reads it from there).</summary>
        internal static void OnServerMove(string account, int item, long delta)
        {
            if (delta != 0 && account != null && visits.TryGetValue(account, out var visit)) visit.Move(item, delta);
        }

        /// <summary>The pilot is in space (NetPlayer's place).</summary>
        internal static void OnTakeOff(ulong client)
        {
            string account = NetProfiles.Enabled ? NetProfiles.AccountOf(client) : null;
            if (account != null) flown.Add(account);
        }

        /// <summary>An upload of the profile was accepted.</summary>
        internal static void OnUpload(string account, bool inSpace)
        {
            if (account == null || !flown.Contains(account)) return;
            visits.Remove(account);
            if (!inSpace) flown.Remove(account);
        }
    }
}
