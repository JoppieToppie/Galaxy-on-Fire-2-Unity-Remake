// NetTrade.cs
// Remake-only, multiplayer, the server: trades between two players docked in the same hangar (NetTradeClient is a
// player's side, the Multiplayer window's Trade tab and the hangar's pilot list its UI). The server keeps every request
// and trade, but not the goods: credits and cargo are each player's own game's (like the shop's), so a trade runs in steps:
//   a request (the pilot list's Trade, /trade <pilot>): only to a player docked at the same station, answered within 60 s;
//   accepted: the trade is open; each side puts credits and cargo items into its offer (NetTradeClient sends the whole
//     offer when it changes); every change makes a new version and takes back both accepts, so nobody can swap an offer
//     after the other side looked at it;
//   both accept the same version: each game is asked to pay its own offer (TradePayRpc: it checks it still has it, takes it
//     out of the hold and answers); only once both have paid does each get the other's offer (TradeDeliverRpc); a side
//     that can't pay (sold meanwhile), doesn't answer within 15 s or leaves ends it, and whoever paid gets their own offer
//     back (a payment arriving after that is sent back too);
//   either side cancels, takes off, leaves the station or the session: the trade ends (before the payment).
// A server that keeps profiles doesn't take the games' word for it: both offers have to be in the saved games (credits,
// goods, no story items: Missing) before the payment starts, the payment only locks them in the running games, and once
// both have answered all of it moves between the two saved games in one journalled commit (Settle: both sides or neither,
// also through a crash). Until then the saved games stay as they were (uploads wait, Provisional), so a side that leaves
// or a failed trade has lost nothing. Without profiles there is nothing to check against: the paying game's answer counts.
// Story items (Session.Unsaleable) are refused by the paying game too; the Courier's secure containers and the passenger
// cabins by the server.

