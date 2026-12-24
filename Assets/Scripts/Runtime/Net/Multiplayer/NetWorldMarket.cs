// NetWorldMarket.cs
// NetWorld: market orders, a station's player market (the user's request 2026-11-30 "cool multiplayer features": EVE's
// orders that fill while the seller is away; part of the partial NetWorld, saved in world.json). /market sell <item>
// <amount> <price each> (docked): the seller's game pays the goods out of its hold through the trades' payment step
// (NetState.TradePay with an id from MarketIdBase; NetTrade.Paid hands those here), and the order lists at that station.
// /market buy <number> [amount] (docked there): the buyer's game pays the credits the same way, gets the goods
// (TradeDeliver), and the seller is paid 95 % (NetWorld.Pay: at once, or when they next come online); the 5 % is a money
// sink. /market cancel <number> (docked there): the goods back. /market all: the cheapest orders on the server. A server
// that keeps profiles moves the goods and credits in the saved games itself, the seller's pay too, in one journalled commit
// with the order (Settle, MarketTarget): goods the saved game hasn't can't be listed. Ten orders a seller.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Events;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetWorld
    {
        public const int MarketIdBase = 1 << 29;
        const float MarketPaySeconds = 20f;
        const int MaxOrdersEach = 10;
        const long MaxPrice = 100000000;

        /// <summary>A payment asked of a game: a new order's goods (order.id 0) or a purchase's credits.</summary>
        sealed class MarketPay
        {
            public ulong client;
            public string key, name, account;
            public MarketOrder order;     // the new order (sell) or the order bought from
            public int amount;            // units bought
            public long total;
            public bool sell;
            public float until;
        }
        static int nextMarketPay = MarketIdBase;
        static readonly Dictionary<int, MarketPay> marketPays = new Dictionary<int, MarketPay>(), latePays = new Dictionary<int, MarketPay>();

        static string ItemName(int item) => GameNames.Item(item);

        internal static string MarketCommand(string args, IPilot by)
        {
            if (!running || save == null) return X("worldOff", "The world director doesn't run in this session.");
            var p = by != null ? NetSquad.Find(by.OwnerClientId) : null;
            if (p == null) return "";
            var w = (args ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string verb = w.Length > 0 ? w[0].ToLowerInvariant() : "";
            if (verb == "all")
            {
                var best = save.market.Where(o => Available(o) > 0).GroupBy(o => o.item).Select(g => g.OrderBy(o => o.price).First()).OrderBy(o => ItemName(o.item)).Take(15).ToList();
                return best.Count == 0 ? X("marketEmpty", "No market orders on this server.")
                    : string.Join("\n", best.Select(o => string.Format(X("marketBest", "{0}: {1:N0} cr at {2} ({3} units)"), ItemName(o.item), o.price, Place(o.station), Available(o))));
            }
            if (!p.InHangar || !NetGuard.Station(p.Station)) return X("marketDocked", "Dock at a station to use its market.");
            int station = p.Station;
            if (verb == "")
            {
                var here = save.market.Where(o => o.station == station && Available(o) > 0).OrderBy(o => o.item).ThenBy(o => o.price).Take(20).ToList();
                return here.Count == 0 ? string.Format(X("marketNoneHere", "No market orders at {0}. /market sell <item> <amount> <price each>"), Place(station))
                    : string.Join("\n", here.Select(o => string.Format(X("marketRow", "#{0} {1} x{2}: {3:N0} cr each ({4})"), o.id, ItemName(o.item), Available(o), o.price, o.name)));
            }
            if (NetProfiles.Enabled && (NetProfiles.AccountOf(p.OwnerClientId) == null || !NetProfiles.Controls(p.OwnerClientId)))
                return X("marketProfile", "The market needs your profile on this server, on the device that controls it.");
            string key = KeyOf(p);
            if ((verb == "sell" || verb == "buy") &&
                marketPays.Values.Count(q => q.client == p.OwnerClientId) + latePays.Values.Count(q => q.client == p.OwnerClientId) >= 16)
                return "Too many pending market payments. Try again later.";
            switch (verb)
            {
                case "sell":
                {
                    if (w.Length < 4 || !int.TryParse(w[w.Length - 2], out int amount) || !long.TryParse(w[w.Length - 1].Replace(",", ""), out long price)
                        || amount < 1 || amount > NetTrade.MaxUnits || price < 1 || price > MaxPrice)
                        return X("marketSellUsage", "/market sell <item> <amount> <price each>");
                    int item = NetAdmin.FindItem(string.Join(" ", w.Skip(1).Take(w.Length - 3)), out string error);
                    if (item < 0) return error;
                    if (!NetTrade.Tradeable(item)) return X("marketNotTradeable", "That can't be sold to other pilots.");
                    if (save.market.Count(o => o.key == key) + marketPays.Values.Count(q => q.sell && q.key == key) >= MaxOrdersEach) return string.Format(X("marketTooMany", "{0} orders at most: cancel one first."), MaxOrdersEach);
                    var order = new MarketOrder { station = station, item = item, amount = amount, price = price, key = key, name = p.DisplayName.Replace('|', '/') };
                    var offer = new NetTrade.Offer();
                    offer.items.Add(new ItemStack(item, amount));
                    AskPay(p, new MarketPay { sell = true, order = order, amount = amount }, offer);
                    return "";
                }
                case "buy":
                {
                    var order = w.Length > 1 && int.TryParse(w[1].TrimStart('#'), out int id) ? save.market.Find(o => o.id == id && o.station == station) : null;
                    if (order == null) return X("marketNoOrder", "No such order here (/market lists them).");
                    if (order.key == key) return X("marketOwn", "That's your own order: /market cancel it.");
                    int available = Available(order);
                    if (available <= 0) return X("marketBusy", "Someone is buying that order right now.");
                    int amount = available;
                    if (w.Length > 3 || (w.Length == 3 && (!int.TryParse(w[2], out amount) || amount < 1 || amount > available)))
                        return "/market buy <number> [amount]";
                    long total = order.price * amount;
                    if (NetProfiles.Enabled && total > NetProfiles.SpendableCredits(p.OwnerClientId, NetProfiles.AccountOf(p.OwnerClientId)))
                        return string.Format(Localization.Extra("mpFactionSavedShort", "Your saved game has {0:N0} credits: dock to save it, then deposit."),
                            NetProfiles.SpendableCredits(p.OwnerClientId, NetProfiles.AccountOf(p.OwnerClientId)));
                    AskPay(p, new MarketPay { order = order, amount = amount, total = total }, new NetTrade.Offer { credits = total });
                    return "";
                }
                case "cancel":
                {
                    var order = w.Length > 1 && int.TryParse(w[1].TrimStart('#'), out int id) ? save.market.Find(o => o.id == id && o.key == key) : null;
                    if (order == null) return X("marketNoOwnOrder", "You have no such order (/market at its station).");
                    if (order.station != station) return string.Format(X("marketCancelThere", "Dock at {0} to take those goods back."), Place(order.station));
                    if (order.amount <= 0 || MarketHeld(order)) return X("marketBusy", "Someone is buying that order right now.");
                    if (!TakeBack(p.OwnerClientId, NetProfiles.Enabled ? NetProfiles.AccountOf(p.OwnerClientId) : null, order))
                        return X("marketNotSaved", "The server couldn't save that. Try again in a moment.");
                    Deliver(p, order.item, order.amount, true, "");
                    return "";
                }
            }
            return X("marketUsage", "/market [sell <item> <amount> <price each> | buy <number> [amount] | cancel <number> | all]");
        }

        static void AskPay(NetPlayer p, MarketPay pay, NetTrade.Offer offer)
        {
            int id = nextMarketPay++;
            if (nextMarketPay < MarketIdBase) nextMarketPay = MarketIdBase;
            pay.client = p.OwnerClientId; pay.key = KeyOf(p); pay.name = p.DisplayName; pay.account = NetProfiles.Enabled ? NetProfiles.AccountOf(p.OwnerClientId) : null;
            pay.until = Time.realtimeSinceStartup + MarketPaySeconds;
            marketPays[id] = pay;
            NetState.Instance?.TradePay(p.OwnerClientId, id, offer.Pack());
        }

        internal static IReadOnlyList<MarketOrder> Market => save?.market;

        /// <summary>A new order: its goods out of the seller's saved game.</summary>
        internal static bool ListOrder(ulong client, string account, MarketOrder order)
        {
            order.id = save.marketSerial + 1;
            order.posted = Now;
            return Settle(client, account, order.item, -order.amount, 0, new List<MarketOrder>(save.market) { order }, order.id);
        }

        /// <summary>'order' cancelled: what is left of it back into the seller's saved game.</summary>
        internal static bool TakeBack(ulong client, string account, MarketOrder order) =>
            Settle(client, account, order.item, order.amount, 0, save.market.Where(o => o != order).ToList(), save.marketSerial);

        /// <summary>'amount' units of 'order' for 'total' credits, the seller's part to the seller. 'sellerPaid' false: that one
        /// has no saved game the server could pay it into (Pay does).</summary>
        internal static bool Buy(ulong client, string account, MarketOrder order, int amount, long total, out bool sellerPaid)
        {
            long earned = SellerProceeds(total);
            long has = account == null ? -1 : NetProfiles.CreditAmount(order.key);
            sellerPaid = has >= 0 && has <= long.MaxValue - earned;
            var orders = new List<MarketOrder>();
            foreach (var o in save.market)
                if (o != order) orders.Add(o);
                else if (o.amount > amount || MarketHeld(o))
                    orders.Add(new MarketOrder { id = o.id, station = o.station, item = o.item, amount = o.amount - amount, price = o.price, key = o.key, name = o.name, posted = o.posted });
            return Settle(client, account, order.item, amount, -total, orders, save.marketSerial, sellerPaid && earned > 0 ? order.key : null, earned);
        }

        /// <summary>'units' of 'item' and 'credits' into (negative: out of) the pilot's saved game, 'earned' into the seller's and
        /// the market's new orders, all of it or nothing. False: a saved game hasn't them, or can't be written. A server
        /// without profiles has none (null): the games' word.</summary>
        static bool Settle(ulong client, string account, int item, int units, long credits, List<MarketOrder> orders, int serial,
                           string seller = null, long earned = 0)
        {
            var target = new MarketTarget { commits = save.marketCommits + 1, serial = serial, orders = orders };
            if (account != null)
            {
                if (!NetProfiles.PlaysAs(client, account) || !NetProfiles.Controls(client)) return false;
                if (units < 0 && !NetProfiles.EconomySaleable(client, item)) return false;
                var moved = new List<(string account, long delta)>();
                if (credits != 0) moved.Add((account, credits));
                if (seller != null) moved.Add((seller, earned));
                if (!NetPlayerStations.CommitTransfer(new List<(string account, int item, int delta)> { (account, item, units) }, moved, target)) return false;
            }
            Merge(target);   // (the commit did already, unless a file couldn't be written yet)
            return true;
        }

        /// <summary>The orders of a commit into the running world, once. An order bought from stays the same object (payments
        /// under way hold on to it).</summary>
        static void Merge(MarketTarget target)
        {
            if (save.marketCommits >= target.commits) return;
            var now = new List<MarketOrder>();
            foreach (var o in target.orders)
            {
                var known = save.market.Find(m => m.id == o.id);
                if (known != null) known.amount = o.amount;
                now.Add(known ?? o);
            }
            save.market = now;
            save.marketSerial = Math.Max(save.marketSerial, target.serial);
            save.marketCommits = target.commits;
            dirty = true;
        }

        /// <summary>A commit's journal (now, or replayed after a crash): its orders into world.json. False: it couldn't be
        /// written, the journal stays.</summary>
        internal static bool ApplyMarket(MarketTarget target)
        {
            if (running && save != null)
            {
                Merge(target);
                if (dirty) Save();
                return !dirty;
            }
            // Before the world director starts (it reads the file then), or after it stopped.
            WorldSave world = null;
            try { if (File.Exists(PathOf)) world = JsonUtility.FromJson<WorldSave>(File.ReadAllText(PathOf)); }
            catch (Exception e) { Debug.LogError($"Server: world.json couldn't be read ({e.Message}); the world starts anew."); }
            world ??= new WorldSave();
            if (world.marketCommits >= target.commits) return true;
            world.market = target.orders ?? new List<MarketOrder>();
            world.marketSerial = Math.Max(world.marketSerial, target.serial);
            world.marketCommits = target.commits;
            return NetProfiles.Write(PathOf, JsonUtility.ToJson(world, true));
        }

        /// <summary>'client''s payments under way end (its profile is saved or handed over): one that still arrives goes
        /// back.</summary>
        internal static void EndMarketPays(ulong client)
        {
            foreach (var kv in marketPays.Where(kv => kv.Value.client == client).ToList())
            {
                marketPays.Remove(kv.Key);
                latePays[kv.Key] = kv.Value;
            }
        }

        /// <summary>A payment that came to nothing goes back to the payer's game (the saved game never lost it; an upload
        /// without it, sent meanwhile, is turned away).</summary>
        static void GiveBack(ulong client, MarketPay pay)
        {
            var offer = new NetTrade.Offer { credits = pay.sell ? 0 : pay.total };
            if (pay.sell) offer.items.Add(new ItemStack(pay.order.item, pay.order.amount));
            NetProfiles.InvalidateEconomyUploads(pay.account);
            if (!NetProfiles.PlaysAs(client, pay.account)) return;   // on another profile by now: that one never paid
            NetState.Instance?.TradeDeliver(client, 0, offer.Pack(), true, "");
        }

        static void Deliver(NetPlayer p, int item, int amount, bool refund, string from)
        {
            var offer = new NetTrade.Offer();
            offer.items.Add(new ItemStack(item, amount));
            NetState.Instance?.TradeDeliver(p.OwnerClientId, 0, offer.Pack(), refund, from);
        }

        /// <summary>NetTrade.Paid for an id from MarketIdBase: a game paid (or couldn't) what the market asked.</summary>
        internal static void MarketPaid(ulong client, int id, bool ok)
        {
            var p = NetSquad.Find(client);
            if (latePays.TryGetValue(id, out var late) && late.client == client)
            {
                // Paid after the market stopped waiting: back to the payer.
                latePays.Remove(id);
                if (ok && p != null) GiveBack(client, late);
                return;
            }
            if (!marketPays.TryGetValue(id, out var pay) || pay.client != client) return;
            marketPays.Remove(id);
            if (save == null || p == null)
            {
                if (ok && p != null) GiveBack(client, pay);
                return;
            }
            if (pay.sell)
            {
                if (!ok) { NetState.Instance?.Notify(client, X("marketNoGoods", "Your hold doesn't have that many.")); return; }
                if (!ListOrder(client, pay.account, pay.order))
                {
                    GiveBack(client, pay);
                    NetState.Instance?.Notify(client, X("marketUnsaved", "Your saved game doesn't have that many: dock again to save it, then list them."));
                    return;
                }
                NetState.Instance?.Notify(client, string.Format(X("marketListed", "Order #{0}: {1} x{2} at {3:N0} cr each, listed at {4}."),
                    pay.order.id, ItemName(pay.order.item), pay.order.amount, pay.order.price, Place(pay.order.station)));
                return;
            }
            // A purchase.
            bool sellerPaid = false;
            if (!ok || !Buy(client, pay.account, pay.order, pay.amount, pay.total, out sellerPaid))
            {
                if (ok) GiveBack(client, pay);
                NetState.Instance?.Notify(client, Localization.Extra("mpFactionNoCredits", "You don't have that many credits."));
                return;
            }
            Deliver(p, pay.order.item, pay.amount, false, pay.order.name);
            long earned = SellerProceeds(pay.total);
            string news = string.Format(X("marketSold", "Market: {0} bought {1} x{2} at {3}. +{4:N0} cr (after the 5 % fee)."),
                NetNews.Safe(pay.name), ItemName(pay.order.item), pay.amount, Place(pay.order.station), earned);
            if (!sellerPaid) Pay(pay.order.key, earned, 0, 0, news);
            else TellSeller(pay.order.key, earned, news);
            if (dirty) Save();
        }

        /// <summary>The seller's saved game has been paid: their running game too, or the news when they are back.</summary>
        static void TellSeller(string account, long earned, string news)
        {
            foreach (ulong client in NetProfiles.ClientsOf(account))
            {
                if (!NetProfiles.Controls(client)) continue;
                bool own = NetGame.PersistentHost && client == NetGame.LocalId;   // the commit moved the host's game
                NetState.Instance?.CareerReward(client, own ? 0 : earned, 0, 0, news);
                return;
            }
            Pay(account, 0, 0, 0, news);
        }

        static int Available(MarketOrder order) => order.amount - marketPays.Values.Where(q => !q.sell && q.order == order).Sum(q => q.amount);
        internal static long SellerProceeds(long total) => total * 95 / 100;

        /// <summary>A purchase on the order still waits for its payment: its held units may come back, so the order
        /// stays listed (and can't be cancelled) until then, else those units would be lost.</summary>
        static bool MarketHeld(MarketOrder order) => marketPays.Values.Any(q => !q.sell && q.order == order);

        /// <summary>Payments that never came back: a held purchase goes back on sale.</summary>
        static void ExpireMarketPays()
        {
            float t = Time.realtimeSinceStartup;
            foreach (int id in latePays.Where(kv => kv.Value.until + 120f < t).Select(kv => kv.Key).ToList()) latePays.Remove(id);
            if (marketPays.Count == 0) return;
            foreach (var kv in marketPays.Where(kv => kv.Value.until < t).ToList())
            {
                marketPays.Remove(kv.Key);
                latePays[kv.Key] = kv.Value;
            }
        }
    }
}
