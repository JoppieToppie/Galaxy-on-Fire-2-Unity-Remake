// MovieModePicks.cs
// Movie mode's pick lists (MovieMode.cs has the fields), asked for 2026-12-02: "Moves with / Looks at ... selectable from
// list instead of typing, also other fields like that, only when manual input is actually necessary", and "add cue gets
// over the screen, long lists need a scroll". A list is a button showing the value that opens the options' drop-down
// (ChoicePopup: over the whole HUD, kept on screen, scrolling past 8 rows):
//   names    what a camera or object key moves with / looks at, the object of a track, the ship and the target of an
//            "npc" cue: the player, the tracks' ships, the ships the cues name, missiles; "Other..." swaps the list for
//            a field (a ship the movie doesn't make, a scene object's name)
//   orders   an "npc" cue's order and a spawn's ship type and side: the command's own words (Events.MovieCueWords
//            changes that part of the line; the line itself stays below for the rest)
//   tweens   how a speed, effect or rotation key's number is reached (MovieTimeline.Ease)
//   Add cue  the cue templates
// Still typed: numbers, a new ship's name, texts, and anything in a command the lists don't cover.

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Events;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public sealed partial class MovieMode
    {
        /// <summary>A list in the inspector: a button showing 'values[current]' ('shown' when it isn't one of them).</summary>
        Button Pick(VisualElement parent, IList<string> values, int current, Action<int> pick, string shown = null, Func<int, Texture2D> icon = null)
        {
            var list = new string[values.Count];
            values.CopyTo(list, 0);
            Button b = null;
            b = Btn(parent, (shown ?? (current >= 0 && current < list.Length ? list[current] : "—")) + " ▼", () =>
            {
                if (ChoicePopup.IsOpenFor(b)) ChoicePopup.Close(); else ChoicePopup.Open(b, list, current, pick, icon);
            });
            b.AddToClassList("movie-pick");
            return b;
        }

        /// <summary>A name from a list, with "Other..." to type one that isn't in it ('none': a first row for no name).
        /// 'owner' and 'which' tell the field being typed in from the inspector's other lists.</summary>
        void PickName(string label, object owner, string which, List<string> names, string current, bool none, Action<string> set)
        {
            var row = Pair(label);
            if (typedFor == owner && typedWhich == which)
            {
                var f = Field(row, "movie-field--name", v => { typedFor = null; set(v.Trim()); });
                f.name = "movieTyped";
                f.SetValueWithoutNotify(current);
                f.RegisterCallback<FocusOutEvent>(_ => { if (typedFor == owner) { typedFor = null; inspector.schedule.Execute(Rebuild); } });
                return;
            }
            var values = new List<string>();
            if (none) values.Add("—");
            values.AddRange(names);
            int at = values.FindIndex(n => string.Equals(n, current, StringComparison.OrdinalIgnoreCase));
            if (current.Length == 0) at = none ? 0 : -1;
            else if (at < 0) { at = values.Count; values.Add(current); }
            values.Add(T("moviePickOther", "Other (type a name)..."));
            Pick(row, values, at, i =>
            {
                if (i == values.Count - 1)
                {
                    typedFor = owner; typedWhich = which;
                    Rebuild();
                    inspector.Q<TextField>("movieTyped")?.Focus();
                }
                else set(none && i == 0 ? "" : values[i]);
            });
        }

        /// <summary>The movie's ships by name: the player's (in a movie with one), the tracks' objects, the ships the
        /// cues name ("named X"); 'without': not this one.</summary>
        List<string> ShipNames(string without = null)
        {
            var names = new List<string>();
            void Add(string n)
            {
                if (n.Length > 0 && !string.Equals(n, without, StringComparison.OrdinalIgnoreCase)
                    && !names.Exists(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase))) names.Add(n);
            }
            if (!noShip) Add("player");
            foreach (var t in movie.tracks) if (!noShip || !string.Equals(t.target, "player", StringComparison.OrdinalIgnoreCase)) Add(t.target);
            foreach (var c in movie.cues)
            {
                var w = MovieTimeline.Clean(c.command).Split(' ');
                for (int j = 0; j + 1 < w.Length; j++) if (w[j] == "named") Add(w[j + 1]);
            }
            return names;
        }

        /// <summary>... and the missiles in flight: the newest of all, or a ship's own (Find).</summary>
        List<string> TargetNames(string without = null)
        {
            var names = ShipNames(without);
            int ships = names.Count;
            names.Add("missile");
            for (int i = 0; i < ships; i++) names.Add("missile of " + names[i]);
            return names;
        }

        /// <summary>Every ship type there is (the active mods' too; not the placeholders of mods that are off, nor the
        /// table's rows without a model: the menu's rule): its number and its name.</summary>
        static void ShipTypes(List<int> numbers, List<string> names)
        {
            var db = Database.Shared;
            for (int i = 0; db.Ship(i) != null; i++)
                if (!Modding.ModContent.IsMissingShip(i) && db.ShipAssembly(i) != null) { numbers.Add(i); names.Add(ItemInfo.ShipName(i)); }
        }

        /// <summary>The items a cue's gun (lasers, blasters, auto cannons, thermo) or missile (rockets, missiles, cluster
        /// missiles: what an NPC's launcher flies, NpcShip.MakeGun) can be, the active mods' too.</summary>
        static void Weapons(bool missiles, List<int> numbers, List<string> names)
        {
            foreach (var it in Database.Shared.Items)
            {
                int kind = it.categoryId;
                bool fits = missiles ? kind == (int)Flight.Gun.Kind.Rocket || kind == (int)Flight.Gun.Kind.Missile || kind == (int)Flight.Gun.Kind.ClusterMissile
                                     : kind >= (int)Flight.Gun.Kind.Laser && kind <= (int)Flight.Gun.Kind.Thermo;
                if (!fits || Modding.ModContent.IsMissingItem(it.index)) continue;
                string name = GameNames.Item(it.index);
                numbers.Add(it.index);
                names.Add(string.IsNullOrEmpty(name) ? it.name : name);
            }
        }

        /// <summary>A spawn's ship type and side as lists ('words': a "spawn" cue's line or a track's spawn words).</summary>
        void SpawnPicks(string words, Action<string> set)
        {
            int ship = MovieCueWords.SpawnShip(words);
            if (ship >= 0)
            {
                var numbers = new List<int>();
                var types = new List<string>();
                ShipTypes(numbers, types);
                Pick(Pair(T("movieShipType", "Ship type")), types, numbers.IndexOf(ship), i => set(MovieCueWords.WithSpawnShip(words, numbers[i])), ItemInfo.ShipName(ship),
                     i => ItemInfo.ShipIcon(numbers[i]));
            }
            Pick(Pair(T("movieSide", "Side")), MovieCueWords.Sides, MovieCueWords.SpawnSide(words), i => set(MovieCueWords.WithSpawnSide(words, i)));
        }

        /// <summary>The lists of a cue whose line they can read: an "npc" order's ship, order and target, a spawn's ship
        /// type and side. The line itself is the field under them.</summary>
        void CuePicks(MovieCue cue)
        {
            string c = cue.command;
            void Set(string command) { Change(); cue.command = command; Rebuild(); }
            if (MovieCueWords.Npc(c, out _, out _, out _))
            {
                string ship = MovieCueWords.NpcShip(c), order = MovieCueWords.NpcOrder(c);
                PickName(T("movieCueShip", "Ship"), cue, "ship", ShipNames(), ship, false, v => { if (v.Length > 0) Set(MovieCueWords.WithNpcShip(c, v)); });
                var orders = EventShipOrders.Orders;
                Pick(Pair(T("movieCueOrder", "Order")), orders, Array.IndexOf(orders, order), i => Set(MovieCueWords.WithNpcOrder(c, orders[i], OrderRest(orders[i], ship))));
                if (MovieCueWords.TakesTarget(order, out bool optional))
                    PickName(T("movieCueTarget", "Target"), cue, "target", ShipNames(ship), MovieCueWords.NpcTarget(c), optional, v => Set(MovieCueWords.WithNpcTarget(c, v)));
                // Its gun or missile for this cue (asked for 2026-12-02: "different missiles ... can look different"); the
                // player's ship fires what it has mounted.
                if ((order == "fire" || order == "missile") && !string.Equals(ship, "player", StringComparison.OrdinalIgnoreCase))
                {
                    var numbers = new List<int> { -1 };
                    var names = new List<string> { T("movieCueOwn", "Its own") };
                    Weapons(order == "missile", numbers, names);
                    int item = MovieCueWords.NpcItem(c);
                    Pick(Pair(T("movieCueWeapon", "Weapon")), names, numbers.IndexOf(item), i => Set(MovieCueWords.WithNpcItem(c, numbers[i])),
                         numbers.Contains(item) ? null : GameNames.Item(item), i => numbers[i] < 0 ? null : ItemInfo.ItemIcon(numbers[i]));
                }
                if (order == "cloak") Check(T("movieCueCloak", "CLOAK"), MovieCueWords.CloakOn(c), v => cue.command = MovieCueWords.WithCloak(c, v));
            }
            else if (MovieTimeline.Clean(c).StartsWith("spawn ", StringComparison.OrdinalIgnoreCase)) SpawnPicks(c, Set);
        }

        /// <summary>What follows a new order's word: where the camera looks, the player (or another ship), a usual number.</summary>
        string OrderRest(string order, string ship)
        {
            switch (order)
            {
                case "goto": case "route": return Ahead();
                case "follow": case "escort": case "attack":
                    bool me = string.Equals(ship, "player", StringComparison.OrdinalIgnoreCase);
                    var others = ShipNames(ship);
                    return !noShip && !me ? "player" : others.Count > 0 && others[0] != "player" ? "ship " + others[0] : "player";
                case "speed": return "2";
                case "fire": return "for 3";
                case "cloak": return "on";
                default: return "";
            }
        }

        /// <summary>A key's tween as a list.</summary>
        void PickTween(int current, Action<int> set)
        {
            string[] names = { T("movieTweenSmooth", "Smooth"), T("movieTweenLinear", "Linear"), T("movieTweenIn", "Ease in"), T("movieTweenOut", "Ease out") };
            Pick(Pair(T("movieTween", "Transition")), names, Mathf.Clamp(current, 0, names.Length - 1), i => { Change(); set(i); Rebuild(); });
        }

        /// <summary>The clips' settings as lists (the recorder's own: Options and the clips manager show them too), asked
        /// for 2026-12-02: set before a track is made, changed later. Another frame rate puts every marker on its frames.</summary>
        void ClipPicks()
        {
            if (!ScreenRecorder.Supported) return;
            Pick(Pair(T("recordFrameRate", "Recording frame rate")), Array.ConvertAll(Settings.RecordFrameRates, f => f + " fps"), Settings.RecordFrameRate, i =>
            {
                Change();
                Settings.RecordFrameRate = i;
                movie.SnapTimes(Snap);
                SetPlayhead(playhead);
                Rebuild();
            });
            Pick(Pair(T("recordResolution", "Recording resolution")), Array.ConvertAll(Settings.RecordHeights, h => h == 0 ? T("recordScreen", "Screen") : h + "p"),
                 Settings.RecordResolution, i => { Settings.RecordResolution = i; Rebuild(); });
            Pick(Pair(T("recordAspect", "Recording aspect ratio")), Array.ConvertAll(Settings.RecordAspectNames, n => n.Length == 0 ? T("recordScreen", "Screen") : n),
                 Settings.RecordAspect, i => { Settings.RecordAspect = i; Rebuild(); });
        }

        /// <summary>The frames' lines behind the lanes: one per frame where they are 4 px apart or more, else every 2nd,
        /// 5th, 10th... (zoom in to see each frame).</summary>
        void DrawFrames(MeshGenerationContext ctx)
        {
            float w = frameGrid.contentRect.width, h = frameGrid.contentRect.height, span = ViewSpan, frame = Snap;
            if (w < 1f || h < 1f || span <= 0f) return;
            int fps = Mathf.RoundToInt(1f / frame), every = 1;
            foreach (int n in new[] { 1, 2, 5, 10, fps, fps * 2, fps * 5, fps * 10, fps * 30, fps * 60 })
            {
                every = n;
                if (w / span * frame * n >= 4f) break;
            }
            var p = ctx.painter2D;
            p.lineWidth = 1f;
            p.strokeColor = new Color(1f, 1f, 1f, every == 1 ? 0.12f : 0.06f);
            p.BeginPath();
            float step = frame * every;
            for (int i = Mathf.CeilToInt(viewStart / step - 1e-3f); i * step <= viewStart + span; i++)
            {
                float x = (i * step - viewStart) / span * w;
                p.MoveTo(new Vector2(x, 0f));
                p.LineTo(new Vector2(x, h));
            }
            p.Stroke();
        }

        /// <summary>A list of actions at a button of the bar (a second press closes it); an entry without a text is left out.</summary>
        void Menu(Button button, params (string text, Action act)[] items)
        {
            if (ChoicePopup.IsOpenFor(button)) { ChoicePopup.Close(); return; }
            var list = Array.FindAll(items, i => i.text != null);
            ChoicePopup.Open(button, Array.ConvertAll(list, i => i.text), -1, i => list[i].act());
        }

        // ---- the cue list -------------------------------------------------------------------------------------------

        /// <summary>The cue templates' list at its button (a second press closes it).</summary>
        void ToggleCueMenu()
        {
            if (ChoicePopup.IsOpenFor(cueButton)) { ChoicePopup.Close(); return; }
            ChoicePopup.Open(cueButton, cueTemplates.ConvertAll(c => c.text).ToArray(), -1, i => AddCue(cueTemplates[i].command()));
        }

        /// <summary>The orders for one ship as a list at 'button' (an object track's "Add event").</summary>
        void ToggleEventMenu(Button button, MovieObjectTrack track)
        {
            if (ChoicePopup.IsOpenFor(button)) { ChoicePopup.Close(); return; }
            // (the player's own ship takes the four cue orders only: EventShipOrders.GivePlayer)
            var orders = string.Equals(track.target, "player", StringComparison.OrdinalIgnoreCase) ? new[] { "fire", "missile", "cloak", "boost" } : EventShipOrders.Orders;
            ChoicePopup.Open(button, orders, -1, i =>
            {
                string rest = OrderRest(orders[i], track.target);
                AddCue($"npc @a {track.target} {orders[i]}{(rest.Length > 0 ? " " + rest : "")}");
            });
        }
    }
}
