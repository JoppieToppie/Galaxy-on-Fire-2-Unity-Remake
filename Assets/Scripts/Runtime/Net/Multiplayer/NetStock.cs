// NetStock.cs
// Multiplayer: every station's shop stock (the items and the dealer's ships) is shared by all players. The host keeps one
// list per station, made with the single-player rules (Shop.GenerateItems / GenerateShips) the first time a player docks
// there, and made again every ResetSeconds (instead of the single-player re-roll after 3 other stations and the nibbling
// on re-docking); every player docked there gets it (NetState.StockRpc) and it replaces their own list in place
// (StationStock.items / ships; the bar's agents stay each player's). A trade is sent to the host (a bought or sold unit, a
// dealer row swapped), which applies it and sends the list to everyone docked there, so they see it at once (the hangar
// window rebuilds, StationMenu). Not shared: the owned Kaamo Club's storage (108) and a Stolen goods mission's documents
// (only its team sees them, Freelance.OnEnterStation; one member buying them takes them for the squad).
// The host decides: a unit it no longer has (another player bought the last one) is taken back from the buyer and paid
// back (ItemRefused); a dealer ship is reserved with the host before the trade (ReserveShip). Until the host's list is
// here the docked player's list is empty (no trade against a list of their own). The host's lists get the stations'
// docking extras (HostExtras: energy cells at the deep science stations). A co-op campaign shares none (Shared). Lists arriving
// are applied between frames (Flush), never in the middle of a trade. The host checks each trade (NetState: the trader is
// docked there, one unit of an item that exists, a dealer row only as reserved: the reserved one back or the trader's old
// hull), sends the list once per frame however many units changed, and caps a row (MaxRowAmount) and the dealer list
// (MaxShips), so no client grows the list everyone docked there receives.
// Rare goods (players' report: Buskat at Sao Perula was back after one other system): commodities worth RarePrice or more
// (Buskat, Vossk Organs, Implants, the add-ons' rare goods) don't come back with the 15-minute list. Each list's roll sets
// how many of each the station should have (Entry.rareTarget: the roll's amount, 0 when the roll has none), what is left
// is kept, and every RareStepSeconds a sold-out or short row gets a third of its target back: empty to full in 30 minutes.
// Remake (players' request): the list carries the seconds to the next re-roll and to the next rare-goods step (Encode), so
// the hangar window's footer can count them down (RestockLeft); the clocks run per station from its first docking.
// Shipments, not a clock (the user's request): each new list and each rare step really comes after a delay drawn anew
// (ResetSeconds x ShipmentEarly..ShipmentLate, RareStepSeconds the same: Entry.due / rareDue), while the list sends the
// nominal schedule (made + ResetSeconds, rareNext), so the footer's estimate is sometimes early, sometimes late.

