// MultiplayerWindowCareer.cs
// Remake (the multiplayer progression rework, docs/notes/multiplayer-progression.md): the window's Career, World and Pilots
// tabs (part of the partial MultiplayerWindow; its fields are in MultiplayerWindow.cs). Built from this game's own state
// (Data.Career, NetWorldClient, NetPlayer), so they need no snapshot; rebuilt when their key changes (LiveKey).
//   Career: the rank with its title and bar, merit tokens, perk points, the bonuses now; pages: Contracts (today's and
//     the week's, a Swap a day), Perks (raise, reset while docked), Quartermaster (the week's merit items), Mastery & card
//     (the hulls flown, the pilot's face and motto).
//   World: the server-wide bonus, the operation (its goal, progress, time), the world events (Set course), the weekly
//     board, last week's best, the latest results.
//   Pilots: Looking for wingmen, every pilot online with rank and title, where, their card, Join (an open squad), Invite,
//     Whisper, Fly to.

using System;
using System.Collections.Generic;
using System.Text;
using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public partial class MultiplayerWindow
    {
        static bool LiveTab(Tab t) => t == Tab.Career || t == Tab.World || t == Tab.Pilots;

        /// <summary>What the live tabs show, as one string: a change rebuilds them.</summary>
        string LiveKey()
        {
            var sb = new StringBuilder();
            sb.Append(careerPage).Append('|').Append(Career.State.renown).Append('|').Append(Career.State.tokens).Append('|').Append(Career.PerksSpent());
            sb.Append('|').Append(NetState.Instance != null ? NetState.Instance.WorldJson.GetHashCode() : 0);
            foreach (var c in Career.State.contracts) sb.Append('|').Append(c.kind).Append(c.progress).Append(c.done);
            if (tab == Tab.Pilots)
                foreach (var p in NetPlayer.All)
                    if (p != null && p.IsSpawned) sb.Append('|').Append(p.OwnerClientId).Append(p.Station).Append(p.InSpace).Append(p.SquadId).Append(p.LookingForWing).Append(p.CareerRank).Append(p.Leading);
            if (tab == Tab.Pilots) sb.Append('|').Append(NetLead.InFormation).Append(NetFollow.Following).Append(NetAdmission.Revision);
            if (tab == Tab.Career) sb.Append('|').Append(Career.Day).Append(NetPlayer.Local != null && NetPlayer.Local.InHangar);
            sb.Append('|').Append((int)(NetWorldClient.Now / 30));   // the clocks
            return sb.ToString();
        }

        void BuildLive()
        {
            liveKey = LiveKey();
            switch (tab)
            {
                case Tab.Career: BuildCareer(); break;
                case Tab.World: BuildWorld(); break;
                case Tab.Pilots: BuildPilots(); break;
            }
        }

        // ---- Career

        static readonly string[] PageKeys = { "careerPageContracts", "careerPagePerks", "careerPageShop", "careerPageMastery", "careerPageContacts" };
        static readonly string[] PageNames = { "Contracts", "Perks", "Quartermaster", "Mastery & card", "Contacts" };

        void BuildCareer()
        {
            int rank = Career.Rank;
            var head = Row();
            head.style.alignItems = Align.FlexStart;
            head.Add(SmallFace(Career.Face(), 0.55f));
            var col = new VisualElement();
            col.style.flexGrow = 1; col.style.flexShrink = 1; col.style.marginLeft = 12;
            col.Add(Text(Career.RankLine(rank), 22, Accent));
            col.Add(Bar(Career.RankProgress));
            col.Add(Text(Career.NextLine(), 16, Dim));
            var line = new List<string>
            {
                string.Format(Localization.Extra("careerTokens", "{0} merits"), Career.State.tokens),
                string.Format(Localization.Extra("careerPointsFree", "{0} perk points free"), Career.PerkPointsFree),
                string.Format(Localization.Extra("careerWeek", "{0} renown this week"), Career.WeekRenown.ToString("N0")),
            };
            col.Add(Text(string.Join("  ·  ", line), 16, Color.white));
            float wing = Career.WingFactor(), server = NetWorldClient.RenownBonus;
            if (wing > 1f || server > 0f)
                col.Add(Text(string.Format(Localization.Extra("careerBonusNow", "Renown bonus now: {0}"),
                    (wing > 1f ? string.Format(Localization.Extra("careerWingBonus", "+{0} % wing"), Mathf.RoundToInt((wing - 1f) * 100)) : "")
                    + (wing > 1f && server > 0f ? ", " : "")
                    + (server > 0f ? string.Format(Localization.Extra("careerServerBonus", "+{0} % server victory"), Mathf.RoundToInt(server * 100)) : "")), 16, Good));
            else col.Add(Text(Localization.Extra("careerWingHint", "Fly with squadmates in the same orbit for up to +30 % renown."), 16, Dim));
            head.Add(col);
            body.Add(head);

            var pages = Row();
            pages.style.marginTop = 8;
            for (int i = 0; i < PageKeys.Length; i++)
            {
                int page = i;
                var b = Btn(Localization.Extra(PageKeys[i], PageNames[i]), () => { careerPage = page; Rebuild(); }, page == careerPage ? "squad-button--accept" : null);
                pages.Add(b);
            }
            body.Add(pages);
            switch (careerPage)
            {
                case 1: BuildPerks(); break;
                case 2: BuildShop(); break;
                case 3: BuildMastery(); break;
                case 4: BuildContacts(); break;
                default: BuildContracts(); break;
            }
        }

        void BuildContracts()
        {
            var list = Career.Contracts;
            Section(string.Format(Localization.Extra("careerDaily", "Today's contracts (new in {0})"), Career.Duration(Career.SecondsToDay)));
            foreach (var c in list) if (!c.weekly) ContractRow(c);
            Section(string.Format(Localization.Extra("careerWeekly", "This week's contracts (new in {0})"), Career.Duration(Career.SecondsToWeek)));
            foreach (var c in list) if (c.weekly) ContractRow(c);
            body.Add(Text(Localization.Extra("careerContractsHint", "Contracts pay the moment they are done. The weekly ones pay the most, so a missed day costs little. Kills count your squad's kills in the same orbit and your assists."), 16, Dim));
            Section(Localization.Extra("careerStats", "Service record"));
            var s = Career.State;
            body.Add(Text(string.Format(Localization.Extra("careerStatsLine", "Kills {0} · assists {1} · squad kills {2} · missions {3} · arena wins {4} · distress calls answered {5} · sieges {6} · contracts {7} · trade profit {8} cr · {9} min with squadmates"),
                Session.Kills, s.assists, s.squadKills, Session.FreelanceCompleted, s.arenaWins, s.distressAnswered, s.sieges, s.contractsDone, s.tradeProfit.ToString("N0"), s.wingMinutes), 16, Color.white));
        }

        void ContractRow(CareerContract c)
        {
            string text = Career.ContractText(c);
            string progress = c.done ? "✓" : $"{c.progress:N0} / {c.target:N0}";
            var row = Line($"{text}   {progress}", c.done ? Good : Color.white);
            if (!c.done)
            {
                var reward = Text(string.Format(Localization.Extra("contractReward", "+{0} renown · +{1} merits · +{2} cr"), Career.ContractRenown(c), Career.ContractTokens(c),
                                  Career.ContractCredits(c).ToString("N0")), 16, Dim);
                reward.style.marginLeft = 6;
                row.Add(reward);
                if (Career.CanReroll(c)) row.Add(Btn(Localization.Extra("contractSwap", "Swap"), () => { Career.Reroll(c); Rebuild(); }, null));
            }
            body.Add(row);
            if (!c.done) body.Add(Bar(c.target > 0 ? c.progress / (float)c.target : 0f));
        }

        void BuildPerks()
        {
            if (!Settings.CareerPerks)
                body.Add(Text(Localization.Extra("careerPerksOff", "This server has the perks and ship mastery off (even PvP): they wait for another server."), 16, Bad));
            body.Add(Text(string.Format(Localization.Extra("careerPerksHint", "A perk point every second rank ({0} free). Each perk has {1} levels. Resetting them is free while docked."),
                Career.PerkPointsFree, Career.MaxPerkLevel), 16, Dim));
            for (int g = 0; g < Career.PerkGroupCount; g++)
            {
                Section(Career.PerkGroup(g));
                for (int i = g * 3; i < g * 3 + 3 && i < Career.PerkCount; i++)
                {
                    var p = (Perk)i;
                    int lvl = Career.PerkLevel(p);
                    string stars = new string('★', lvl) + new string('☆', Career.MaxPerkLevel - lvl);
                    string info = lvl > 0 ? Career.PerkInfo(p, lvl) : Career.PerkInfo(p, 1);
                    var row = Line($"{Career.PerkName(p)}  {stars}   {info}", lvl > 0 ? Color.white : Dim);
                    if (Career.CanRaise(p))
                        row.Add(Btn(lvl == 0 ? Localization.Extra("perkLearn", "Learn") : string.Format(Localization.Extra("perkRaise", "Raise ({0})"), Career.PerkInfo(p, lvl + 1)),
                                    () => { Career.Raise(p); Rebuild(); }, "squad-button--accept"));
                    body.Add(row);
                }
            }
            bool docked = NetPlayer.Local != null && NetPlayer.Local.InHangar;
            if (Career.PerksSpent() > 0)
            {
                var row = Row();
                row.style.marginTop = 10;
                if (docked) row.Add(Btn(Localization.Extra("perkReset", "Reset every perk"), () => { Career.ResetPerks(); Rebuild(); }, "squad-button--leave"));
                else row.Add(Text(Localization.Extra("perkResetDocked", "Dock to reset the perks."), 16, Dim));
                body.Add(row);
            }
            if (docked) body.Add(Text(Localization.Extra("perkNextLaunch", "Changes take effect on your next launch."), 16, Dim));
        }

        void BuildShop()
        {
            var db = NetGame.Db;
            body.Add(Text(string.Format(Localization.Extra("shopHint", "{0} merits. Merits come with every rank, contract, battle and operation. Six rare items a week, one of each per pilot. New stock in {1}."),
                Career.State.tokens, Career.Duration(Career.SecondsToWeek)), 16, Dim));
            bool docked = NetPlayer.Local != null && NetPlayer.Local.InHangar;
            foreach (int item in Career.ShopItems(db, Career.Week))
            {
                var it = db.Item(item);
                if (it == null) continue;
                int price = Career.ShopPrice(it);
                bool bought = Career.ShopBought(item);
                var row = Line($"{GameNames.Item(item)}  ·  {it.category}  ·  {price} {Localization.Extra("careerMerits", "merits")}", bought ? Dim : Color.white);
                if (bought) row.Add(Text(Localization.Extra("shopBought", "Bought this week"), 16, Good));
                else if (!docked) row.Add(Text(Localization.Extra("shopDocked", "Dock to buy"), 16, Dim));
                else
                    row.Add(Btn(Localization.Extra("shopBuy", "Buy"), () =>
                    {
                        var r = Career.Buy(db, item);
                        status.text = r switch
                        {
                            Career.ShopResult.Ok => string.Format(Localization.Extra("shopDone", "{0} is in your hold."), GameNames.Item(item)),
                            Career.ShopResult.NoTokens => Localization.Extra("shopNoTokens", "Not enough merits."),
                            Career.ShopResult.HoldFull => Localization.Extra("shopHoldFull", "No room in the hold."),
                            _ => "",
                        };
                        if (r == Career.ShopResult.Ok) { UiHooks.RefreshStationCredits?.Invoke(); NetProfileClient.Upload(); }
                        Rebuild();
                    }, Career.State.tokens >= price ? "squad-button--accept" : null));
                body.Add(row);
            }
        }

        void BuildMastery()
        {
            Section(Localization.Extra("masteryTitle", "Ship mastery"));
            body.Add(Text(Localization.Extra("masteryHint", "The renown you earn flying a hull masters it: +1 % hull and shield a level, 5 levels."), 16, Dim));
            var list = Career.MasteryList(NetGame.Db);
            if (list.Count == 0) body.Add(Text(Localization.Extra("masteryNone", "Fly and fight to master your ships."), 16, Dim));
            foreach (var (ship, xp) in list)
            {
                int lvl = Career.MasteryLevel(xp);
                long next = Career.MasteryNext(xp);
                string stars = new string('★', lvl) + new string('☆', Career.MaxMastery - lvl);
                body.Add(Line($"{GameNames.Ship(ship)}  {stars}   " + (next < 0 ? Localization.Extra("masteryMax", "mastered") : $"{xp:N0} / {next:N0}"), ship == Session.ShipIndex ? Accent : Color.white));
            }

            // Simulator training: credits into the flown hull's mastery.
            int flown = Session.ShipIndex;
            if (Career.Mastery(flown) < Career.MaxMastery)
            {
                var train = Line(string.Format(Localization.Extra("trainLine", "Simulator training for the {0}: +{1} mastery for {2} ({3} sessions left today)"),
                    GameNames.Ship(flown), Career.TrainingMastery, ItemInfo.Credits(Career.TrainingCost(flown)), Career.TrainingLeft), Dim);
                if (Career.TrainingLeft > 0)
                    train.Add(Btn(Localization.Extra("trainButton", "Train"), () =>
                    {
                        status.text = Career.Train(flown) ? Localization.Extra("trainDone", "Training done.") : Localization.Extra("shopNoCredits", "Not enough credits.");
                        UiHooks.RefreshStationCredits?.Invoke();
                        Rebuild();
                    }, Session.Credits >= Career.TrainingCost(flown) ? "squad-button--accept" : null));
                body.Add(train);
            }

            Section(Localization.Extra("cardTitle", "Your pilot card"));
            var row = Row();
            row.style.alignItems = Align.FlexStart;
            row.Add(SmallFace(Career.Face(), 0.55f));
            var col = new VisualElement();
            col.style.marginLeft = 12; col.style.flexGrow = 1; col.style.flexShrink = 1;
            var chosen = Career.ChosenFace(out int chosenRace);
            bool faceMale = Career.IsMaleFace(chosen);
            var races = Row();
            for (int race = 0; race < 4; race++)
            {
                int r = race;
                races.Add(Btn(Localization.Get(406 + r), () => NewFace(r, true), chosen != null && chosenRace == r ? "squad-button--accept" : null));
            }
            col.Add(races);
            var more = Row();
            more.Add(Btn(Localization.Extra("cardNewFace", "Another face"), () => NewFace(chosenRace, faceMale), null));
            if (chosenRace == 0)
                more.Add(Btn(faceMale ? Localization.Extra("cardFemale", "Female") : Localization.Extra("cardMale", "Male"), () => NewFace(0, !faceMale), null));
            col.Add(more);
            var motto = Row();
            motto.Add(Field(Localization.Extra("cardMotto", "Your motto"), mottoText ?? Career.State.motto, 48, 360, v => mottoText = v));
            motto.Add(Btn(Localization.Extra("cardSave", "Save"), () => { Career.State.motto = (mottoText ?? Career.State.motto ?? "").Trim(); mottoText = null; Rebuild(); }, "squad-button--accept"));
            col.Add(motto);
            col.Add(Text(Localization.Extra("cardHint", "Other pilots see your face, rank, motto and record on your card (the Pilots tab, a name in the chat) and in their radio when you talk."), 16, Dim));
            row.Add(col);
            body.Add(row);
        }

        void BuildContacts()
        {
            body.Add(Text(Localization.Extra("contactsHint", "The mission givers who keep a table in their bar. Their jobs raise your reputation; higher reputation unlocks bigger jobs and pays more. Investing in their business raises it too, once a day each."), 16, Dim));
            var ids = new List<string>(Contacts.Names.Keys);
            foreach (var k in Session.ContactRep.Keys) if (!ids.Contains(k)) ids.Add(k);
            ids.Sort((a, b) => Contacts.Points(b).CompareTo(Contacts.Points(a)));
            if (ids.Count == 0) body.Add(Text(Localization.Extra("contactsNone", "You haven't met any of them yet: look for them in the bars."), 16, Dim));
            foreach (string id in ids)
            {
                var info = Contacts.InfoOf(id);
                Section(Contacts.NameOf(id));
                if (info != null && info.bio.Length > 0) body.Add(Text(info.bio, 16, Dim));
                var row = Line(string.Format(Localization.Extra("contactRepLine", "Reputation: {0}"), Contacts.Line(id)), Color.white);
                if (Contacts.Level(id) < Contacts.MaxLevel)
                {
                    long cost = Career.InvestCost(id);
                    if (Career.InvestedToday(id)) row.Add(Text(Localization.Extra("investDone", "Invested today"), 16, Good));
                    else row.Add(Btn(string.Format(Localization.Extra("investButton", "Invest {0} (+{1})"), ItemInfo.Credits(cost), Career.InvestRep), () =>
                    {
                        status.text = Career.Invest(id) ? string.Format(Localization.Extra("investThanks", "{0} appreciates the investment."), Contacts.NameOf(id))
                                                       : Localization.Extra("shopNoCredits", "Not enough credits.");
                        UiHooks.RefreshStationCredits?.Invoke();
                        NetProfileClient.Upload();
                        Rebuild();
                    }, Session.Credits >= cost ? "squad-button--accept" : null));
                }
                body.Add(row);
            }
        }

        void NewFace(int race, bool male)
        {
            Career.SetChosenFace(Career.MakeFace(new System.Random(), race, male), race);
            Rebuild();
        }

        // ---- World

        void BuildWorld()
        {
            var w = NetWorldClient.State;
            if (w == null) { body.Add(Text(Localization.Extra("worldNone", "This session has no world events (a co-op campaign, or the server hasn't said yet)."), 16, Dim)); return; }
            double now = NetWorldClient.Now;
            if (w.bonus > 0f && w.bonusUntil > now)
                body.Add(Text(string.Format(Localization.Extra("worldBonusLine", "Victory bonus: +{0} % renown for everyone, {1} left."), Mathf.RoundToInt(w.bonus * 100), Career.Duration(w.bonusUntil - now)), 18, Good));

            if (w.hasOp)
            {
                var op = w.op;
                Section(op.title);
                if (!string.IsNullOrEmpty(op.text)) body.Add(Text(op.text, 16, Dim));
                if (op.state == 0)
                {
                    string goal = !string.IsNullOrEmpty(op.phaseTitle) ? op.phaseTitle : NetWorld.GoalText(op.goal, op.target, op.item, op.station);
                    body.Add(Text(string.Format(Localization.Extra("worldPhaseLine", "Phase {0} of {1}: {2}"), op.phase + 1, op.phases, goal), 18, Color.white));
                    if (!string.IsNullOrEmpty(op.phaseText)) body.Add(Text(op.phaseText, 16, Dim));
                    body.Add(Bar(op.target > 0 ? op.total / (float)op.target : 0f));
                    var row = Line(string.Format(Localization.Extra("worldPhaseProgress", "{0} / {1} · closes in {2} · then: {3}"), op.total.ToString("N0"), op.target.ToString("N0"),
                        Career.Duration(op.phaseEnds - now), op.phase + 1 < op.phases ? Localization.Extra("worldNextPhase", "the next phase") : op.climax), Dim);
                    if (op.goal == "deliver") row.Add(Btn(Localization.Extra("worldSetCourse", "Set course"), () => SetCourse(op.station), null));
                    body.Add(row);
                    body.Add(Text(Localization.Extra("worldPhaseHint", "Everyone who helps is paid when the phase closes: more the further the server got, more for a bigger share, half again for the top three."), 16, Dim));
                }
                else if (op.state == 1) body.Add(Text(string.Format(Localization.Extra("worldClimaxLine", "The decisive battle: {0} at {1}."), op.climax, NetNews.Place(op.station)), 18, Accent));
                else body.Add(Text(string.Format(op.won ? Localization.Extra("worldOpDoneWon", "Success. The next operation in {0}.") : Localization.Extra("worldOpDoneLost", "Failed. The next operation in {0}."),
                    Career.Duration(op.nextAt - now)), 16, op.won ? Good : Bad));
            }

            Section(Localization.Extra("worldBattles", "Battles"));
            bool any = false;
            foreach (var e in w.events)
            {
                any = true;
                string when = e.Over ? (e.state == 2 ? Localization.Extra("worldWon", "won") : Localization.Extra("worldLost", "lost"))
                            : e.Running ? string.Format(Localization.Extra("worldNow", "now, {0} left"), Career.Duration(e.end - now))
                            : string.Format(Localization.Extra("worldIn", "in {0}"), Career.Duration(e.start - now));
                var row = Line($"⚔ {e.title}  ·  {NetNews.Place(e.station)}  ·  {when}", e.Running ? Accent : e.Over ? Dim : Color.white);
                if (!e.Over) row.Add(Btn(Localization.Extra("worldSetCourse", "Set course"), () => SetCourse(e.station), e.Running ? "squad-button--accept" : null));
                body.Add(row);
                if (!e.Over && !string.IsNullOrEmpty(e.text)) body.Add(Text(e.text, 16, Dim));
                if (e.Running && e.kind == "waves") body.Add(Bar(e.budget > 0 ? e.killed / (float)e.budget : 0f));
            }
            if (!any) body.Add(Text(Localization.Extra("worldNoBattle", "No battle right now. They come every few hours, announced 10 minutes ahead, and as each operation's climax."), 16, Dim));
            body.Add(Text(Localization.Extra("worldBattleHint", "Every pilot in the battle's orbit for 2 minutes is paid; each kill adds to it, the boss ten times. A victory gives the whole server a renown bonus."), 16, Dim));

            // The war chest: a money sink everyone sees.
            Section(Localization.Extra("worldChest", "War chest"));
            body.Add(Text(string.Format(Localization.Extra("worldChestLine", "{0} donated in all. Every {1} buys every pilot +10 % renown for 2 hours, in the sponsor's name: {2} to the next boost. Donors earn renown and merits."),
                ItemInfo.Credits(w.warChest), ItemInfo.Credits(NetWorld.SponsorStep), ItemInfo.Credits(Math.Max(0, NetWorld.SponsorStep - w.sponsorPool))), 16, Dim));
            var give = Row();
            foreach (long amount in new long[] { 100000, 1000000, 10000000 })
            {
                long a = amount;
                give.Add(Btn(string.Format(Localization.Extra("worldDonateButton", "Donate {0}"), ItemInfo.Credits(a)), () => Send($"/world donate {a}"), Session.Credits >= a ? "squad-button--accept" : null));
            }
            body.Add(give);
            if (w.patrons.Count > 0)
            {
                var names = new List<string>();
                foreach (var l in w.patrons) { var f = l.Split('|'); if (f.Length >= 2) names.Add($"{f[0]} ({ItemInfo.Credits(long.Parse(f[1]))})"); }
                body.Add(Text(string.Format(Localization.Extra("worldPatrons", "Patrons this week: {0}"), string.Join(", ", names)), 16, Color.white));
            }

            Section(Localization.Extra("worldBoard", "Pilots of the week (renown)"));
            if (w.board.Count == 0) body.Add(Text(Localization.Extra("worldBoardEmpty", "Nobody yet this week."), 16, Dim));
            for (int i = 0; i < w.board.Count; i++)
            {
                var parts = w.board[i].Split('|');
                if (parts.Length < 2) continue;
                body.Add(Line($"{i + 1}. {parts[0]}   {long.Parse(parts[1]):N0}", i == 0 ? Accent : Color.white));
            }
            if (w.lastBoard.Count > 0)
            {
                var names = new List<string>();
                foreach (var l in w.lastBoard) names.Add(l.Split('|')[0]);
                body.Add(Text(string.Format(Localization.Extra("worldLastWeek", "Last week's best: {0}"), string.Join(", ", names)), 16, Dim));
            }
            if (w.history.Count > 0)
            {
                Section(Localization.Extra("worldHistory", "Latest"));
                foreach (var h in w.history) body.Add(Text(h, 16, Dim));
            }
        }

        // ---- Pilots

        void BuildPilots()
        {
            if (NetGame.IsServer) JoinApprovalView.Build(body, true);
            var me = NetPlayer.Local;
            if (me != null)
            {
                var row = Line(me.LookingForWing ? Localization.Extra("lfgOn", "You are looking for wingmen: anyone may join your squad from anywhere.")
                                                 : Localization.Extra("lfgOff", "Looking for wingmen? Open your squad and anyone can join from anywhere."), me.LookingForWing ? Good : Dim);
                row.Add(Btn(me.LookingForWing ? Localization.Extra("lfgStop", "Close my squad") : Localization.Extra("lfgStart", "Look for wingmen"),
                            () => { me.SetLookingForWing(!me.LookingForWing); Rebuild(); }, me.LookingForWing ? null : "squad-button--accept"));
                body.Add(row);
            }
            if (me != null && me.SquadId != 0)
            {
                var leader = NetLead.LeaderOf(me);
                if (me.Leading)
                {
                    var row = Line(Localization.Extra("leadYou", "You lead the squad's travel: your squadmates follow your jumps, gates, docking and launches."), Good);
                    row.Add(Btn(Localization.Extra("leadStop", "Stop leading"), () => { status.text = NetLead.Toggle() ?? ""; Rebuild(); }, null));
                    body.Add(row);
                }
                else if (leader != null)
                {
                    bool with = NetLead.InFormation;
                    var row = Line(string.Format(with ? Localization.Extra("leadWith", "You travel with {0}, the squad's leader.") : Localization.Extra("leadOwnWay", "{0} leads the squad; you fly your own way."), leader.DisplayName), with ? Good : Dim);
                    if (with) row.Add(Btn(Localization.Extra("leadLeave", "Fly my own way"), () => { status.text = NetFollow.Stop() ?? ""; Rebuild(); }, null));
                    else row.Add(Btn(Localization.Extra("leadRejoin", "Travel with them"), () => { NetLead.Rejoin(); Rebuild(); }, "squad-button--accept"));
                    body.Add(row);
                }
                else
                {
                    var row = Line(Localization.Extra("leadNone", "Travel together: lead the squad, and your squadmates follow you everywhere."), Dim);
                    row.Add(Btn(Localization.Extra("leadStart", "Lead the squad"), () => { status.text = NetLead.Toggle() ?? ""; Rebuild(); }, "squad-button--accept"));
                    body.Add(row);
                }
            }
            var open = new List<NetPlayer>();
            var others = new List<NetPlayer>();
            foreach (var p in NetPlayer.All)
            {
                if (p == null || !p.IsSpawned || p.IsOwner) continue;
                if (p.LookingForWing && !NetSquad.Same(me, p)) open.Add(p); else others.Add(p);
            }
            if (open.Count > 0)
            {
                Section(Localization.Extra("lfgOpen", "Squads looking for wingmen"));
                foreach (var p in open) PilotRow(p, me);
            }
            Section(string.Format(Localization.Extra("pilotsOnline", "Pilots online ({0})"), others.Count + open.Count + (me != null ? 1 : 0)));
            others.Sort((a, b) => b.CareerRank.CompareTo(a.CareerRank));
            foreach (var p in others) PilotRow(p, me);
            if (others.Count + open.Count == 0) body.Add(Text(Localization.Extra("mpPanelNobody", "Nobody else is online."), 16, Dim));
        }

        void PilotRow(NetPlayer p, NetPlayer me)
        {
            var card = PilotCard.Parse(p.Card, (int)p.OwnerClientId);
            string name = (p.FactionTag.Length > 0 ? $"[{p.FactionTag}] " : "") + p.DisplayName;
            string where = p.InSpace ? string.Format(Localization.Extra("pilotInSpace", "in space at {0}"), NetNews.Place(p.Station))
                         : p.InHangar ? string.Format(Localization.Extra("pilotDocked", "docked at {0}"), NetNews.Place(p.Station)) : Localization.Extra("pilotTravelling", "travelling");
            var row = Row();
            row.style.marginBottom = 6;
            row.style.alignItems = Align.Center;
            row.Add(SmallFace(card.face, 0.3f));
            var col = new VisualElement();
            col.style.marginLeft = 8; col.style.flexGrow = 1; col.style.flexShrink = 1;
            col.Add(Text($"{name}  ·  {Career.RankLine(card.rank)}" + (NetSquad.Same(me, p) ? "  ·  " + Localization.Extra("pilotSquadmate", "squadmate") : ""), 17, NetSquad.Same(me, p) ? Good : Color.white));
            col.Add(Text($"{where}  ·  {GameNames.Ship(p.ShipIndex)}" + (string.IsNullOrEmpty(card.motto) ? "" : $"  ·  “{card.motto}”"), 16, Dim));
            string wanted = NetWorldClient.WantedText(p.DisplayName);
            if (wanted.Length > 0) col.Add(Text(wanted, 16, Bad));
            var buttons = Row();
            buttons.Add(Btn(Localization.Extra("pilotCard", "Card"), () => PilotCardView.Show(window, p), null));
            if (p.LookingForWing && !NetSquad.Same(me, p))
                buttons.Add(Btn(Localization.Extra("pilotJoin", "Join"), () => { AwaitAnswer(); NetState.Instance?.JoinOpenSquadRpc(p.OwnerClientId); }, "squad-button--accept"));
            if (me != null && me.InHangar && p.InHangar && p.Station == me.Station && !NetSquad.Same(me, p))
                buttons.Add(Btn(NetSquad.WasInvited(p) ? Localization.Extra("mpInvited", "Invited") : Localization.Extra("mpInvite", "Invite"), () => { NetSquad.InviteTo(p); Rebuild(); }, null));
            buttons.Add(Btn(Localization.Extra("pilotWhisper", "Whisper"), () => Whisper(p.DisplayName), null));
            if (p.InSpace && !(me != null && me.InSpace && me.Station == p.Station))
                buttons.Add(Btn(Localization.Extra("pilotFlyTo", "Fly to"), () => { status.text = NetDistress.Help(p) ?? ""; }, null));
            if (NetSquad.Same(me, p))
                buttons.Add(Btn(NetFollow.IsFollowing(p) ? Localization.Extra("mpStopFollow", "Stop following") : Localization.Extra("mpFollow", "Follow"), () => { status.text = NetFollow.Toggle(p) ?? ""; Rebuild(); }, null));
            col.Add(buttons);
            row.Add(col);
            body.Add(row);
        }

        /// <summary>The Chat tab with "/w name " typed (a pilot card's Whisper).</summary>
        public static void WhisperAny(string name)
        {
            if (current == null) return;
            if (!current.isOpen) current.Open();
            current.Whisper(name);
        }

        void Whisper(string name)
        {
            OpenTab(Tab.Chat);
            if (chatField != null)
            {
                chatField.value = $"/w {name} ";
                FocusLater(chatField);
            }
        }

        /// <summary>The autopilot's course to 'station' (the star map's programmed station); in flight it flies there.</summary>
        void SetCourse(int station)
        {
            if (station == Session.StationIndex && NetPlayer.Local != null && NetPlayer.Local.InSpace) { status.text = Localization.Extra("worldHere", "You are there."); return; }
            Session.ProgrammedStation = station;
            Session.InstantJump = false;
            var level = UnityEngine.Object.FindAnyObjectByType<World.SpaceLevel>();
            level?.Navigation?.ContinueToProgrammedStation();
            status.text = string.Format(Localization.Extra("worldCourseSet", "Course set for {0}: launch and the autopilot takes you there."), NetNews.Place(station));
        }

        // ---- small builders

        /// <summary>A bar 0..1 across the tab.</summary>
        static VisualElement Bar(float share)
        {
            var bg = new VisualElement { pickingMode = PickingMode.Ignore };
            bg.style.height = 8; bg.style.marginTop = 3; bg.style.marginBottom = 6;
            bg.style.backgroundColor = new Color(1f, 1f, 1f, 0.1f);
            bg.style.borderTopLeftRadius = bg.style.borderTopRightRadius = bg.style.borderBottomLeftRadius = bg.style.borderBottomRightRadius = 4;
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.style.height = Length.Percent(100);
            fill.style.width = Length.Percent(Mathf.Clamp01(share) * 100f);
            fill.style.backgroundColor = Accent;
            fill.style.borderTopLeftRadius = fill.style.borderTopRightRadius = fill.style.borderBottomLeftRadius = fill.style.borderBottomRightRadius = 4;
            bg.Add(fill);
            return bg;
        }

        /// <summary>A pilot's face at 'size' x the portrait's 160 x 200.</summary>
        internal static VisualElement SmallFace(int[] face, float size)
        {
            var holder = new VisualElement { pickingMode = PickingMode.Ignore };
            holder.style.width = 160 * size; holder.style.height = 200 * size;
            holder.style.flexShrink = 0;
            holder.style.overflow = Overflow.Hidden;
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList("portrait");
            box.style.position = Position.Absolute;
            box.style.left = 0; box.style.top = 0;
            box.style.scale = new Scale(new Vector3(size, size, 1f));
            box.style.transformOrigin = new TransformOrigin(0, 0);
            Portrait.Show(box, face, false);
            holder.Add(box);
            return holder;
        }
    }
}
