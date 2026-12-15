// NetWorldNemesis.cs
// NetWorld: nemeses, the pirates who destroyed a pilot (the user's request 2026-11-30 "cool multiplayer features": player
// bounty boards as on the Freelancer Discovery servers and EVE; part of the partial NetWorld). A pilot destroyed in space
// by anything but another player (the server sees their hull at 0; a player's kill comes through NetState.DestroyedByRpc,
// NotePvpDeath) may raise a nemesis there: 35 %, three on the server at most, none where another world event runs. It is a
// world event of the built-in kind "nemesis" (builtin.json): no waves, only its boss (an NPC ship type, named "<pirate>,
// Bane of <pilot>", its hull and guns stronger with each rank), waiting a day in that orbit (NetOrbitWorld spawns it when a
// pilot is there). Each further pilot it gets there ranks it up and adds to the bounty. Pilots add credits with
// /bounty <number> <credits> (charged like a war chest donation). Destroyed: the bounty is split by points among those who
// hit it (the killer's 10 points); escaped after its day: the bounty goes to the war chest.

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
        public const string NemesisKey = "nemesis";
        const float AllianceBonus = 0.2f, NemesisChance = 0.35f;
        const int MaxNemeses = 3;
        const long NemesisBounty = 25000, MinBounty = 5000;

        static readonly string[] PirateNames =
            { "Krag", "Vesh", "Morrow", "Tavik", "Sable", "Rook", "Jinx", "Corvo", "Hatch", "Drez", "Kessa", "Varn", "Ilka", "Grist", "Solen", "Mako" };
        static readonly HashSet<ulong> downed = new HashSet<ulong>(), pvpDowned = new HashSet<ulong>();

        /// <summary>NetState.DestroyedByRpc: that pilot's death was another player's doing (no nemesis from it).</summary>
        internal static void NotePvpDeath(ulong client) => pvpDowned.Add(client);

        static IEnumerable<WorldEventState> Nemeses => save.events.Where(e => e.key == NemesisKey && e.state <= 1);

        static void TickNemeses(double now)
        {
            var def = WorldDefs.Event(NemesisKey);
            foreach (var p in NetPlayer.All)
            {
                if (p == null || !p.IsSpawned || p.Observer) continue;
                ulong id = p.OwnerClientId;
                if (!(p.InSpace && p.Hull <= 0f)) { if (downed.Remove(id) || !p.InSpace) pvpDowned.Remove(id); continue; }
                if (!downed.Add(id) || def == null || pvpDowned.Contains(id) || !NetGuard.Station(p.Station) || p.Station == 25) continue;
                Downed(p, def, now);
            }
        }

        static void Downed(NetPlayer p, WorldEventDef def, double now)
        {
            var e = Nemeses.FirstOrDefault(x => x.station == p.Station);
            if (e != null)
            {
                e.rank++;
                e.hull = 1f + 0.35f * e.rank;
                e.guns = 1f + 0.15f * e.rank;
                e.bounty += NemesisBounty;
                e.end = Math.Max(e.end, now + def.minutes * 60.0);
                dirty = true;
                Announce(string.Format(X("nemesisRanked", "{0} got {1} too: rank {2}, the bounty is {3:N0} cr."), e.bossName, NetNews.Safe(p.DisplayName), e.rank, e.bounty),
                    e.station, NetNews.Kind.Pilot);
                return;
            }
            if (Nemeses.Count() >= MaxNemeses || save.events.Any(x => x.state <= 1 && x.station == p.Station) || rng.NextDouble() > NemesisChance) return;
            string name = string.Format(X("nemesisName", "{0}, Bane of {1}"), PirateNames[rng.Next(PirateNames.Length)], NetNews.Safe(p.DisplayName));
            e = new WorldEventState
            {
                id = ++save.eventSerial % 200000, key = NemesisKey, station = p.Station, start = now, end = now + def.minutes * 60.0, state = 1,
                budget = 0, title = name, bossName = name, rank = 1, hull = 1.35f, guns = 1.15f, bounty = NemesisBounty,
            };
            save.events.Add(e);
            dirty = true;
            Announce(string.Format(X("nemesisRises", "The pirate who destroyed {0} at {1} is now a nemesis: {2}. Bounty {3:N0} cr (/bounty)."),
                NetNews.Safe(p.DisplayName), Place(p.Station), name, e.bounty), p.Station, NetNews.Kind.Pilot);
        }

        /// <summary>EndEvent's end for a nemesis (its hunters already paid).</summary>
        static void EndNemesis(WorldEventState e, bool won, string ace)
        {
            if (won)
            {
                Announce(string.Format(X("nemesisDown", "{0} is destroyed at {1}! The {2:N0} cr bounty is paid.{3}"), e.bossName, Place(e.station), e.bounty, ace), e.station, NetNews.Kind.Pilot);
                History(string.Format(X("nemesisHistory", "{0}: destroyed"), e.bossName));
            }
            else
            {
                save.warChest += e.bounty;
                Announce(string.Format(X("nemesisEscaped", "{0} slipped away from {1}. The {2:N0} cr bounty goes to the war chest."), e.bossName, Place(e.station), e.bounty), e.station, NetNews.Kind.Pilot);
            }
            dirty = true;
        }

        /// <summary>/bounty [&lt;number&gt; &lt;credits&gt;]: the nemeses, or credits added to one's bounty (charged).</summary>
        internal static string BountyCommand(string args, IPilot by)
        {
            if (!running || save == null) return X("worldOff", "The world director doesn't run in this session.");
            var list = Nemeses.OrderByDescending(e => e.bounty).ToList();
            var w = (args ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length == 0)
                return string.Join("\n", (list.Count == 0 ? new[] { X("bountyNone", "No nemesis is at large.") }
                    : list.Select(e => string.Format(X("bountyRow", "{0}. {1} at {2}: rank {3}, {4:N0} cr, {5} left"),
                        e.id, e.bossName, Place(e.station), e.rank, e.bounty, Career.Duration(e.end - Now)))).Concat(WantedLines()));
            if (w.Length < 2 || !int.TryParse(w[0], out int n) || !list.Any(e => e.id == n && e.end > Now)) return X("bountyUsage", "/bounty <number> <credits> (the numbers: /bounty).");
            string error = Charge(by, w[1], MinBounty, n);
            return error;
        }

        /// <summary>A paid charge for a bounty: on the nemesis's head (gone meanwhile: the war chest).</summary>
        static void BountyPaid(NetPlayer p, int eventId, long amount)
        {
            var e = Nemeses.FirstOrDefault(x => x.id == eventId);
            if (e == null) { save.warChest += amount; dirty = true; NetState.Instance?.Notify(p.OwnerClientId, X("bountyGone", "That nemesis is gone: the credits went to the war chest.")); return; }
            e.bounty += amount;
            dirty = true;
            Announce(string.Format(X("bountyRaised", "{0} put {1:N0} cr on {2}: the bounty is {3:N0} cr."), NetNews.Safe(p.DisplayName), amount, e.bossName, e.bounty), e.station, NetNews.Kind.Pilot);
        }
    }
}
