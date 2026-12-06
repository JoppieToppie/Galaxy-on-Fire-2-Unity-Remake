// NetWorldMarket.cs
// NetWorld: market orders, a station's player market (the user's request 2026-11-30 "cool multiplayer features": EVE's
// orders that fill while the seller is away; part of the partial NetWorld, saved in world.json). /market sell <item>
// <amount> <price each> (docked): the seller's game pays the goods out of its hold through the trades' payment step
// (NetState.TradePay with an id from MarketIdBase; NetTrade.Paid hands those here), and the order lists at that station.
// /market buy <number> [amount] (docked there): the buyer's game pays the credits the same way, gets the goods
// (TradeDeliver), and the seller is paid 95 % (NetWorld.Pay: at once, or when they next come online); the 5 % is a money
// sink. /market cancel <number> (docked there): the goods back. /market all: the cheapest orders on the server. A
// profile's recorded worth and saved credits move with the goods and credits (as NetTrade's do). Ten orders a seller.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Events;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetWorld
    {
        public const int MarketIdBase = 1 << 29;
        const float MarketFee = 0.05f, MarketPaySeconds = 20f;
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
                var best = save.market.GroupBy(o => o.item).Select(g => g.OrderBy(o => o.price).First()).OrderBy(o => ItemName(o.item)).Take(15).ToList();
                return best.Count == 0 ? X("marketEmpty", "No market orders on this server.")
                    : string.Join("\n", best.Select(o => string.Format(X("marketBest", "{0}: {1:N0} cr at {2} ({3} units)"), ItemName(o.item), o.price, Place(o.station), o.amount)));
            }
            if (!p.InHangar || !NetGuard.Station(p.Station)) return X("marketDocked", "Dock at a station to use its market.");
            int station = p.Station;
            if (verb == "")
            {
                var here = save.market.Where(o => o.station == station && o.amount > 0).OrderBy(o => o.item).ThenBy(o => o.price).Take(20).ToList();
                return here.Count == 0 ? string.Format(X("marketNoneHere", "No market orders at {0}. /market sell <item> <amount> <price each>"), Place(station))
                    : string.Join("\n", here.Select(o => string.Format(X("marketRow", "#{0} {1} x{2}: {3:N0} cr each ({4})"), o.id, ItemName(o.item), o.amount, o.price, o.name)));
            }
            if (NetProfiles.Enabled && (NetProfiles.AccountOf(p.OwnerClientId) == null || !NetProfiles.Controls(p.OwnerClientId)))
                return X("marketProfile", "The market needs your profile on this server, on the device that controls it.");
            string key = KeyOf(p);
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
                    if (save.market.Count(o => o.key == key) >= MaxOrdersEach) return string.Format(X("marketTooMany", "{0} orders at most: cancel one first."), MaxOrdersEach);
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
                    if (order.amount <= 0) return X("marketBusy", "Someone is buying that order right now.");
                    int amount = w.Length > 2 && int.TryParse(w[2], out int a) ? Mathf.Clamp(a, 1, order.amount) : order.amount;
                    long total = order.price * amount;
                    if (NetProfiles.Enabled && total > NetProfiles.SpendableCredits(p.OwnerClientId, NetProfiles.AccountOf(p.OwnerClientId)))
                        return string.Format(Localization.Extra("mpFactionSavedShort", "Your saved game has {0:N0} credits: dock to save it, then deposit."),
                            NetProfiles.SpendableCredits(p.OwnerClientId, NetProfiles.AccountOf(p.OwnerClientId)));
                    order.amount -= amount;   // held for this buyer while their game pays (back if it doesn't)
                    AskPay(p, new MarketPay { order = order, amount = amount, total = total }, new NetTrade.Offer { credits = total });
                    return "";
                }
                case "cancel":
                {
                    var order = w.Length > 1 && int.TryParse(w[1].TrimStart('#'), out int id) ? save.market.Find(o => o.id == id && o.key == key) : null;
                    if (order == null) return X("marketNoOwnOrder", "You have no such order (/market at its station).");
                    if (order.station != station) return string.Format(X("marketCancelThere", "Dock at {0} to take those goods back."), Place(order.station));
                    if (order.amount <= 0 || MarketHeld(order)) return X("marketBusy", "Someone is buying that order right now.");
                    save.market.Remove(order);
                    dirty = true;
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

        static long Worth(int item, int amount) => (long)(NetGame.Db.Item(item)?.minPrice ?? 0) * amount;

        static void Deliver(NetPlayer p, int item, int amount, bool refund, string from)
        {
            var offer = new NetTrade.Offer();
            offer.items.Add(new ItemStack(item, amount));
            NetState.Instance?.TradeDeliver(p.OwnerClientId, 0, offer.Pack(), refund, from);
            string account = NetProfiles.Enabled ? NetProfiles.AccountOf(p.OwnerClientId) : null;
            if (account != null) NetProfiles.AdjustWorth(account, Worth(item, amount));
        }

        /// <summary>NetTrade.Paid for an id from MarketIdBase: a game paid (or couldn't) what the market asked.</summary>
        internal static void MarketPaid(ulong client, int id, bool ok)
        {
            var p = NetSquad.Find(client);
            if (latePays.TryGetValue(id, out var late) && late.client == client)
            {
                // Paid after the market stopped waiting: back to the payer.
                latePays.Remove(id);
                if (ok && p != null)
                {
                    if (late.sell) Deliver(p, late.order.item, late.order.amount, true, "");
                    else NetState.Instance?.TradeDeliver(client, 0, new NetTrade.Offer { credits = late.total }.Pack(), true, "");
                }
                return;
            }
            if (!marketPays.TryGetValue(id, out var pay) || pay.client != client) return;
            marketPays.Remove(id);
            if (save == null || p == null)
            {
                if (!pay.sell) pay.order.amount += pay.amount;
                return;
            }
            if (pay.sell)
            {
                if (!ok) { NetState.Instance?.Notify(client, X("marketNoGoods", "Your hold doesn't have that many.")); return; }
                if (pay.account != null) NetProfiles.AdjustWorth(pay.account, -Worth(pay.order.item, pay.order.amount));
                pay.order.id = ++save.marketSerial;
                pay.order.posted = Now;
                save.market.Add(pay.order);
                dirty = true;
                NetState.Instance?.Notify(client, string.Format(X("marketListed", "Order #{0}: {1} x{2} at {3:N0} cr each, listed at {4}."),
                    pay.order.id, ItemName(pay.order.item), pay.order.amount, pay.order.price, Place(pay.order.station)));
                return;
            }
            // A purchase.
            if (!ok || (pay.account != null && !NetProfiles.MoveCredits(client, pay.account, -pay.total)))
            {
                if (ok) NetState.Instance?.TradeDeliver(client, 0, new NetTrade.Offer { credits = pay.total }.Pack(), true, "");
                pay.order.amount += pay.amount;
                NetState.Instance?.Notify(client, Localization.Extra("mpFactionNoCredits", "You don't have that many credits."));
                return;
            }
            Deliver(p, pay.order.item, pay.amount, false, pay.order.name);
            long earned = (long)(pay.total * (1f - MarketFee));
            Pay(pay.order.key, earned, 0, 0, string.Format(X("marketSold", "Market: {0} bought {1} x{2} at {3}. +{4:N0} cr (after the 5 % fee)."),
                NetNews.Safe(pay.name), ItemName(pay.order.item), pay.amount, Place(pay.order.station), earned));
            if (pay.order.amount <= 0 && !MarketHeld(pay.order)) save.market.Remove(pay.order);
            dirty = true;
        }

        /// <summary>A purchase on the order still waits for its payment: its held units may come back, so the order
        /// stays listed (and can't be cancelled) until then, else those units would be lost.</summary>
        static bool MarketHeld(MarketOrder order) => marketPays.Values.Any(q => !q.sell && q.order == order);

        /// <summary>Payments that never came back: a held purchase goes back on sale.</summary>
        static void ExpireMarketPays()
        {
            if (marketPays.Count == 0) return;
            float t = Time.realtimeSinceStartup;
            foreach (var kv in marketPays.Where(kv => kv.Value.until < t).ToList())
            {
                marketPays.Remove(kv.Key);
                latePays[kv.Key] = kv.Value;
                if (latePays.Count > 200) latePays.Remove(latePays.Keys.Min());
                if (!kv.Value.sell) kv.Value.order.amount += kv.Value.amount;
            }
        }
    }
}