using System;
using System.Collections.Generic;
using System.Text;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NetStock
    {
        /// <summary>How long a station's stock lasts before the host makes it again.</summary>
        public const float ResetSeconds = 15f * 60f;
        /// <summary>Rare goods: the price that makes a commodity one, and how often their rows restock (a third each time).</summary>
        public const int RarePrice = 5000;
        public const float RareStepSeconds = 10f * 60f;
        const int RareSteps = 3;
        /// <summary>A shipment arrives between these shares of its nominal delay (15 min: 12.75 to 18).</summary>
        public const float ShipmentEarly = 0.85f, ShipmentLate = 1.2f;

        /// <summary>The real delay of a shipment whose nominal one is 'seconds'.</summary>
        static float Shipment(float seconds) => seconds * UnityEngine.Random.Range(ShipmentEarly, ShipmentLate);

        class Entry
        {
            public readonly object shipment = new object();
            public List<ItemStack> items;
            public List<int> ships;
            public float made;
            public float due;        // when this list is really replaced (made + a Shipment of ResetSeconds)
            public float rareDue;    // when the rare rows really restock next (rareNext is the nominal time sent)
            public readonly Dictionary<int, int> rareTarget = new Dictionary<int, int>();   // item -> the units it restocks to
            public readonly Dictionary<int, int> resale = new Dictionary<int, int>();       // item -> units players sold into it (no VAT bought back)
            public float rareNext;

        }

        static readonly Dictionary<int, Entry> stocks = new Dictionary<int, Entry>();   // the host's
        static Database db;
        static Dictionary<string, string> localSave;
        struct MarketQuote
        {
            public int basis, stock, target, pressure, hops, localStock, localTarget, localHops, peerPrice, peerStock, peerSurplus;
        }
        static readonly Dictionary<(int station, int item), MarketQuote> quotes =
            new Dictionary<(int, int), MarketQuote>();

        static bool priceTradePending;
        static long priceTradeSequence;
        static int priceTradeStation, priceTradeItem, priceTradeUnits;
        static long priceTradeQuote;
        static bool priceTradeBuy, priceTradeCompact;
        internal static bool PriceTradePending => priceTradePending;

        public static bool ManagedPricing(int station, int item) =>
            ModAdvancedEconomy.DynamicPricing && NetState.Instance?.ProfilesOn == true &&
            Shared(station) && ModAdvancedEconomy.At(station)?.ContainsKey(item) == true;

        public static int? DisplayBuyQuote(int station, int item) =>
            TryPrice(station, item, true, out int price) ? price : (int?)null;

        public static bool TryPrice(int station, int item, bool buy, out int price)
        {
            price = 0;
            if (!ManagedPricing(station, item) || !quotes.TryGetValue((station, item), out var q)) return false;
            int listPrice = CompetitiveUnitPrice(q, 0, buy);
            price = buy ? NetFactionsClient.BuyPrice(station, listPrice) : NetFactionsClient.SellPrice(station, listPrice);
            return true;
        }

        static int UnitPrice(int basis, int stock, int target, int pressure, int hops, bool buy) =>
            ModAdvancedEconomy.TradeUnitPrice(basis, stock, target, pressure, hops,
                ModAdvancedEconomy.ScarcityMarkup, ModAdvancedEconomy.SurplusDiscount, ModAdvancedEconomy.WarMarkup,
                ModAdvancedEconomy.TransportCosts ? ModAdvancedEconomy.TransportPerHop : 0, ModAdvancedEconomy.SellSpread, buy);

        static int RawPrice(int basis, int stock, int target, int pressure, int hops) =>
            ModAdvancedEconomy.Quote(basis, target > 0 ? stock : 1, Math.Max(1, target), pressure, hops,
                ModAdvancedEconomy.ScarcityMarkup, ModAdvancedEconomy.SurplusDiscount, ModAdvancedEconomy.WarMarkup,
                ModAdvancedEconomy.TransportCosts ? ModAdvancedEconomy.TransportPerHop : 0, 0).buy;

        static int CompetitiveUnitPrice(MarketQuote q, int delta, bool buy, int basisOverride = 0, bool marginal = true, int deliveryHops = 0)
        {
            int basis = basisOverride > 0 ? basisOverride : q.basis;
            int offset = delta - (buy && marginal ? 1 : 0);
            int system = RawPrice(basis, (int)Math.Clamp((long)q.stock + offset, 0, int.MaxValue), q.target, q.pressure, q.hops + deliveryHops);
            int price = system;
            if (q.localTarget > 0)
            {
                int localStock = (int)Math.Clamp((long)q.localStock + offset, 0, int.MaxValue);
                int local = RawPrice(basis, localStock, q.localTarget, q.pressure, q.localHops + deliveryHops);
                int peer = (int)Math.Clamp(Math.Round((double)basis * q.peerPrice / 10000), 0, int.MaxValue);
                price = ModAdvancedEconomy.CompetitiveBuyPrice(local, system, peer, q.peerStock, q.peerSurplus,
                    Math.Max(0, q.localTarget - localStock), ModAdvancedEconomy.CompetitiveSubsidy);
            }
            return buy ? price : (int)((long)price * (100 - ModAdvancedEconomy.SellSpread) / 100);
        }

        // Aggregate quantities, not orbit price averages: a large producer contributes more than a
        // small outpost. Freight distance is weighted by stock actually on hand, not by station count.
        internal struct SystemSupply
        {
            long amount, target, weightedHops;
            public int Amount => (int)Math.Min(int.MaxValue, amount);
            public int Target => (int)Math.Min(int.MaxValue, target);
            public int Hops => amount > 0 ? (int)Math.Round(weightedHops / (double)amount) : 0;
            public void Add(int stock, int goal, int hops)
            {
                amount += Math.Max(0, stock);
                target += Math.Max(0, goal);
                weightedHops += (long)Math.Max(0, stock) * Math.Max(0, hops);
            }
        }

        // Include configured NPC orbits at their saved/initial balances even before first docking;
        // the visit-only option still controls simulation, not which markets count towards a quote.
        static IEnumerable<int> MarketOrbits(Database database, int station)
        {
            var system = database.Systems.Find(s => s.index == Shop.SystemOf(database, station));
            if (system?.stations == null) yield break;
            foreach (int orbit in system.stations)
                if (!Shop.UsesPlayerMarketplace(orbit) && !KaamoClub.StorageAt(orbit) &&
                    ModAdvancedEconomy.At(orbit) != null) yield return orbit;
        }

        // Build a whole-system snapshot in one pass for the wire quote; the station's physical
        // stock is encoded separately, so no aggregate quantity can be bought as local inventory.
        static SortedDictionary<int, SystemSupply> SystemSupplies(Database database, int station)
        {
            var result = new SortedDictionary<int, SystemSupply>();
            foreach (int orbit in MarketOrbits(database, station))
                foreach (var rule in ModAdvancedEconomy.At(orbit).Values)
                {
                    if (!ModAdvancedEconomy.Eligible(database, rule.Item)) continue;
                    var balance = AdvancedEconomyLedger.Get(orbit, rule);
                    result.TryGetValue(rule.Item, out var supply);
                    supply.Add(balance.Amount, rule.Target, balance.ImportHops);
                    result[rule.Item] = supply;
                }
            return result;
        }

        static MarketQuote BuildMarketQuote(Database database, int station, int item, int basis)
        {
            var system = new SystemSupply();
            var q = new MarketQuote { basis = basis, pressure = MarketPressure(database, station) };
            long peerStock = 0, peerSurplus = 0;
            foreach (int orbit in MarketOrbits(database, station))
            {
                var local = new SystemSupply();
                void AddRule(ModAdvancedEconomy.Rule rule)
                {
                    if (!ModAdvancedEconomy.Eligible(database, rule.Item)) return;
                    var balance = AdvancedEconomyLedger.Get(orbit, rule);
                    local.Add(balance.Amount, rule.Target, balance.ImportHops);
                    system.Add(balance.Amount, rule.Target, balance.ImportHops);
                }
                var rules = ModAdvancedEconomy.At(orbit);
                if (item >= 0)
                {
                    if (rules.TryGetValue(item, out var rule)) AddRule(rule);
                }
                else foreach (var rule in rules.Values) AddRule(rule);
                if (orbit == station)
                { q.localStock = local.Amount; q.localTarget = local.Target; q.localHops = local.Hops; }
                else if (local.Amount > 0 && local.Target > 0)
                {
                    int competitor = RawPrice(10000, local.Amount, local.Target, q.pressure, local.Hops);
                    q.peerPrice = q.peerPrice == 0 ? competitor : Math.Min(q.peerPrice, competitor);
                    peerStock += local.Amount; peerSurplus += Math.Max(0, local.Amount - local.Target);
                }
            }
            q.stock = system.Amount; q.target = system.Target; q.hops = system.Hops;
            q.peerStock = (int)Math.Min(int.MaxValue, peerStock); q.peerSurplus = (int)Math.Min(int.MaxValue, peerSurplus);
            return q;
        }

        static int MarketPressure(Database database, int station) =>
            ModAdvancedEconomy.SystemPressure(database, Shop.SystemOf(database, station));

        // Only occupied NPC shops need price-only updates. Local stock remains independent.
        internal static void AddSystemMarketRefreshes(HashSet<int> changed)
        {
            if (!ModAdvancedEconomy.DynamicPricing || !AdvancedEconomyLedger.Active || changed.Count == 0 || db == null) return;
            var systems = new HashSet<int>();
            foreach (int station in changed) systems.Add(Shop.SystemOf(db, station));
            if (AdvancedEconomyLedger.LocalActive)
            {
                int station = Session.StationIndex;
                if (station >= 0 && systems.Contains(Shop.SystemOf(db, station)) && LocalParticipates(station)) changed.Add(station);
                return;
            }
            foreach (var player in NetPlayer.All)
                if (player != null && player.IsSpawned && player.InHangar && Shared(player.Station) &&
                    systems.Contains(Shop.SystemOf(db, player.Station))) changed.Add(player.Station);
        }

        // Managed multiplayer commodities retain the authoritative transaction RPC; other
        // goods and hulls retain their existing stock/purchase protocols.
        public static int? NpcMarketPrice(int station, int item, int basis, bool buy)
        {
            if (!ModAdvancedEconomy.DynamicPricing || !ModAdvancedEconomy.Enabled ||
                Shop.UsesPlayerMarketplace(station) || KaamoClub.StorageAt(station) || item == Freelance.Documents)
                return null;
            if (!NetGame.Active && !AdvancedEconomyLedger.LocalActive || CoopCampaign.Active)
                return null;

            var database = Database.Shared;
            if (database == null) return null;
            if (item >= 0) basis = Shop.SystemItemPrice(database, station, item);
            if (basis <= 0) return 0;
            if (AdvancedEconomyLedger.LocalActive)
            {
                EnsureLocalSession();
                if (item >= 0)
                {
                    var own = BuildMarketQuote(database, station, item, basis);
                    if (own.target > 0) return CompetitiveUnitPrice(own, 0, buy, basis);
                }
                return CompetitiveUnitPrice(BuildMarketQuote(database, station, -1, basis), 0, buy, basis, false);
            }
            if (!Shared(station)) return null;
            if (item >= 0 && quotes.TryGetValue((station, item), out var quote))
                return CompetitiveUnitPrice(quote, 0, buy, basis);
            if (quotes.TryGetValue((station, -1), out var market))
                return CompetitiveUnitPrice(market, 0, buy, basis, false);
            return CompetitiveUnitPrice(new MarketQuote { basis = basis, pressure = MarketPressure(database, station) }, 0, buy, basis, false);
        }

        static bool TryTotal(int station, int item, int units, bool buy, out long total)
        {
            total = 0;
            if (!ManagedPricing(station, item) || !quotes.TryGetValue((station, item), out var q) ||
                units < 1 || units > 500) return false;
            // The quote's stock is system-wide, but only the current shop can fulfil the order.
            if (buy && units > (Session.RecentStations.Find(s => s.station == station)?.items.Find(s => s.item == item)?.amount ?? 0)) return false;
            for (int i = 0; i < units; i++)
            {
                int list = CompetitiveUnitPrice(q, buy ? -i : i, buy);
                total += buy ? NetFactionsClient.BuyPrice(station, list) : NetFactionsClient.SellPrice(station, list);
            }
            return true;
        }

        public static string EconomyInfo(int station, int item)
        {
            if (!quotes.TryGetValue((station, item), out var q) ||
                !TryPrice(station, item, true, out int buy) || !TryPrice(station, item, false, out int sell)) return "";
            string supply = q.stock < q.target ? $"Shortage {q.target - q.stock:N0} t" : q.stock > q.target ? $"Surplus {q.stock - q.target:N0} t" : "Balanced";
            return $"Next unit: Buy {buy:N0} / Sell {sell:N0} cr • Local {q.localStock:N0}/{q.localTarget:N0} t • System {q.stock:N0}/{q.target:N0} t • {supply} • War {q.pressure}% • Import {q.hops} hops";
        }

        public static bool RequestPricedTrade(int station, int item, int units, bool buy)
        {
            units = Math.Min(500, units);
            if (!Ready || priceTradePending || !TryTotal(station, item, units, buy, out long quote)) return false;
            bool host = NetGame.IsServer && NetGame.PersistentHost;
            if (!host && !NetProfileClient.CanRequestCompactTrade) return false;
            priceTradePending = true;
            priceTradeStation = station; priceTradeItem = item;
            priceTradeUnits = units; priceTradeBuy = buy; priceTradeQuote = quote;
            priceTradeCompact = !host;
            long request = ++priceTradeSequence;
            if (host) NetState.Instance.EconomyTradeRpc(station, item, units, buy, quote, 0, request);
            else NetState.Instance.EconomyTradeCompactRpc(station, item, units, buy, quote, request,
                NetProfileClient.EconomyRevision, Session.ShipIndex, Session.Credits, Shop.CargoOf(item),
                Math.Max(0, Shop.FreeCargo(NetGame.Db)), Hangar.IsSaleable(item));
            return true;
        }

        internal static void PriceTradeResult(int station, int item, int delta, long credits, string result, long request, bool needsUpload = false)
        {
            if (!priceTradePending || request != priceTradeSequence || station != priceTradeStation || item != priceTradeItem) return;
            priceTradePending = false;
            // Only a refusal before settlement can request an upload. Retry at most once, with
            // a new request sequence and the original quote. Never retry a committed transfer.
            if (needsUpload && priceTradeCompact && delta == 0 && NetPlayer.Local?.InHangar == true && NetPlayer.Local.Station == station)
            {
                priceTradeCompact = false;
                int sequence = NetProfileClient.UploadForStationStorage();
                if (sequence != 0)
                {
                    priceTradePending = true;
                    NetState.Instance.EconomyTradeRpc(station, item, priceTradeUnits, priceTradeBuy, priceTradeQuote, sequence, ++priceTradeSequence);
                    return;
                }
            }
            priceTradeCompact = false;
            if (!(NetGame.IsServer && NetGame.PersistentHost) && delta != 0)
            {
                if (delta > 0) Shop.AddToCargo(item, delta); else Shop.RemoveFromCargo(item, -delta);
                Session.Credits = Math.Max(0L, Session.SaturatingAdd(Session.Credits, credits));
            }
            if (!string.IsNullOrEmpty(result)) NetChat.Notice(result);
            changedStations.Add(station);
            GoF2Remake.UI.UiHooks.RefreshStationCredits?.Invoke();
        }
        static float nextEconomyTick, nextFreightPulse, nextFreightDispatch, nextLocalTrade;
        static bool economyDiagnosticStarted;
        static float nextEconomyDiagnosticWarning;
        static readonly List<Action> pending = new List<Action>();
        // A trade receipt and its stock snapshot often arrive together. Rebuild the hangar
        // once after both have been applied, rather than once per packet.
        static readonly HashSet<int> changedStations = new HashSet<int>();
        /// <summary>A player's: each station's clocks as the last list said (seconds left, -1 = none) and when it arrived.</summary>
        static readonly Dictionary<int, (float at, int reset, int rare)> clocks = new Dictionary<int, (float, int, int)>();
        static readonly Dictionary<int, string> receivedQuotes = new Dictionary<int, string>();
        static readonly Dictionary<int, float> lastCatalogueChange = new Dictionary<int, float>();
        static readonly Dictionary<int, float> nextCatalogueWarning = new Dictionary<int, float>();
        static readonly Dictionary<long, (Action granted, Action refused)> reservations = new Dictionary<long, (Action, Action)>();
        static long Key(int station, int ship) => (long)station << 32 | (uint)ship;

        /// <summary>A station's stock changed here (another player's trade, the reset): its station.</summary>
        public static event Action<int> Changed;

        static bool Ready => NetGame.Active && NetState.Instance != null && NetState.Instance.IsSpawned;

        /// <summary>Is 'station's stock the shared one (in a session, not the owned Kaamo Club's storage)? Not in a co-op
        /// campaign: the story stocks one set for each player (Var Hastra's free starter gear before step 7, Kappa's free
        /// EMP bombs at step 20), so a shared list left the second pilot an empty shop (a Discord report, 2026-11-11).</summary>
        public static bool Shared(int station) => NetGame.Active && !CoopCampaign.Active &&
            !KaamoClub.StorageAt(station) && !Shop.UsesPlayerMarketplace(station);

        /// <summary>A new session: the host's lists start empty.</summary>
        public static void Reset()
        {
            localSave = null;
            NetSaleLedger.Reset();
            stocks.Clear();
            quotes.Clear(); priceTradePending = false;
            nextEconomyTick = nextFreightPulse = nextFreightDispatch = nextLocalTrade = 0;
            economyDiagnosticStarted = false;
            nextEconomyDiagnosticWarning = 0;
            db = null;
            AdvancedEconomyLedger.Reset();
            AdvancedEconomyRoutes.ResetCache();
            pending.Clear();
            changedStations.Clear();
            reservations.Clear();
            clocks.Clear(); receivedQuotes.Clear(); lastCatalogueChange.Clear(); nextCatalogueWarning.Clear();
        }

        /// <summary>The hangar window's footer: seconds to the next re-roll of 'station's shared stock and to its rare goods'
        /// next restock step (-1 = no rare row is short), counted down from the last list; false = no list (yet).</summary>
        public static bool RestockLeft(int station, out float reset, out float rare)
        {
            reset = rare = -1f;
            if (!Shared(station) || !clocks.TryGetValue(station, out var c) || c.reset < 0) return false;
            float gone = Time.unscaledTime - c.at;
            reset = Mathf.Max(0f, c.reset - gone);
            if (c.rare >= 0) rare = Mathf.Max(0f, c.rare - gone);
            return true;
        }

        /// <summary>NetState, every frame: what arrived is applied now (not inside a trade).</summary>
        internal static void Flush()
        {
            if (pending.Count > 0)
            {
                var now = pending.ToArray();
                pending.Clear();
                foreach (var a in now) a();
            }
            if (changedStations.Count == 0) return;
            var changed = new List<int>(changedStations);
            changedStations.Clear();
            foreach (int station in changed) Changed?.Invoke(station);
        }

        // ---- the players --------------------------------------------------------------------------------------

        /// <summary>Shop.EnterStation: ask the host for the shared stock (it replaces this list when it arrives).</summary>
        public static void OnEnterStation(StationStock stock)
        {
            if (AdvancedEconomyLedger.LocalActive)
            {
                EnsureLocalSession();
                ApplyLocalStock(stock);
                return;
            }
            if (!Ready || stock == null || !Shared(stock.station)) return;
            // Nothing to trade until the host's list is here (Apply); the bar's agents stay.
            receivedQuotes.Remove(stock.station);
            lastCatalogueChange.Remove(stock.station);
            nextCatalogueWarning.Remove(stock.station);
            stock.items.Clear();
            stock.ships?.Clear();   // (a traded-in row's mods wait for the list: Apply prunes against it)
            NetState.Instance.StockRequestRpc(stock.station);
        }

        /// <summary>Hangar.Buy / Sell: one unit of 'item' out (-1, bought for 'price') or in (+1).</summary>
        public static void ItemChanged(int station, int item, int delta, int price = 0)
        {
            if (AdvancedEconomyLedger.LocalActive)
            {
                EnsureLocalSession();
                if (LocalParticipates(station) && ModAdvancedEconomy.At(station)?.TryGetValue(item, out var rule) == true && ModAdvancedEconomy.Eligible(db, item))
                {
                    var balance = AdvancedEconomyLedger.Get(station, rule);
                    int before = balance.Amount;
                    AdvancedEconomyLedger.Set(station, rule, balance.Amount + delta, balance.Resale + delta);
                    if (price > 0) LocalNpcActivity.RecordSupplyTrade(station, item, balance.Amount - before);
                }
                return;
            }
            if (!Ready) return;
            if (item == Freelance.Documents)
            {
                // The Stolen goods documents aren't stock: bought, they are gone for the squad (NetMissions.OnStatus).
                if (delta < 0 && Freelance.Active && Freelance.Mission.type == MissionType.StolenGoods && Freelance.Mission.status == 0)
                {
                    Freelance.Mission.status = 1;   // the buyer's own: no documents again in the next list either
                    NetMissions.AddStatus(Freelance.Mission, 1);
                }
                return;
            }
            if (Shared(station)) NetState.Instance.StockItemRpc(station, item, delta, price);
        }

        /// <summary>NetState: the host had no unit left of 'count' units this player bought at 'price' each (someone was first):
        /// back they go, paid back.</summary>
        internal static void ItemRefused(int station, int item, int price, int count = 1) => pending.Add(() =>
        {
            int back = 0;
            for (int n = 0; n < count; n++)
            {
                if (Story.CargoOf(item) > 0) Shop.RemoveFromCargo(item, 1);
                else
                {
                    var mounted = Session.Equipment.Find(e => e.item == item);
                    if (mounted == null) break;   // already sold on: nothing to take back
                    if (mounted.amount > 1) mounted.amount--; else Session.Equipment.Remove(mounted);
                }
                back++;
            }
            if (back == 0) return;
            Session.AddCredits((long)price * back);
            NetChat.Notice(string.Format(Localization.Extra("mpSoldOut", "Sold out: another pilot bought the last {0}."), UI.ItemInfo.ItemName(item)));
            Changed?.Invoke(station);
        });

        /// <summary>Hangar's ship trade: the dealer's row 'ship' is reserved with the host first (another pilot may be buying
        /// it); 'granted' trades, 'refused' tells. Outside a session: at once.</summary>
        public static void ReserveShip(int station, int ship, Action granted, Action refused)
        {
            if (!Ready || !Shared(station)) { granted(); return; }
            reservations[Key(station, ship)] = (granted, refused);
            NetState.Instance.ReserveShipRpc(station, ship);
        }

        /// <summary>NetState: the reservation's answer.</summary>
        internal static void ReserveResult(int station, int ship, bool ok) => pending.Add(() =>
        {
            if (!reservations.TryGetValue(Key(station, ship), out var r)) { if (ok) ShipChanged(station, -1, ship); return; }   // not wanted any more: back
            reservations.Remove(Key(station, ship));
            if (ok) r.granted(); else r.refused();
        });

        /// <summary>Hangar.BuyShip / KeepAndBuyShip: the dealer's row 'removed' became 'added' (-1 = none).</summary>
        public static void ShipChanged(int station, int removed, int added)
        {
            if (!Ready || !Shared(station)) return;
            NetState.Instance.StockShipRpc(station, removed, added);
        }

        /// <summary>NetState: the host's stock of 'station' (Encode): into this player's list for it (between frames).</summary>
        internal static void Apply(int station, string text) => pending.Add(() => ApplyNow(station, text));

        static void ApplyNow(int station, string text)
        {
            var stock = Session.RecentStations.Find(s => s.station == station);
            if (stock == null || !Shared(station)) return;
            Decode(text, out var items, out var ships, out int reset, out int rare);
            var parts = text.Split('|');
            string quotePayload = parts.Length >= 5 ? parts[4] : "";
            // Add the player's private mission documents before comparing the visible catalogue.
            var incoming = new StationStock { station = station, items = items, ships = ships };
            Freelance.OnEnterStation(incoming);
            bool sameItems = SameItemRows(stock.items, items);
            bool sameShips = SameShipRows(stock.ships, ships);
            bool received = receivedQuotes.TryGetValue(station, out string previousQuotes);
            clocks[station] = (Time.unscaledTime, reset, rare);
            if (received && sameItems && sameShips && previousQuotes == quotePayload) return;
            // A clock-only update must not rebuild the entire hangar. However, compare
            // against the actual local rows (not just the last packet) to reconcile trades.
            if (received && (!sameItems || !sameShips))
            {
                float now = Time.unscaledTime;
                if (lastCatalogueChange.TryGetValue(station, out float last) && now - last < 5f &&
                    (!nextCatalogueWarning.TryGetValue(station, out float warn) || now >= warn))
                {
                    int changed = 0, unmanaged = 0;
                    var rules = ModAdvancedEconomy.At(station);
                    var before = new Dictionary<int, int>();
                    foreach (var row in stock.items) if (row != null) before[row.item] = row.amount;
                    foreach (var row in items)
                    {
                        if (!before.TryGetValue(row.item, out int amount) || amount != row.amount)
                        { changed++; if (rules?.ContainsKey(row.item) != true) unmanaged++; }
                        before.Remove(row.item);
                    }
                    foreach (var row in before)
                    { changed++; if (rules?.ContainsKey(row.Key) != true) unmanaged++; }
                    Debug.LogWarning($"[MarketSync] rapid catalogue change: station={station}, seconds={now - last:F2}, changedRows={changed}, unmanagedRows={unmanaged}, dealerChanged={!sameShips}, quotesChanged={previousQuotes != quotePayload}");
                    nextCatalogueWarning[station] = now + 15f;
                }
                lastCatalogueChange[station] = now;
            }
            else if (!received) lastCatalogueChange[station] = Time.unscaledTime;
            receivedQuotes[station] = quotePayload;
            var oldQuotes = new List<(int station, int item)>();
            foreach (var key in quotes.Keys) if (key.station == station) oldQuotes.Add(key);
            foreach (var key in oldQuotes) quotes.Remove(key);
            if (parts.Length >= 5)
                foreach (string entry in parts[4].Split(','))
                {
                    var fields = entry.Split(':');
                    if (fields.Length != 12) continue;
                    var numbers = new int[12];
                    bool valid = true;
                    for (int i = 0; i < numbers.Length; i++)
                        if (!int.TryParse(fields[i], out numbers[i])) { valid = false; break; }
                    if (!valid) continue;
                    quotes[(station, numbers[0])] = new MarketQuote
                    {
                        basis = numbers[1], stock = numbers[2], target = numbers[3], pressure = numbers[4], hops = numbers[5],
                        localStock = numbers[6], localTarget = numbers[7], localHops = numbers[8],
                        peerPrice = numbers[9], peerStock = numbers[10], peerSurplus = numbers[11]
                    };
                }
            stock.items.Clear();
            stock.items.AddRange(items);
            if (stock.ships == null) stock.ships = new List<int>();
            stock.ships.Clear();
            stock.ships.AddRange(ships);
            stock.PruneShipMods();   // the shared list carries no mods: a modded row only this player traded in keeps them
            changedStations.Add(station);
        }

        internal static bool SameItemRows(IReadOnlyList<ItemStack> first, IReadOnlyList<ItemStack> second)
        {
            if (first == null || second == null || first.Count != second.Count) return false;
            for (int i = 0; i < first.Count; i++)
                if (first[i] == null || second[i] == null || first[i].item != second[i].item ||
                    first[i].amount != second[i].amount) return false;
            return true;
        }

        internal static bool SameShipRows(IReadOnlyList<int> first, IReadOnlyList<int> second)
        {
            if (first == null || second == null || first.Count != second.Count) return false;
            for (int i = 0; i < first.Count; i++) if (first[i] != second[i]) return false;
            return true;
        }

        /// <summary>NetMissions: a squadmate bought the documents: gone from this player's list too.</summary>
        internal static void RemoveDocuments(int station)
        {
            var stock = Session.RecentStations.Find(s => s.station == station);
            if (stock == null || stock.items.RemoveAll(r => r.item == Freelance.Documents) == 0) return;
            Changed?.Invoke(station);
        }

        // ---- the host -----------------------------------------------------------------------------------------

        static Entry Get(int station)
        {
            if (stocks.TryGetValue(station, out var e)) return e;
            if (db == null) db = Database.Load();
            e = Make(station, null);
            stocks[station] = e;
            Debug.Log($"[MarketSync] initial catalogue: station={station}, rows={e.items.Count}, dealer={e.ships.Count}, nextRestockSeconds={e.due - Time.unscaledTime:F1}");
            return e;
        }

        /// <summary>A new list for 'station'. With the old one ('old'), its rare goods stay as they are (what is left) and
        /// restock gradually toward the new roll's amounts (UpdateRare) instead of coming back whole.</summary>
        static Entry Make(int station, Entry old)
        {
            var e = new Entry { items = Shop.GenerateItems(db, station), ships = Shop.GenerateShips(db, station) ?? new List<int>(), made = Time.unscaledTime,
                                due = Time.unscaledTime + Shipment(ResetSeconds),
                                rareNext = Time.unscaledTime + RareStepSeconds, rareDue = Time.unscaledTime + Shipment(RareStepSeconds) };
            HostExtras(station, e.items);
            ThinForVat(station, e);
            foreach (var r in e.items) if (IsRare(r.item)) e.rareTarget[r.item] = r.amount;
            if (old == null) { CarryEconomy(station, e); return e; }   // a first list: full
            e.items.RemoveAll(r => IsRare(r.item));
            foreach (var r in old.items)
            {
                if (!IsRare(r.item) || r.amount <= 0) continue;
                int at = e.items.FindIndex(x => x.item > r.item);
                e.items.Insert(at < 0 ? e.items.Count : at, new ItemStack(r.item, r.amount));
                if (old.resale.TryGetValue(r.item, out int resold)) e.resale[r.item] = Math.Min(resold, r.amount);
            }
            e.rareNext = old.rareNext;
            e.rareDue = old.rareDue;
            CarryEconomy(station, e);
            return e;
        }

        // Only explicitly managed commodity rows survive the normal shipment replacement.
        // The remaining goods and dealer ships still use the vanilla generator and rare-goods clock.
        static void CarryEconomy(int station, Entry entry)
        {
            if (!AdvancedEconomyLedger.Active) return;
            var rules = ModAdvancedEconomy.At(station);
            if (rules == null) return;
            foreach (var rule in rules.Values)
            {
                entry.rareTarget.Remove(rule.Item);
                entry.items.RemoveAll(r => r.item == rule.Item);
                entry.resale.Remove(rule.Item);
                if (!ModAdvancedEconomy.Eligible(db, rule.Item)) continue;
                var balance = AdvancedEconomyLedger.Get(station, rule);
                SetEconomyRow(entry, rule.Item, balance.Amount);
                if (balance.Resale > 0) entry.resale[rule.Item] = balance.Resale;
            }
        }

        static void SetEconomyRow(Entry entry, int item, int amount)
        {
            var row = entry.items.Find(r => r.item == item);
            if (amount <= 0)
            {
                if (row != null) entry.items.Remove(row);
                entry.resale.Remove(item);
                return;
            }
            if (row != null) row.amount = amount;
            else
            {
                int at = entry.items.FindIndex(r => r.item > item);
                entry.items.Insert(at < 0 ? entry.items.Count : at, new ItemStack(item, amount));
            }
            if (entry.resale.TryGetValue(item, out int resale) && resale > amount) entry.resale[item] = amount;
        }

        static void EnsureLocalSession()
        {
            if (!ReferenceEquals(localSave, Session.ScriptData))
            {
                Reset();
                localSave = Session.ScriptData;
            }
            db = Database.Shared;
        }

        static bool LocalParticipates(int station) => !Shop.UsesPlayerMarketplace(station) && !KaamoClub.StorageAt(station) &&
            (ModAdvancedEconomy.SimulateUnvisitedStations || Session.VisitedStations.Contains(station) || station == Session.StationIndex);

        internal static bool RefreshEmergencySupply(NpcResponseBoard board, Database database, Func<int, bool> docked)
        {
            const int deliveryWindow = 120;
            bool local = AdvancedEconomyLedger.LocalActive;
            bool enabled = ModAdvancedEconomy.RegionalTrade && AdvancedEconomyLedger.Active &&
                (local || (NetProfiles.Enabled && ModAdvancedEconomy.DynamicPricing && AdvancedEconomyLedger.CanJournal &&
                    !NetPlayerStations.ProfileWritesBlocked));
            float now = local ? Time.time : Time.unscaledTime;
            bool Market(int station) => enabled && !Shop.UsesPlayerMarketplace(station) && !KaamoClub.StorageAt(station) &&
                (local ? LocalParticipates(station) : ModAdvancedEconomy.SimulateUnvisitedStations || stocks.ContainsKey(station));
            int secondsToEconomy = nextEconomyTick <= 0 ? ModAdvancedEconomy.TickSeconds : Mathf.CeilToInt(Mathf.Max(0, nextEconomyTick - now));
            var soon = enabled ? AdvancedEconomyLedger.IncomingForSupply(database, Market, deliveryWindow, secondsToEconomy) :
                new Dictionary<(int, int), int>();
            int dispatch = AdvancedEconomyLedger.IndependentFreightClock ? ModAdvancedEconomy.FreightDispatchSeconds : ModAdvancedEconomy.TickSeconds;
            return board.RefreshSupply(database, now, Math.Max(deliveryWindow, dispatch), Market, docked, soon);
        }

        static void ApplyLocalStock(StationStock stock)
        {
            if (stock == null || !LocalParticipates(stock.station)) return;
            var rules = ModAdvancedEconomy.At(stock.station);
            if (rules == null) return;
            foreach (var rule in rules.Values)
            {
                if (!ModAdvancedEconomy.Eligible(db, rule.Item)) continue;
                stock.items.RemoveAll(r => r.item == rule.Item);
                int amount = AdvancedEconomyLedger.Get(stock.station, rule).Amount;
                if (amount > 0) Shop.InsertStock(stock, new ItemStack(rule.Item, amount));
            }
        }

        public static void TickLocal()
        {
            if (!AdvancedEconomyLedger.LocalActive || Time.timeScale <= 0f || Modding.ModBuilder.Active) return;
            EnsureLocalSession();
            TickEconomy(null);
        }

        internal static void SaveLocal()
        {
            if (!AdvancedEconomyLedger.LocalActive) return;
            EnsureLocalSession();
            AdvancedEconomyLedger.Flush(true);
        }

        // One batch for the entire configured network; unopened shops need no generated dealer or item lists.
        static void TickEconomy(NetState state)
        {
            if (!ModAdvancedEconomy.Enabled) return;
            bool local = state == null;
            float now = local ? Time.time : Time.unscaledTime;
            bool active = AdvancedEconomyLedger.Active;
            bool blocked = !local && NetPlayerStations.ProfileWritesBlocked;
            if (!active || blocked || !AdvancedEconomyLedger.RetryFreightLosses())
            {
                if (now >= nextEconomyDiagnosticWarning)
                {
                    nextEconomyDiagnosticWarning = now + 60f;
                    Debug.LogWarning($"[AdvancedEconomy] paused: ledgerActive={active}, profileWritesBlocked={blocked}, profiles={NetProfiles.Enabled}");
                }
                return;
            }
            if (!economyDiagnosticStarted)
            {
                economyDiagnosticStarted = true;
                int stations = 0, rows = 0;
                foreach (int station in ModAdvancedEconomy.Stations)
                { stations++; rows += ModAdvancedEconomy.At(station)?.Count ?? 0; }
                Debug.Log($"[AdvancedEconomy] active: stations={stations}, rows={rows}, tickSeconds={ModAdvancedEconomy.TickSeconds}, saved={ModAdvancedEconomy.SaveInventory}, pricing={ModAdvancedEconomy.DynamicPricing}, freight={ModAdvancedEconomy.PhysicalFreight}");
                if (rows == 0) Debug.LogWarning("[AdvancedEconomy] no managed stock rules; NPC commodity stock remains vanilla.");
            }
            bool freightClock = AdvancedEconomyLedger.IndependentFreightClock;
            if (nextEconomyTick <= 0) nextEconomyTick = now + ModAdvancedEconomy.TickSeconds;
            if (freightClock && nextFreightPulse <= 0) nextFreightPulse = now + 1f;
            if (freightClock && nextFreightDispatch <= 0) nextFreightDispatch = now + ModAdvancedEconomy.FreightDispatchSeconds;
            if (ModAdvancedEconomy.LocalOrbitTrade && nextLocalTrade <= 0) nextLocalTrade = now + ModAdvancedEconomy.LocalTradeSeconds;
            bool localTradeDue = ModAdvancedEconomy.LocalOrbitTrade && now >= nextLocalTrade;
            bool economyDue = now >= nextEconomyTick;
            bool freightDue = freightClock && now >= nextFreightPulse;
            bool dispatchDue = freightClock && now >= nextFreightDispatch;
            if (economyDue || freightDue || dispatchDue || localTradeDue)
            {
                if (localTradeDue) nextLocalTrade = now + ModAdvancedEconomy.LocalTradeSeconds;
                if (economyDue) nextEconomyTick = now + ModAdvancedEconomy.TickSeconds;
                if (freightDue) nextFreightPulse = now + 1f;
                if (dispatchDue) nextFreightDispatch = now + ModAdvancedEconomy.FreightDispatchSeconds;
                if (db == null) db = Database.Load();
                bool Participates(int station) => !Shop.UsesPlayerMarketplace(station) && !KaamoClub.StorageAt(station) &&
                    (local ? LocalParticipates(station) : ModAdvancedEconomy.SimulateUnvisitedStations || stocks.ContainsKey(station));
                var pressures = new Dictionary<int, int>();
                int Pressure(int station)
                {
                    if (!pressures.TryGetValue(station, out int p))
                        pressures[station] = p = ModAdvancedEconomy.Pressure(db, station);
                    return p;
                }
                var changed = new HashSet<int>();
                if (dispatchDue || economyDue) AdvancedEconomyLedger.TickLife(db);
                if (freightDue) AdvancedEconomyLedger.TickMining(db, Participates, changed);
                if (economyDue) AdvancedEconomyLedger.PrepareMiningBatches(db, Participates);
                var diagnosticTimer = economyDue || dispatchDue ? System.Diagnostics.Stopwatch.StartNew() : null;
                int diagnosticRows = 0, diagnosticShort = 0, diagnosticEmpty = 0;
                long diagnosticNetFlow = 0;
                if (economyDue) foreach (int station in ModAdvancedEconomy.Stations)
                {
                    if (!Participates(station)) continue;
                    foreach (var rule in ModAdvancedEconomy.At(station).Values)
                    {
                        if (!ModAdvancedEconomy.Eligible(db, rule.Item)) continue;
                        var balance = AdvancedEconomyLedger.Get(station, rule);
                        int next = rule.Advance(balance.Amount, ModAdvancedEconomy.Production && AdvancedEconomyLedger.LifeAllowsProduction(db, station, rule.Item), ModAdvancedEconomy.Consumption, Pressure(station));
                        diagnosticRows++;
                        if (next < rule.Target) diagnosticShort++;
                        if (next == 0) diagnosticEmpty++;
                        diagnosticNetFlow += (long)next - balance.Amount;
                        if (next == balance.Amount) continue;
                        int before = balance.Amount;
                        AdvancedEconomyLedger.Set(station, rule, next, balance.Resale);
                        if (next > before) balance.ImportHops = (int)Math.Round((long)before * balance.ImportHops / (double)next);
                        changed.Add(station);
                    }
                }
                if (localTradeDue) AdvancedEconomyLedger.TickLocalOrbitTrade(db, Participates, changed);
                if (local && (economyDue || dispatchDue)) PirateReports.Refresh(db);
                var graph = ModAdvancedEconomy.RegionalTrade && (economyDue || freightDue || dispatchDue) ? AdvancedEconomyRoutes.Cached(db) : null;
                var incoming = economyDue || freightDue || dispatchDue
                    ? AdvancedEconomyLedger.TickTrade(db, Participates, Pressure, changed, graph,
                        advance: freightClock ? freightDue : economyDue, dispatch: freightClock ? dispatchDue : economyDue)
                    : null;
                if (economyDue && !local)
                {
                    var autoGraph = ModAdvancedEconomy.AutomaticRoutes ? graph : null;
                    TickPlayerMarket(Participates, Pressure, changed, incoming, autoGraph);
                    TickNpcConstruction(Participates, Pressure, changed, autoGraph);
                }
                // Price-only refreshes are needed for open shops; undocked shops
                // get a fresh quote on their next request. Actual stock mutations
                // still update every affected generated shop below.
                if (economyDue && !local && ModAdvancedEconomy.DynamicPricing)
                    foreach (var player in NetPlayer.All)
                        if (player != null && player.IsSpawned && player.InHangar &&
                            stocks.ContainsKey(player.Station) && Shared(player.Station))
                            changed.Add(player.Station);
                AddSystemMarketRefreshes(changed);
                foreach (int station in changed)
                    if (local)
                    {
                        var stock = Session.RecentStations.Find(s => s.station == station);
                        if (stock != null) { ApplyLocalStock(stock); Changed?.Invoke(station); }
                    }
                    else if (stocks.TryGetValue(station, out var entry))
                    {
                        CarryEconomy(station, entry);
                        state.BroadcastStock(station);
                    }
                if (diagnosticTimer != null)
                {
                    diagnosticTimer.Stop();
                    Debug.Log($"[AdvancedEconomy] tick: productionDue={economyDue}, dispatchDue={dispatchDue}, rows={diagnosticRows}, preTradeShort={diagnosticShort}, preTradeEmpty={diagnosticEmpty}, netLocalFlow={diagnosticNetFlow}, changedStations={changed.Count}, ms={diagnosticTimer.Elapsed.TotalMilliseconds:F2}");
                }
            }
            AdvancedEconomyLedger.Flush();
        }

        // Supply only from surplus, after ordinary NPC routes and procurement have run.
        static void TickNpcConstruction(Func<int, bool> participates, Func<int, int> pressureAt, HashSet<int> changed, AdvancedEconomyRoutes graph)
        {
            if (!ModAdvancedEconomy.NpcConstructionSupply || !NetProfiles.Enabled ||
                NetPlayerStations.ProfileWritesBlocked || !AdvancedEconomyLedger.CanJournal ||
                NetPlayerStations.Stations == null) return;
            int remaining = ModAdvancedEconomy.NpcConstructionUnits;
            var sources = new List<int>(ModAdvancedEconomy.Stations);
            sources.Sort();
            var projects = new List<PlayerStationRecord>(NetPlayerStations.Stations);
            projects.Sort((a, b) => (a?.id ?? int.MaxValue).CompareTo(b?.id ?? int.MaxValue));
            foreach (var project in projects)
            {
                if (project?.buyOrders == null || project.retired || project.destroyed || project.wreckClaimOpen ||
                    project.offeredForClaimUtc > 0) continue;
                foreach (var order in new List<PlayerStationBuyOrder>(project.buyOrders))
                {
                    if (order == null || order.remaining <= 0 || order.unitPrice <= 0 ||
                        !ModAdvancedEconomy.Eligible(db, order.item)) continue;
                    foreach (int station in sources)
                    {
                        if (remaining <= 0 || NetPlayerStations.ProfileWritesBlocked) return;
                        if (order.remaining <= 0 || project.buyOrders == null || !project.buyOrders.Contains(order)) break;
                        if (!participates(station) || !ModAdvancedEconomy.At(station).TryGetValue(order.item, out var rule)) continue;
                        int system = Shop.SystemOf(db, station);
                        int distance = system == project.system ? 0 : graph?.Distance(system, project.system) ?? -1;
                        if (distance < 0 || distance > ModAdvancedEconomy.MaxAutoHops) continue;
                        var balance = AdvancedEconomyLedger.Get(station, rule);
                        int count = ModAdvancedEconomy.ConstructionSupplyAmount(balance.Amount, rule.Target,
                            order.remaining, NetPlayerStations.NpcConstructionRemaining(project, order.item), remaining);
                        if (count == 0) continue;
                        bool aggregate = ModAdvancedEconomy.DynamicPricing;
                        int basis = aggregate ? Shop.SystemItemPrice(db, station, rule.Item) : Shop.PriceList(db, station, new[] { rule.Item })[0];
                        int pressure = aggregate ? MarketPressure(db, station) : pressureAt(station);
                        var quote = aggregate ? BuildMarketQuote(db, station, rule.Item, basis) : default;
                        // The order covers the source's competitive marginal quote plus delivery distance.
                        while (count > 0 && order.unitPrice < (aggregate
                            ? CompetitiveUnitPrice(quote, 1 - count, true, deliveryHops: distance)
                            : UnitPrice(basis, balance.Amount - count + 1, rule.Target, pressure, balance.ImportHops + distance, true))) count--;
                        if (count == 0 || basis <= 0) continue;
                        int old = balance.Amount, resale = balance.Resale, hops = balance.ImportHops;
                        int shipped = NetPlayerStations.SupplyNpcConstruction(project, order, count,
                            () => AdvancedEconomyLedger.Set(station, rule, old - count, Math.Max(0, resale - count)),
                            () => { AdvancedEconomyLedger.Set(station, rule, old, resale); balance.ImportHops = hops; });
                        if (shipped > 0) { changed.Add(station); remaining -= shipped; }
                    }
                }
            }
        }

        // Player listings supply local NPC demand only after the ordinary shipment pass.
        // This cannot touch personal storage, factories, ships, or construction escrow.
        static void TickPlayerMarket(Func<int, bool> participates, Func<int, int> pressureAt, HashSet<int> changed,
            IReadOnlyDictionary<(int station, int item), int> incoming, AdvancedEconomyRoutes graph)
        {
            if (!ModAdvancedEconomy.PlayerMarketTrade || !NetProfiles.Enabled ||
                NetPlayerStations.ProfileWritesBlocked || !AdvancedEconomyLedger.CanJournal ||
                NetPlayerStations.Stations == null) return;
            long budget = ModAdvancedEconomy.PlayerMarketBudget;
            int remainingUnits = ModAdvancedEconomy.PlayerMarketUnits;
            if (budget <= 0 || remainingUnits <= 0) return;
            // Regional automatic routing also opts in to abstract cross-system procurement.
            var markets = new List<PlayerStationRecord>(NetPlayerStations.Stations);
            markets.Sort((a, b) => (a?.id ?? int.MaxValue).CompareTo(b?.id ?? int.MaxValue));
            // Snapshot and sort each reachable market at most once per procurement pass.
            // Listing objects remain live: successful purchases reduce their amounts and
            // the settlement path still checks membership before transferring escrow.
            var byMarket = new Dictionary<PlayerStationRecord, Dictionary<int, List<PlayerStationListing>>>();
            foreach (int station in ModAdvancedEconomy.Stations)
            {
                if (!participates(station)) continue;
                int system = Shop.SystemOf(db, station);
                foreach (var rule in ModAdvancedEconomy.At(station).Values)
                {
                    if (!ModAdvancedEconomy.Eligible(db, rule.Item)) continue;
                    var balance = AdvancedEconomyLedger.Get(station, rule);
                    incoming.TryGetValue((station, rule.Item), out int reserved);
                    if (balance.Amount + reserved >= rule.Target) continue;
                    bool aggregate = ModAdvancedEconomy.DynamicPricing;
                    int basis = aggregate ? Shop.SystemItemPrice(db, station, rule.Item) : Shop.PriceList(db, station, new[] { rule.Item })[0];
                    int pressure = aggregate ? MarketPressure(db, station) : pressureAt(station);
                    foreach (var market in markets)
                    {
                        if (market == null || !market.npcEconomyPurchases || market.listings == null) continue;
                        int distance = market.system == system ? 0 : graph?.Distance(market.system, system) ?? -1;
                        if (distance < 0 || distance > ModAdvancedEconomy.MaxAutoHops) continue;
                        if (!byMarket.TryGetValue(market, out var byItem))
                        {
                            byMarket[market] = byItem = new Dictionary<int, List<PlayerStationListing>>();
                            var sorted = new List<PlayerStationListing>(market.listings);
                            sorted.Sort((a, b) => (a?.unitPrice ?? long.MaxValue).CompareTo(b?.unitPrice ?? long.MaxValue));
                            foreach (var offer in sorted)
                            {
                                if (offer == null) continue;
                                if (!byItem.TryGetValue(offer.item, out var offers))
                                    byItem[offer.item] = offers = new List<PlayerStationListing>();
                                offers.Add(offer);
                            }
                        }
                        if (!byItem.TryGetValue(rule.Item, out var listings)) continue;
                        foreach (var listing in listings)
                        {
                            if (listing.amount <= 0) continue;
                            int need = Math.Min(remainingUnits, rule.Target - balance.Amount - reserved);
                            if (need <= 0) break;
                            // Earlier purchases may have changed the system price; re-read before each settlement.
                            int ceiling = aggregate
                                ? CompetitiveUnitPrice(BuildMarketQuote(db, station, rule.Item, basis), 0, true, marginal: false)
                                : RawPrice(basis, balance.Amount, rule.Target, pressure, balance.ImportHops);
                            int old = balance.Amount, resale = balance.Resale, hops = balance.ImportHops;
                            int count = NetPlayerStations.PurchaseForNpcEconomy(market, listing, need, ceiling, budget,
                                units =>
                                {
                                    AdvancedEconomyLedger.Set(station, rule, old + units, resale + units);
                                    balance.ImportHops = (int)Math.Round(((long)old * hops + (long)units * distance) / (double)(old + units));
                                },
                                () =>
                                {
                                    AdvancedEconomyLedger.Set(station, rule, old, resale);
                                    balance.ImportHops = hops;
                                }, out long spent);
                            if (count > 0) { changed.Add(station); budget -= spent; remainingUnits -= count; }
                            if (NetPlayerStations.ProfileWritesBlocked || budget <= 0 || remainingUnits <= 0) return;
                        }
                    }
                }
            }
        }

        /// <summary>A faction station's VAT thins its goods: every row keeps (100 - rate) % of its units (at least 1), the dealer
        /// keeps that share of its ships (NetFactions.VatAt).</summary>
        static void ThinForVat(int station, Entry e)
        {
            int rate = NetFactions.VatAt(station);
            if (rate <= 0) return;
            float keep = (100 - rate) / 100f;
            foreach (var r in e.items) if (r.amount > 1) r.amount = Math.Max(1, Mathf.RoundToInt(r.amount * keep));
            int ships = Mathf.RoundToInt(e.ships.Count * keep);
            while (e.ships.Count > ships) e.ships.RemoveAt(UnityEngine.Random.Range(0, e.ships.Count));
        }

        static bool IsRare(int item)
        {
            var it = db != null ? db.Item(item) : null;
            return it != null && it.TypeId == 4 && it.maxPrice >= RarePrice;
        }

        /// <summary>Every RareStepSeconds: each rare row short of its target gets a third of the target back (at least 1).
        /// True = the list changed.</summary>
        static bool UpdateRare(Entry e)
        {
            if (Time.unscaledTime < e.rareDue) return false;
            e.rareNext = Time.unscaledTime + RareStepSeconds;
            e.rareDue = Time.unscaledTime + Shipment(RareStepSeconds);
            bool changed = false;
            foreach (var kv in e.rareTarget)
            {
                if (kv.Value <= 0) continue;
                var row = e.items.Find(r => r.item == kv.Key);
                int have = row != null ? row.amount : 0;
                if (have >= kv.Value) continue;
                int add = Math.Min(kv.Value - have, Math.Max(1, (kv.Value + RareSteps - 1) / RareSteps));
                if (row != null) row.amount += add;
                else
                {
                    int at = e.items.FindIndex(r => r.item > kv.Key);
                    e.items.Insert(at < 0 ? e.items.Count : at, new ItemStack(kv.Key, add));
                }
                changed = true;
            }
            return changed;
        }

        /// <summary>Story.OnDocked's stock extras that aren't about one player, in the shared list (a player's own copy would be
        /// replaced by it): the deep science stations' and the battlestation's energy cells (the single-player rule gives them for a nearly empty hold: here always, so
        /// nobody is stranded in a gateless system).</summary>
        static void HostExtras(int station, List<ItemStack> items)
        {
            void Add(int item, int amount)
            {
                var row = items.Find(r => r.item == item);
                if (row != null) { row.amount += amount; return; }
                int at = items.FindIndex(r => r.item > item);
                items.Insert(at < 0 ? items.Count : at, new ItemStack(item, amount));
            }
            if ((station == 10 || station == 100 || station == 101) && !items.Exists(r => r.item == GalaxyMap.EnergyCellItem)) Add(GalaxyMap.EnergyCellItem, 10);
        }

        /// <summary>A dealer ship's reservation: taken from the host's list (false = none left: another pilot has it).</summary>
        internal static bool HostReserveShip(int station, int ship, out object shipment)
        {
            shipment = null;
            if (Shop.UsesPlayerMarketplace(station)) return false;
            var e = Get(station);
            int row = e.ships.IndexOf(ship);
            if (row < 0) return false;
            e.ships.RemoveAt(row);
            shipment = e.shipment;
            return true;
        }

        /// <summary>The stock of 'station' (made now if there is none), encoded for the RPC.</summary>
        internal static string HostGet(int station)
        {
            if (Shop.UsesPlayerMarketplace(station)) return "||0|-1";
            var e = Get(station);
            if (ModAdvancedEconomy.DynamicPricing && AdvancedEconomyLedger.Active) CarryEconomy(station, e);
            return Encode(e, station);
        }

        internal static bool HostManagedPricing(int station, int item) =>
            AdvancedEconomyLedger.Active && NetProfiles.Enabled && ModAdvancedEconomy.DynamicPricing &&
            !Shop.UsesPlayerMarketplace(station) && !KaamoClub.StorageAt(station) &&
            ModAdvancedEconomy.At(station)?.ContainsKey(item) == true;

        internal static string HostPricedTrade(ulong client, int station, int item, int units, bool buy, long expected,
            int uploadSequence, out int delta, out long credits, bool compactValidated = false)
        {
            delta = 0; credits = 0;
            if (!HostManagedPricing(station, item) || !NetProfiles.Controls(client) ||
                NetPlayerStations.ProfileWritesBlocked || !AdvancedEconomyLedger.CanJournal ||
                !(NetGame.PersistentHost && client == NetGame.LocalId) && !compactValidated && !NetProfiles.ConsumeActionUpload(client, uploadSequence))
                return "Economy unavailable or profile not synchronized. Try again.";
            var pilot = NetSquad.Find(client);
            string account = NetProfiles.AccountOf(client);
            if (pilot == null || !NetGuard.DockedAt(client, station) || string.IsNullOrEmpty(account) ||
                units < 1 || units > 500) return "Invalid commodity trade.";
            var entry = Get(station);
            if (!ModAdvancedEconomy.Eligible(db, item) || !NetProfiles.EconomySaleable(client, item))
                return "This commodity cannot be traded.";
            var rule = ModAdvancedEconomy.At(station)[item];
            var balance = AdvancedEconomyLedger.Get(station, rule);
            int basis = Shop.SystemItemPrice(db, station, item);
            var quote = BuildMarketQuote(db, station, item, basis);
            if (buy && (units > balance.Amount || units > NetProfiles.WreckSalvageCargoRoom(pilot, account)))
                return "Not enough stock or cargo capacity.";
            if (!buy && (units > rule.Maximum - balance.Amount || units > NetProfiles.CargoAmount(account, item)))
                return "Not enough cargo or station capacity.";
            long total = 0, tax = 0;
            string faction = null;
            for (int i = 0; i < units; i++)
            {
                int list = CompetitiveUnitPrice(quote, buy ? -i : i, buy);
                total += NetFactions.EconomyPrice(client, station, list, buy, buy && i >= balance.Resale ? 1 : 0,
                    out string owner, out long unitTax);
                if (unitTax > 0) { faction = owner; tax += unitTax; }
            }
            if (total != expected) return "The market price has changed. Review the new quote.";
            if (buy && NetProfiles.CreditAmount(account) < total) return "Not enough credits.";
            int old = balance.Amount, oldResale = balance.Resale;
            int moved = buy ? units : -units;
            long creditChange = buy ? -total : total;
            AdvancedEconomyLedger.Set(station, rule, old - moved, buy ? Math.Max(0, oldResale - units) : oldResale + units);
            if (!NetPlayerStations.CommitEconomyTrade(account, item, moved, creditChange, faction, tax, AdvancedEconomyLedger.Snapshot(), registryUnchanged: true))
            {
                AdvancedEconomyLedger.Set(station, rule, old, oldResale);
                return "Trade could not be journalled. No transfer was committed.";
            }
            CarryEconomy(station, entry);
            delta = moved; credits = creditChange;
            return $"{(buy ? "Purchased" : "Sold")} {units:N0} t for {total:N0} credits.";
        }

        /// <summary>One unit of 'item' bought (-1) or sold (+1) at 'station'; false = refused (no unit left to buy). (The
        /// clients only send what their own game shares: no Kaamo check here, the host's club isn't theirs.)</summary>
        /// <summary>The host's stock row changes by 'delta' units (a sale +, a purchase -; several at once from a shop's
        /// Buy all / Sell all, Hangar.EndBatch). Returns the units done: a purchase gets only what the row still has (another
        /// pilot may have bought some first); the caller refuses the rest.</summary>
        /// 'vatUnits' = the bought units that carry a faction station's VAT: not those players sold into the row (resale).
        internal static int HostStockAmount(int station, int item) =>
            Get(station).items.Find(row => row.item == item)?.amount ?? 0;

        internal static int HostItem(int station, int item, int delta, out int vatUnits)
        {
            vatUnits = 0;
            if (delta == 0 || Shop.UsesPlayerMarketplace(station)) return 0;
            var e = Get(station);
            var row = e.items.Find(r => r.item == item);
            if (delta < 0)
            {
                if (row == null || row.amount <= 0) return 0;   // another pilot bought the last one
                int granted = Math.Min(row.amount, -delta);
                row.amount -= granted;
                if (row.amount <= 0) e.items.Remove(row);
                e.resale.TryGetValue(item, out int resold);
                int fromResale = Math.Min(resold, granted);
                if (fromResale > 0) e.resale[item] = resold - fromResale;
                vatUnits = granted - fromResale;
                var buyRules = AdvancedEconomyLedger.Active ? ModAdvancedEconomy.At(station) : null;
                if (buyRules != null && buyRules.TryGetValue(item, out var buyRule))
                    AdvancedEconomyLedger.Set(station, buyRule, row.amount, resold - fromResale);
                return granted;
            }
            if (Shop.NotInSession(db, item)) return delta;   // a time extender sold: paid for, not on sale (Shop.NotInSession)
            var managed = AdvancedEconomyLedger.Active ? ModAdvancedEconomy.At(station) : null;
            if (managed != null && managed.TryGetValue(item, out var rule))
            {
                if (!ModAdvancedEconomy.Eligible(db, item)) return delta;
                int have = row?.amount ?? 0;
                int retained = (int)Math.Min((long)delta, Math.Max(0, rule.Maximum - have));
                if (retained > 0)
                {
                    SetEconomyRow(e, item, have + retained);
                    e.resale.TryGetValue(item, out int resoldUnits);
                    e.resale[item] = Math.Min(have + retained, resoldUnits + retained);
                    AdvancedEconomyLedger.Set(station, rule, have + retained, e.resale[item]);
                }
                // As with vanilla's row cap, overflow is sold but does not grow public stock.
                return delta;
            }
            e.resale.TryGetValue(item, out int sold);
            e.resale[item] = (int)Math.Min((long)sold + delta, MaxRowAmount);
            if (row != null) row.amount = Math.Min(row.amount + delta, MaxRowAmount);   // a seller can't grow a row without end
            else
            {
                int at = e.items.FindIndex(r => r.item > item);
                e.items.Insert(at < 0 ? e.items.Count : at, new ItemStack(item, Math.Min(delta, MaxRowAmount)));   // item index order, like Shop
            }
            return delta;
        }

        /// <summary>A reserved hull has already left the dealer. Only put back a return from this shipment, or a trade-in.</summary>
        internal static bool HostShip(int station, int added, object returning = null)
        {
            if (added < 0 || Shop.UsesPlayerMarketplace(station)) return false;
            var e = Get(station);
            if ((returning != null && returning != e.shipment) || e.ships.Count >= MaxShips) return false;
            e.ships.Add(added);
            return true;
        }

        /// <summary>The most units of one item and the most dealer ships the host keeps for a station (the generator's are
        /// far fewer; trades beyond them don't grow the list sent to everyone docked there).</summary>
        const int MaxRowAmount = 100000, MaxShips = 32;

        /// <summary>NetState's sweep: every stock whose shipment is due (Entry.due) is made again (its rare goods kept, Make), the rare
        /// rows restock a step (UpdateRare); the changed lists go to the players docked there.</summary>
        internal static void HostTick(NetState state)
        {
            TickEconomy(state);
            if (stocks.Count == 0) return;
            List<int> expired = null, restocked = null, playerStations = null;
            foreach (var kv in stocks)
            {
                if (Shop.UsesPlayerMarketplace(kv.Key)) (playerStations ??= new List<int>()).Add(kv.Key);
                else if (Time.unscaledTime >= kv.Value.due) (expired ??= new List<int>()).Add(kv.Key);
                else if (UpdateRare(kv.Value)) (restocked ??= new List<int>()).Add(kv.Key);
            }
            if (playerStations != null)
                foreach (int station in playerStations) stocks.Remove(station);
            if (expired != null)
                foreach (int station in expired)
                {
                    var previous = stocks[station];
                    stocks[station] = Make(station, previous);   // the rare and managed goods carried over
                    Debug.Log($"[MarketSync] full restock: station={station}, previousAgeSeconds={Time.unscaledTime - previous.made:F1}, nextRestockSeconds={stocks[station].due - Time.unscaledTime:F1}");
                    state.BroadcastStock(station);
                }
            if (restocked != null)
                foreach (int station in restocked) state.BroadcastStock(station);
        }

        // ---- the wire format: "item:amount,...|ship,..." --------------------------------------------------------

        static string Encode(Entry e, int station)
        {
            var sb = new StringBuilder();
            foreach (var r in e.items)
            {
                if (r.amount <= 0) continue;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(r.item).Append(':').Append(r.amount);
            }
            sb.Append('|');
            for (int i = 0; i < e.ships.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(e.ships[i]);
            }
            // "|reset|rare": the seconds to the next re-roll and the next rare step as scheduled (-1 when no rare row is short);
            // the real ones (due, rareDue) vary, so a shipment can come early or late.
            int reset = Mathf.Max(0, Mathf.CeilToInt(e.made + ResetSeconds - Time.unscaledTime));
            bool rareShort = false;
            foreach (var kv in e.rareTarget)
            {
                if (kv.Value <= 0) continue;
                var row = e.items.Find(r => r.item == kv.Key);
                if (row == null || row.amount < kv.Value) { rareShort = true; break; }
            }
            int rare = rareShort ? Mathf.Max(0, Mathf.CeilToInt(e.rareNext - Time.unscaledTime)) : -1;
            sb.Append('|').Append(reset).Append('|').Append(rare);
            if (ModAdvancedEconomy.DynamicPricing && AdvancedEconomyLedger.Active)
            {
                sb.Append('|');
                void AppendQuote(int item, MarketQuote q)
                {
                    sb.Append(item).Append(':').Append(q.basis).Append(':').Append(q.stock).Append(':')
                        .Append(q.target).Append(':').Append(q.pressure).Append(':').Append(q.hops).Append(':')
                        .Append(q.localStock).Append(':').Append(q.localTarget).Append(':').Append(q.localHops).Append(':')
                        .Append(q.peerPrice).Append(':').Append(q.peerStock).Append(':').Append(q.peerSurplus);
                }
                AppendQuote(-1, BuildMarketQuote(db, station, -1, 10000));
                foreach (var pair in SystemSupplies(db, station))
                {
                    sb.Append(',');
                    AppendQuote(pair.Key, BuildMarketQuote(db, station, pair.Key, Shop.SystemItemPrice(db, station, pair.Key)));
                }
            }
            return sb.ToString();
        }

        static void Decode(string text, out List<ItemStack> items, out List<int> ships, out int reset, out int rare)
        {
            items = new List<ItemStack>();
            ships = new List<int>();
            reset = rare = -1;
            if (string.IsNullOrEmpty(text)) return;
            var parts = text.Split('|');
            foreach (var one in parts[0].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = one.Split(':');
                if (kv.Length == 2 && int.TryParse(kv[0], out int item) && int.TryParse(kv[1], out int amount)) items.Add(new ItemStack(item, amount));
            }
            if (parts.Length < 2) return;
            foreach (var one in parts[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(one, out int ship)) ships.Add(ship);
            if (parts.Length >= 4 && int.TryParse(parts[2], out int r1) && int.TryParse(parts[3], out int r2)) { reset = r1; rare = r2; }
        }
    }
}
