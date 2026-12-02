// NetWorldBounties.cs
// NetWorld: faction bounties on players (a Discord suggestion "Faction Bounties"; docs/notes/multiplayer-progression.md
// "Faction bounties"; the rules in Data.FactionBounties). The server counts the ships of each race a pilot destroys (every
// NPC kill reaches it as its NetProxy's status turning dead with a killer, NoteRaceKill) and reads their standing from
// their NetPlayer; at the line a race posts a bounty on them, announced to everyone and told to them, published in
// WorldPublic.wanted (the pilot card, the Pilots tab, /bounty). A player who destroys them (NetState.DestroyedByRpc, a
// checked kill; not in an arena match) is paid by the race: credits and a little standing. Session rule "factionbounties"
// (on by default); the books live for the session (in memory, like the kills they count).

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.Flight;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetWorld
    {
        static readonly FactionBounties bounties = new FactionBounties();

        /// <summary>The session rule, handed to the books each time they are used (off: they count, post and pay nothing).</summary>
        static bool BountiesOn => bounties.On = running && save != null
            && !(Modding.ModPvpPiracy.Enabled && NetProfiles.Enabled)
            && Modding.ModContent.RemakeFeatureEnabled("disableFactionBounties") && NetRules.TryGet(NetRules.FactionBounties, out bool on) && on;

        /// <summary>The standing of the pilot with that key toward a game race, null while they are offline.</summary>
        static int? StandingOf(string key, int race)
        {
            var p = Online(key);
            return p != null ? Standing.TowardWith(race, p.Standing0, p.Standing1, p.Signature) : (int?)null;
        }

        static string RaceText(int race) => NetNews.Safe(Standing.RaceName(race));

        /// <summary>Server (NetProxy's status): 'killer' destroyed an NPC ship of 'race'.</summary>
        internal static void NoteRaceKill(ulong killer, int race)
        {
            if (!BountiesOn || !FactionBounties.PaysRace(race)) return;
            var p = NetSquad.Find(killer);
            if (p == null || p.Observer || NetArena.InMatch(killer)) return;
            bounties.NoteKill(KeyOf(p), p.DisplayName, race);
        }

        static void TickBounties(double now)
        {
            if (!BountiesOn) { bounties.Clear(); return; }
            foreach (var (b, change) in bounties.Update(now, StandingOf))
            {
                string race = RaceText(b.race), name = NetNews.Safe(b.name);
                if (change == FactionBounties.Change.Posted)
                {
                    Announce(string.Format(X("fbPosted", "Faction bounty ({0}): {1:N0} cr on {2}, who destroyed its ships. Destroy them to collect it (/bounty)."),
                        race, b.credits, name), -1, NetNews.Kind.Pilot);
                    if (Online(b.target) is NetPlayer t)
                        NetState.Instance?.Notify(t.OwnerClientId, string.Format(X("fbYou", "Faction bounty ({0}): {1:N0} cr on your head. Any pilot who destroys you collects it. It lapses in {2}, or once your standing recovers."),
                            race, b.credits, Career.Duration(b.end - now)));
                }
                else Announce(string.Format(X("fbLifted", "Faction bounty ({0}) on {1} is lifted."), race, name), -1, NetNews.Kind.Pilot);
            }
        }

        /// <summary>Server (NetState.DestroyedByRpc, a checked kill): 'by' destroyed 'victim'; any bounty on them is paid.</summary>
        internal static void OnPilotKilled(NetPlayer victim, NetPlayer by)
        {
            if (!BountiesOn || victim == null || by == null || NetArena.InMatch(victim.OwnerClientId)) return;
            var paid = bounties.Claim(KeyOf(victim), KeyOf(by), NetSquad.Same(victim, by),
                race => Standing.TowardWith(race, by.Standing0, by.Standing1, by.Signature), Now, out var why);
            foreach (var b in paid)
            {
                string race = RaceText(b.race);
                Pay(KeyOf(by), b.credits, 0, 0, string.Format(X("fbReward", "Faction bounty ({0}) on {1}: +{2:N0} cr, +{3} standing."),
                    race, NetNews.Safe(victim.DisplayName), b.credits, FactionBounties.StandingGain));
                EventHost.Send(by.OwnerClientId, NetAdmin.Order.Standing, b.race, FactionBounties.StandingGain, 0, null, race);
                Announce(string.Format(X("fbPaid", "Faction bounty ({0}): {1} destroyed {2} and collects {3:N0} cr."),
                    race, NetNews.Safe(by.DisplayName), NetNews.Safe(victim.DisplayName), b.credits), victim.Station, NetNews.Kind.Pilot);
            }
            string refused = why switch
            {
                FactionBounties.Refusal.Squadmate => X("fbSquadmate", "No faction bounty for destroying a squadmate."),
                FactionBounties.Refusal.Cooldown => string.Format(X("fbCooldown", "You collected a bounty on {0} less than a day ago: none this time."), NetNews.Safe(victim.DisplayName)),
                FactionBounties.Refusal.KillerEnemy => X("fbEnemy", "No faction bounty: that race counts you as its enemy too."),
                _ => null,
            };
            if (refused != null) NetState.Instance?.Notify(by.OwnerClientId, refused);
        }

        /// <summary>WorldPublic.wanted: "name|race|credits|end", the biggest first.</summary>
        static IEnumerable<string> WantedPublic() => bounties.Active.OrderByDescending(b => b.credits).Take(8).Select(b =>
            b.name + "|" + b.race.ToString(CultureInfo.InvariantCulture) + "|" + b.credits.ToString(CultureInfo.InvariantCulture)
            + "|" + ((long)b.end).ToString(CultureInfo.InvariantCulture));

        /// <summary>/bounty's lines for the wanted pilots.</summary>
        static IEnumerable<string> WantedLines() => bounties.Active.OrderByDescending(b => b.credits).Select(b =>
            string.Format(X("fbRow", "{0}: wanted ({1}), {2:N0} cr, {3} left"), NetNews.Safe(b.name), RaceText(b.race), b.credits, Career.Duration(b.end - Now)));
    }
}
