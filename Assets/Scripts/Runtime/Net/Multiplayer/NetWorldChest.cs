// NetWorldChest.cs
// NetWorld: the server's war chest, a money sink for pilots with millions (the user's request 2026-11-30: "large money
// sinks in multiplayer to keep players investing"; part of the partial NetWorld). A pilot donates credits (/world donate N,
// the World tab's buttons): the server charges their game like a faction deposit (NetState.Charge, checked against the
// profile's saved game, NetProfiles.MoveCredits); the donation feeds the operation's "fund" goal, pays the donor renown
// (1 per 2 000 cr, 25 000 a week at most) and merits (1 per 250 000 cr), and every 5 million in the chest's pool buys the
// whole server +10 % renown for 2 hours (up to +50 %), announced with the sponsor's name. The week's patrons are published.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetWorld
    {
        /// <summary>The charge tokens of donations (NetState.ChargedRpc routes them here; the factions' stay below).</summary>
        public const int TokenBase = 1 << 30;
        public const long MinDonation = 10000, SponsorStep = 5000000, CreditsPerRenown = 2000, CreditsPerMerit = 250000;
        public const int WeeklyDonationRenown = 25000;
        const float ChargeSeconds = 30f, SponsorBonus = 0.1f, MaxBonus = 0.5f;
        const double SponsorSeconds = 2 * 3600;

        static int nextToken = TokenBase;
        /// <summary>The charges asked of the players' games; 'target' -1 a donation, else a nemesis's event id (a bounty).</summary>
        static readonly Dictionary<int, (ulong client, string key, string name, long amount, float until, int target)> charges = new();

        /// <summary>/world donate N: the charge asked of the player's game; the answer for now ("" = wait for it).</summary>
        static string Donate(GoF2Remake.Events.IPilot by, string arg) => Charge(by, arg, MinDonation, -1);

        static string Charge(GoF2Remake.Events.IPilot by, string arg, long min, int target)
        {
            if (by == null) return X("worldDonateConsole", "Only a pilot can donate.");
            if (!long.TryParse((arg ?? "").Replace(",", "").Replace(".", "").Replace(" ", ""), out long amount) || amount < min)
                return target < 0 ? string.Format(X("worldDonateUsage", "/world donate <credits>: {0:N0} at least."), min)
                                  : string.Format(X("bountyMin", "A bounty takes {0:N0} credits at least."), min);
            ulong client = by.OwnerClientId;
            var p = NetSquad.Find(client);
            if (p == null) return "";
            if (NetProfiles.Enabled)
            {
                string id = NetProfiles.AccountOf(client);
                if (id == null) return X("worldDonateProfile", "Donations need a profile on this server.");
                if (!NetProfiles.Controls(client)) return Localization.Extra("mpFactionController", "Do that on the device that controls your profile.");
                long saved = NetProfiles.SpendableCredits(client, id);
                if (amount > saved) return string.Format(Localization.Extra("mpFactionSavedShort", "Your saved game has {0:N0} credits: dock to save it, then deposit."), saved);
            }
            int token = nextToken++;
            if (nextToken < TokenBase) nextToken = TokenBase;
            charges[token] = (client, KeyOf(p), p.DisplayName, amount, Time.realtimeSinceStartup + ChargeSeconds, target);
            NetState.Instance?.Charge(client, token, amount);
            return "";
        }

        /// <summary>NetState.ChargedRpc: the player's game paid a donation (or couldn't).</summary>
        internal static void OnCharged(ulong client, int token, bool paid)
        {
            var p = NetSquad.Find(client);
            if (!charges.TryGetValue(token, out var c) || c.client != client || !charges.Remove(token) ||
                p == null || KeyOf(p) != c.key || save == null || Time.realtimeSinceStartup > c.until)
            {
                if (paid) NetState.Instance?.WorldPaymentResult(client, token, false);
                return;
            }
            if (!paid) { NetState.Instance?.Notify(client, Localization.Extra("mpFactionNoCredits", "You don't have that many credits.")); return; }
            if (NetProfiles.Enabled)
            {
                string id = NetProfiles.AccountOf(client);
                if (id == null || !NetProfiles.MoveCredits(client, id, -c.amount))
                {
                    NetState.Instance?.WorldPaymentResult(client, token, false);
                    NetState.Instance?.Notify(client, X("worldDonateRefused", "The donation couldn't be taken from your saved game: dock to save it, then try again."));
                    return;
                }
            }
            NetState.Instance?.WorldPaymentResult(client, token, true);
            if (c.target >= 0) BountyPaid(p, c.target, c.amount);
            else Donated(p, c.key, c.name, c.amount);
        }

        static void Donated(NetPlayer p, string key, string name, long amount)
        {
            double now = Now;
            int week = Career.WeekOfDay((int)Math.Floor(now / 86400.0));
            if (save.donationWeek != week) { save.donationWeek = week; save.donations.Clear(); }
            int i = save.donations.FindIndex(l => l.StartsWith(key + "|", StringComparison.Ordinal));
            long total = amount, renownGiven = 0;
            if (i >= 0)
            {
                var f = save.donations[i].Split('|');
                if (f.Length >= 4) { total = Session.SaturatingAdd(total, long.Parse(f[2], CultureInfo.InvariantCulture)); renownGiven = long.Parse(f[3], CultureInfo.InvariantCulture); }
            }
            int renown = (int)Math.Max(0, Math.Min(amount / CreditsPerRenown, WeeklyDonationRenown - renownGiven));
            int merits = (int)Math.Min(40, amount / CreditsPerMerit);
            string line = key + "|" + name.Replace('|', '/') + "|" + total.ToString(CultureInfo.InvariantCulture) + "|" + (renownGiven + renown).ToString(CultureInfo.InvariantCulture);
            if (i >= 0) save.donations[i] = line; else save.donations.Add(line);
            save.warChest = Session.SaturatingAdd(save.warChest, amount);
            save.sponsorPool = Session.SaturatingAdd(save.sponsorPool, amount);
            if (save.hasOp && save.op.state == 0 && CurrentPhase()?.goal == "fund") Contribute(p, amount / 1000);
            NetAudit.Bank("WAR", "donated", name, amount, save.warChest);
            NetCareer.Reward(p.OwnerClientId, 0, renown, merits, string.Format(X("worldDonated", "War chest: {0:N0} cr donated. +{1} renown, +{2} merits. Thank you, pilot."), amount, renown, merits));
            // Sponsored boosts: every SponsorStep in the pool.
            long steps = save.sponsorPool / SponsorStep;
            if (steps > 0)
            {
                save.sponsorPool %= SponsorStep;
                save.bonus = Mathf.Min(MaxBonus, (save.bonusUntil > now ? save.bonus : 0f) + steps * SponsorBonus);
                // Career.Duration formats the remaining seconds with TimeSpan.
                save.bonusUntil = Math.Min(TimeSpan.MaxValue.TotalSeconds - 1d,
                    Math.Max(save.bonusUntil, now) + steps * SponsorSeconds);
                Announce(string.Format(X("worldSponsored", "{0} sponsored the fleet: every pilot earns +{1} % renown for the next {2}!"), NetNews.Safe(name),
                    Mathf.RoundToInt(save.bonus * 100), Career.Duration(save.bonusUntil - now)), -1, NetNews.Kind.Pilot);
            }
            if (amount >= 1000000) NetNews.Post(NetNews.Kind.Pilot, string.Format(X("worldDonatedNews", "{0} gives {1:N0} cr to the war chest"), NetNews.Safe(name), amount), -1);
            dirty = true;
        }

        /// <summary>Old charges that never came back.</summary>
        static void ExpireCharges()
        {
            if (charges.Count == 0) return;
            float t = Time.realtimeSinceStartup;
            foreach (var k in charges.Where(kv => kv.Value.until + 120f < t).Select(kv => kv.Key).ToList()) charges.Remove(k);
        }

        /// <summary>The week's patrons, "name|credits", the most generous first.</summary>
        static IEnumerable<string> Patrons() =>
            save.donations.Select(l => l.Split('|')).Where(f => f.Length >= 3)
                .Select(f => (name: f[1], total: long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : 0))
                .OrderByDescending(r => r.total).Take(5).Select(r => Cut(r.name, 24) + "|" + r.total.ToString(CultureInfo.InvariantCulture));
    }
}
