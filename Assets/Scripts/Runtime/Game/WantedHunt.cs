// WantedHunt.cs
// Remake option "Reworked Most Wanted" (Settings.WantedRework; a player's suggestion, Discord 2026-11-14 "New wanted
// individuals": too few criminals, and late weapons kill them in one hit). Plain C#; off = the original's boards.
//   threat tiers      every criminal 1 Minor .. 5 Extremely dangerous (PirateReports.TierName): the game's by their place on
//                     the board (requiredBounties 0..5, the storyline pair 1), the made-up ones rolled; +1 per escape
//   the fight         (TrafficPlan.AddWanted) hull x HullFactor, a shield of a third of it, no hit above HitCap of the hull,
//                     its gun stronger, ExtraEscorts more escorts (the race's dearer fighters from tier 4), a stash from
//                     tier 3 and munitions from tier 4 (the pirate bosses' rules, Star Citizen's risk tiers)
//   escapes           (World.Traffic.UpdateWanted) from tier 2, not the storyline pair: below a quarter of its hull it charges
//                     a jump drive for EscapeChargeSeconds and is gone unless killed (Starfield's fleeing targets): it moves
//                     on (WantedBoard.OnEscaped), its tier +1, its bounty +EscapeBounty a time, and it remembers you
//                     (Shadow of Mordor's nemeses)
//   personalities     Showman, Brute, Fanatic, Coward, Professional, Tinkerer (the game's by their board description, a
//                     made-up one by its crime, a mod's none): its greeting when you meet again (two, then a weary one
//                     from the second escape on) with Keith's word after it, its line as it runs and its last words; a
//                     Coward runs from 40 % of its hull, a Brute only at 15 %, a Fanatic never
//   new faces         once a board's own criminals are dealt with (in free play at once, where the game's never come), it
//                     keeps BoardSize made-up criminals of its race on it (Replenish at docking): a name and face from the bar
//                     agents' tables, a crime and a line of their own, a ship of the race, a gun and loot from a criminal of
//                     the game's of that tier; each kill on the board makes the next ones tougher. They are kept in the save
//                     (Session.HuntedCriminals) and join db.Wanted after the mods' (Append), keyed like a mod's.

