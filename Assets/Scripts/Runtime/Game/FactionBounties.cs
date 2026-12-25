// FactionBounties.cs
// Remake (multiplayer; a Discord suggestion "Faction Bounties", docs/notes/multiplayer-progression.md "Faction bounties"):
// a pilot whose standing toward a race (Terran, Vossk, Nivelian, Midorian) is at the enemy line or below and who has
// destroyed at least MinKills of its ships has a bounty posted on them by that race; another pilot who destroys them is
// paid it. The bounty lapses after Lifetime, or when the target's standing recovers past RecoverAt. The rules only; the
// server's books (NetWorld, NetWorldBounties.cs) keep one of these for the session.

using System;
using System.Collections.Generic;

namespace GoF2Remake.Data
{
    public sealed class FactionBounties
    {
        /// <summary>Posted at the enemy line (Standing.IsEnemy: -71) or below; lifted above RecoverAt (no flicker).</summary>
        public const int Threshold = -71, RecoverAt = -50, MinKills = 10, StandingGain = 3;
        public const long BaseBounty = 20000, PerKill = 2500, PerPoint = 1000, MaxBounty = 400000;
        /// <summary>A bounty's life, and how long one killer can't collect on the same target again (no farming by two
        /// friends taking turns).</summary>
        public const double Lifetime = 2 * 3600, PairCooldown = 24 * 3600;

        public sealed class Bounty
        {
            public string target, name;
            public int race;
            public long credits;
            public double end;
        }

        public enum Change { Posted, Expired, Recovered }
        public enum Refusal { None, NoBounty, Self, Squadmate, KillerEnemy, Cooldown }

        /// <summary>The session rule ("factionbounties"): off = vanilla, nothing counted, posted or paid, and what was
        /// posted is dropped without a word.</summary>
        public bool On = true;

        public readonly List<Bounty> Active = new List<Bounty>();
        readonly Dictionary<(string target, int race), int> kills = new Dictionary<(string, int), int>();
        readonly Dictionary<string, string> names = new Dictionary<string, string>();
        readonly Dictionary<(string killer, string target), double> paidAt = new Dictionary<(string, string), double>();

        /// <summary>Only the four great races post bounties (pirates, the Void, the Specters and mods' races don't).</summary>
        public static bool PaysRace(int race) => race >= 0 && race <= 3;

        /// <summary>The bounty's size: more for each ship destroyed and each point of standing below the line.</summary>
        public static long Size(int standing, int kills) =>
            Math.Min(MaxBounty, BaseBounty + PerKill * Math.Max(0, kills) + PerPoint * Math.Max(0, Threshold - standing));

        public Bounty Find(string target, int race) => Active.Find(b => b.target == target && b.race == race);

        public int Kills(string target, int race) => kills.TryGetValue((target, race), out int n) ? n : 0;

        /// <summary>'target' destroyed a ship of 'race': counted toward a bounty, or a running one grows.</summary>
        public void NoteKill(string target, string name, int race)
        {
            if (!On || string.IsNullOrEmpty(target) || !PaysRace(race)) return;
            names[target] = name ?? "";
            var b = Find(target, race);
            if (b != null) { b.credits = Math.Min(MaxBounty, b.credits + PerKill); b.name = name ?? b.name; return; }
            kills[(target, race)] = Kills(target, race) + 1;
        }

        /// <summary>Posts, lapses and lifts bounties. standingOf(target, race): the target's standing toward the race now,
        /// null while they are offline (nothing is posted or lifted for them; the clock still runs).</summary>
        public List<(Bounty bounty, Change change)> Update(double now, Func<string, int, int?> standingOf)
        {
            var changes = new List<(Bounty, Change)>();
            if (!On) { Clear(); return changes; }
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var b = Active[i];
                int? s = standingOf(b.target, b.race);
                bool expired = now >= b.end, recovered = s.HasValue && s.Value > RecoverAt;
                if (!expired && !recovered) continue;
                Active.RemoveAt(i);
                changes.Add((b, expired ? Change.Expired : Change.Recovered));
            }
            List<(string, int)> post = null;
            int minKills = Modding.ModContent.RemakeFeatureValue("factionBountyMinKills", MinKills);
            foreach (var kv in kills)
                if (kv.Value >= minKills && standingOf(kv.Key.target, kv.Key.race) is int s && s <= Threshold)
                    (post ??= new List<(string, int)>()).Add(kv.Key);
            if (post != null)
                foreach (var (target, race) in post)
                {
                    int s = standingOf(target, race) ?? Threshold;
                    var b = new Bounty { target = target, name = names.TryGetValue(target, out var n) ? n : target, race = race,
                                         credits = Size(s, kills[(target, race)]), end = now + Lifetime };
                    kills.Remove((target, race));   // a new bounty after this one needs MinKills more
                    Active.Add(b);
                    changes.Add((b, Change.Posted));
                }
            return changes;
        }

        /// <summary>'killer' destroyed 'target': the bounties paid to them (taken off the books), or why none was.
        /// killerStanding(race): the killer's own standing toward it (a race doesn't pay its enemies).</summary>
        public List<Bounty> Claim(string target, string killer, bool squadmates, Func<int, int> killerStanding, double now, out Refusal why)
        {
            var paid = new List<Bounty>();
            why = Refusal.NoBounty;
            if (!On || string.IsNullOrEmpty(target) || !Active.Exists(b => b.target == target && now < b.end)) return paid;
            if (string.IsNullOrEmpty(killer) || killer == target) { why = Refusal.Self; return paid; }
            if (squadmates) { why = Refusal.Squadmate; return paid; }
            if (paidAt.TryGetValue((killer, target), out double at) && now - at < PairCooldown) { why = Refusal.Cooldown; return paid; }
            foreach (var b in Active.FindAll(x => x.target == target && now < x.end))
            {
                if (killerStanding(b.race) <= Threshold) { why = Refusal.KillerEnemy; continue; }
                Active.Remove(b);
                paid.Add(b);
            }
            if (paid.Count > 0) { why = Refusal.None; paidAt[(killer, target)] = now; }
            return paid;
        }

        public void Clear() { Active.Clear(); kills.Clear(); names.Clear(); paidAt.Clear(); }
    }
}
