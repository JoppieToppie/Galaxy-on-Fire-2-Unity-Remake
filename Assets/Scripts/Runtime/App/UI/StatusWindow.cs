// StatusWindow.cs
// The Status window (StatusWindow 0x18345c / reInit 0x183784 / draw 0x183a64 / getMedalHintText 0x185da4; Reference/
// research/lounge_ui.md 6), station button 169 "Status". HD layout, both columns side by side:
//   left   1597 Keith T. Maxwell (in multiplayer the pilot's own name; credits, 321 Level N, playing time hh:mm), the ship (icon, name, 569 Fire power, 570
//          Defense), 576 Reputation (Terran / Vossk and Nivelian / Midorian bars, the marker toward the liked race, the
//          emblem tinted while that race is hostile), 577 Statistics (568 missions, 176 kills, 552 asteroids, 559 cargo
//          salvaged, 557 stations, 3235 battleships | 564 jumpgates, 558 goods produced, 560 ore, 561 cores, 567 wingmen)
//   right  168 Medals: 45 plates in three columns, coloured by grade (Achievements); an earned medal shows its hint
//          (1552 + i, # = the threshold of its grade). Remake: the count earned above them, a bar toward the next grade
//          under each medal short of gold (Achievements.NextGrade), and a missing medal's hint too (its next grade's);
//          the mods' medals after the game's (Modding.ModMedals: their tiers' plates and colours, numbered from 45)
// Fire power: Shop.FirePower, Ship::refreshValue's sum (verified in the iOS build: the sorts of the mask 0x200010F, the
// Nirai mod's factors, x 1000). Medal images: GoF2 > Build > HUD Images (GoF2Hud/medal_*). Plain class driven by
// StationMenu.

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class StatusWindow
    {
        readonly StationMenu menu;
        readonly StationLevel level;
        readonly VisualElement root, left, grid;
        readonly Label hint;
        readonly Button close;
        readonly List<Button> medalButtons = new List<Button>();
        int selectedMedal = -1;

        static string T(int id) => Localization.Get(id);

        public StatusWindow(StationMenu menu, StationLevel level, VisualElement root)
        {
            this.menu = menu;
            this.level = level;
            this.root = root;
            left = root.Q("statusLeft");
            grid = root.Q("medalGrid");
            hint = root.Q<Label>("medalHint");
            close = root.Q<Button>("statusClose");
            close.text = Localization.Extra("hudBack", "BACK").OgCase();
            close.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
            close.clicked += () => { menu.PlayRelease(); Close(); };
            root.Q<Label>("statusTitle").text = T(169).UiCaps();
            root.Q<Label>("medalsTitle").text = T(168).UiCaps();
            // Modified: as the Missions window: two tabs, Status and Medals, in place of the title (one page at a time), and a
            // "?" beside Back with the help of the tab shown (640 / 641 the status, 647 the medals; the hint box under the
            // medals now shows only a picked medal's hint). The medals' own title gives way to their tab.
            var title = root.Q<Label>("statusTitle");
            title.style.display = DisplayStyle.None;
            root.Q<Label>("medalsTitle").style.display = DisplayStyle.None;
            statusTab = TabButton(T(169), false);
            medalsTab = TabButton(T(168), true);
            int at = title.parent.IndexOf(title);
            title.parent.Insert(at + 1, statusTab);
            title.parent.Insert(at + 2, medalsTab);
            var help = OptionInfo.Icon(() => showMedals ? T(647) : T(InputMode.Current == InputKind.Touch ? 640 : 641));
            help.AddToClassList("window-help");
            help.style.position = Position.Relative;
            help.style.width = help.style.height = 34f;
            close.parent.Insert(close.parent.IndexOf(close), help);
            // Rework: the window's keys (select, switch tab with Q / E or LB / RB, confirm, back) as a prompt row in the strip
            // under the window, like the hangar's hint row (docs/UI-DESIGN.md "Button prompts"; it was an "i").
            var prompts = MenuKeys.Bar(MenuKeys.Rows.Select | MenuKeys.Rows.Tabs | MenuKeys.Rows.Confirm | MenuKeys.Rows.Back);
            prompts.AddToClassList("prompt-bar--below");
            close.parent.parent.Add(prompts);
            scroll = root.Q<ScrollView>("medalScroll");
            scroll.verticalScrollerVisibility = ScrollerVisibility.Auto;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        }

        ScrollView scroll;

        public bool IsOpen => root.ClassListContains("status-open");

        /// <summary>Modified: the labels set while this window was built, read again from the table loaded now
        /// (StationMenu.RefreshTexts on Localization.Changed). What Open / Build writes already reads it as it goes.</summary>
        public void RefreshTexts()
        {
            close.text = Localization.Extra("hudBack", "BACK").OgCase();
            if (statusTab != null) statusTab.text = T(169).UiCaps();
            if (medalsTab != null) medalsTab.text = T(168).UiCaps();
            if (IsOpen) { Build(); ShowTab(showMedals); }
        }

        public void Open()
        {
            root.AddToClassList("status-open");
            Build();
            ShowTab(false);   // Modified: the Status page first
        }

        public void Close()
        {
            if (!IsOpen) return;
            root.RemoveFromClassList("status-open");
            menu.OnStatusClosed();
        }

        void Build()
        {
            var db = level.Database;
            left.Clear();
            // Pilot and ship.
            // Remake: in a multiplayer session the pilot's own name (the one the others see), not Keith's.
            var me = GoF2Remake.Multiplayer.NetGame.Active ? GoF2Remake.Multiplayer.NetPlayer.Local : null;
            Plate(left, me != null && !string.IsNullOrEmpty(me.DisplayName) ? me.DisplayName : T(1597));
            var row = Row(left);
            var pilot = Box(row, false);
            pilot.AddToClassList("status-pilot");
            var portrait = new VisualElement { pickingMode = PickingMode.Ignore };
            portrait.AddToClassList("portrait");
            pilot.Add(portrait);
            string raceKey = GoF2Remake.Multiplayer.NetGame.Active
                ? GoF2Remake.Multiplayer.NetProfileClient.SelectedRace : Session.PlayerIdentityRace;
            string portraitKey = GoF2Remake.Multiplayer.NetGame.Active
                ? GoF2Remake.Multiplayer.NetProfileClient.SelectedPortrait : Session.PlayerIdentityPortrait;
            if (Modding.ModPlayerInfrastructure.Current.PlayerIdentityEnabled &&
                GoF2Remake.Multiplayer.PlayerIdentity.TryResolveRace(raceKey, out int portraitRace) &&
                GoF2Remake.Multiplayer.PlayerIdentity.TryResolvePortrait(portraitRace, portraitKey, out var parts, out var character))
            {
                if (character != null) Portrait.ShowCharacter(portrait, character, false);
                else Portrait.Show(portrait, parts, false);
            }
            else Portrait.ShowSpeaker(portrait, 0, false);
            var lines = new VisualElement { pickingMode = PickingMode.Ignore };
            lines.AddToClassList("status-pilot-lines");
            pilot.Add(lines);
            Line(lines, ItemInfo.Credits(Session.Credits), true);
            Line(lines, PlayerLevel.Line(), false);   // remake: with the XP to the next level
            int minutes = (int)(Session.PlaySeconds / 60f);
            Line(lines, $"{minutes / 60:00}:{minutes % 60:00}", false);

            var shipBox = Box(row, true);
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("status-ship-icon");
            icon.style.backgroundImage = new StyleBackground(ItemInfo.ShipIcon(Session.ShipIndex));
            // Remake: the ship's name and stats to the right of its icon.
            shipBox.AddToClassList("status-ship-box");
            shipBox.Add(icon);
            var shipLines = new VisualElement { pickingMode = PickingMode.Ignore };
            shipLines.AddToClassList("status-ship-lines");
            shipBox.Add(shipLines);
            Line(shipLines, ItemInfo.TaggedShipName(Session.ShipIndex), true);
            StatLine(shipLines, T(569), ItemInfo.OriginalDecimals(Shop.FirePower(db)));   // StatusWindow::draw 0x1840e2: two decimals
            StatLine(shipLines, T(570), Shop.CombinedHp(db).ToString());

            // Reputation.
            Plate(left, T(576));
            if (Standing.Independent)
            {
                var note = new Label(Standing.PiracyLocked
                    ? "PIRATE: all standings locked at -100. Pay a diplomat to lift the lock."
                    : "Hostile standings cannot recover through enemy kills; visit a diplomat.");
                note.style.whiteSpace = WhiteSpace.Normal;
                left.Add(note);
                for (int race = 0; race < 4; race += 2)
                {
                    var pair = Row(left);
                    IndependentRaceReputation(Box(pair, false), race);
                    IndependentRaceReputation(Box(pair, true), race + 1);
                }
            }
            else
            {
                var rep = Row(left);
                Reputation(Box(rep, false), 0, 1, StandingShown(0));
                Reputation(Box(rep, true), 2, 3, StandingShown(1));
            }
            // Remake mods: the mods' races (ModRaces), two to a row, each with its own standing; not the always hostile
            // ones (like the game's pirates and the Void, which have no reputation box either).
            var races = new List<Modding.ModRaces.Def>();
            foreach (var f in Modding.ModRaces.All) if (!f.hostile && f.showReputation) races.Add(f);
            for (int i = 0; i < races.Count; i += 2)
            {
                var frow = Row(left);
                ModRaceReputation(Box(frow, false), races[i]);
                if (i + 1 < races.Count) ModRaceReputation(Box(frow, true), races[i + 1]);
                else Box(frow, true).style.visibility = Visibility.Hidden;   // (an odd one keeps its half of the row)
            }

            // Statistics.
            Plate(left, T(577));
            var stats = Row(left);
            var a = Box(stats, false);
            StatLine(a, T(568), Session.FreelanceCompleted.ToString());
            StatLine(a, T(176), Session.Kills.ToString());
            StatLine(a, T(552), Session.AsteroidsDestroyed.ToString());
            StatLine(a, T(559), Session.CratesSalvaged.ToString());
            StatLine(a, T(557), Session.VisitedStations.Count.ToString());
            StatLine(a, T(3235), Session.BattleshipsDestroyed.ToString());
            var b = Box(stats, true);
            StatLine(b, T(564), Session.JumpgatesUsed.ToString());
            StatLine(b, T(558), Session.GoodsProduced.ToString());
            StatLine(b, T(560), Session.OreMined.ToString());
            StatLine(b, T(561), Session.CoresMined.ToString());
            StatLine(b, T(567), Session.WingmenHired.ToString());

            // Medals (none in multiplayer or a game without medals: the column is hidden).
            grid.Clear();
            medalButtons.Clear();
            bool medals = MedalsShown;
            var column = root.Q(className: "status-right");
            if (column != null) column.style.display = medals ? DisplayStyle.Flex : DisplayStyle.None;
            if (!medals) { hint.text = ""; hint.style.display = DisplayStyle.None; menu.Focus(close); return; }
            // Remake (a player's request 2026-11-02): how many are earned above the grid, and under each medal short of
            // gold a bar toward its next grade, tinted in that grade's colour, with the count.
            if (summary == null)
            {
                summary = new Label { pickingMode = PickingMode.Ignore };
                summary.AddToClassList("medal-summary");
                scroll.parent.Insert(scroll.parent.IndexOf(scroll), summary);
            }
            var (earned, gold) = Achievements.Earned();
            int total = 0;
            for (int i = 0; i < Achievements.Count; i++) if (Modding.ModCampaigns.MedalAllowed(i)) total++;
            var goldTier = Modding.ModMedals.TierOf("gold");
            foreach (var mm in Modding.ModMedals.All)
            {
                if (!Modding.ModMedals.Shown(mm)) continue;
                total++;
                var t = Modding.ModMedals.Earned(mm);
                if (t == null) continue;
                earned++;
                if (t.rank >= goldTier.rank) gold++;   // gold or a tier above it
            }
            summary.text = string.Format(Localization.Extra("medalsEarned", "{0} of {1} medals earned, {2} of them gold"),
                                         earned, total, gold);
            for (int i = 0; i < Achievements.Count; i++)
            {
                // Remake mods (#313): a campaign naming its "medals" shows only those (the others keep their number, no button).
                if (!Modding.ModCampaigns.MedalAllowed(i)) { medalButtons.Add(null); continue; }
                int medal = i;
                int grade = Achievements.Grade(i);
                bool elite = i >= Achievements.BaseCount;
                var m = new Button();
                m.AddToClassList("medal");
                if (grade > 0) m.AddToClassList("medal--earned");
                // TouchButton::draw style 4: the plate by grade, the symbol centred at (114, 41) tinted by grade, the
                // pressed overlay 2412 on the selected medal, the name 1507 + i in white under the plate.
                var plate = MedalPlate(i, grade);
                var pressed = new VisualElement { pickingMode = PickingMode.Ignore };
                pressed.AddToClassList("medal-pressed");
                pressed.style.backgroundImage = Hud("medal_pressed");
                plate.Add(pressed);
                m.Add(plate);
                var n = new Label(T(1507 + i)) { pickingMode = PickingMode.Ignore };
                n.AddToClassList("medal-name");
                n.AddToClassList("gof-semibold");
                m.Add(n);
                if (Achievements.NextGrade(db, i, out int next, out int count, out int target, out float fraction))
                    m.Add(ProgressBar(elite, next, count, target, fraction));
                // TouchButton enabled by level: earned medals react, the elite ones (36-44) always (their hint then uses
                // the grade-1 threshold). Modified: every medal, so a missing one tells what it takes.
                m.clicked += () => { menu.PlayRelease(); ShowHint(medal); };
                // The keys / a controller move the focus through the grid: the list follows it (#45: it never scrolled).
                m.RegisterCallback<FocusInEvent>(_ => { ShowHint(medal); scroll?.ScrollTo(m); });
                grid.Add(m);
                medalButtons.Add(m);
            }
            // Remake mods: the mods' medals (Modding.ModMedals) after the game's, numbered from Achievements.Count; one hidden
            // until earned or not available keeps its number with no button.
            var mods = Modding.ModMedals.All;
            for (int k = 0; k < mods.Count; k++)
            {
                var mm = mods[k];
                if (!Modding.ModMedals.Shown(mm)) { medalButtons.Add(null); continue; }
                int medal = Achievements.Count + k;
                var m = new Button();
                m.AddToClassList("medal");
                if (Modding.ModMedals.Earned(mm) != null) m.AddToClassList("medal--earned");
                var plate = MedalPlate(medal, 0);
                var pressed = new VisualElement { pickingMode = PickingMode.Ignore };
                pressed.AddToClassList("medal-pressed");
                pressed.style.backgroundImage = Hud("medal_pressed");
                plate.Add(pressed);
                m.Add(plate);
                var n = new Label(mm.Name) { pickingMode = PickingMode.Ignore };
                n.AddToClassList("medal-name");
                n.AddToClassList("gof-semibold");
                m.Add(n);
                if (Modding.ModMedals.Next(mm, out var nextTier, out long count, out long target, out float fraction))
                    m.Add(ProgressBar(nextTier.color, count, target, fraction));
                m.clicked += () => { menu.PlayRelease(); ShowHint(medal); };
                m.RegisterCallback<FocusInEvent>(_ => { ShowHint(medal); scroll?.ScrollTo(m); });
                grid.Add(m);
                medalButtons.Add(m);
            }
            hint.text = "";
            hint.style.display = DisplayStyle.None;   // Modified: until a medal is picked (its help is the title's "?")
            menu.Focus(close);
        }

        /// <summary>TouchButton::draw style 4 / ChoiceWindow::setMedal: the plate by grade with the medal's symbol tinted by
        /// grade (also the "New medal!" window's picture).</summary>
        public static VisualElement MedalPlate(int medal, int grade)
        {
            if (medal >= Achievements.Count) return ModMedalPlate(Modding.ModMedals.At(medal));
            bool elite = medal >= Achievements.BaseCount;
            var plate = new VisualElement { pickingMode = PickingMode.Ignore };
            plate.AddToClassList("medal-plate");
            plate.style.backgroundImage = Hud(elite ? (grade == 1 ? "medal_plate_elite_gold" : grade == 0 ? "medal_plate_elite_none" : grade == 2 ? "medal_plate_silver" : "medal_plate_bronze")
                                                    : grade == 1 ? "medal_plate_gold" : grade == 2 ? "medal_plate_silver" : grade == 3 ? "medal_plate_bronze" : "medal_plate_none");
            var symbol = new VisualElement { pickingMode = PickingMode.Ignore };
            symbol.AddToClassList("medal-symbol");
            symbol.style.backgroundImage = Hud($"medal_{medal:00}");
            symbol.style.unityBackgroundImageTintColor = MedalTint(elite, grade);
            plate.Add(symbol);
            return plate;
        }

        /// <summary>Remake mods: a mod medal's plate by its earned tier (Modding.ModMedals: the game's plates, a mod tier's
        /// own image or the silver plate tinted in its colour; none earned: the game's empty plate) and its symbol (its own
        /// image, else a game medal's symbol tinted like the game's).</summary>
        static VisualElement ModMedalPlate(Modding.ModMedals.Medal m)
        {
            var plate = new VisualElement { pickingMode = PickingMode.Ignore };
            plate.AddToClassList("medal-plate");
            var symbol = new VisualElement { pickingMode = PickingMode.Ignore };
            symbol.AddToClassList("medal-symbol");
            plate.Add(symbol);
            if (m == null) return plate;
            var tier = Modding.ModMedals.Earned(m);
            var image = tier != null ? Modding.ModMedals.PlateImage(tier) : null;
            if (image != null) plate.style.backgroundImage = new StyleBackground(image);
            else
            {
                string name = tier == null ? "none" : tier.plate == "supernova" ? "elite_gold" : tier.plate;
                plate.style.backgroundImage = Hud("medal_plate_" + name);
                if (tier != null && tier.tintPlate) plate.style.unityBackgroundImageTintColor = tier.color;
            }
            var own = Modding.ModMedals.Icon(m);
            if (own != null)
            {
                symbol.style.backgroundImage = new StyleBackground(own);
                // Its own colours once earned; dimmed until then.
                symbol.style.unityBackgroundImageTintColor = tier != null ? Color.white : new Color(0.5f, 0.5f, 0.5f, 0.35f);
            }
            else
            {
                symbol.style.backgroundImage = Hud($"medal_{Mathf.Max(0, m.symbol):00}");
                symbol.style.unityBackgroundImageTintColor = tier != null ? tier.color : MedalTint(false, 0);
            }
            return plate;
        }

        /// <summary>The colour of a medal's grade: the game's (MedalTint), a mod medal's tier colour (Modding.ModMedals).</summary>
        internal static Color MedalColor(int medal, int grade)
        {
            if (medal < Achievements.Count) return MedalTint(medal >= Achievements.BaseCount, grade);
            var t = Modding.ModMedals.Earned(Modding.ModMedals.At(medal));
            return t != null ? t.color : MedalTint(false, 0);
        }

        /// <summary>Status::getStandingRate -> Standing::getStanding 0x14283a: with a signature mounted the axis of its race reads
        /// +-100 (100 toward the signature's race), the other 70; else the stored value.</summary>
        static int StandingShown(int axis)
        {
            int sig = Standing.SignatureRace;
            if (sig < 0 || sig > 3) return Session.Standing[axis];
            if (axis == 0) return sig == 0 ? 100 : sig == 1 ? -100 : 70;
            return sig == 2 ? 100 : sig == 3 ? -100 : 70;
        }

        static readonly System.Collections.Generic.Dictionary<string, Texture2D> hudImages = new System.Collections.Generic.Dictionary<string, Texture2D>();

        static StyleBackground Hud(string name)
        {
            if (!hudImages.TryGetValue(name, out var t)) hudImages[name] = t = GoF2Remake.Data.OriginalTextures.Image("GoF2Hud/" + name);
            return t != null ? new StyleBackground(t) : new StyleBackground(StyleKeyword.None);
        }

        /// <summary>DAT_00252060 (base: none 0x2198ff2f, gold 0xfad10eff, silver white, bronze 0xce8258ff) and DAT_00252050
        /// (elite: none 0xfa792160, gold 0xfa7921ff), RGBA.</summary>
        internal static Color MedalTint(bool elite, int grade)
        {
            uint c = elite ? (grade == 1 ? 0xfa7921ffu : grade == 0 ? 0xfa792160u : grade == 2 ? 0xffffffffu : 0xce8258ffu)
                           : grade == 1 ? 0xfad10effu : grade == 2 ? 0xffffffffu : grade == 3 ? 0xce8258ffu : 0x2198ff2fu;
            return new Color32((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);
        }

        /// <summary>The medal selected and in view (the station's new-medal toast was tapped).</summary>
        public void SelectMedal(int medal)
        {
            if (medal < 0 || medal >= medalButtons.Count || medalButtons[medal] == null) return;
            // Modified: on the Medals tab (the window opens on the Status page: the toast's tap landed there, the medal unseen).
            if (statusTab != null && MedalsShown && !showMedals) ShowTab(true);
            ShowHint(medal);
            var button = medalButtons[medal];
            button.schedule.Execute(() =>
            {
                for (var v = button.parent; v != null; v = v.parent)
                    if (v is ScrollView scroll) { scroll.ScrollTo(button); break; }
                if (InputMode.Current != InputKind.Touch) button.Focus();
            });
        }

        void ShowHint(int medal)
        {
            selectedMedal = medal;
            for (int i = 0; i < medalButtons.Count; i++) medalButtons[i]?.EnableInClassList("medal--selected", i == medal);
            var mod = Modding.ModMedals.At(medal);
            if (mod != null)
            {
                // Remake mods: the medal's tier earned in its colour, its hint, the progress and its grades.
                var tier = Modding.ModMedals.Earned(mod);
                string modProgress = Modding.ModMedals.Next(mod, out _, out long mc, out long mt, out _)
                    ? string.Format(Localization.Extra("medalProgress", "Progress: {0} / {1}"), mc.ToString("#,0"), mt.ToString("#,0"))
                    : null;
                string earnedAt = tier != null ? $" <color=#{ColorUtility.ToHtmlStringRGB(tier.color)}>({tier.Name})</color>" : "";
                hint.text = $"{mod.Name}{earnedAt}\n{Modding.ModMedals.Hint(mod, modProgress)}";
                hint.style.display = DisplayStyle.Flex;
                return;
            }
            string progress = Achievements.NextGrade(level.Database, medal, out _, out int count, out int target, out _)
                ? string.Format(Localization.Extra("medalProgress", "Progress: {0} / {1}"), count.ToString("#,0"), target.ToString("#,0"))
                : null;
            hint.text = $"{T(1507 + medal)}\n{Achievements.Hint(medal, progress)}";
            hint.style.display = DisplayStyle.Flex;
        }

        Label summary;

        /// <summary>Remake: the bar toward the medal's next grade, filled in that grade's tint, and "count / target".</summary>
        static VisualElement ProgressBar(bool elite, int grade, int count, int target, float fraction) =>
            ProgressBar(MedalTint(elite, grade), count, target, fraction);

        static VisualElement ProgressBar(Color tint, long count, long target, float fraction)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("medal-progress");
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("medal-progress-bar");
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("medal-progress-fill");
            fill.style.width = Length.Percent(fraction * 100f);
            tint.a = 1f;
            fill.style.backgroundColor = tint;
            bar.Add(fill);
            row.Add(bar);
            var text = new Label($"{System.Math.Min(count, target):#,0} / {target:#,0}") { pickingMode = PickingMode.Ignore };
            text.AddToClassList("medal-progress-count");
            row.Add(text);
            return row;
        }


        // ---- building blocks -----------------------------------------------------------------------------

        static Label Plate(VisualElement parent, string text)
        {
            var l = new Label(text.UiCaps()) { pickingMode = PickingMode.Ignore };
            l.AddToClassList("status-plate");
            l.AddToClassList("gof-semibold");
            parent.Add(l);
            return l;
        }

        // ---- tabs (Modified) ----------------------------------------------------------------------------------

        Button statusTab, medalsTab;
        bool showMedals;
        static bool MedalsShown => Achievements.Enabled;   // none in a game without medals, nor in a session whose "medals" rule is off

        Button TabButton(string text, bool medals)
        {
            var b = new Button { text = text.UiCaps() };
            b.AddToClassList("missions-tab");
            b.AddToClassList("gof-semibold");
            b.clicked += () => { menu.PlayRelease(); ShowTab(medals); };
            return b;
        }

        /// <summary>The Status page or the Medals page, its tab marked.</summary>
        void ShowTab(bool medals)
        {
            showMedals = medals && MedalsShown;
            statusTab.EnableInClassList("missions-tab--active", !showMedals);
            medalsTab.EnableInClassList("missions-tab--active", showMedals);
            medalsTab.style.display = MedalsShown ? DisplayStyle.Flex : DisplayStyle.None;
            var leftScroll = root.Q("statusLeftScroll");
            var right = root.Q(className: "status-right");
            if (leftScroll != null) { leftScroll.style.display = showMedals ? DisplayStyle.None : DisplayStyle.Flex; leftScroll.style.paddingRight = 0f; }
            if (right != null)
            {
                right.style.display = showMedals ? DisplayStyle.Flex : DisplayStyle.None;
                right.style.borderLeftWidth = 0f;   // alone: no divider
                right.style.paddingLeft = 0f;
            }
            if (!showMedals) { hint.text = ""; hint.style.display = DisplayStyle.None; }
            else if (selectedMedal >= 0 && selectedMedal < medalButtons.Count) ShowHint(selectedMedal);
        }

        /// <summary>Q / E, LB / RB: the other tab.</summary>
        public void StepTab(int dir)
        {
            if (!MedalsShown) return;
            menu.PlayRelease();
            ShowTab(!showMedals);
        }

        static VisualElement Row(VisualElement parent)
        {
            var r = new VisualElement { pickingMode = PickingMode.Ignore };
            r.AddToClassList("status-row");
            parent.Add(r);
            return r;
        }

        static VisualElement Box(VisualElement parent, bool last)
        {
            var b = new VisualElement { pickingMode = PickingMode.Ignore };
            b.AddToClassList("status-box");
            if (last) b.AddToClassList("status-box--last");
            parent.Add(b);
            return b;
        }

        static void Line(VisualElement parent, string text, bool big)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList(big ? "status-big" : "status-line");
            if (big) l.AddToClassList("gof-semibold");
            parent.Add(l);
        }

        static void StatLine(VisualElement parent, string label, string value)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("stat-line");
            var a = new Label(label) { pickingMode = PickingMode.Ignore };
            a.AddToClassList("stat-line-label");
            var b = new Label(value) { pickingMode = PickingMode.Ignore };
            b.AddToClassList("stat-line-value");
            b.AddToClassList("gof-semibold");
            row.Add(a);
            row.Add(b);
            parent.Add(row);
        }

        /// <summary>Remake mods: one mod race's standing in the game's reputation look (ReputationBar): its emblem in its
        /// standing's glow (green a friend, blue neutral, red hostile, like GoF2Races/<race>_allied / _neutral / _enemy) with
        /// its name under it, and the race status bar lit from the centre toward the emblem while liked, away from it while
        /// disliked. The right end is left empty: a mod race has no rival race on its bar.</summary>
        static void ModRaceReputation(VisualElement box, Modding.ModRaces.Def f) => IndependentRaceReputation(box, f.race);

        static void IndependentRaceReputation(VisualElement box, int race)
        {
            int value = Standing.RawToward(race);
            float rate = Mathf.Clamp(value / 100f, -1f, 1f);
            var bar = Resources.Load<Texture2D>("GoF2Races/race_status_bar");
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("rep-row");
            row.AddToClassList("rep-row--bar");
            var side = new VisualElement { pickingMode = PickingMode.Ignore };
            side.AddToClassList("rep-side");
            side.Add(race < 4 ? Emblem(race) : RaceEmblem(race));
            var name = new Label(Standing.RaceName(race) + (Standing.Independent ? $" {value:+0;-0;0}" : "")) { pickingMode = PickingMode.Ignore };
            name.AddToClassList("rep-name");
            name.AddToClassList("rep-side-name");
            side.Add(name);
            row.Add(side);
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("rep-bar");
            var empty = Resources.Load<Texture2D>("GoF2Races/race_status_bar_empty");
            if (empty != null || bar != null) track.style.backgroundImage = new StyleBackground(empty != null ? empty : bar);
            track.EnableInClassList("rep-bar--dimmed", empty == null);
            float markerPct = 50f - rate * 50f;   // toward the mod race's emblem (the left) while liked
            float from = Mathf.Min(50f, markerPct), to = Mathf.Max(50f, markerPct);
            var lit = new VisualElement { pickingMode = PickingMode.Ignore };
            lit.AddToClassList("rep-bar-lit");
            lit.style.left = Length.Percent(from);
            lit.style.width = Length.Percent(to - from);
            var litImage = new VisualElement { pickingMode = PickingMode.Ignore };
            litImage.AddToClassList("rep-bar-lit-image");
            if (bar != null) litImage.style.backgroundImage = new StyleBackground(bar);
            litImage.style.left = -RepBarWidth * from / 100f;
            lit.Add(litImage);
            track.Add(lit);
            var marker = new VisualElement { pickingMode = PickingMode.Ignore };
            marker.AddToClassList("rep-bar-marker");
            marker.style.left = Length.Percent(markerPct);
            track.Add(marker);
            row.Add(track);
            var rest = new VisualElement { pickingMode = PickingMode.Ignore };   // the rival's place, kept so the bars line up
            rest.AddToClassList("rep-side");
            row.Add(rest);
            box.Add(row);
        }

        /// <summary>Remake mods: a mod race's emblem (its icon, else its look race's radar emblem) over a glow in its standing's
        /// colour: three copies behind it, each larger and fainter, the game's _allied / _neutral / _enemy halo.</summary>
        static VisualElement RaceEmblem(int race)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList("rep-emblem");
            int look = Standing.Look(race);
            var tex = Modding.ModRaces.Icon(race) ?? GoF2Remake.Data.OriginalTextures.Image($"GoF2Hud/race_{(look <= 3 ? look : look == 9 ? 9 : 8)}");
            if (tex == null) return e;
            Color glow = Standing.IsEnemy(race) ? new Color(0.95f, 0.28f, 0.16f) : Standing.IsFriend(race) ? new Color(0.1f, 0.8f, 0.1f)
                       : new Color(0.24f, 0.6f, 0.8f);
            float[] scales = { 1.32f, 1.2f, 1.09f }, alphas = { 0.16f, 0.28f, 0.5f };
            for (int i = 0; i < scales.Length; i++)
            {
                var h = new VisualElement { pickingMode = PickingMode.Ignore };
                h.AddToClassList("rep-emblem-layer");
                h.style.backgroundImage = new StyleBackground(tex);
                h.style.unityBackgroundImageTintColor = new Color(glow.r, glow.g, glow.b, alphas[i]);
                h.style.scale = new Scale(new Vector3(scales[i], scales[i], 1f));
                e.Add(h);
            }
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("rep-emblem-layer");
            icon.style.backgroundImage = new StyleBackground(tex);
            e.Add(icon);
            return e;
        }

        /// <summary>A reputation bar: rate = standing / 100 toward the first race (+) or the second (-).</summary>
        static void Reputation(VisualElement box, int raceA, int raceB, int standing)
        {
            float rate = Mathf.Clamp(standing / 100f, -1f, 1f);
            var bar = Resources.Load<Texture2D>("GoF2Races/race_status_bar");
            if (bar != null) { ReputationBar(box, raceA, raceB, rate, bar); return; }
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("rep-row");
            row.Add(Emblem(raceA));
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("rep-track");
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("rep-fill");
            // Drawn from the centre toward the favoured side (the left race when positive).
            fill.style.left = Length.Percent(rate > 0f ? 50f - rate * 50f : 50f);
            fill.style.width = Length.Percent(Mathf.Abs(rate) * 50f);
            track.Add(fill);
            var marker = new VisualElement { pickingMode = PickingMode.Ignore };
            marker.AddToClassList("rep-marker");
            marker.style.left = Length.Percent(50f - rate * 50f);
            track.Add(marker);
            row.Add(track);
            row.Add(Emblem(raceB));
            box.Add(row);
            var names = new VisualElement { pickingMode = PickingMode.Ignore };
            names.AddToClassList("rep-names");
            var na = new Label(T(406 + raceA)) { pickingMode = PickingMode.Ignore };
            na.AddToClassList("rep-name");
            var nb = new Label(T(406 + raceB)) { pickingMode = PickingMode.Ignore };
            nb.AddToClassList("rep-name");
            names.Add(na);
            names.Add(nb);
            box.Add(names);
        }

        /// <summary>Remake: the bar width in panel units (the image's 164 x 28 at x1.5).</summary>
        const float RepBarWidth = 246f;

        /// <summary>Remake: the race status bar image (GoF2Races/race_status_bar). Its whole width is -100..+100, the centre
        /// neutral, the dividers before the end caps at 71 (Standing: hostile past them). The empty bar
        /// (GoF2Races/race_status_bar_empty) underneath; the lit image over it from the centre to the marker (brighter toward
        /// it, the image's own gradient). Each race's emblem against its end of
        /// the bar, its name centred under it.</summary>
        static void ReputationBar(VisualElement box, int raceA, int raceB, float rate, Texture2D bar)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("rep-row");
            row.AddToClassList("rep-row--bar");
            row.Add(RaceSide(raceA));
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("rep-bar");
            var empty = Resources.Load<Texture2D>("GoF2Races/race_status_bar_empty");
            track.style.backgroundImage = new StyleBackground(empty != null ? empty : bar);
            track.EnableInClassList("rep-bar--dimmed", empty == null);   // no empty bar: the lit one dimmed
            float markerPct = 50f - rate * 50f;   // toward the left race when positive
            float from = Mathf.Min(50f, markerPct), to = Mathf.Max(50f, markerPct);
            var lit = new VisualElement { pickingMode = PickingMode.Ignore };
            lit.AddToClassList("rep-bar-lit");
            lit.style.left = Length.Percent(from);
            lit.style.width = Length.Percent(to - from);
            var litImage = new VisualElement { pickingMode = PickingMode.Ignore };
            litImage.AddToClassList("rep-bar-lit-image");
            litImage.style.backgroundImage = new StyleBackground(bar);
            litImage.style.left = -RepBarWidth * from / 100f;   // the image stays put, the window over it moves
            lit.Add(litImage);
            track.Add(lit);
            var marker = new VisualElement { pickingMode = PickingMode.Ignore };
            marker.AddToClassList("rep-bar-marker");
            marker.style.left = Length.Percent(markerPct);
            track.Add(marker);
            row.Add(track);
            row.Add(RaceSide(raceB));
            box.Add(row);
        }

        /// <summary>Remake: a race's emblem with its name centred under it.</summary>
        static VisualElement RaceSide(int race)
        {
            var side = new VisualElement { pickingMode = PickingMode.Ignore };
            side.AddToClassList("rep-side");
            side.Add(Emblem(race));
            var name = new Label(T(406 + race)) { pickingMode = PickingMode.Ignore };
            name.AddToClassList("rep-name");
            name.AddToClassList("rep-side-name");
            side.Add(name);
            return side;
        }

        /// <summary>Remake: a race's name in the GoF2Races images (terran_icon, vossk_allied ...).</summary>
        public static string RaceFile(int race) => race switch { 0 => "terran", 1 => "vossk", 2 => "nivelian", _ => "midorian" };

        /// <summary>Remake: GoF2Races/<race>_allied, _neutral or _enemy for the player's current standing with that race
        /// (shared by the status window and the star map); null when the image is missing or the race isn't one of the four.</summary>
        public static Texture2D StandingIcon(int race)
        {
            if (race < 0 || race > 3) return null;
            string state = Standing.IsEnemy(race) ? "enemy" : Standing.IsFriend(race) ? "allied" : "neutral";
            return Resources.Load<Texture2D>($"GoF2Races/{RaceFile(race)}_{state}");
        }

        /// <summary>Remake: the race's emblem in its standing's colours: GoF2Races/<race>_allied (green, a friend), _enemy (red,
        /// hostile) or _neutral (blue); the radar's emblem tinted red while hostile if those images are missing.</summary>
        static VisualElement Emblem(int race)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList("rep-emblem");
            var tex = StandingIcon(race);
            if (tex != null) e.style.backgroundImage = new StyleBackground(tex);
            else
            {
                tex = GoF2Remake.Data.OriginalTextures.Image($"GoF2Hud/race_{race}");
                if (tex != null) e.style.backgroundImage = new StyleBackground(tex);
                e.EnableInClassList("rep-emblem--hostile", Standing.IsEnemy(race));
            }
            return e;
        }

        public VisualElement[] NavItems()
        {
            // Modified: the tabs first, then the page's items (the medals on their page), Back.
            var l = new List<VisualElement> { statusTab };
            if (MedalsShown) l.Add(medalsTab);
            if (showMedals) foreach (var b in medalButtons) if (b != null) l.Add(b);
            l.Add(close);
            return l.ToArray();
        }
    }
}
