// NetFactionsClient.cs
// Remake-only: a player's side of the factions (NetFactions): who holds which station (NetState.Claims, read again when it
// changes) for the star map, the station's header and the orbit information; the faction bank's deposits (the server asks,
// the game pays from its credits and answers) and payouts; the home station a destroyed member respawns at
// (NetPlayer.FactionHome). Phase 3: the sieges (NetState.Sieges: who may fire at whom in a besieged orbit, the HUD's
// banner), the toll this pilot paid for the current visit (TollStation, shown to the others by NetPlayer), the station
// defence's verdict on a pilot (Relation: the held station's own race's fighters), and the trade cut (BuyPrice).

using System.Collections.Generic;
using GoF2Remake.Data;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NetFactionsClient
    {
        static string parsedFrom;
        static readonly Dictionary<int, (string tag, string name)> owners = new Dictionary<int, (string, string)>();
        static readonly Dictionary<int, int> vats = new Dictionary<int, int>();   // station -> the holder's VAT rate

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { parsedFrom = siegesFrom = null; owners.Clear(); vats.Clear(); sieges.Clear(); ResetToll(); }

        /// <summary>A siege as the players see it: the seconds left counted from when the line arrived (to the arming, the
        /// call-off while armed, or the fight's end). armed = waiting for both sides or fighting, started = fighting.</summary>
        public sealed class SiegeInfo
        {
            public int station, garrisonAlive, garrisonLevel = 1, defenders, defenderLevel = 1, attKills, defKills, extensions;
            public long stake; public string attacker, defender; public bool armed, started; public float secondsLeft, receivedAt;
        }

        static string siegesFrom;
        static readonly Dictionary<int, SiegeInfo> sieges = new Dictionary<int, SiegeInfo>();

        static void RefreshSieges()
        {
            string text = NetGame.Active && NetState.Instance != null ? NetState.Instance.Sieges : "";
            if (text == siegesFrom) return;
            siegesFrom = text;
            sieges.Clear();
            foreach (var line in text.Split('\n'))
            {
                var p = line.Split('|');
                if (p.Length < 6 || !int.TryParse(p[0], out int station)) continue;
                int.TryParse(p[4], out int left);
                long.TryParse(p[5], out long stake);
                int garrison = 0, level = 1;
                if (p.Length >= 8) { int.TryParse(p[6], out garrison); int.TryParse(p[7], out level); }
                int defenders = 0, defenderLevel = 1, attKills = 0, defKills = 0, extensions = 0;
                if (p.Length >= 13)
                {
                    int.TryParse(p[8], out defenders); int.TryParse(p[9], out defenderLevel);
                    int.TryParse(p[10], out attKills); int.TryParse(p[11], out defKills); int.TryParse(p[12], out extensions);
                }
                sieges[station] = new SiegeInfo { station = station, attacker = p[1], defender = p[2], armed = p[3] != "0", started = p[3] == "2",
                                                  secondsLeft = left, stake = stake, receivedAt = UnityEngine.Time.unscaledTime,
                                                  garrisonAlive = garrison, garrisonLevel = level, defenders = defenders,
                                                  defenderLevel = defenderLevel, attKills = attKills, defKills = defKills, extensions = extensions };
            }
        }

        /// <summary>The siege of 'station', null = none.</summary>
        public static SiegeInfo SiegeAt(int station)
        {
            RefreshSieges();
            return sieges.TryGetValue(station, out var s) ? s : null;
        }

        /// <summary>Two pilots in 'station''s orbit may fire at each other: its siege runs and they are of its two factions.</summary>
        public static bool SiegePvp(int station, string tagA, string tagB)
        {
            var s = SiegeAt(station);
            if (s == null || !s.started || string.IsNullOrEmpty(tagA) || string.IsNullOrEmpty(tagB)) return false;
            return (tagA == s.attacker && tagB == s.defender) || (tagA == s.defender && tagB == s.attacker);
        }

        /// <summary>The local pilot defends 'station' in its running fight: destroyed, they respawn docked there (not at the
        /// faction's home).</summary>
        public static bool DefendsSiegeHere(int station)
        {
            var s = SiegeAt(station);
            string tag = NetPlayer.Local != null ? NetPlayer.Local.FactionTag : null;
            return s != null && s.started && !string.IsNullOrEmpty(tag) && tag == s.defender;
        }

        /// <summary>A besieged station's garrison fighter toward a pilot ('tag' their faction): -1 the attackers, +1 the
        /// holders, 0 anyone else (the system's fighters' usual rules).</summary>
        public static int GarrisonRelation(int station, string tag)
        {
            var s = SiegeAt(station);
            if (s == null || string.IsNullOrEmpty(tag)) return 0;
            return tag == s.attacker ? -1 : tag == s.defender ? 1 : 0;
        }

        /// <summary>The station this pilot paid the toll at for the current visit (-1 = none; TerritoryView).</summary>
        public static int TollStation { get; set; } = -1;

        /// <summary>The held station's defence toward a pilot ('tag' their faction, 'tollAt' where they paid): +1 friend (a
        /// member), -1 enemy (another faction's pilot without the toll), 0 as always (no holder, no faction, the toll paid).</summary>
        public static int Relation(int station, string tag, int tollAt)
        {
            if (string.IsNullOrEmpty(tag) || !Owner(station, out string owner, out _)) return 0;
            if (tag == owner) return 1;
            return tollAt == station ? 0 : -1;
        }

        /// <summary>The trade cut on a unit's list price at 'station' (multiplayer, a held station): members pay
        /// NetFactions.MemberDiscountPercent less, everyone else the holder's VAT markup (a tenth of its rate, NetFactions.VatMarkup;
        /// the rate's share goes to the holder's bank, server-side).</summary>
        public static int BuyPrice(int station, int price)
        {
            if (price <= 0 || NetPlayer.Local == null || !Owner(station, out string owner, out _)) return price;
            string tag = NetPlayer.Local.FactionTag;
            return !string.IsNullOrEmpty(tag) && tag == owner ? UnityEngine.Mathf.RoundToInt(price * (100 - NetFactions.MemberDiscountPercent) / 100f)
                                                              : NetFactions.VatMarkup(price, VatAt(station));
        }

        /// <summary>The holder's VAT rate at 'station' (0 = no holder).</summary>
        public static int VatAt(int station) { Refresh(); return vats.TryGetValue(station, out int v) ? v : 0; }

        /// <summary>A dealer ship's price for the local pilot at 'station': non-members pay the VAT markup (members the list
        /// price: ships get no member discount).</summary>
        public static int ShipBuyPrice(int station, int price)
        {
            if (price <= 0 || NetPlayer.Local == null || !Owner(station, out string owner, out _)) return price;
            string tag = NetPlayer.Local.FactionTag;
            return !string.IsNullOrEmpty(tag) && tag == owner ? price : NetFactions.VatMarkup(price, VatAt(station));
        }

        /// <summary>What a sale at 'station' pays: the list price, never more than this player pays there (a member buying at
        /// the member's cut and selling at the full price made 10 % on every round trip).</summary>
        public static int SellPrice(int station, int price) => UnityEngine.Mathf.Min(price, BuyPrice(station, price));

        /// <summary>The toll for this station's holder: the credits go, the server banks them.</summary>
        /// <summary>What the local pilot pays for the toll now (the server's fixed amount, or its share of their credits; 0 = none).</summary>
        public static int TollAmount => NetState.Instance != null && NetState.Instance.Toll != 0 ? NetFactions.TollFor(NetState.Instance.Toll, Session.Credits) : 0;

        static readonly Dictionary<int, long> worldPayments = new();
        internal static bool WorldPaymentPending => worldPayments.Count != 0;
        static int pendingStation = -1, reservedToll;
        internal static bool TollPending => reservedToll > 0;
        public static int RetryStation { get; set; } = -1;
        internal static void ResetToll()
        {
            worldPayments.Clear();
            TollStation = pendingStation = RetryStation = -1;
            reservedToll = 0;
        }

        public static bool PayToll(int station, int toll)
        {
            if (TollPending || toll <= 0 || Session.Credits < toll || NetState.Instance == null) return false;
            // Upload the unreserved balance first. A host reads its own balance synchronously.
            int upload = NetGame.IsServer ? 0 : NetProfileClient.UploadForStationStorage();
            if (!NetGame.IsServer && upload == 0) { RetryStation = station; return false; }
            pendingStation = station;
            reservedToll = toll;
            if (!NetGame.IsServer) Session.Credits -= toll;
            NetState.Instance.TollPaidRpc(station, toll, upload);
            return true;
        }

        static void Refresh()
        {
            string text = NetGame.Active && NetState.Instance != null ? NetState.Instance.Claims : "";
            if (text == parsedFrom) return;
            parsedFrom = text;
            owners.Clear();
            vats.Clear();
            foreach (var line in text.Split('\n'))
            {
                var parts = line.Split('|');
                if (parts.Length < 3 || !int.TryParse(parts[0], out int station)) continue;
                owners[station] = (parts[1], parts[2]);
                vats[station] = parts.Length >= 4 && int.TryParse(parts[3], out int v) ? UnityEngine.Mathf.Clamp(v, 0, NetFactions.MaxVat) : 0;
            }
        }

        /// <summary>The faction holding 'station' (its tag and name), false = nobody (or no session).</summary>
        public static bool Owner(int station, out string tag, out string name)
        {
            Refresh();
            if (owners.TryGetValue(station, out var o)) { tag = o.tag; name = o.name; return true; }
            tag = name = null;
            return false;
        }

        /// <summary>The local pilot's faction holds 'station' (false outside a session or without a faction).</summary>
        public static bool LocalHolds(int station)
        {
            string tag = NetPlayer.Local != null ? NetPlayer.Local.FactionTag : null;
            return !string.IsNullOrEmpty(tag) && Owner(station, out string owner, out _) && tag == owner;
        }

        /// <summary>"[TAG] Name" of the station's faction, "" = none.</summary>
        public static string OwnerText(int station) => Owner(station, out string tag, out string name) ? $"[{tag}] {name}" : "";

        /// <summary>The first faction tag holding a station in 'system' (the star map's galaxy view), null = none.</summary>
        public static string SystemTag(Database db, int system)
        {
            Refresh();
            foreach (var pair in owners)
            {
                var st = db.Stations.Find(s => s.index == pair.Key);
                if (st != null && st.system == system) return pair.Value.tag;
            }
            return null;
        }

        /// <summary>The local player's faction home (respawn), -1 = none.</summary>
        public static int Home => NetPlayer.Local != null ? NetPlayer.Local.FactionHome : -1;

        /// <summary>The server asks for a faction deposit: paid from the credits if there are enough; the answer either way.</summary>
        internal static void OnCharge(int token, long amount)
        {
            bool paid = amount > 0 && Session.Credits >= amount;
            bool world = token >= NetWorld.TokenBase;
            if (world && worldPayments.ContainsKey(token)) return;
            if (paid && world) worldPayments.Add(token, amount);
            if (paid) Session.Credits -= amount;
            NetState.Instance?.ChargedRpc(token, paid);
            if (paid && !world) { NetProfileClient.Upload(); RefreshStationCredits(); }
        }

        internal static void OnWorldPayment(int token, bool accepted)
        {
            if (!worldPayments.Remove(token, out long amount)) return;
            if (!accepted) Session.AddCredits(amount);
            NetProfileClient.Upload();
            RefreshStationCredits();
        }

        static void RefreshStationCredits() => UI.UiHooks.RefreshStationCredits?.Invoke();

        internal static void OnTollAccepted(int station, int amount)
        {
            if (station != pendingStation || amount != reservedToll) return;
            if (NetGame.IsServer) Session.Credits -= amount;
            reservedToll = 0;
            pendingStation = -1;
            if (NetPlayer.Local != null && NetPlayer.Local.Station == station) TollStation = station;
            NetProfileClient.Upload();
            RefreshStationCredits();
        }

        internal static void OnTollRefused(int station, int amount)
        {
            if (station != pendingStation || !TollPending) return;
            if (!NetGame.IsServer) Session.AddCredits(reservedToll);
            if (amount > 0 && NetPlayer.Local?.Station == station) RetryStation = station;
            reservedToll = 0;
            pendingStation = -1;
            NetChat.Notice(Localization.Extra("mpTollNotTaken", "Toll not accepted. No credits were taken."));
            RefreshStationCredits();
        }

        /// <summary>Credits from the faction bank.</summary>
        internal static void OnGrant(long amount)
        {
            if (amount <= 0) return;
            Session.AddCredits(amount);   // saturating at the 64-bit top
            NetChat.Notice(string.Format(Localization.Extra("mpFactionGranted", "+{0:N0} credits from the faction bank."), amount));
            NetProfileClient.Upload();
            RefreshStationCredits();
        }
    }
}
