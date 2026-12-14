// Contacts.cs
// Remake (the user's request 2026-11-30: "reputation with mission givers that stay in a bar, the higher the reputation the
// bigger missions unlock and bigger rewards"; docs/notes/multiplayer-progression.md "Contacts"): the pilot's reputation
// with the bar missions' named clients. A mission file names its contact ("contact": "id") and the reputation level it
// needs ("repLevel"); completing it adds its "repGain" (default 40 + 20 x its level). Six levels: Stranger, Known, Trusted,
// Valued, Partner, Legend. The lounge shows a contact's best mission for the pilot's level (EventMissions.ReceiveOffers),
// a success pays a reputation bonus (5 % of the reward a level). Saved (SaveData.contactRep), single player and profiles.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GoF2Remake.Data
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class Contacts
    {
        /// <summary>Reputation points each level starts at (0..5).</summary>
        static readonly int[] LevelAt = { 0, 100, 260, 500, 850, 1400 };
        public const int MaxLevel = 5;

        static readonly string[] LevelKeys = { "repLevel0", "repLevel1", "repLevel2", "repLevel3", "repLevel4", "repLevel5" };
        static readonly string[] LevelNames = { "Stranger", "Known", "Trusted", "Valued", "Partner", "Legend" };

        /// <summary>Contact id -> its display name (the clients' names the missions gave, as they were read).</summary>
        static readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Every contact with a file (id -> English name).</summary>
        public static Dictionary<string, string> Names { get { InfoOf(null); return names; } }

        /// <summary>A contact's file (Resources/GoF2Base/contacts/&lt;id&gt;.json, a mod's contacts/ too): who they are and
        /// what they say in the bar, in their own voice.</summary>
        [Serializable]
        public class Info
        {
            public string id = "", lang = "", speaker = "", name = "", bio = "", listIntro = "", noJobs = "", busy = "", farewell = "";
            public List<string> greetings = new List<string>();
            /// <summary>Their greeting for a reputation level.</summary>
            public string Greeting(int level) => greetings != null && greetings.Count > 0 ? greetings[Math.Max(0, Math.Min(greetings.Count - 1, level))] : "";
        }

        static Dictionary<string, Info> infos;

        /// <summary>The contact's file in the game's language (a translated copy, contacts/<lang>/<id>.json with "lang" set,
        /// else the English one), null when it has none.</summary>
        public static Info InfoOf(string id)
        {
            if (infos == null)
            {
                infos = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase);
                foreach (var a in UnityEngine.Resources.LoadAll<UnityEngine.TextAsset>("GoF2Base/contacts"))
                {
                    try
                    {
                        var i = UnityEngine.JsonUtility.FromJson<Info>(a.text);
                        if (i == null || string.IsNullOrEmpty(i.id)) continue;
                        if (!string.IsNullOrEmpty(i.lang)) { infos[i.lang + "/" + i.id] = i; continue; }
                        infos[i.id] = i;
                        if (!string.IsNullOrEmpty(i.name)) names[i.id] = i.name;
                    }
                    catch (Exception e) { UnityEngine.Debug.LogWarning($"Contacts: {a.name}: {e.Message}"); }
                }
            }
            if (string.IsNullOrEmpty(id)) return null;
            return infos.TryGetValue(Localization.Language + "/" + id, out var info) || infos.TryGetValue(id, out info) ? info : null;
        }

        /// <summary>A mission's difficulty for this pilot: 1..5 as its writer estimated, against the pilot's level and the
        /// squad flying with them (each squadmate counts as 3 levels): "Easy for you", "Fair", "Hard", "Very hard".</summary>
        public static string DifficultyText(int difficulty, int pilots)
        {
            difficulty = Math.Max(1, Math.Min(5, difficulty));
            string stars = new string('★', difficulty) + new string('☆', 5 - difficulty);
            int power = Session.Rank + 3 * Math.Max(0, pilots - 1), need = difficulty * 4;
            string word = power >= need + 4 ? Localization.Extra("diffEasy", "easy for you")
                        : power >= need ? Localization.Extra("diffFair", "a fair fight")
                        : power >= need - 4 ? Localization.Extra("diffHard", "hard for you")
                        : Localization.Extra("diffVeryHard", "very hard: bring a squad");
            return stars + " " + word;
        }

        /// <summary>A stable number for a text (FNV-1a; string.GetHashCode differs per run): a named speaker's face.</summary>
        public static int StableHash(string s)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (char c in (s ?? "").ToLowerInvariant()) { h ^= c; h *= 16777619; }
                return (int)(h & 0x7fffffff);
            }
        }

        public static int Points(string id) => !string.IsNullOrEmpty(id) && Session.ContactRep.TryGetValue(id.ToLowerInvariant(), out int p) ? p : 0;

        public static int LevelOf(int points)
        {
            int l = 0;
            for (int i = 1; i < LevelAt.Length; i++) if (points >= LevelAt[i]) l = i;
            return l;
        }

        public static int Level(string id) => LevelOf(Points(id));

        /// <summary>The points the next level needs, -1 at the last.</summary>
        public static int NextAt(string id) { int l = Level(id); return l >= MaxLevel ? -1 : LevelAt[l + 1]; }

        public static string LevelName(int level) => Localization.Extra(LevelKeys[Math.Max(0, Math.Min(MaxLevel, level))], LevelNames[Math.Max(0, Math.Min(MaxLevel, level))]);

        public static string NameOf(string id) =>
            InfoOf(id) is Info i && i.name.Length > 0 ? i.name : id != null && names.TryGetValue(id, out string n) ? n : id ?? "";

        /// <summary>Reputation with 'id' gained; a new level is announced (the HUD's message plate or the station's toast).</summary>
        public static void Add(string id, int points)
        {
            if (string.IsNullOrEmpty(id) || points == 0) return;
            id = id.ToLowerInvariant();
            int before = Level(id);
            Session.ContactRep[id] = Math.Max(0, Points(id) + points);
            int after = Level(id);
            if (after > before)
                GameHooks.Notice?.Invoke(string.Format(Localization.Extra("repLevelUp", "{0} now counts you as {1}: bigger jobs and better pay."), NameOf(id), LevelName(after)));
        }

        /// <summary>"Trusted (340 / 500)".</summary>
        public static string Line(string id)
        {
            int l = Level(id), next = NextAt(id);
            return next < 0 ? LevelName(l) : string.Format(CultureInfo.InvariantCulture, "{0} ({1} / {2})", LevelName(l), Points(id), next);
        }

        /// <summary>A mission's reputation gain when it gives none: 40 + 20 x the level it needs.</summary>
        public static int DefaultGain(int repLevel) => 40 + 20 * Math.Max(0, repLevel);

        /// <summary>The reputation bonus on a mission's reward: 5 % a level.</summary>
        public static double BonusFactor(string id) => 0.05 * Level(id);

        // ---- Keeping the bar's other people in the game (the user's concern 2026-11-30): a contact needs a breather after
        // each of their jobs (BusyMinutes), and every ordinary freelance mission shortens it and spreads the word.

        public const double BusyMinutes = 30, ShortenMinutes = 10;
        public const int WordGain = 15;

        static double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

        /// <summary>Seconds until 'id' has a new job (0: now).</summary>
        public static double BusyFor(string id) =>
            !string.IsNullOrEmpty(id) && Session.ContactBusyUntil.TryGetValue(id, out double t) ? Math.Max(0, t - Now) : 0;

        public static void StartBreather(string id) { if (!string.IsNullOrEmpty(id)) Session.ContactBusyUntil[id.ToLowerInvariant()] = Now + BusyMinutes * 60; }

        /// <summary>An ordinary freelance mission done (a bar agent's, not a contact's): every contact already met hears of it
        /// (+WordGain reputation) and their breather shortens by ShortenMinutes.</summary>
        public static void WordGetsAround()
        {
            var met = new List<string>();
            foreach (var kv in Session.ContactRep) if (kv.Value > 0) met.Add(kv.Key);
            foreach (var k in new List<string>(Session.ContactBusyUntil.Keys)) Session.ContactBusyUntil[k] -= ShortenMinutes * 60;
            if (met.Count == 0) return;
            foreach (string id in met) Add(id, WordGain);
            GameHooks.Notice?.Invoke(string.Format(Localization.Extra("repWordAround", "Word gets around: your contacts heard about the job (+{0} reputation each)."), WordGain));
        }

        // ---- The job board (the user's request 2026-11-30: not always the same missions; a taken one is gone and a new one
        // fills its place up to a limit; missions expire): per contact a few jobs drawn from what the pilot's reputation
        // unlocks, each for 40-90 minutes; a taken one leaves at once.

        public static int BoardSize(string id) => 3 + (Level(id) >= 3 ? 1 : 0);
        public const double BoardMinMinutes = 40, BoardMaxMinutes = 90;

        /// <summary>The board of 'id' brought up to date: expired jobs and ones not in 'pool' (no longer offered or unlocked)
        /// go, new ones from 'pool' (name, reputation level) fill it up, the higher levels likelier, never the one done
        /// last. The board's mission names, in their order.</summary>
        public static List<string> Board(string id, IList<KeyValuePair<string, int>> pool, System.Random rng = null)
        {
            id = (id ?? "").ToLowerInvariant();
            rng ??= new System.Random();
            if (!Session.ContactBoards.TryGetValue(id, out var board)) Session.ContactBoards[id] = board = new List<KeyValuePair<string, double>>();
            double now = Now;
            var gone = board.Where(e => e.Value <= now).Select(e => e.Key).ToList();   // expired: not drawn again at once
            board.RemoveAll(e => e.Value <= now || !pool.Any(p => p.Key == e.Key));
            Session.ContactLastDone.TryGetValue(id, out string last);
            var free = pool.Where(p => !board.Any(e => e.Key == p.Key) && p.Key != last && !gone.Contains(p.Key)).ToList();
            if (free.Count == 0) free = pool.Where(p => !board.Any(e => e.Key == p.Key) && p.Key != last).ToList();
            if (free.Count == 0 && board.Count == 0) free = pool.Where(p => !board.Any(e => e.Key == p.Key)).ToList();   // only the last one left
            while (board.Count < BoardSize(id))
            {
                if (free.Count == 0)
                {
                    free = pool.Where(p => p.Key != last && !board.Any(e => e.Key == p.Key)).ToList();
                    if (free.Count == 0) break;
                }
                int total = free.Sum(p => 1 + p.Value * 2), r = rng.Next(total), pick = 0;
                for (int i = 0; i < free.Count; i++) { r -= 1 + free[i].Value * 2; if (r < 0) { pick = i; break; } }
                double minutes = BoardMinMinutes + rng.NextDouble() * (BoardMaxMinutes - BoardMinMinutes);
                board.Add(new KeyValuePair<string, double>(free[pick].Key, now + minutes * 60));
                free.RemoveAt(pick);
            }
            return board.Select(e => e.Key).ToList();
        }

        /// <summary>Seconds a board job stays (0: not on the board).</summary>
        public static double ExpiresIn(string id, string mission) =>
            Session.ContactBoards.TryGetValue(id ?? "", out var b) && b.Find(e => e.Key == mission) is var e && e.Key != null ? Math.Max(0, e.Value - Now) : 0;

        /// <summary>A job taken: off the board at once (its place is filled at the next look), and remembered as the last.</summary>
        public static void Take(string id, string mission)
        {
            if (string.IsNullOrEmpty(id)) return;
            id = id.ToLowerInvariant();
            if (Session.ContactBoards.TryGetValue(id, out var b)) b.RemoveAll(e => e.Key == mission);
            Session.ContactLastDone[id] = mission;
        }

        public static List<string> Save()
        {
            var list = new List<string>();
            foreach (var kv in Session.ContactRep) list.Add(kv.Key + "|" + kv.Value.ToString(CultureInfo.InvariantCulture));
            foreach (var kv in Session.ContactBusyUntil) if (kv.Value > Now) list.Add("busy:" + kv.Key + "|" + ((long)kv.Value).ToString(CultureInfo.InvariantCulture));
            foreach (var kv in Session.ContactBoards)
                foreach (var e in kv.Value) if (e.Value > Now) list.Add("board:" + kv.Key + ":" + e.Key + "|" + ((long)e.Value).ToString(CultureInfo.InvariantCulture));
            foreach (var kv in Session.ContactLastDone) list.Add("last:" + kv.Key + ":" + kv.Value + "|0");
            return list;
        }

        public static void Load(List<string> lines)
        {
            Session.ContactRep = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Session.ContactBusyUntil = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            Session.ContactBoards = new Dictionary<string, List<KeyValuePair<string, double>>>(StringComparer.OrdinalIgnoreCase);
            Session.ContactLastDone = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in lines ?? new List<string>())
            {
                int bar = e?.LastIndexOf('|') ?? -1;
                if (bar > 0 && e.StartsWith("board:", StringComparison.Ordinal) && long.TryParse(e.Substring(bar + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out long ends))
                {
                    string rest = e.Substring(6, bar - 6);
                    int colon = rest.IndexOf(':');
                    if (colon <= 0) continue;
                    string cid = rest.Substring(0, colon).ToLowerInvariant();
                    if (!Session.ContactBoards.TryGetValue(cid, out var b)) Session.ContactBoards[cid] = b = new List<KeyValuePair<string, double>>();
                    b.Add(new KeyValuePair<string, double>(rest.Substring(colon + 1), ends));
                }
                else if (bar > 0 && e.StartsWith("last:", StringComparison.Ordinal))
                {
                    string rest = e.Substring(5, bar - 5);
                    int colon = rest.IndexOf(':');
                    if (colon > 0) Session.ContactLastDone[rest.Substring(0, colon).ToLowerInvariant()] = rest.Substring(colon + 1);
                }
                else if (bar > 0 && e.StartsWith("busy:", StringComparison.Ordinal) && long.TryParse(e.Substring(bar + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out long until))
                    Session.ContactBusyUntil[e.Substring(5, bar - 5).ToLowerInvariant()] = until;
                else if (bar > 0 && int.TryParse(e.Substring(bar + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int p))
                    Session.ContactRep[e.Substring(0, bar).ToLowerInvariant()] = Math.Max(0, p);
            }
        }
    }
}
