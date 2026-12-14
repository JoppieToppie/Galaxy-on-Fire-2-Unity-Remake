// ModBuilderScreenConditions.cs
// The Mod Builder's condition fields (part of ModBuilderScreen; Modding/README.md "Conditions"): the expression as text, an
// "+ Add…" / "+ And…" / "+ Or…" picker of the words (their station, item, ship, race or mission from the reference pickers,
// so no name has to be typed) and a line under it saying whether the game reads it (EventRunner.Condition, what the game
// itself checks). Discord 2026-11-13 (Spectre): "an interface to ensure we don't screw up syntax".

using System;
using System.Collections.Generic;
using GoF2Remake.Events;
using GoF2Remake.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public abstract partial class ModBuilderScreen
    {
        /// <summary>A condition word: its tile, the reference it takes (null: none) and the text it adds ({0} = the pick).</summary>
        internal static readonly (string key, string english, RefKind? kind, string text)[] ConditionWords =
        {
            ("mbCondWonMain", "The main story is won", null, "won(main)"),
            ("mbCondWonValkyrie", "The Valkyrie story is won", null, "won(valkyrie)"),
            ("mbCondWonSupernova", "The Supernova story is won", null, "won(supernova)"),
            ("mbCondLeftMido", "The player has left Mido", null, "systemsvisited >= 2"),
            ("mbCondStory", "The story step is at least", null, "campaign >= 20"),
            ("mbCondCredits", "Credits at least", null, "credits >= 100000"),
            ("mbCondRank", "Rank at least", null, "rank >= 5"),
            ("mbCondKills", "Kills at least", null, "kills >= 50"),
            ("mbCondStanding", "Standing with a race at least", RefKind.Race, "standing({0}) >= 50"),
            ("mbCondVisited", "Has docked at a station", RefKind.Station, "visited({0})"),
            ("mbCondHas", "Owns an item", RefKind.Item, "has({0}) > 0"),
            ("mbCondCargo", "Has an item in the hold", RefKind.Item, "cargo({0}) >= 1"),
            ("mbCondQuestDone", "A mission is done", RefKind.Quest, "quest({0}) == 2"),
            ("mbCondQuestOn", "A mission is under way", RefKind.Quest, "quest({0}) == 1"),
            ("mbCondBought", "Has bought a ship", RefKind.Ship, "bought({0})"),
            ("mbCondKilled", "Ships of a type destroyed", RefKind.Ship, "killed({0}) >= 10"),
            ("mbCondKillsWith", "Kills with a weapon", RefKind.Item, "killswith({0}) >= 10"),
            ("mbCondUnlocked", "Knows an item's blueprint", RefKind.Item, "unlocked({0})"),
            ("mbCondProduced", "Has built an item's blueprint", RefKind.Item, "produced({0}) > 0"),
            ("mbCondGold", "Gold medals at least", null, "medals(gold) >= 5"),
            ("mbCondAllGold", "Every medal gold", null, "medals(allgold)"),
        };

        /// <summary>A condition field (the event graphs' expressions, Modding/README.md "Conditions"): text, a picker of the
        /// words and, with 'check', whether the game reads it. A mission step's condition passes check false: it may name the
        /// mission's own variables, which only exist while it runs.</summary>
        protected void ConditionField(VisualElement parent, string label, string value, Action<string> set, bool check = true)
        {
            var f = Text(parent, label, value, 300, v => set(string.IsNullOrWhiteSpace(v) ? null : v.Trim()));
            f.textEdition.placeholder = T("mbAlways", "always");
            var row = Row(parent);
            Label verdict = check ? Add(parent, new Label(), "mbv-note") : null;
            var addButton = Act(row, T("mbCondAdd", "+ Add…"), () => Join(null), "mbv-step");
            var andButton = Act(row, T("mbCondAnd", "+ And…"), () => Join("and"), "mbv-step");
            var orButton = Act(row, T("mbCondOr", "+ Or…"), () => Join("or"), "mbv-step");
            void Check(string text)
            {
                bool empty = string.IsNullOrWhiteSpace(text);
                addButton.style.display = empty ? DisplayStyle.Flex : DisplayStyle.None;
                andButton.style.display = orButton.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
                if (verdict == null) return;
                string why = null;
                if (!empty) EventRunner.Condition(text, out why);   // the game's own check: a bad one counts as false there
                verdict.text = why == null ? "✓ " + T("mbCondReads", "The game reads it.") : "× " + why;
                verdict.EnableInClassList("mbv-warn", why != null);
                verdict.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
            }
            f.RegisterValueChangedCallback(e => Check(e.newValue));
            Check(value);
            void Join(string op) => PickConditionWord(word =>
            {
                string cur = f.value?.Trim() ?? "";
                f.value = JoinCondition(cur, op, word);   // fires set and Check
            });
            Note(parent, T("mbConditionNote", "Empty = always. E.g. won(main), credits > 100000, quest(my_quest) == 2."));
        }

        /// <summary>Joins a picked word onto the condition so it reads as built: 'and' binds tighter than 'or'
        /// (EventRunner), so text holding an 'or' is wrapped before an 'and' is added.</summary>
        internal static string JoinCondition(string cur, string op, string word)
        {
            if (cur.Length == 0) return word;
            if (op == "or") return $"({cur}) or {word}";
            bool hasOr = cur.Contains(" or ") || cur.Contains("||");   // extra brackets are harmless
            return $"{(hasOr ? $"({cur})" : cur)} and {word}";
        }

        /// <summary>The condition words as tiles; one taking a reference opens its picker next.</summary>
        void PickConditionWord(Action<string> done)
        {
            var choices = new List<(string, Texture2D, Action)>();
            foreach (var w in ConditionWords)
            {
                var word = w;
                choices.Add(($"{T(word.key, word.english)}\n{string.Format(word.text, "…")}", null, () =>
                {
                    if (word.kind == null) done(word.text);
                    else PickRef(word.kind.Value, T(word.key, word.english), e => { if (e != null) done(string.Format(word.text, e.value)); });
                }));
            }
            ShowPicker(T("mbCondPick", "Add a condition"), choices, true);
        }
    }
}
