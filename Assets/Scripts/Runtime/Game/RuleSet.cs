// RuleSet.cs
// Remake (the user's call, 2026-12-01: "dont use a number, use tags"): a set of named rules, each one its name (a tag).
// The game's own rules (SavedGameRules, kept in each save) and a multiplayer session's (SessionRules, sent by the host)
// were bits of one int: they ran out at 32, and features built side by side picked the same bit. Now a rule is its name,
// saved and sent as text ("capitalShips,crew"; ToString / Parse, the names sorted), so there is no limit and no number
// to share. Immutable: With / Without / the operators give a new set.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace GoF2Remake.Data
{
    public sealed class RuleSet : IEquatable<RuleSet>, IEnumerable<string>
    {
        readonly HashSet<string> tags;
        string text;

        public static readonly RuleSet Empty = new RuleSet(Array.Empty<string>());

        RuleSet(IEnumerable<string> names)
        {
            tags = new HashSet<string>(StringComparer.Ordinal);
            foreach (var n in names)
                if (!string.IsNullOrWhiteSpace(n)) tags.Add(n.Trim());
        }

        /// <summary>A set of these rules.</summary>
        public static RuleSet Of(params string[] names) => names is null || names.Length == 0 ? Empty : new RuleSet(names);
        public static RuleSet Of(IEnumerable<string> names) => names is null ? Empty : new RuleSet(names);

        /// <summary>A set written by ToString ("a,b,c"; null or blank: none).</summary>
        public static RuleSet Parse(string text) => string.IsNullOrWhiteSpace(text) ? Empty : new RuleSet(text.Split(','));

        public int Count => tags.Count;
        public bool IsEmpty => tags.Count == 0;
        public bool Has(string name) => name != null && tags.Contains(name);
        /// <summary>Any rule of 'other' is in this set.</summary>
        public bool HasAny(RuleSet other) => other is object && other.tags.Overlaps(tags);
        /// <summary>Every rule of 'other' is in this set.</summary>
        public bool HasAll(RuleSet other) => other is null || other.tags.IsSubsetOf(tags);

        public RuleSet With(string name, bool on = true)
        {
            if (string.IsNullOrWhiteSpace(name) || Has(name) == on) return this;
            return on ? new RuleSet(tags.Append(name)) : new RuleSet(tags.Where(t => t != name));
        }
        public RuleSet With(RuleSet other, bool on = true) => other is null ? this : on ? this | other : this - other;
        public RuleSet Without(string name) => With(name, false);

        public static RuleSet operator |(RuleSet a, RuleSet b) => b is null || b.IsEmpty ? a ?? Empty : a is null || a.IsEmpty ? b : new RuleSet(a.tags.Concat(b.tags));
        public static RuleSet operator |(RuleSet a, string b) => (a ?? Empty).With(b);
        public static RuleSet operator &(RuleSet a, RuleSet b) => a is null || b is null ? Empty : new RuleSet(a.tags.Where(b.tags.Contains));
        /// <summary>The rules in one of the two sets only (a toggle: set ^= rule).</summary>
        public static RuleSet operator ^(RuleSet a, RuleSet b) => (a - b) | (b - a);
        public static RuleSet operator -(RuleSet a, RuleSet b) => a is null ? Empty : b is null || b.IsEmpty ? a : new RuleSet(a.tags.Where(t => !b.tags.Contains(t)));

        /// <summary>The names, sorted, joined by commas: what saves and the session keep.</summary>
        public override string ToString() => text ??= string.Join(",", tags.OrderBy(t => t, StringComparer.Ordinal));

        public bool Equals(RuleSet other) => other is object && tags.SetEquals(other.tags);
        public override bool Equals(object obj) => obj is RuleSet r && Equals(r);
        public override int GetHashCode() => ToString().GetHashCode();
        public static bool operator ==(RuleSet a, RuleSet b) => ReferenceEquals(a, b) || (a is object && a.Equals(b));
        public static bool operator !=(RuleSet a, RuleSet b) => !(a == b);

        public IEnumerator<string> GetEnumerator() => tags.OrderBy(t => t, StringComparer.Ordinal).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