using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GoF2Remake.Data
{
    /// <summary>A made-up criminal as the save keeps it (WantedHunt).</summary>
    [Serializable]
    public class HuntedCriminal
    {
        public string key, name;
        public int board, race, ship, weapon, secondary = -1, loot, lootAmount, reward, tier, numWingmen, crime, taunt;
        public bool male;
        public int[] portraitParts;
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WantedHunt
    {
        public const string KeyPrefix = "hunt:";
        public const int BoardSize = 2, MaxTier = 5;
        public const float EscapeChargeSeconds = 12f, EscapeHullShare = 0.25f, EscapeBounty = 0.25f;
        /// <summary>The fight's radio (World.Traffic.UpdateWantedChatter, FightRadio): a big hit takes this share of the hull
        /// in a frame.</summary>
        public const float BigHitShare = 0.08f;
        /// <summary>The game's criminals' tier by their place on the board (requiredBounties 0..5).</summary>
        static readonly int[] BoardTier = { 1, 2, 2, 3, 4, 5 };
        static readonly float[] HullFactor = { 1.5f, 2f, 3f, 4f, 6f };
        /// <summary>The most one hit takes of its hull (shield first), by tier.</summary>
        static readonly float[] HitCaps = { 0.25f, 0.2f, 0.15f, 0.12f, 0.1f };
        static readonly int[] ExtraEscortCount = { 0, 0, 1, 1, 2 };
        static readonly int[] HuntHull = { 6000, 7000, 8000, 9000, 10000 };
        static readonly int[] HuntReward = { 60000, 90000, 130000, 180000, 250000 };

        public static bool On => Settings.WantedRework;
        public static bool CombatRadioOn => Modding.ModContent.RemakeFeatureEnabled("disableWantedCombatRadio")
            && (On || Modding.ModContent.RemakeFeatureValue("enableWantedCombatRadio", 0) != 0);

        static int T(int tier) => Mathf.Clamp(tier, 1, MaxTier) - 1;

        public static int BaseTier(WantedData w) =>
            w == null ? 1 : w.Hunted ? Mathf.Clamp(w.huntTier, 1, MaxTier) : !w.IsMod && WantedBoard.IsStoryline(w.index) ? 1
            : BoardTier[Mathf.Clamp(w.requiredBounties, 0, BoardTier.Length - 1)];

        /// <summary>Its threat now: its own and +1 per escape.</summary>
        public static int Tier(WantedData w, WantedState st) => Mathf.Clamp(BaseTier(w) + (st?.escapes ?? 0), 1, MaxTier);
        public static int Tier(Database db, WantedData w) => w == null ? 1 : Tier(w, WantedBoard.State(db, w.index));

        public static float Hull(int tier) => HullFactor[T(tier)];
        public static float HitCap(int tier) => HitCaps[T(tier)];
        public static int ExtraEscorts(int tier) => ExtraEscortCount[T(tier)];
        public static float GunFactor(int tier) => 4f * (1f + 0.15f * T(tier));
        /// <summary>Who may run: from tier 2, never the storyline pair (they give up instead) nor a Fanatic (fights to the end).</summary>
        public static bool CanEscape(WantedData w, int tier) => tier >= 2 && w != null && (w.IsMod || !WantedBoard.IsStoryline(w.index))
                                                                && PersonalityOf(w) != Personality.Fanatic;
        /// <summary>The hull share below which it charges its jump drive: a Coward early, a Brute late.</summary>
        public static float EscapeShare(WantedData w) => PersonalityOf(w) switch
        {
            Personality.Coward => 0.4f,
            Personality.Brute => 0.15f,
            _ => EscapeHullShare,
        };

        // ---- personalities -----------------------------------------------------------------------------------------------
        // Each criminal of the game's has one by its board description (3174 + i), a made-up one by its crime; a mod's has
        // none (its own "taunt" and the generic lines). It sets what it says when you meet again, when it runs and when it
        // dies, and when it runs (EscapeShare, CanEscape).

        public enum Personality { None = -1, Showman, Brute, Fanatic, Coward, Professional, Tinkerer }
        public enum Line { Rematch0, Rematch1, Again, Escape, Last, Taunt0, Taunt1, Taunt2, BigHit0, BigHit1, Hurt, EscortLost, Gloat0, Gloat1 }

        static readonly Personality[] OriginalPersonality =
        {
            Personality.Professional,   //  0 Pal Tyyrt, the drug dealer (the storyline: surrenders)
            Personality.Tinkerer,       //  1 Kehnor, the chemist bomber (the storyline: surrenders)
            Personality.Showman,        //  2 Gendol Ethor, the stage actor
            Personality.Tinkerer,       //  3 Korr Bekkt, the arms dealer and blueprint thief
            Personality.Showman,        //  4 Hongar Meton "Bloodscar", master of disguise
            Personality.Showman,        //  5 Trent Jameson, the waltzing smuggler
            Personality.Brute,          //  6 Qyrr Myfft, the marauding gang leader
            Personality.Coward,         //  7 Mrrkt Nimkk, retired from crime
            Personality.Showman,        //  8 Alvar Julen, the graffiti rioter
            Personality.Tinkerer,       //  9 Vortt Baskk, the armour engineer
            Personality.Coward,         // 10 Oluchi Erland, the wrong turn
            Personality.Professional,   // 11 Orp Tsam, the assassin
            Personality.Brute,          // 12 Urr Sakant, no survivors
            Personality.Fanatic,        // 13 Borsul Tarand, the clone-farm destroyer
            Personality.Professional,   // 14 Vilhelm Lindon, the crime lord
            Personality.Professional,   // 15 Tamir Prakupy, the double agent
            Personality.Showman,        // 16 Merson Surr, the bon-vivant racer
            Personality.Fanatic,        // 17 Ganfor Kant, the Liberators' leader
            Personality.Fanatic,        // 18 Malon Sentendar, the Eanya Revolt
            Personality.Brute,          // 19 Toma Prakupy, never leaves survivors
            Personality.Brute,          // 20 Nombur Talénah, the escaped killer
            Personality.Brute,          // 21 Bartolomeu Drew, the organ smuggler
            Personality.Coward,         // 22 Doni Trillyx, the con man
            Personality.Tinkerer,       // 23 Mashon Redal, the laser inventor
            Personality.Fanatic,        // 24 Heinrich Wickel, the Storm Warriors
        };

        /// <summary>A made-up criminal's, by its crime (Crimes).</summary>
        static readonly Personality[] CrimePersonality =
        {
            Personality.Brute, Personality.Coward, Personality.Professional, Personality.Brute,
            Personality.Showman, Personality.Fanatic, Personality.Professional, Personality.Tinkerer,
        };

        public static Personality PersonalityOf(WantedData w) =>
            w == null ? Personality.None
            : w.Hunted ? CrimePersonality[Mathf.Clamp(w.huntCrime, 0, CrimePersonality.Length - 1)]
            : w.IsMod ? w.personality
            : w.index >= 0 && w.index < OriginalPersonality.Length ? OriginalPersonality[w.index] : Personality.None;

        /// <summary>The English lines by personality and Line (null: none; the Fanatic never runs). Extra key
        /// "wanted" + personality + the Line's name. The fight's (from Taunt0, World.Traffic.UpdateWantedChatter): taunts now
        /// and then, a big hit taken, half its hull gone, an escort lost, the player's hull below half.</summary>
        static readonly string[][] Lines =
        {
            new[] { "Ah, my favourite audience returns! Shall we play the second act?", "Back for an encore? How flattering.",
                    "Again? Darling, even my fans know when the show is over.", "Exit, stage left! Hold your applause!",
                    "What a finale... at least it was a good show...",
                    "Watch closely, this next move is my signature!", "Is that all? The critics were harsher than you.", "Smile, pilot! You're on the galaxy's biggest stage!",
                    "Ow! Mind the paint job!", "That one will leave a scar on my good side!", "The show must go on... even with a few holes in the set.",
                    "My supporting cast! Do you know how hard it is to find good extras?", "And the crowd goes wild!", "Bravo! Your hull is putting on quite a show of sparks!" },
            new[] { "You again? This time I'm keeping your ship for scrap.", "I remember your hull. I remember where it cracked.",
                    "How many times do I have to tear you apart?", "This isn't over! I'll be back for your hide!",
                    "Should have... rammed you...",
                    "I'll crack your ship open like a shell!", "Come closer. I want to hear you scream on the radio.", "Is that a ship or a coffin you're flying?",
                    "Rrraah! That only makes me angrier!", "You'll pay for that one, hunter!", "Bleeding just makes me hungrier.",
                    "Weaklings! I'll do it myself!", "Hear that? That's your hull breaking!", "Ha! You're coming apart!" },
            new[] { "The cause has sent me back to you. It will not fail twice.", "You delayed us once. You will not stop us.",
                    "Every time you come, the cause grows stronger.", null, "Others will rise... in my place...",
                    "You fight for credits. I fight for something greater.", "Every shot you fire makes me a martyr.", "The galaxy will remember our struggle, not your name.",
                    "Pain is nothing! The cause is everything!", "You cannot wound an idea!", "If I fall, I fall for the cause!",
                    "Their sacrifice will be remembered!", "See? The cause protects its own!", "Kneel, hunter! Your end is near!" },
            new[] { "Oh no. Not you. Not again.", "Please, I've changed my route twice already! Leave me alone!",
                    "Why do you keep finding me? What do you want from me?", "Nope, nope, nope! I'm out of here!",
                    "I should have stayed retired...",
                    "Can't we talk about this? I have credits! Some credits!", "I'm warning you, I'm... I'm very dangerous!", "Why me? There are much worse people out there!",
                    "Aaah! That hurt! That really hurt!", "Stop shooting! My insurance doesn't cover this!", "I'm leaking! Why is everything beeping?",
                    "Hey! You were supposed to protect me!", "Ha! I hit you! I actually hit you!", "See? Leave me alone and nobody else gets hurt!" },
            new[] { "We have unfinished business. I don't like unfinished business.", "I studied our last fight. You won't surprise me twice.",
                    "You're persistent. That makes you expensive to keep alive.", "Withdrawing. This contract isn't worth my life.",
                    "Sloppy... I got sloppy...",
                    "Nothing personal. You're just in the way.", "I've been paid to finish better pilots than you.", "Your flight pattern is predictable. Change it, or die.",
                    "Hm. Good shot. It won't happen again.", "Hull damage noted. Adjusting.", "Half my hull. Still within acceptable losses.",
                    "One wingman down. Irrelevant.", "Your shields are gone. This is where it ends.", "Clean hit. Shall we finish this?" },
            new[] { "Excellent, my test target is back! I've made some improvements since.", "I've upgraded my weapons just for you. Hold still.",
                    "You again? Wonderful, more data!", "Retreat protocol engaged! Back to the workshop!",
                    "Fascinating... a critical... design flaw...",
                    "Hold still, I'm calibrating!", "Let's see how your hull handles version two!", "Every hit you take is a data point. Thank you for your contribution!",
                    "Interesting! The armour plating needs work.", "Note to self: more shielding on the port side!", "Structural integrity at fifty percent. Fascinating!",
                    "Hmm, the escort design needs a revision.", "It works! It actually works!", "Look at those numbers! Magnificent!" },
        };

        public static string Key(Personality p, Line line) => "wanted" + p + line;
        public static string English(Personality p, Line line) => p == Personality.None ? null : Lines[(int)p][(int)line];

        /// <summary>What it says: its personality's line, else the generic one (a rematch, an escape) or nothing.</summary>
        public static string Say(WantedData w, Line line)
        {
            var p = PersonalityOf(w);
            string english = English(p, line);
            if (english != null) return Localization.Extra(Key(p, line), english);
            return line == Line.Escape ? EscapeLine : line <= Line.Again ? RematchLine : null;   // (a mod's: no fight lines)
        }

        /// <summary>Its greeting when it got away from you before: one of two the first time, a weary one after that.</summary>
        public static string Rematch(WantedData w, int escapes) => Say(w, escapes >= 2 ? Line.Again : Random.Range(0, 2) == 0 ? Line.Rematch0 : Line.Rematch1);

        /// <summary>The fight's radio pacing (the user's request: no spam, like a person on the radio), one per fight. Not
        /// before FirstDelay after the fight starts, only after the radio has been quiet for RadioPause, then GapMin..GapMax
        /// before the next; at most MaxLines a fight, no line twice. By priority: a big hit it took (heard about within
        /// BigHitMemory, answered half the time, at most MaxBigHits), half its hull gone (once), an escort lost (within
        /// EscortMemory), the player's hull below half (once), else a taunt (the first after 20-35 s, then 45-75 s apart, at
        /// most MaxTaunts). Plain C#: World.Traffic reports the events and the time.</summary>
        public sealed class FightRadio
        {
            public const float FirstDelay = 12f, RadioPause = 3f, GapMin = 15f, GapMax = 25f, BigHitMemory = 3f, EscortMemory = 6f,
                               BigHitChance = 0.5f, FirstTauntMin = 20f, FirstTauntMax = 35f, TauntMin = 45f, TauntMax = 75f;
            public const int MaxLines = 6, MaxBigHits = 2, MaxTaunts = 3;
            float talkAt = -1f, tauntAt, quietSince, bigHitAt = -99f, escortLostAt = -99f;
            int lines, bigHits, taunts, said;
            bool hurt, gloat;

            public void BigHit(float now) => bigHitAt = now;
            public void EscortLost(float now) => escortLostAt = now;

            /// <summary>The line to say now, or null. 'radioBusy': a line is showing or waiting.</summary>
            public Line? Next(float now, bool radioBusy, bool halfHull, bool playerHurt)
            {
                if (talkAt < 0f) { talkAt = now + FirstDelay; tauntAt = now + Random.Range(FirstTauntMin, FirstTauntMax); quietSince = now; }
                if (radioBusy) { quietSince = now; return null; }
                if (lines >= MaxLines || now < talkAt || now - quietSince < RadioPause) return null;
                Line? pick = null;
                if (now - bigHitAt < BigHitMemory && bigHits < MaxBigHits)
                {
                    bigHitAt = -99f;
                    if (Random.value < BigHitChance && (pick = Fresh(Line.BigHit0, 2)) != null) bigHits++;
                }
                if (pick == null && halfHull && !hurt) { hurt = true; pick = Fresh(Line.Hurt, 1); }
                if (pick == null && now - escortLostAt < EscortMemory) { escortLostAt = -99f; pick = Fresh(Line.EscortLost, 1); }
                if (pick == null && playerHurt && !gloat) { gloat = true; pick = Fresh(Line.Gloat0, 2); }
                if (pick == null && now >= tauntAt && taunts < MaxTaunts)
                {
                    tauntAt = now + Random.Range(TauntMin, TauntMax);
                    if ((pick = Fresh(Line.Taunt0, 3)) != null) taunts++;
                }
                if (pick == null) return null;
                said |= 1 << (int)pick.Value;
                lines++;
                talkAt = now + Random.Range(GapMin, GapMax);
                return pick;
            }

            /// <summary>One of 'count' lines from 'first' not said yet this fight, at random (null: all said).</summary>
            Line? Fresh(Line first, int count)
            {
                int left = 0;
                for (int i = 0; i < count; i++) if ((said & (1 << (int)(first + i))) == 0) left++;
                if (left == 0) return null;
                int k = Random.Range(0, left);
                for (int i = 0; i < count; i++)
                    if ((said & (1 << (int)(first + i))) == 0 && k-- == 0) return first + i;
                return null;
            }
        }

        /// <summary>Keith's word after the greeting, Extra "wantedKeithRematch" + i.</summary>
        public static readonly string[] KeithRematchLines =
        {
            "That's the one who got away from me last time. Not again.",
            "Same ship, same face. This time I finish it.",
            "They ran from me before. I'd better watch that jump drive.",
        };
        public static string KeithRematch()
        {
            int i = Random.Range(0, KeithRematchLines.Length);
            return Localization.Extra("wantedKeithRematch" + i, KeithRematchLines[i]);
        }

        /// <summary>The bounty paid and shown: its own, with the option +EscapeBounty per escape.</summary>
        public static int Bounty(WantedData w, WantedState st)
        {
            if (w == null) return 0;
            if (!On || st == null || st.escapes <= 0) return w.reward;
            return Mathf.RoundToInt(w.reward * (1f + EscapeBounty * st.escapes) / 1000f) * 1000;
        }

        // ---- new faces ---------------------------------------------------------------------------------------------------

        /// <summary>A board makes up criminals of its own: in free play always, else once it is open (the Terran board from
        /// 128, the others from WantedBoard.AllBoards) and its own criminals are dead (the storyline pair, who give up, aside),
        /// so a cleared board never stands empty: each kill is replaced at the next docking (Replenish).</summary>
        public static bool Open(Database db, int board)
        {
            if (!On || board < 0 || board > 3) return false;
            if (Session.FreePlay) return true;
            if (Session.CampaignMission < (board == 0 ? WantedBoard.StorylineFirst : WantedBoard.AllBoards)) return false;
            foreach (var w in db.Wanted)
                if (!w.IsMod && w.board == board && !WantedBoard.IsStoryline(w.index) && WantedBoard.State(db, w.index)?.terminated != true) return false;
            return true;
        }

        /// <summary>At docking (WantedBoard.ActivateNew): the station's board back up to BoardSize living made-up criminals;
        /// the new ones join 'db' and the save. Returns how many came.</summary>
        public static int Replenish(Database db, int board)
        {
            if (!Open(db, board)) return 0;
            int alive = 0;
            foreach (var w in db.Wanted) if (w.Hunted && w.board == board && WantedBoard.State(db, w.index)?.terminated != true) alive++;
            int made = 0;
            int boardSize = Modding.ModContent.RemakeFeatureValue("wantedGeneratedBoardSize", BoardSize);
            for (; alive < boardSize; alive++, made++)
            {
                var h = Make(db, board);
                if (h == null) break;
                Session.HuntedCriminals.Add(h);
                db.Wanted.Add(Data(h, db.Wanted.Count));
            }
            if (made > 0) Prune(db, board);
            return made;
        }

        /// <summary>The save keeps the newest few dead ones of a board (the board shows them dim); their states stay, so a
        /// table loaded before still finds them dead.</summary>
        static void Prune(Database db, int board)
        {
            const int keepDead = 3;
            int dead = 0;
            for (int i = Session.HuntedCriminals.Count - 1; i >= 0; i--)
            {
                var h = Session.HuntedCriminals[i];
                if (h.board != board || !(Session.ModWanted.TryGetValue(h.key, out var st) && st.terminated)) continue;
                if (++dead > keepDead)
                {
                    st.prunedHunt = true;
                    Session.HuntedCriminals.RemoveAt(i);
                }
            }
        }

        /// <summary>A new criminal for 'board' (its race): tougher the more were killed on it.</summary>
        public static HuntedCriminal Make(Database db, int board)
        {
            int race = Mathf.Clamp(board, 0, 3);
            int tier = Mathf.Clamp(2 + Session.HuntKills[race] / 2 + Random.Range(-1, 2), 1, MaxTier);
            // its gun, loot and escort from one of the game's own criminals of that tier (the nearest tier there is)
            WantedData model = null;
            for (int d = 0; d <= MaxTier && model == null; d++)
            {
                var pool = db.Wanted.FindAll(w => !w.IsMod && !WantedBoard.IsStoryline(w.index) && Math.Abs(BaseTier(w) - tier) == d);
                if (pool.Count > 0) model = pool[Random.Range(0, pool.Count)];
            }
            if (model == null) return null;
            bool male = race != 0 || Random.Range(0, 100) < 80;
            int ship = tier >= 3 ? Flight.FighterPool.Strong(db, race) : Flight.FighterPool.Random(race);
            return new HuntedCriminal
            {
                key = KeyPrefix + (++Session.HuntNext), name = AgentGenerator.RandomName(race, male), male = male,
                board = race, race = race, ship = ship, weapon = model.weapon, secondary = tier >= 3 ? 31 : -1,   // 31: the wanted ships' rocket gun
                loot = model.loot, lootAmount = model.lootAmount, reward = HuntReward[T(tier)], tier = tier,
                numWingmen = Mathf.Min(model.numWingmen, 3), crime = Random.Range(0, Crimes.Length), taunt = Random.Range(0, Taunts.Length),
                portraitParts = AgentGenerator.CreatePortrait(male, race),
            };
        }

        /// <summary>A made-up criminal as a db.Wanted entry at 'index' (its texts in the current language).</summary>
        public static WantedData Data(HuntedCriminal h, int index) => new WantedData
        {
            index = index, key = h.key, name = h.name, board = h.board, race = h.race, male = h.male, ship = h.ship,
            weapon = h.weapon, secondary = h.secondary, hitpoints = HuntHull[T(h.tier)], loot = h.loot, lootAmount = h.lootAmount,
            reward = h.reward, numWingmen = h.numWingmen, portraitParts = h.portraitParts, huntTier = h.tier, huntCrime = h.crime,
            routeMin = 2, routeMax = 5,
            description = string.Format(Localization.Extra("huntCrime" + Mathf.Clamp(h.crime, 0, Crimes.Length - 1), Crimes[Mathf.Clamp(h.crime, 0, Crimes.Length - 1)]), h.name),
            taunt = Localization.Extra("huntTaunt" + Mathf.Clamp(h.taunt, 0, Taunts.Length - 1), Taunts[Mathf.Clamp(h.taunt, 0, Taunts.Length - 1)]),
        };

        /// <summary>Database.Load (after the mods' criminals, Modding.ModContent): the save's made-up criminals.</summary>
        public static void Append(Database db)
        {
            foreach (var h in Session.HuntedCriminals)
                if (h != null && !string.IsNullOrEmpty(h.key) && !db.Wanted.Exists(w => w.key == h.key)) db.Wanted.Add(Data(h, db.Wanted.Count));
        }

        // ---- texts -------------------------------------------------------------------------------------------------------

        /// <summary>The board's description ({0} its name), Extra "huntCrime" + i.</summary>
        public static readonly string[] Crimes =
        {
            "Wanted for raiding freighters on the trade routes. {0} leaves no witnesses.",
            "{0} smuggles void-tainted goods past the checkpoints and fires on any patrol that asks questions.",
            "A deserter who sold their squadron's ships to the pirates. {0} is armed and dangerous.",
            "{0} hijacked a mining convoy and sold the crews' ships for parts.",
            "{0} runs a protection racket on the jumpgate stations. Traders who don't pay disappear.",
            "Wanted for the attack on a medical transport. The authorities want {0} badly.",
            "{0} escaped from a prison transport and has been hunting bounty hunters ever since.",
            "{0} steals prototype weapons from the shipyards and tests them on whoever comes looking.",
        };

        /// <summary>What it says after Keith's uncover line, Extra "huntTaunt" + i.</summary>
        public static readonly string[] Taunts =
        {
            "Another bounty hunter? I've lost count of how many of you I've sent home in pieces.",
            "You should have stayed docked, pilot.",
            "My bounty goes up today. Your career ends.",
            "Come on, then. Let's see what they pay you for.",
            "You'll make a fine trophy for my hangar.",
            "Nobody takes me in. Nobody.",
            "I know your ship. Now you'll know mine.",
            "Turn back now and I'll forget I ever saw you.",
        };

        public static string RematchLine => Localization.Extra("wantedRematch", "You again? You should have learned the first time.");
        public static string EscapeLine => Localization.Extra("wantedEscapeTaunt", "Not today, hunter. We'll meet again!");
        public static string EscapeWarning => Localization.Extra("wantedEscapeCharge", "Their jump drive is charging. I've got seconds to finish this!");   // Keith to himself (he is the player)
        public static string Escaped(string name) => string.Format(Localization.Extra("wantedEscaped", "{0} got away. The bounty has gone up."), name);
    }
}
