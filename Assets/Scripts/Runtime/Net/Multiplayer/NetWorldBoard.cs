// NetWorldBoard.cs
// NetWorld: the weekly renown board, what every game sees (NetState's world) and the /world command (part of the partial
// NetWorld).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetWorld
    {
        // ---- the board

        /// <summary>Every 10 s: the renown each pilot online earned this week (their card's), the week's top kept; a new week
        /// keeps the last one's top three and tells everyone.</summary>
        static void TickBoard()
        {
            int week = Career.WeekOfDay((int)Math.Floor(Now / 86400.0));
            if (save.boardWeek != week)
            {
                save.lastBoard.Clear();
                if (save.boardWeek >= 0 && save.board.Count > 0)
                {
                    var top = Sorted().Take(3).ToList();
                    save.lastBoard = top.Select(r => r.name + "|" + r.renown.ToString(CultureInfo.InvariantCulture)).ToList();
                    if (top.Count > 0)
                        Announce(string.Format(X("worldBoardWeek", "Pilots of the week: {0}."), string.Join(", ", top.Select((r, i) => $"{i + 1}. {NetNews.Safe(r.name)} ({r.renown:N0})"))),
                                 -1, NetNews.Kind.Pilot);
                }
                save.board.Clear();
                save.boardWeek = week;
                dirty = true;
            }
            foreach (var p in NetPlayer.All)
            {
                if (p == null || !p.IsSpawned || p.Observer) continue;
                var card = PilotCard.Parse(p.Card, 0);
                if (card.weekRenown <= 0) continue;
                long renown = Math.Min(card.weekRenown, 250000);   // a card is the player's own word: a sane ceiling
                string key = KeyOf(p);
                int i = save.board.FindIndex(l => l.StartsWith(key + "|", StringComparison.Ordinal));
                string line = key + "|" + p.DisplayName.Replace('|', '/') + "|" + renown.ToString(CultureInfo.InvariantCulture);
                if (i < 0) { save.board.Add(line); dirty = true; }
                else if (save.board[i] != line) { save.board[i] = line; dirty = true; }
            }
            if (save.board.Count > 500) save.board = Sorted().Take(500).Select(r => r.key + "|" + r.name + "|" + r.renown.ToString(CultureInfo.InvariantCulture)).ToList();
        }

        static IEnumerable<(string key, string name, long renown)> Sorted() =>
            save.board.Select(l => l.Split('|')).Where(p => p.Length >= 3)
                .Select(p => (p[0], p[1], long.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : 0))
                .OrderByDescending(r => r.Item3);

        // ---- published

        static void Publish()
        {
            var state = NetState.Instance;
            if (state == null || !state.IsSpawned) return;
            var pub = new WorldPublic { bonus = save.bonusUntil > Now ? save.bonus : 0f, bonusUntil = save.bonusUntil, opsWon = save.opsWon, eventsWon = save.eventsWon,
                                        warChest = save.warChest, sponsorPool = save.sponsorPool };
            pub.patrons.AddRange(Patrons());
            pub.wanted.AddRange(WantedPublic());
            pub.history.AddRange(save.history.Take(5).Select(h => Cut(h, 90)));
            pub.board.AddRange(Sorted().Take(10).Select(r => Cut(r.name, 24) + "|" + r.renown.ToString(CultureInfo.InvariantCulture)));
            pub.lastBoard.AddRange(save.lastBoard);
            var def = OpDef;
            if (def != null)
            {
                var op = save.op;
                var phase = CurrentPhase();
                pub.hasOp = true;
                pub.op = new WorldOpPublic
                {
                    title = Cut(def.title, 48), text = Cut(def.text, 220), phase = op.phase, phases = def.phases.Count, station = op.station, item = op.item,
                    total = op.total, target = op.target, phaseEnds = op.phaseEnds, nextAt = op.nextAt, state = op.state, climaxEvent = op.climaxEvent, won = op.won,
                    goal = phase?.goal ?? "", phaseTitle = Cut(phase?.title ?? "", 60), phaseText = Cut(phase?.text ?? "", 160),
                    climax = Cut(WorldDefs.Event(def.climax)?.title ?? "", 48),
                };
            }
            foreach (var e in save.events.OrderBy(x => x.state >= 2).ThenByDescending(x => x.climax))
            {
                var d = WorldDefs.Event(e.key);
                if (!WorldDefs.CanRun(d)) continue;
                if (pub.events.Count >= 8) break;
                pub.events.Add(new WorldEventPublic
                {
                    id = e.id, station = e.station, state = e.state, killed = e.killed, budget = e.budget, race = d.race, alive = d.alive,
                    alivePerPlayer = d.alivePerPlayer, maxAlive = d.maxAlive, allyRace = d.allyRace, allies = d.allies, tag = TagBase + e.id * 4,
                    key = d.key, title = Cut(e.title.Length > 0 ? e.title : d.title, 48), text = Cut(d.text, 160), kind = d.kind, boss = d.boss, scenario = d.scenario ?? "",
                    bossName = Cut(e.bossName.Length > 0 ? e.bossName : d.bossName, 32),
                    ships = d.ships.Take(12).ToList(), hull = d.hull * e.hull, guns = d.guns * e.guns, start = e.start, end = e.end,
                    carrierStation = d.kind == "heist" ? (e.carrier.Length > 0 ? CarrierStation(e) : e.cargoStation) : -1, carrierName = Cut(e.carrierName, 24),
                    bossSeen = e.bossSeen, alliesSeen = e.alliesSeen, enemyCapitalSeen = e.enemyCapitalSeen, allyCapitalSeen = e.allyCapitalSeen, climax = e.climax,
                });
            }
            string json = PublicJson(pub);
            if (json != published && state.SetWorld(json)) published = json;
        }

        internal static string PublicJson(WorldPublic pub)
        {
            string json = JsonUtility.ToJson(pub);
            while (Encoding.UTF8.GetByteCount(json) > 4000)
            {
                if (pub.events.Count > 0 && pub.events[pub.events.Count - 1].state >= 2) pub.events.RemoveAt(pub.events.Count - 1);
                else if (pub.history.Count > 0) pub.history.RemoveAt(pub.history.Count - 1);
                else if (pub.board.Count > 0) pub.board.RemoveAt(pub.board.Count - 1);
                else if (pub.wanted.Count > 0) pub.wanted.RemoveAt(pub.wanted.Count - 1);
                else if (pub.patrons.Count > 0) pub.patrons.RemoveAt(pub.patrons.Count - 1);
                else if (pub.lastBoard.Count > 0) pub.lastBoard.RemoveAt(pub.lastBoard.Count - 1);
                else if (pub.events.Exists(e => !string.IsNullOrEmpty(e.text))) pub.events.ForEach(e => e.text = "");
                else if (pub.hasOp && !string.IsNullOrEmpty(pub.op.text)) pub.op.text = "";
                else if (pub.events.Count > 0) pub.events.RemoveAt(pub.events.Count - 1);
                else if (pub.hasOp) { pub.hasOp = false; pub.op = null; }
                else break;
                json = JsonUtility.ToJson(pub);
            }
            return json;
        }

        static string Cut(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s.Substring(0, n);

        // ---- /world

        /// <summary>/world [list | start &lt;key&gt; [station] | stop | op [key | next | off | on] | skirmish &lt;hours&gt; | scale
        /// &lt;x&gt; | reload]: everyone may read the state, admins change it.</summary>
        internal static string Command(string args, GoF2Remake.Events.IPilot by)
        {
            if (!running || save == null) return X("worldOff", "The world director doesn't run in this session.");
            var words = (args ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string verb = words.Length > 0 ? words[0].ToLowerInvariant() : "";
            if (verb == "" || verb == "info") return Info();
            if (verb == "donate") return Donate(by, words.Length > 1 ? words[1] : "");
            if (verb == "list")
                return string.Format(X("worldList", "World events: {0}. Operations: {1}."), string.Join(", ", WorldDefs.Events.Where(WorldDefs.CanRun).Select(e => e.key)),
                    string.Join(", ", WorldDefs.Operations.Select(o => o.key)));
            if (by != null && !NetCommands.IsAdmin(by)) return X("worldAdminOnly", "Only admins change the world events.");
            double now = Now;
            switch (verb)
            {
                case "start":
                {
                    if (words.Length < 2) return X("worldStartUsage", "/world start <event> [station] [now]");
                    var def = WorldDefs.Event(words[1]);
                    if (def != null && !WorldDefs.CanRun(def)) return X("worldEventDisabled", "That world event is disabled.");
                    if (def == null) return X("worldNoEvent", "No such world event (/world list).");
                    bool at = words.Length > 2 && int.TryParse(words[2], out int s) && NetGuard.Station(s);
                    int station = at ? int.Parse(words[2]) : (by != null && by.Station >= 0 ? by.Station : PickStation());
                    if (station < 0) station = PickStation();
                    bool soon = words.Any(w => w.Equals("now", StringComparison.OrdinalIgnoreCase));   // in 5 s (tests, an admin's surprise)
                    station = NewEvent(def, station, now + (soon ? 5 : 60), false).station;
                    return string.Format(soon ? X("worldStartedNow", "{0} at {1} in a moment.") : X("worldStarted", "{0} at {1} in a minute."), def.title, Place(station));
                }
                case "stop":
                {
                    var e = save.events.FirstOrDefault(x => x.state <= 1);
                    if (e == null) return X("worldNoneRunning", "No world event is on.");
                    var def = WorldDefs.Event(e.key);
                    if (def != null) EndEvent(e, def, false, now); else save.events.Remove(e);
                    return "";
                }
                case "op":
                {
                    if (Modding.ModContent.WorldOperationsDisabled) return X("worldOpsDisabledByMod", "Community operations are disabled by an active mod.");
                    string what = words.Length > 1 ? words[1].ToLowerInvariant() : "";
                    if (what == "off") { save.operationsOff = true; dirty = true; return X("worldOpsOff", "Operations off."); }
                    if (what == "on") { save.operationsOff = false; dirty = true; return X("worldOpsOn", "Operations on."); }
                    if (what == "next")
                    {
                        if (!save.hasOp) { save.nextOp = now; return ""; }
                        if (save.op.state == 0) { save.op.phaseEnds = now; return ""; }
                        if (save.op.state == 1) return "The operation is waiting for its climax. It cannot skip that battle.";
                        save.op.nextAt = now; return "";
                    }
                    if (what.Length > 0)
                    {
                        if (WorldDefs.Operation(what) == null) return X("worldNoOperation", "No such operation.");
                        return StartOperation(what, now);
                    }
                    return Info();
                }
                case "skirmish":
                    if (words.Length < 2 || !float.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float h)) return X("worldSkirmishUsage", "/world skirmish <hours, 0 = off>");
                    save.skirmishHours = Mathf.Clamp(h, 0f, 168f);
                    save.nextSkirmish = now + save.skirmishHours * 3600.0;
                    dirty = true;
                    return string.Format(X("worldSkirmishSet", "A world event every {0} h."), save.skirmishHours.ToString("0.##", CultureInfo.InvariantCulture));
                case "scale":
                    if (words.Length < 2 || !float.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)) return X("worldScaleUsage", "/world scale <x: the goals' size>");
                    save.goalScale = Mathf.Clamp(x, 0.05f, 100f);
                    dirty = true;
                    return string.Format(X("worldScaleSet", "Goals x{0} (from the next phase)."), save.goalScale.ToString("0.##", CultureInfo.InvariantCulture));
                case "reload":
                    WorldDefs.Load();
                    return string.Format(X("worldReloaded", "{0} events, {1} operations.{2}"), WorldDefs.Events.Count, WorldDefs.Operations.Count,
                        WorldDefs.Problems.Count > 0 ? " " + string.Join("; ", WorldDefs.Problems.Take(5)) : "");
            }
            return X("worldUsage", "/world [list | donate <credits> | start <event> [station] [now] | stop | op [key | next | on | off] | skirmish <hours> | scale <x> | reload]");
        }

        static string Info()
        {
            var sb = new StringBuilder();
            double now = Now;
            var def = OpDef;
            if (def != null && save.op.state == 0)
                sb.Append(string.Format(X("worldInfoOp", "{0}, phase {1}/{2}: {3}: {4} / {5} ({6} left). "), def.title, save.op.phase + 1, def.phases.Count, PhaseTitle(),
                    save.op.total.ToString("N0"), save.op.target.ToString("N0"), Career.Duration(save.op.phaseEnds - now)));
            foreach (var e in save.events.Where(x => x.state <= 1))
            {
                var d = WorldDefs.Event(e.key);
                if (!WorldDefs.CanRun(d)) continue;
                sb.Append(e.state == 0 ? string.Format(X("worldInfoSoon", "{0} at {1} in {2}. "), d.title, Place(e.station), Career.Duration(e.start - now))
                                       : string.Format(X("worldInfoNow", "{0} at {1} now ({2} left). "), d.title, Place(e.station), Career.Duration(e.end - now)));
            }
            if (sb.Length == 0) sb.Append(string.Format(X("worldInfoQuiet", "All quiet. The next world event in about {0}."), Career.Duration(save.nextSkirmish - now)));
            return sb.ToString().Trim();
        }
    }
}