using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NetTrade
    {
        /// <summary>How long a request waits for its answer; how long the payments may take; how long a failed trade is kept
        /// for late payments (they are sent back).</summary>
        public const float RequestSeconds = 60f, PaySeconds = 15f, FailedKeepSeconds = 60f;
        /// <summary>The most item kinds and units of one kind an offer may hold.</summary>
        public const int MaxKinds = 16, MaxUnits = 100000;

        public enum Phase : byte { Open, Paying, Done }

        public sealed class Offer
        {
            public long credits;
            public readonly List<ItemStack> items = new List<ItemStack>();

            public bool Empty => credits <= 0 && items.Count == 0;

            /// <summary>The credits (64-bit: low, high), then item / amount pairs (the RPCs' form).</summary>
            public int[] Pack()
            {
                var a = new int[2 + items.Count * 2];
                a[0] = (int)(credits & 0xFFFFFFFFL);
                a[1] = (int)(credits >> 32);
                for (int i = 0; i < items.Count; i++) { a[2 + i * 2] = items[i].item; a[3 + i * 2] = items[i].amount; }
                return a;
            }

            /// <summary>The 64-bit credits of a packed offer (0 when it is too short).</summary>
            public static long PackedCredits(int[] a) => a == null || a.Length < 2 ? 0L : ((long)a[1] << 32) | (uint)a[0];

            /// <summary>The packed form back (no checks: NetTradeClient's side, from the server).</summary>
            public static Offer Unpack(int[] a)
            {
                var o = new Offer();
                if (a == null || a.Length < 2) return o;
                o.credits = System.Math.Max(0L, PackedCredits(a));
                for (int i = 2; i + 1 < a.Length; i += 2) if (a[i + 1] > 0) o.items.Add(new ItemStack(a[i], a[i + 1]));
                return o;
            }

            public bool Same(Offer other)
            {
                if (other == null || other.credits != credits || other.items.Count != items.Count) return false;
                for (int i = 0; i < items.Count; i++)
                    if (items[i].item != other.items[i].item || items[i].amount != other.items[i].amount) return false;
                return true;
            }
        }

        sealed class Trade
        {
            public int id, station, version;
            public ulong a, b;
            public Offer offerA = new Offer(), offerB = new Offer();
            public bool acceptA, acceptB, answeredA, answeredB, paidA, paidB;
            /// <summary>The sides' profiles (taken when the payments start: a side leaving takes its login with it).</summary>
            public string accA, accB;
            public Phase phase;
            public float payStart, failedAt;

            public bool Has(ulong client) => client == a || client == b;
            public ulong Other(ulong client) => client == a ? b : a;
            public Offer OfferOf(ulong client) => client == a ? offerA : offerB;
        }

        static readonly Dictionary<(ulong from, ulong to), float> requests = new Dictionary<(ulong, ulong), float>();
        static readonly Dictionary<int, Trade> trades = new Dictionary<int, Trade>();
        static readonly Dictionary<int, Trade> failed = new Dictionary<int, Trade>();   // late payments go back
        static int nextId = 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Reset();

        /// <summary>A new session (NetState.OnNetworkSpawn on the server).</summary>
        public static void Reset()
        {
            requests.Clear();
            trades.Clear();
            failed.Clear();
            nextId = 1;
        }

        static string X(string key, string english) => Localization.Extra(key, english);

        internal static bool Paying(ulong client) => Of(client)?.phase == Phase.Paying;
        internal static bool Provisional(ulong client)
        {
            var trade = Of(client);
            return trade?.phase == Phase.Paying && !trade.OfferOf(client).Empty;
        }

        static Trade Of(ulong client)
        {
            foreach (var t in trades.Values) if (t.Has(client)) return t;
            return null;
        }

        static bool Docked(NetPlayer p, int station) => p != null && p.IsSpawned && p.InHangar && p.Station == station;

        /// <summary>An item a trade may move: one that exists, not a Courier's container or a passenger cabin.</summary>
        public static bool Tradeable(int item) => NetGuard.Item(item) && item != Freelance.SecureContainer && item != Freelance.SecureCabin;

        // ---- requests -----------------------------------------------------------------------------------------

        /// <summary>'from' asks 'to' to trade (the pilot list's Trade, /trade): the answer for 'from'.</summary>
        internal static string Request(NetPlayer from, NetPlayer to)
        {
            if (from == null || to == null) return "";
            if (from == to) return X("mpTradeSelf", "You can't trade with yourself.");
            if (!from.InHangar || !to.InHangar || from.Station != to.Station || !NetKaamoInstances.SameHangar(from, to, from.Station))
                return X("mpTradeHangarOnly", "Trades are only possible while docked in the same hangar.");
            foreach (var p in new[] { from, to })
                if (NoProfile(p.OwnerClientId))
                    return string.Format(X("mpTradeProfile", "{0} can't trade: it takes a profile on this server, on the device that controls it."), p.DisplayName);
            if (Of(from.OwnerClientId) != null) return X("mpTradeBusySelf", "You are trading already.");
            if (Of(to.OwnerClientId) != null) return string.Format(X("mpTradeBusyOther", "{0} is trading with someone else."), to.DisplayName);
            requests[(from.OwnerClientId, to.OwnerClientId)] = Time.unscaledTime;
            NetState.Instance?.TradeRequested(to.OwnerClientId, from.OwnerClientId, from.DisplayName);
            return string.Format(X("mpTradeSent", "Trade request sent to {0}."), to.DisplayName);
        }

        /// <summary>'client' accepted the request of 'from': the trade opens (both still docked there, neither trading).</summary>
        internal static void Accept(ulong client, ulong from)
        {
            var asker = NetSquad.Find(from);
            var me = NetSquad.Find(client);
            if (asker == null || me == null) return;
            if (!requests.TryGetValue((from, client), out float sent) || Time.unscaledTime - sent > RequestSeconds + 10f)
            {
                NetRateLimit.Reject(client, $"a trade with {asker.DisplayName} without a request");
                return;
            }
            requests.Remove((from, client));
            if (!asker.InHangar || !me.InHangar || asker.Station != me.Station || !NetKaamoInstances.SameHangar(asker, me, me.Station))
            {
                Notify(client, X("mpTradeHangarOnly", "Trades are only possible while docked in the same hangar."));
                return;
            }
            if (Of(from) != null || Of(client) != null)
            {
                Notify(client, string.Format(X("mpTradeBusyOther", "{0} is trading with someone else."), asker.DisplayName));
                return;
            }
            requests.Remove((client, from));   // the same two asked each other: one trade
            var t = new Trade { id = nextId++, a = from, b = client, station = me.Station, version = 1 };
            trades[t.id] = t;
            SendState(t);
        }

        /// <summary>'client' said no to 'from''s request.</summary>
        internal static void Decline(ulong client, ulong from)
        {
            if (!requests.Remove((from, client))) return;
            var me = NetSquad.Find(client);
            if (me != null) Notify(from, string.Format(X("mpTradeDeclined", "{0} declined the trade."), me.DisplayName));
        }

        // ---- the open trade --------------------------------------------------------------------------------------

        /// <summary>'client''s whole offer (NetTradeClient): checked, a new version, both accepts taken back.</summary>
        internal static void SetOffer(ulong client, int id, int[] packed)
        {
            if (!trades.TryGetValue(id, out var t) || !t.Has(client) || t.phase != Phase.Open) return;
            if (!TryParse(packed, out var offer, out string problem)) { NetRateLimit.Reject(client, "a trade offer with " + problem); return; }
            var current = t.OfferOf(client);
            if (current.Same(offer)) { SendState(t); return; }
            if (client == t.a) t.offerA = offer; else t.offerB = offer;
            t.version++;
            t.acceptA = t.acceptB = false;
            SendState(t);
        }

        static bool TryParse(int[] packed, out Offer offer, out string problem)
        {
            offer = new Offer();
            problem = null;
            if (packed == null || packed.Length < 2 || packed.Length % 2 == 1 || packed.Length > 2 + MaxKinds * 2) { problem = "a bad length"; return false; }
            offer.credits = Offer.PackedCredits(packed);
            if (offer.credits < 0) { problem = "negative credits"; return false; }
            var seen = new HashSet<int>();
            for (int i = 2; i < packed.Length; i += 2)
            {
                int item = packed[i], amount = packed[i + 1];
                if (!Tradeable(item) || amount < 1 || amount > MaxUnits || !seen.Add(item)) { problem = $"item {item} x {amount}"; return false; }
                offer.items.Add(new ItemStack(item, amount));
            }
            offer.items.Sort((x, y) => x.item.CompareTo(y.item));
            return true;
        }

        /// <summary>'client' accepts the trade as it is at 'version' (an older version: the offers changed since, ignored).</summary>
        internal static void Confirm(ulong client, int id, int version)
        {
            if (!trades.TryGetValue(id, out var t) || !t.Has(client) || t.phase != Phase.Open || version != t.version) return;
            if (t.offerA.Empty && t.offerB.Empty) return;   // nothing to trade
            if (client == t.a) t.acceptA = true; else t.acceptB = true;
            if (t.acceptA && t.acceptB) StartPaying(t);
            else SendState(t);
        }

        /// <summary>'client' cancels (before the payment).</summary>
        internal static void Cancel(ulong client, int id)
        {
            if (!trades.TryGetValue(id, out var t) || !t.Has(client) || t.phase != Phase.Open) return;
            var me = NetSquad.Find(client);
            End(t, string.Format(X("mpTradeCancelled", "{0} cancelled the trade."), me != null ? me.DisplayName : "?"));
        }

        // ---- the exchange ------------------------------------------------------------------------------------------

        static void StartPaying(Trade t)
        {
            if (NetProfiles.Enabled && NetPlayerStations.ProfileWritesBlocked)
            {
                End(t, "Profile recovery is pending. Try again later.");
                return;
            }
            // Checked against each profile's saved game: a game claiming credits or goods it never had can't hand them to
            // another player.
            string missing = NetProfiles.Enabled ? Missing(t.a, t.offerA) ?? Missing(t.b, t.offerB) : null;
            if (missing != null) { End(t, missing); return; }
            t.phase = Phase.Paying;
            t.payStart = Time.unscaledTime;
            t.accA = NetProfiles.AccountOf(t.a);
            t.accB = NetProfiles.AccountOf(t.b);
            SendState(t);
            NetState.Instance?.TradePay(t.a, t.id, t.offerA.Pack());
            NetState.Instance?.TradePay(t.b, t.id, t.offerB.Pack());
        }

        /// <summary>'client''s game paid its offer (or couldn't).</summary>
        internal static void Paid(ulong client, int id, bool ok)
        {
            if (id >= NetWorld.MarketIdBase) { NetWorld.MarketPaid(client, id, ok); return; }   // a market order's payment
            if (failed.TryGetValue(id, out var gone) && gone.Has(client))
            {
                // Paid after the trade had already failed: it goes back.
                if (ok && !(client == gone.a ? gone.paidA : gone.paidB))
                {
                    if (client == gone.a) gone.paidA = true; else gone.paidB = true;
                    Refund(gone, client);
                }
                return;
            }
            if (!trades.TryGetValue(id, out var t) || !t.Has(client) || t.phase != Phase.Paying) return;
            if (client == t.a) { if (t.answeredA) return; t.answeredA = true; t.paidA = ok; }
            else { if (t.answeredB) return; t.answeredB = true; t.paidB = ok; }
            if (!ok)
            {
                var me = NetSquad.Find(client);
                Fail(t, string.Format(X("mpTradeNotPaid", "The trade fell through: {0} no longer has everything offered."), me != null ? me.DisplayName : "?"));
                return;
            }
            if (!t.answeredA || !t.answeredB) return;
            // (Still the same pilots: a device link can change a connection's profile meanwhile.)
            bool same = NetProfiles.PlaysAs(t.a, t.accA) && NetProfiles.PlaysAs(t.b, t.accB) && !NoProfile(t.a) && !NoProfile(t.b);
            if (NetProfiles.Enabled && !(same && Settle(t.accA, t.offerA, t.accB, t.offerB)))
            {
                // Spent since StartPaying's check, or the server can't write: nothing moved, Fail gives both back.
                Fail(t, Missing(t.a, t.offerA) ?? Missing(t.b, t.offerB) ??
                        X("mpTradeNotSaved", "The trade fell through: the server couldn't save it."));
                return;
            }
            Complete(t);
        }

        /// <summary>Both offers between the two saved games, all of it or nothing (their recorded worth follows).</summary>
        internal static bool Settle(string accA, Offer offerA, string accB, Offer offerB)
        {
            if (accA == null || accB == null || accA == accB) return false;
            Net(accA, offerA, accB, offerB, out var cargo, out var credits);
            if (cargo.Count > 0 || credits.Count > 0) return NetPlayerStations.CommitTransfer(cargo, credits);
            // Like for like: nothing to write, but an upload sent between paying and the delivery lacks the offer all the same.
            NetProfiles.InvalidateEconomyUploads(accA);
            NetProfiles.InvalidateEconomyUploads(accB);
            return true;
        }

        /// <summary>What each profile ends up with more or less of (the same goods from both sides cancel out).</summary>
        internal static void Net(string accA, Offer offerA, string accB, Offer offerB,
                                 out List<(string account, int item, int delta)> cargo, out List<(string account, long delta)> credits)
        {
            var toB = new SortedDictionary<int, int>();
            foreach (var s in offerA.items) toB[s.item] = (toB.TryGetValue(s.item, out int n) ? n : 0) + s.amount;
            foreach (var s in offerB.items) toB[s.item] = (toB.TryGetValue(s.item, out int n) ? n : 0) - s.amount;
            cargo = new List<(string, int, int)>();
            foreach (var pair in toB)
            {
                if (pair.Value == 0) continue;
                cargo.Add((accA, pair.Key, -pair.Value));
                cargo.Add((accB, pair.Key, pair.Value));
            }
            credits = new List<(string, long)>();
            long paid = offerA.credits - offerB.credits;
            if (paid == 0) return;
            credits.Add((accA, -paid));
            credits.Add((accB, paid));
        }

        static void Complete(Trade t)
        {
            t.phase = Phase.Done;
            trades.Remove(t.id);
            var pa = NetSquad.Find(t.a);
            var pb = NetSquad.Find(t.b);
            NetState.Instance?.TradeDeliver(t.a, t.id, t.offerB.Pack(), false, pb != null ? pb.DisplayName : "");
            NetState.Instance?.TradeDeliver(t.b, t.id, t.offerA.Pack(), false, pa != null ? pa.DisplayName : "");
            Debug.Log($"Server: trade {t.id} between {(pa != null ? pa.DisplayName : t.a.ToString())} and {(pb != null ? pb.DisplayName : t.b.ToString())} done "
                      + $"({t.offerA.credits:N0} cr + {t.offerA.items.Count} item(s) for {t.offerB.credits:N0} cr + {t.offerB.items.Count} item(s)).");
            NetState.Instance?.TradeEnded(t.a, t.id, "");
            NetState.Instance?.TradeEnded(t.b, t.id, "");
        }

        /// <summary>The exchange failed: whoever paid gets their offer back; kept a while for late payments.</summary>
        static void Fail(Trade t, string reason)
        {
            trades.Remove(t.id);
            t.phase = Phase.Done;
            t.failedAt = Time.unscaledTime;
            failed[t.id] = t;
            if (t.paidA) Refund(t, t.a);
            if (t.paidB) Refund(t, t.b);
            NetState.Instance?.TradeEnded(t.a, t.id, reason);
            NetState.Instance?.TradeEnded(t.b, t.id, reason);
        }

        static void Refund(Trade t, ulong client)
        {
            // The saved game still has it all (a side that left finds it there). An upload sent after paying, before this
            // arrives, hasn't: turned away.
            string account = client == t.a ? t.accA : t.accB;
            NetProfiles.InvalidateEconomyUploads(account);
            // (On another profile by now: that one never paid.)
            if (NetSquad.Find(client) == null || !NetProfiles.PlaysAs(client, account)) return;
            NetState.Instance?.TradeDeliver(client, t.id, t.OfferOf(client).Pack(), true, "");
        }

        /// <summary>The trade ends before any payment (cancelled, a side left).</summary>
        static void End(Trade t, string reason)
        {
            trades.Remove(t.id);
            NetState.Instance?.TradeEnded(t.a, t.id, reason);
            NetState.Instance?.TradeEnded(t.b, t.id, reason);
        }

        /// <summary>A server with profiles: why 'client' can't give 'offer' out of its saved game, else null.</summary>
        static string Missing(ulong client, Offer offer)
        {
            string Text(string key, string english) => string.Format(X(key, english), NetSquad.Find(client)?.DisplayName ?? "?");
            if (NoProfile(client)) return Text("mpTradeProfile", "{0} can't trade: it takes a profile on this server, on the device that controls it.");
            string account = NetProfiles.AccountOf(client);
            if (offer.credits > 0 && NetProfiles.CreditAmount(account) < offer.credits)
                return Text("mpTradeUnsaved", "The trade fell through: {0}'s saved game doesn't hold the credits offered (dock again to save it).");
            foreach (var s in offer.items)
                if (NetProfiles.CargoAmount(account, s.item) < s.amount || !NetProfiles.EconomySaleable(client, s.item))
                    return Text("mpTradeUnsavedGoods", "The trade fell through: {0}'s saved game doesn't hold the goods offered (dock again to save it).");
            return null;
        }

        /// <summary>The server keeps profiles and 'client' plays without one (or only watches it from a second device).</summary>
        static bool NoProfile(ulong client) => NetProfiles.Enabled && !NetProfiles.Controls(client);

        static void SendState(Trade t)
        {
            var pa = NetSquad.Find(t.a);
            var pb = NetSquad.Find(t.b);
            NetState.Instance?.TradeState(t.a, t.id, t.b, pb != null ? pb.DisplayName : "", t.station, t.version,
                                          t.offerA.Pack(), t.offerB.Pack(), t.acceptA, t.acceptB, (byte)t.phase);
            NetState.Instance?.TradeState(t.b, t.id, t.a, pa != null ? pa.DisplayName : "", t.station, t.version,
                                          t.offerB.Pack(), t.offerA.Pack(), t.acceptB, t.acceptA, (byte)t.phase);
        }

        static void Notify(ulong client, string text) => NetState.Instance?.Notify(client, text);

        // ---- upkeep -------------------------------------------------------------------------------------------------

        static readonly List<(ulong, ulong)> expired = new List<(ulong, ulong)>();
        static readonly List<Trade> ending = new List<Trade>();

        /// <summary>Server, every frame (NetState.Update): old requests go; a trade whose side left the hangar ends; payments
        /// that didn't come in time fail the exchange.</summary>
        public static void Tick()
        {
            float now = Time.unscaledTime;
            if (requests.Count > 0)
            {
                expired.Clear();
                foreach (var r in requests) if (now - r.Value > RequestSeconds + 10f) expired.Add(r.Key);
                foreach (var k in expired) requests.Remove(k);
            }
            if (failed.Count > 0)
            {
                ending.Clear();
                foreach (var t in failed.Values) if (now - t.failedAt > FailedKeepSeconds) ending.Add(t);
                foreach (var t in ending) failed.Remove(t.id);
            }
            if (trades.Count == 0) return;
            ending.Clear();
            ending.AddRange(trades.Values);
            foreach (var t in ending)
            {
                if (t.phase == Phase.Open)
                {
                    var pa = NetSquad.Find(t.a);
                    var pb = NetSquad.Find(t.b);
                    if (!Docked(pa, t.station)) End(t, Left(pa));
                    else if (!Docked(pb, t.station) || !NetKaamoInstances.SameHangar(pa, pb, t.station)) End(t, Left(pb));
                }
                else if (t.phase == Phase.Paying && now - t.payStart > PaySeconds)
                    Fail(t, X("mpTradeTimeout", "The trade fell through: no answer in time."));
            }
        }

        static string Left(NetPlayer p) =>
            string.Format(X("mpTradeLeft", "The trade ended: {0} left the hangar."), p != null ? p.DisplayName : X("mpTradeOtherPilot", "the other pilot"));

        /// <summary>'client''s profile is about to be saved or handed over: payments in progress end first (a late one goes
        /// back).</summary>
        internal static void SettleBeforeSave(ulong client)
        {
            NetWorld.EndMarketPays(client);
            var trade = Of(client);
            if (trade?.phase == Phase.Paying) Fail(trade, "Trade cancelled before saving the profile.");
        }

        /// <summary>A player left the session: their requests go, their trade ends (an exchange in progress fails).</summary>
        public static void OnDisconnect(ulong client)
        {
            expired.Clear();
            foreach (var r in requests.Keys) if (r.from == client || r.to == client) expired.Add(r);
            foreach (var k in expired) requests.Remove(k);
            var t = Of(client);
            if (t == null) return;
            string reason = X("mpTradeGone", "The trade ended: the other pilot left the session.");
            if (t.phase == Phase.Paying) Fail(t, reason);
            else End(t, reason);
        }
    }
}
