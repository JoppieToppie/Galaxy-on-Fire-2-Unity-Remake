// CheatsCatalogSave.cs
// Part of CheatsCatalog: the station Debug page's Save editor tab (remake, 2026-12-02, the user: "a full savegame editor
// in the game"). Its rows edit the running game (Session) directly; the next save (Save game, or the auto-save at the
// next docking) writes them out through SaveGame.Capture like any other save, so the file stays one the game wrote.
// Before the rows a warning with the dangers (the user: "add a warning before editing"), accepted once per run.

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.UI
{
    public static partial class CheatsCatalog
    {
        /// <summary>The Save editor's warning was accepted (this run only: it asks again after a restart).</summary>
        public static bool SaveEditorAccepted;

        public static string SaveEditorWarning => X("saveEdWarning",
            "The save editor changes this game directly, with no checks against the story or the game's balance.\n\n"
            + "•  The game can stop making sense: a blueprint, system or medal the story only gives later, a Kaamo Club or "
            + "Valkyrie stage skipped. Story and bar missions may break, and so can mods' quests that look at these values.\n"
            + "•  Statistics feed your level and the medals; ship upgrades change what the hangar can carry.\n"
            + "•  Every change is kept by the next save (Save game, or the auto-save when you next dock), in a Hardcore "
            + "game too, and there is no undo.\n\n"
            + "Export your saves first (main menu: Load game, Export saves) to keep a way back.");

        public static string SaveEditorMultiplayer => X("saveEdMultiplayer",
            "The save editor is for single player only: a multiplayer session's game belongs to its host or server.");

        /// <summary>The warning's button: accepts it and calls 'accepted' (the page builds itself again).</summary>
        public static OptionDef SaveEditorAccept(Action accepted) =>
            Button("saveEdAccept", () => X("saveEdAccept", "I understand, edit this game"), () => { SaveEditorAccepted = true; accepted?.Invoke(); });

        // shortcut: a slider's value is a float, so typed credits are exact only up to 16 777 216; a long-typed field when needed.
        const float MaxCreditsShown = 1e9f, MaxCount = 1e6f;

        /// <summary>The Save editor's cards (a title, its rows), each row on Session: pilot, statistics, standing, medals,
        /// Kaamo Club / Valkyrie / ship upgrades, blueprints and the star map.</summary>
        public static List<(string title, List<OptionDef> rows)> SaveEditor(Database db)
        {
            var cards = new List<(string, List<OptionDef>)>();

            cards.Add((X("saveEdPilot", "Pilot"), new List<OptionDef>
            {
                CreditRow(),
                Number("saveEdLevel", () => Localization.Get(321), 0, Session.MaxRank, () => Session.Rank, v => Cheats.SetRank((int)Math.Round(v))),
                Number("saveEdPlayTime", () => X("saveEdPlayTime", "Playing time (hours)"), 0, 10000, () => Session.PlaySeconds / 3600f,
                    v => Session.PlaySeconds = (float)(v * 3600.0), "0.0"),
            }));

            cards.Add((X("saveEdStats", "Statistics"), new List<OptionDef>
            {
                Count("saveEdKills", X("saveEdKills", "Kills"), () => Session.Kills, v => Session.Kills = v),
                Count("saveEdPirateKills", X("saveEdPirateKills", "Pirates killed"), () => Session.PirateKills, v => Session.PirateKills = v),
                Count("saveEdBattleships", X("saveEdBattleships", "Battleships destroyed"), () => Session.BattleshipsDestroyed, v => Session.BattleshipsDestroyed = v),
                Count("saveEdFreelance", X("saveEdFreelance", "Missions completed"), () => Session.FreelanceCompleted, v => Session.FreelanceCompleted = v),
                Count("saveEdJumpgates", X("saveEdJumpgates", "Jumpgates used"), () => Session.JumpgatesUsed, v => Session.JumpgatesUsed = v),
                Count("saveEdWingmen", X("saveEdWingmen", "Wingmen hired"), () => Session.WingmenHired, v => Session.WingmenHired = v),
                Count("saveEdAsteroids", X("saveEdAsteroids", "Asteroids destroyed"), () => Session.AsteroidsDestroyed, v => Session.AsteroidsDestroyed = v),
                Count("saveEdOre", X("saveEdOre", "Ore mined (t)"), () => Session.OreMined, v => Session.OreMined = v),
                Count("saveEdCores", X("saveEdCores", "Cores mined (t)"), () => Session.CoresMined, v => Session.CoresMined = v),
                Count("saveEdCrates", X("saveEdCrates", "Crates salvaged (t)"), () => Session.CratesSalvaged, v => Session.CratesSalvaged = v),
                Count("saveEdJunk", X("saveEdJunk", "Junk destroyed"), () => Session.JunkDestroyed, v => Session.JunkDestroyed = v),
                Count("saveEdGoods", X("saveEdGoods", "Goods produced"), () => Session.GoodsProduced, v => Session.GoodsProduced = v),
            }));

            // Session.Standing: [0] Terran (+) / Vossk (-), [1] Nivelian (+) / Midorian (-), -100..100.
            cards.Add((X("saveEdStanding", "Standing"), new List<OptionDef>
            {
                Number("saveEdStanding0", () => X("saveEdTerranVossk", "Terran (+) / Vossk (-)"), -100, 100, () => StandingOf(0), v => SetStanding(0, v)),
                Number("saveEdStanding1", () => X("saveEdNivelianMidorian", "Nivelian (+) / Midorian (-)"), -100, 100, () => StandingOf(1), v => SetStanding(1, v)),
            }));

            // Session.Medals: 0 none, 1 gold, 2 silver, 3 bronze (Achievements), the choices' order.
            var grades = new[] { X("saveEdMedalNone", "None"), X("saveEdGold", "Gold"), X("saveEdSilver", "Silver"), X("saveEdBronze", "Bronze") };
            var medals = new List<OptionDef>();
            for (int i = 0; i < Achievements.Count; i++)
            {
                int m = i;
                medals.Add(Choice("saveEdMedal" + m, () => Achievements.Name(m), false, () => grades, () => Mathf.Clamp(Achievements.Grade(m), 0, 3),
                    g => { if (Session.Medals != null && m < Session.Medals.Length) Session.Medals[m] = g; }));
            }
            cards.Add((X("saveEdMedals", "Medals"), medals));

            // Session.KaamoState: 0 not owned, 1 Mkkt Bkkt's call heard, 2 purchasable, 3 owned. ShipMods: the flown hull's
            // upgrades, a mod's level = how often it is in the list (0 +40 hull, 1 +30 t cargo, 2 +1 equipment slot, 3 handling).
            string[] modNames = { X("saveEdModHull", "Upgrade: +40 hull"), X("saveEdModCargo", "Upgrade: +30 t cargo"),
                                  X("saveEdModSlot", "Upgrade: +1 equipment slot"), X("saveEdModHandling", "Upgrade: handling +0.2") };
            var kaamo = new List<OptionDef>
            {
                Choice("saveEdKaamoState", () => X("saveEdKaamoState", "Kaamo Club"), false,
                    () => new[] { X("saveEdKaamo0", "Not owned"), X("saveEdKaamo1", "Mkkt Bkkt called"), X("saveEdKaamo2", "For sale"), X("saveEdKaamo3", "Owned") },
                    () => Mathf.Clamp(Session.KaamoState, 0, 3), i => Session.KaamoState = i),
                Toggle("saveEdKaamoVip", () => X("kaamoVip", "Kaamo Club VIP Card"), () => Session.KaamoVip, v => Session.KaamoVip = v),
                Number("saveEdValkyrie", () => X("saveEdValkyrie", "Valkyrie rebuild stage"), 0, Valkyrie.Stages, () => Session.ValkyrieStage,
                    v => Session.ValkyrieStage = (int)Math.Round(v)),
            };
            for (int i = 0; i < modNames.Length; i++)
            {
                int mod = i;
                kaamo.Add(Number("saveEdMod" + mod, () => modNames[mod], 0, Math.Max(1, Session.MaxModLevel), () => ModCount(mod), v => SetModCount(mod, (int)Math.Round(v))));
            }
            cards.Add((X("saveEdKaamo", "Kaamo Club, Valkyrie and ship upgrades"), kaamo));

            var blueprints = new List<OptionDef>();
            foreach (var it in Blueprints.Products(db))
            {
                int product = it.index;
                blueprints.Add(Toggle("saveEdBlueprint" + product, () => ItemName(it), () => Blueprints.IsUnlocked(product),
                    v => { if (v) Blueprints.Unlock(product); else Session.UnlockedBlueprints.Remove(product); }));
            }
            cards.Add((X("saveEdBlueprints", "Blueprints owned"), blueprints));

            // The map is lazy: Debug can be opened before the first star-map visit.
            // Build the saved visibility state before reading or editing its rows.
            GalaxyMap.Visibility(db);
            var systems = new List<OptionDef>();
            foreach (var sys in db.Systems)
            {
                int s = sys.index;
                string name = sys.name;
                systems.Add(Toggle("saveEdSystem" + s, () => PlaceNames.Of(true, s) ?? name,
                    () => Session.SystemVisible != null && s < Session.SystemVisible.Length && Session.SystemVisible[s],
                    v => { if (Session.SystemVisible != null && s < Session.SystemVisible.Length) Session.SystemVisible[s] = v; }));
            }
            cards.Add((X("saveEdSystems", "Systems on the star map"), systems));
            return cards;
        }

        static int StandingOf(int axis) => Session.Standing != null && axis < Session.Standing.Length ? Session.Standing[axis] : 0;

        static void SetStanding(int axis, double v)
        {
            if (Session.Standing != null && axis < Session.Standing.Length) Session.Standing[axis] = Mathf.Clamp((int)Math.Round(v), -100, 100);
        }

        static int ModCount(int mod)
        {
            int n = 0;
            if (Session.ShipMods != null) foreach (int m in Session.ShipMods) if (m == mod) n++;
            return n;
        }

        static void SetModCount(int mod, int count)
        {
            Session.ShipMods ??= new List<int>();
            Session.ShipMods.RemoveAll(m => m == mod);
            for (int i = 0; i < count; i++) Session.ShipMods.Add(mod);
        }

        /// <summary>A whole-number statistic, 0 .. MaxCount.</summary>
        static OptionDef Count(string id, string label, Func<int> get, Action<int> set) =>
            Number(id, () => label, 0, MaxCount, () => get(), v => set((int)Math.Round(v)));

        /// <summary>A number row: a slider whose value box takes a typed number (OptionControl.BeginEdit), shown as 'format'.</summary>
        internal static OptionDef CreditRow()
        {
            var row = Number("saveEdCredits", () => X("cheatCreditsNow", "Credits"), 0, MaxCreditsShown, () => Session.Credits,
                v => Session.Credits = (long)Math.Round(v));
            row.format = _ => Session.Credits.ToString(System.Globalization.CultureInfo.InvariantCulture);
            row.setTyped = text =>
            {
                if (!long.TryParse(text, out long value)) return false;
                Session.Credits = Math.Clamp(value, 0L, (long)MaxCreditsShown);
                return true;
            };
            return row;
        }

        static OptionDef Number(string id, Func<string> label, float min, float max, Func<double> get, Action<double> set, string format = "0") =>
            new OptionDef
            {
                id = id, page = OptionPage.Gameplay, kind = OptionKind.Slider, label = label, min = min, max = max,
                get = () => (float)get(), set = v => set(v),
                // no group separators: OptionControl.TryNumber reads "1,234" as 1.234
                format = v => v.ToString(format, System.Globalization.CultureInfo.InvariantCulture),
                fromShown = v => v,
            };
    }
}
