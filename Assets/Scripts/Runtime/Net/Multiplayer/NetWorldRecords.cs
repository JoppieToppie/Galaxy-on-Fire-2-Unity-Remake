// NetWorldRecords.cs
// NetWorld: the best times and scores of the remake's timed missions (the Void rifts, the time trials; the user's request
// 2026-11-30 "cool multiplayer features": EVE's Abyssal Deadspace tables, an arcade racer's course records; part of the
// partial NetWorld). An event graph's line "record <players> <board> <value> [high]" (NetAdmin.Record) enters each pilot's
// value: lower is better unless "high". A session's server keeps each board's ten best ("board|key|name|value") in
// world.json (in memory without profiles or in a co-op session); single player keeps the pilot's own best per board
// (PlayerPrefs). /records [board] lists them.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GoF2Remake.Events;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetWorld
    {
        const int RecordsKept = 10;
        static readonly List<string> memoryRecords = new List<string>();
        static List<string> Records => save != null ? save.records : memoryRecords;

        /// <summary>"m:ss.s" for a time, else the number.</summary>
        public static string RecordValue(double v, bool high) =>
            high ? Math.Round(v).ToString("N0", CultureInfo.CurrentCulture)
                 : $"{(int)(v / 60)}:{(v % 60).ToString("00.0", CultureInfo.InvariantCulture)}";

        static string BoardName(string board) => board.Replace('_', ' ');

        /// <summary>A pilot's run on a board: kept if it beats their own; the line telling them how it went.</summary>
        internal static string Record(IPilot p, string board, double value, bool high)
        {
            if (p == null || string.IsNullOrEmpty(board) || double.IsNaN(value) || double.IsInfinity(value)) return "";
            board = board.Replace('|', '_');
            string shown = RecordValue(value, high);
            if (EventHost.Local)
            {
                string pref = "gof2.record." + board;
                bool has = PlayerPrefs.HasKey(pref);
                double best = has ? double.Parse(PlayerPrefs.GetString(pref), CultureInfo.InvariantCulture) : value;
                bool better = !has || (high ? value > best : value < best);
                if (better) { PlayerPrefs.SetString(pref, value.ToString("R", CultureInfo.InvariantCulture)); PlayerPrefs.Save(); }
                return better ? string.Format(X("recordNewOwn", "{0}: {1}. A new personal best!"), BoardName(board), shown)
                              : string.Format(X("recordOwn", "{0}: {1}. Your best: {2}."), BoardName(board), shown, RecordValue(best, high));
            }
            string key = p is NetPlayer np ? KeyOf(np) : "name:" + p.DisplayName;
            var rows = Rows(board, high);
            int mine = rows.FindIndex(r => r.key == key);
            bool improved = mine < 0 || (high ? value > rows[mine].value : value < rows[mine].value);
            if (improved)
            {
                if (mine >= 0) rows.RemoveAt(mine);
                rows.Add((key, p.DisplayName.Replace('|', '/'), value));
                rows = high ? rows.OrderByDescending(r => r.value).ToList() : rows.OrderBy(r => r.value).ToList();
                var list = Records;
                list.RemoveAll(l => l.StartsWith(board + "|", StringComparison.Ordinal));
                foreach (var r in rows)
                    list.Add(board + "|" + r.key + "|" + r.name + "|" + r.value.ToString("R", CultureInfo.InvariantCulture) + (high ? "|h" : "|l"));
                dirty = true;
            }
            int rank = rows.FindIndex(r => r.key == key) + 1;
            if (improved && rank == 1 && rows.Count > 1)
                Announce(string.Format(X("recordServer", "{0} set the record on {1}: {2}!"), NetNews.Safe(p.DisplayName), BoardName(board), shown), -1, NetNews.Kind.Pilot);
            string place = rank > 0 && rank <= RecordsKept ? string.Format(X("recordRank", " #{0} on this server."), rank) : "";
            return improved ? string.Format(X("recordNewOwn", "{0}: {1}. A new personal best!"), BoardName(board), shown) + place
                            : string.Format(X("recordOwn", "{0}: {1}. Your best: {2}."), BoardName(board), shown, RecordValue(rows[mine].value, high)) + place;
        }

        static List<(string key, string name, double value)> Rows(string board, bool high)
        {
            var rows = new List<(string, string, double)>();
            foreach (var l in Records)
            {
                var f = l.Split('|');
                if (f.Length < 4 || f[0] != board || !double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) continue;
                rows.Add((f[1], f[2], v));
            }
            return rows;
        }

        /// <summary>/records [board]: the boards, or one board's ten best.</summary>
        internal static string RecordsCommand(string args, IPilot by)
        {
            string board = (args ?? "").Trim().Replace(' ', '_');
            var boards = Records.Select(l => l.Split('|')[0]).Distinct().OrderBy(b => b).ToList();
            if (board.Length == 0)
                return boards.Count == 0 ? X("recordsNone", "No records yet: fly a Void rift or a time trial.")
                                         : string.Format(X("recordsBoards", "Records: {0}. /records <board> for its ten best."), string.Join(", ", boards.Select(BoardName)));
            string found = boards.FirstOrDefault(b => string.Equals(b, board, StringComparison.OrdinalIgnoreCase));
            if (found == null) return X("recordsNoBoard", "No such board (/records lists them).");
            // Times are kept lowest first, scores highest first: the stored order is the board's.
            var rows = Rows(found, false);
            var first = (Records.FirstOrDefault(l => l.StartsWith(found + "|", StringComparison.Ordinal)) ?? "").Split('|');
            bool high = first.Length > 4 ? first[4] == "h" : rows.Count > 1 && rows[0].value > rows[rows.Count - 1].value;
            return BoardName(found) + ": " + string.Join(", ", rows.Take(RecordsKept).Select((r, i) => $"{i + 1}. {r.name} {RecordValue(r.value, high)}"));
        }
    }
}
