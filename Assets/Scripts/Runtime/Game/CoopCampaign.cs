// CoopCampaign.cs
// Remake multiplayer: the co-op campaign (docs/notes/multiplayer-coop.md), the story as a crew shares it (4 by default). The rules as
// plain C#; the networking (NetCoop) fills GameHooks' co-op members and carries the messages.
//   The leader (the host) owns the story: its Session's step, mission and the step's shared counters are the crew's
//     (State, published whenever they change). Every game still keeps and advances its own story (Story.Advance) so the
//     step's side effects (loaner ships, blueprints, revealed systems, rewards, cargo) happen to every player.
//   A guest behind the leader catches up silently (Advance without conversations), stopping at each step won here or by
//     the crew whose success conversation it hasn't shown (CatchUpWaitSeconds at most each; never under one that is open);
//     one ahead (it closed that conversation first) waits for the leader and finds no step complete meanwhile. A guest's own changes to the step's shared counters (the mission value: bars searched,
//     units evacuated, freighters scanned; the story counter; step 59's convoy targets) go to the leader as a Progress
//     and come back merged.
//   Any crew member's game may find a step complete (ReportWon: docked at the target, the cargo aboard...): the leader
//     tells the whole crew (OnStepWon), and each game opens that step's success conversation where it is (RemoteWon).
//   A guest's own advance that wasn't a won step (a level script, the Khador misjump at 78, step 148's broker at Kalun
//     Amir) goes to the leader, who follows (FollowGuestAdvance).
//   Step 13's three freelance missions count the crew's (CrewMissions, each mission once).
//   A failed mission (the leader's level failed, or the leader died in it): the leader's step goes back to its checkpoint
//     (Story.RepairCheckpoint) and every guest's to the leader's (failSerial).
//   A new guest starts with the leader's own ship and loadout (the kit) and catches up from step 0.
//   The host's three settings (the Host card, /coop), in the State for every game: how much stronger the enemies get per
//     player past the first (Strength: their hull in story levels, every hostile NPC's guns at half that), how many more
//     hostile ships a story level spawns per player past the first (Spawns: extra copies of its hostile fighters,
//     CampaignLevel.SpawnExtras), and whether a story step's credits are shared out across the crew or paid to each in
//     full (SplitRewards). Strength and Spawns were one setting until 2026-11-06 (the user's request: two).

using System;
using System.Collections.Generic;
using UnityEngine;

namespace GoF2Remake.Data
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class CoopCampaign
    {
        /// <summary>A crew's default size (the Co-op campaign screen's Max players) and the largest (a session's, NetGame).</summary>
        public const int DefaultCrew = 4, MaxCrew = 100;

        /// <summary>The leader's session's player limit (in its State): the lobby's "crew N / limit".</summary>
        public static int CrewLimit { get; private set; } = DefaultCrew;

        /// <summary>The leader (NetCoop.PrepareHost): the session's player limit.</summary>
        public static void SetCrewLimit(int limit) => CrewLimit = Mathf.Clamp(limit, 2, MaxCrew);
        /// <summary>A guest's own success conversation of the step the leader has just left: how long the catch-up waits for it.</summary>
        public const float CatchUpWaitSeconds = 120f;
        /// <summary>A guest ahead of the leader this long (an advance the leader didn't follow) is set back to the leader's step.</summary>
        public const float AheadSeconds = 120f;
        /// <summary>The Strength choices (% per player past the first) and the default.</summary>
        public static readonly int[] StrengthChoices = { 0, 25, 50, 100, 150, 200 };
        public const int DefaultStrength = 50;
        /// <summary>The Spawns choices (% more hostile ships per player past the first) and the default (Off: the story
        /// levels' own ships, as before the setting).</summary>
        public static readonly int[] SpawnChoices = { 0, 25, 50, 100, 150, 200 };
        public const int DefaultSpawns = 0;

        /// <summary>The session's enemy strength: % more per player past the first (the leader's setting, in its State).</summary>
        public static int Strength { get; private set; } = DefaultStrength;
        /// <summary>The session's enemy spawning: % more hostile ships in a story level per player past the first.</summary>
        public static int Spawns { get; private set; } = DefaultSpawns;
        /// <summary>The session's story rewards are shared out across the crew (else each player gets them in full).</summary>
        public static bool SplitRewards { get; private set; } = true;
        /// <summary>The session gives every crew member the Kaamo Club from the start (the Host card's "Kaamo Club", the
        /// expansion as single player's new-game option; a Discord request 2026-11-30). Off: each breaks the siege and buys it.</summary>
        public static bool KaamoOwned { get; set; }

        /// <summary>KaamoOwned on: this game owns the club (MainMenu.BeginGame's state 3, the storage as it is).</summary>
        public static void GrantKaamo()
        {
            if (KaamoOwned && Session.KaamoState < 3) Session.KaamoState = 3;
        }

        /// <summary>The leader (the Host card at the start, /coop later): the session's settings.</summary>
        public static void SetSettings(int strength, int spawns, bool splitRewards)
        {
            Strength = Mathf.Clamp(strength, 0, 200);
            Spawns = Mathf.Clamp(spawns, 0, 200);
            SplitRewards = splitRewards;
        }

        /// <summary>The crew's squad: every player of a co-op session is in it (NetCoop).</summary>
        public const int CrewSquad = 1;

        /// <summary>The leader's shared story.</summary>
        [Serializable]
        public class State
        {
            public int index = -1;
            public StoryMission mission = new StoryMission();
            public int counter;
            public List<int> targets = new List<int>();
            public int invasionSystem = -1, invasionStation = -1;
            public int crewMissions;
            public int failSerial;
            public int campaign;
            /// <summary>The leader's settings: enemy strength and spawning (% per extra player), story rewards shared. A
            /// State from before the spawning setting reads DefaultSpawns.</summary>
            public int strength = DefaultStrength;
            public int spawns = DefaultSpawns;
            public bool splitRewards = true;
            public int crewLimit = DefaultCrew;
            /// <summary>KaamoOwned (false in a State from before it).</summary>
            public bool kaamo;
            /// <summary>Where the leader last docked: a new guest's start.</summary>
            public int station = -1;
            /// <summary>The leader's own ship and loadout: a new guest's start.</summary>
            public int kitShip = -1;
            public List<ItemStack> kit = new List<ItemStack>();
        }

        /// <summary>A guest's changes to the step's shared counters since the last State it applied.</summary>
        [Serializable]
        public class Progress
        {
            public int index = -1;
            public int valueAdd, valueOr, counterAdd;
            public List<int> targetsDone = new List<int>();
            public bool IsEmpty => valueAdd == 0 && valueOr == 0 && counterAdd == 0 && targetsDone.Count == 0;
        }

        static State leaderState;      // a guest: the last State from the leader
        static State baseline;         // a guest: the shared fields after the last State applied or Progress sent
        static string lastPublished;   // the leader: the last State sent
        // The steps the crew won that this game hasn't shown the success conversation of yet: the current one, and the
        // later ones the leader won while this game was still on an earlier step (a guest one step behind dropped the
        // leader's word: step 6's weapons conversation never opened for a guest, a player's report 2026-11-04).
        static readonly HashSet<int> crewWon = new HashSet<int>();
        static int successOpen = -1;   // this game's success conversation of that step is on screen (or about to open)
        static int waitingIndex = -1;
        static float waitingSince = -1f, aheadSince = -1f;
        static bool catchingUp;
        static int appliedFailSerial = -1;
        /// <summary>A guest: the step it last left through its own success conversation (-1 = none): ahead of a leader still
        /// on it, it waits for the leader rather than being set back (GuestTick).</summary>
        static int wonLeftFrom = -1, wonLeftTo = -1, successFailSerial = -1;
        // The leader's own bookkeeping (in its State).
        static int crewMissions, crewMissionsIndex = -1, failSerial;
        static readonly HashSet<long> missionsCounted = new HashSet<long>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Reset();

        /// <summary>A session starts or ends: nothing of the last one.</summary>
        public static void Reset()
        {
            leaderState = baseline = null;
            lastPublished = null;
            crewWon.Clear();
            successOpen = waitingIndex = -1;
            waitingSince = aheadSince = -1f;
            catchingUp = false;
            appliedFailSerial = wonLeftFrom = wonLeftTo = successFailSerial = -1;
            crewMissions = 0;
            crewMissionsIndex = -1;
            failSerial = 0;
            missionsCounted.Clear();
            Strength = DefaultStrength;
            Spawns = DefaultSpawns;
            SplitRewards = true;
            KaamoOwned = false;
            CrewLimit = DefaultCrew;
        }

        /// <summary>A co-op campaign session runs.</summary>
        public static bool Active => GameHooks.CoopActive != null && GameHooks.CoopActive();
        /// <summary>This game leads it (the host).</summary>
        public static bool Leader => Active && GameHooks.CoopLeader != null && GameHooks.CoopLeader();
        public static bool Guest => Active && !Leader;
        /// <summary>The players in the session (1 outside one).</summary>
        public static int CrewSize => Active && GameHooks.CoopCrewSize != null ? Mathf.Clamp(GameHooks.CoopCrewSize(), 1, MaxCrew) : 1;
        /// <summary>A guest is advancing to the leader's step (no conversations, no reports).</summary>
        public static bool CatchingUp => catchingUp;
        /// <summary>Counts the catch-ups (the station's turntable and menu locks follow one, StationMenu).</summary>
        public static int CatchUpSerial { get; private set; }
        /// <summary>A guest: the leader's last State, null before it has arrived.</summary>
        public static State LeaderState => leaderState;

        // ---- crew rules -----------------------------------------------------------------------------------------

        /// <summary>A story level's hostile ships' hull for 'crew' players: +Strength % per player past the first.</summary>
        public static float HullFactor(int crew) => HullFactor(crew, Strength);
        public static float HullFactor(int crew, int strength) => 1f + strength / 100f * (Mathf.Clamp(crew, 1, MaxCrew) - 1);

        /// <summary>The hostile NPCs' gun damage for 'crew' players: half the hull's increase (the crew's ships share the fire).</summary>
        public static float DamageFactor(int crew) => DamageFactor(crew, Strength);
        public static float DamageFactor(int crew, int strength) => 1f + strength / 200f * (Mathf.Clamp(crew, 1, MaxCrew) - 1);

        /// <summary>This game's hostile NPCs' guns in a co-op session (NpcTables): 1 outside one.</summary>
        public static float NpcDamageFactor => Active ? DamageFactor(CrewSize) : 1f;

        /// <summary>A story level's hostile ships for 'crew' players: x (1 + Spawns % per player past the first).</summary>
        public static float SpawnFactor(int crew, int spawns) => 1f + spawns / 100f * (Mathf.Clamp(crew, 1, MaxCrew) - 1);

        /// <summary>How many extra copies of the hostile ship a story level spawns now: the whole part of what the level's
        /// spawns owe so far ('carry' keeps the fraction, so +50 % with two players adds one ship for every second one).</summary>
        public static int ExtraShips(ref float carry, int crew, int spawns)
        {
            carry += SpawnFactor(crew, spawns) - 1f;
            int n = Mathf.FloorToInt(carry + 1e-4f);
            carry -= n;
            return Mathf.Max(0, n);
        }

        /// <summary>A story reward as this player gets it: shared out across the crew (rounded up), or in full.</summary>
        public static int Share(int reward) => Share(reward, Active ? CrewSize : 1, SplitRewards);
        public static int Share(int reward, int crew, bool split) =>
            !split || reward <= 0 ? reward : (reward + Mathf.Clamp(crew, 1, MaxCrew) - 1) / Mathf.Clamp(crew, 1, MaxCrew);

        /// <summary>Steps whose mission value is a set of bits (bars searched at 116, freighters scanned at 125, brokers at
        /// 148): merged with OR; every other step's value is a count (merged by adding).</summary>
        public static bool BitSteps(int index) => index == 116 || index == 125 || index == 148;

        /// <summary>Step 13's count: the freelance missions the crew finished since the step began.</summary>
        public static int CrewMissions
        {
            get
            {
                if (Leader) return crewMissionsIndex == Story.Index ? crewMissions : 0;
                return leaderState != null && leaderState.index == Story.Index ? leaderState.crewMissions : 0;
            }
        }

        // ---- a won step ---------------------------------------------------------------------------------------------

        /// <summary>This game found the step complete (StationMenu / StorySpace): the leader tells the crew.</summary>
        public static void ReportWon(int index)
        {
            if (!Active || catchingUp) return;
            GameHooks.CoopStepWon?.Invoke(index);
        }

        /// <summary>The leader: step 'index' is won (by any crew member). This game opens its success conversation where it is,
        /// now or, still on an earlier step, once it gets there.</summary>
        public static void OnStepWon(int index)
        {
            if (!Active || index < Story.Index) return;
            crewWon.Add(index);
        }

        /// <summary>Another crew member won the current step and this game hasn't shown its conversation yet.</summary>
        public static bool RemoteWon => Active && crewWon.Contains(Story.Index) && Story.Mission != null
                                        && !Story.Mission.won && !Story.Mission.IsEmpty;

        /// <summary>A guest on a later step than the leader's (it closed a success conversation first): it waits for the
        /// leader there and finds no step complete meanwhile (StationMenu / StorySpace). Docked at Kernstal ahead of the
        /// leader, a guest won step 12 before the leader had shown 11.</summary>
        public static bool AheadOfLeader => Guest && leaderState != null && Story.Index > leaderState.index;

        /// <summary>This game's success conversation of step 'index' opens (in flight from the success pause on): no catch-up
        /// moves the step on under it.</summary>
        public static void SuccessOpened(int index) { if (Active) { successOpen = index; successFailSerial = appliedFailSerial; } }

        /// <summary>That conversation closed: false when the step moved on under it all the same (the leader's level took the
        /// crew along, CatchUpTo), so its close advances nothing; true outside a session. Closing it advanced a second time,
        /// from the caught-up step, which the leader followed (FollowGuestAdvance): the host skipped step 11 and got step 12's
        /// conversation leaving Kernstal, a player's report 2026-11-04.</summary>
        public static bool SuccessClosed(int index) => CloseSuccess(index) == SuccessResult.Advance;

        public enum SuccessResult { Advance, Overtaken, Invalidated }
        public static bool SuccessInvalidated => Guest && successFailSerial >= 0 && successFailSerial != appliedFailSerial;

        public static SuccessResult CloseSuccess(int index)
        {
            successOpen = -1;
            if (!Active) return SuccessResult.Advance;
            if (SuccessInvalidated || Story.Index < index) return SuccessResult.Invalidated;
            return Story.Index == index ? SuccessResult.Advance : SuccessResult.Overtaken;
        }

        /// <summary>A scene starts (Story.ReopenUnshownSuccess): a conversation the last one cut off is gone.</summary>
        public static void SceneStarted() => successOpen = -1;

        /// <summary>A docked game can't open a conversation now (a window or the hangar open): the catch-up's wait for its
        /// success conversation starts again, so browsing the shop doesn't lose it.</summary>
        public static void ConversationDelayed()
        {
            if (waitingIndex >= 0) waitingSince = Time.unscaledTime;
        }

        // ---- advancing ----------------------------------------------------------------------------------------------

        /// <summary>Story.Advance: 'from' was left ('wasWon': through its success conversation). A guest's own advance that
        /// wasn't a won step goes to the leader.</summary>
        public static void OnAdvanced(int from, int to, bool wasWon)
        {
            if (!Active) return;
            crewWon.RemoveWhere(i => i < to);
            if (Guest && leaderState?.index == to && Story.Index == to) Overwrite(leaderState);
            if (Guest && wasWon && !catchingUp) { wonLeftFrom = from; wonLeftTo = to; }
            if (Leader || catchingUp || wasWon) return;
            GameHooks.CoopAdvanced?.Invoke(from);
        }

        /// <summary>A guest jumped steps without Advance (step 148's broker at Kalun Amir sets 151): the leader follows.</summary>
        public static void OnIndexSet(int from)
        {
            if (Guest && !catchingUp) GameHooks.CoopAdvanced?.Invoke(from);
        }

        /// <summary>The leader: a guest advanced from 'from' by itself; it follows when it is on that step and hasn't won it
        /// (a won step advances with its own conversation). 148 goes straight to 151 (the broker found).</summary>
        public static bool FollowGuestAdvance(int from, Database db)
        {
            if (!Leader || Story.Index != from || Story.Mission == null || Story.Mission.won) return false;
            if (from == 148)
            {
                Session.CampaignMission = 151;
                Session.StoryMission = StoryMission.From(StoryTable.Step(151));
                Session.StoryStepStart = Session.PlaySeconds;
                return true;
            }
            Story.Advance(db);
            return true;
        }

        // ---- the leader's State ----------------------------------------------------------------------------------

        public static State Capture()
        {
            var m = Session.StoryMission ?? new StoryMission();
            var s = new State
            {
                index = Session.CampaignMission,
                mission = Clone(m),
                counter = Session.StoryCounter,
                targets = new List<int>(Session.StoryTargets),
                invasionSystem = Session.VoidInvasionSystem,
                invasionStation = Session.VoidInvasionStation,
                crewMissions = crewMissionsIndex == Session.CampaignMission ? crewMissions : 0,
                failSerial = failSerial,
                campaign = (int)Session.Campaign,
                strength = Strength,
                spawns = Spawns,
                splitRewards = SplitRewards,
                crewLimit = CrewLimit,
                kaamo = KaamoOwned,
                station = Session.LastDockedStation >= 0 ? Session.LastDockedStation : Session.StationIndex,
            };
            // The kit: the leader's own ship (the parked one while a loaner is flown).
            var parked = Session.ParkedShip;
            s.kitShip = parked != null ? parked.ship : Session.ShipIndex;
            var gear = parked != null ? parked.equipment : Session.Equipment;
            foreach (var e in gear) if (e != null && !e.builtIn) s.kit.Add(e.Clone());
            return s;
        }

        public static string ToJson(State s) => JsonUtility.ToJson(s);

        public static State FromJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonUtility.FromJson<State>(json); }
            catch (Exception e) { Debug.LogWarning("CoopCampaign: the leader's story didn't read: " + e.Message); return null; }
        }

        /// <summary>The leader, every frame: the State out when it changed.</summary>
        public static void LeaderTick()
        {
            if (!Leader) return;
            if (crewMissionsIndex != Story.Index) { crewMissionsIndex = Story.Index; crewMissions = 0; missionsCounted.Clear(); }
            string json = ToJson(Capture());
            if (json == lastPublished) return;
            lastPublished = json;
            GameHooks.CoopPublish?.Invoke(json);
        }

        /// <summary>The leader: a guest's Progress on the current step, merged into its own.</summary>
        public static void Merge(string json)
        {
            if (!Leader || string.IsNullOrEmpty(json)) return;
            Progress p;
            try { p = JsonUtility.FromJson<Progress>(json); }
            catch (Exception) { return; }
            if (p == null) return;
            Merge(p);
        }

        public static void Merge(Progress p)
        {
            if (p == null || p.index != Story.Index || Story.Mission == null) return;
            if (BitSteps(p.index)) Story.Mission.value |= p.valueOr;
            else Story.Mission.value += p.valueAdd;
            Session.StoryCounter += p.counterAdd;
            if (p.targetsDone != null)
                foreach (int t in p.targetsDone)
                    for (int i = 0; i < Session.StoryTargets.Count; i++) if (Session.StoryTargets[i] == t) Session.StoryTargets[i] = -1;
        }

        /// <summary>A freelance mission of this player succeeded (Freelance.Succeed): it counts for the crew's step 13.</summary>
        public static void FreelanceDone(long missionId)
        {
            if (!Active) return;
            if (Leader) CountCrewMission(missionId);
            else GameHooks.CoopFreelanceDone?.Invoke(missionId);
        }

        /// <summary>The leader: a crew member's freelance success (a squad mission's members count it once).</summary>
        public static void CountCrewMission(long missionId)
        {
            if (!Leader) return;
            if (crewMissionsIndex != Story.Index) { crewMissionsIndex = Story.Index; crewMissions = 0; missionsCounted.Clear(); }
            if (missionId != 0 && !missionsCounted.Add(missionId)) return;
            crewMissions++;
        }

        /// <summary>The leader: its level failed (or it died in it). The step goes back to where it can be tried again (an
        /// in-space chain's first step), and every guest follows.</summary>
        public static void LeaderFailed()
        {
            if (!Leader) return;
            Story.RepairCheckpoint();
            if (Story.Mission != null) Story.Mission.won = false;
            crewWon.Clear();
            failSerial++;
        }

        // ---- a guest applying the leader's State -------------------------------------------------------------------

        /// <summary>A guest: the leader's State arrived.</summary>
        public static void ApplyLeader(string json, Database db)
        {
            var s = FromJson(json);
            if (s == null || s.index < 0) return;
            leaderState = s;
            if (!Guest) return;
            SetSettings(s.strength, s.spawns, s.splitRewards);   // the leader's settings
            SetCrewLimit(s.crewLimit);
            KaamoOwned = s.kaamo;
            GrantKaamo();
            if (appliedFailSerial < 0) { appliedFailSerial = s.failSerial; if (successOpen >= 0) successFailSerial = s.failSerial; }
            if (s.failSerial != appliedFailSerial)
            {
                appliedFailSerial = s.failSerial;
                wonLeftFrom = wonLeftTo = -1;
                if (Story.Index == s.index && Story.Mission != null) Story.Mission.won = false;
                crewWon.Clear();   // the chain's steps are won again
                if (Story.Index > s.index) ForceTo(s);   // the failed chain starts again
            }
            CatchUp(s, db);
            if (Story.Index == s.index) { SendProgress(); Overwrite(s); }   // its own changes since the last tick first
        }

        /// <summary>A guest: its changes to the step's shared fields since the baseline, to the leader.</summary>
        static void SendProgress()
        {
            if (baseline == null || baseline.index != Story.Index) return;
            var p = Diff(baseline);
            if (p.IsEmpty) return;
            baseline = Snapshot();
            GameHooks.CoopProgress?.Invoke(JsonUtility.ToJson(p));
        }

        /// <summary>A guest, every frame: the catch-up's wait, the time ahead, its own Progress out.</summary>
        public static void GuestTick(Database db)
        {
            if (!Guest || leaderState == null) return;
            CatchUp(leaderState, db);
            // A step this guest left through its own success conversation, the leader still in (or before) its own: the leader
            // follows through it, so the guest waits ahead. Set back after 120 s, it was paid the step and ran its moves again
            // (every 120 s while the leader sat in the hangar or its conversation).
            if (Story.Index > leaderState.index && leaderState.index == wonLeftFrom && Story.Index == wonLeftTo) aheadSince = -1f;
            else if (Story.Index > leaderState.index)
            {
                if (aheadSince < 0f) aheadSince = Time.unscaledTime;
                else if (Time.unscaledTime - aheadSince > AheadSeconds) { Debug.Log($"CoopCampaign: step {Story.Index} ahead of the leader's {leaderState.index} too long"); ForceTo(leaderState); }
            }
            else aheadSince = -1f;
            if (baseline == null || baseline.index != Story.Index)
            {
                if (Story.Index == leaderState.index) Overwrite(leaderState);
                else baseline = Snapshot();
                return;
            }
            SendProgress();
        }

        static void CatchUp(State s, Database db, bool now = false)
        {
            if (Story.Index >= s.index) { waitingIndex = -1; return; }
            if (!now)
            {
                // This game's success conversation of a step the leader has left is on screen: closing it advances.
                if (successOpen == Story.Index) return;
                // A step won here or by the crew whose conversation this game hasn't shown: it runs first (its moves, its
                // reward), CatchUpWaitSeconds at most (a game that can't open it).
                if (Story.Mission != null && Story.Mission.won || RemoteWon)
                {
                    if (waitingIndex != Story.Index) { waitingIndex = Story.Index; waitingSince = Time.unscaledTime; }
                    if (Time.unscaledTime - waitingSince < CatchUpWaitSeconds) return;
                }
            }
            waitingIndex = -1;
            int from = Story.Index;
            catchingUp = true;
            try
            {
                for (int guard = 0; Story.Index < s.index && guard < 200; guard++)
                {
                    int before = Story.Index;
                    Story.Advance(db);
                    if (Story.Index <= before) break;
                    if (!now && crewWon.Contains(Story.Index)) break;   // a step the crew won: its conversation first
                }
            }
            finally { catchingUp = false; }
            crewWon.RemoveWhere(i => i < Story.Index);
            CatchUpSerial++;
            Debug.Log($"CoopCampaign: caught up from step {from} to {Story.Index}");
        }

        /// <summary>A guest: the leader is on step 'index' now (its level moved the crew on before its State arrived): at once
        /// to that step, so the next orbit is built as the story's.</summary>
        public static void CatchUpTo(int index, Database db)
        {
            if (!Guest || Story.Index >= index) return;
            var s = leaderState != null && leaderState.index >= index ? leaderState : new State { index = index };
            CatchUp(s, db, true);   // no waiting for this game's own conversation
        }

        /// <summary>The leader's step as it is, without Advance (a failure's checkpoint, a guest ahead for too long).</summary>
        static void ForceTo(State s)
        {
            Story.SettleLoaner(s.index);   // set back before a loaner: the own ship again
            Session.CampaignMission = s.index;
            Session.StoryMission = Clone(s.mission);
            Session.StoryMission.won = false;
            Session.StoryStepStart = Session.PlaySeconds;
            crewWon.Clear();
            aheadSince = -1f;
            Overwrite(s);
        }

        /// <summary>The leader's shared fields of the step both are on (the local mission object kept: its won flag is this
        /// game's own conversation).</summary>
        static void Overwrite(State s)
        {
            var m = Session.StoryMission;
            if (m == null) Session.StoryMission = m = new StoryMission();
            var l = s.mission ?? new StoryMission();
            m.type = l.type; m.reward = l.reward; m.station = l.station; m.value = l.value;
            m.goodsItem = l.goodsItem; m.goodsAmount = l.goodsAmount; m.visible = l.visible;
            if (l.won && !m.won) crewWon.Add(s.index);
            Session.StoryCounter = s.counter;
            Session.StoryTargets.Clear();
            if (s.targets != null) Session.StoryTargets.AddRange(s.targets);
            Session.VoidInvasionSystem = s.invasionSystem;
            Session.VoidInvasionStation = s.invasionStation;
            baseline = Snapshot();
        }

        static State Snapshot() => new State
        {
            index = Session.CampaignMission,
            mission = Clone(Session.StoryMission ?? new StoryMission()),
            counter = Session.StoryCounter,
            targets = new List<int>(Session.StoryTargets),
        };

        /// <summary>A guest's changes to the step's shared fields since 'from'.</summary>
        public static Progress Diff(State from)
        {
            var p = new Progress { index = Session.CampaignMission };
            var m = Session.StoryMission;
            if (from == null || m == null || from.index != p.index) return p;
            int before = from.mission != null ? from.mission.value : 0;
            if (BitSteps(p.index)) p.valueOr = m.value & ~before;
            else p.valueAdd = m.value - before;
            p.counterAdd = Session.StoryCounter - from.counter;
            for (int i = 0; i < from.targets.Count && i < Session.StoryTargets.Count; i++)
                if (from.targets[i] >= 0 && Session.StoryTargets[i] < 0) p.targetsDone.Add(from.targets[i]);
            return p;
        }

        static StoryMission Clone(StoryMission m) => new StoryMission
        {
            type = m.type, reward = m.reward, station = m.station, value = m.value,
            goodsItem = m.goodsItem, goodsAmount = m.goodsAmount, visible = m.visible, won = m.won,
        };

        // ---- starting ---------------------------------------------------------------------------------------------

        /// <summary>The host's new co-op campaign (NetGame.PrepareSession made a fresh game): the campaign's start. The main
        /// game opens with the prologue in flight (step 0, the crew's Phantoms in the Dareius belt; NetCoop's lobby gathers
        /// them first), the add-ons docked.</summary>
        public static void NewCampaign(Database db, Campaign campaign)
        {
            Session.FreePlay = false;
            Session.CompletedWorld = false;
            Session.Campaign = campaign;
            // Status::resetGame's Phantom and no credits, not the multiplayer pilot's Betty and 10000 (NetGame.PrepareSession):
            // the prologue is flown in the Phantom, and step 1's docking (Story.OnDocked) swaps it for Betty with Gunant's
            // Drill only when the ship isn't Betty already (#229). The add-ons set their own ship and loadout.
            Session.ResetStartShip();
            Story.StartCampaign(db, campaign);
            Session.LaunchedFromStation = false;
            Session.ArrivedByTravel = false;
        }

        /// <summary>A single-player save the co-op host may continue: one of the three campaigns, not hardcore (a death in a
        /// session ends nothing) and not a mod's campaign (the crew's story is the original's steps).</summary>
        public static bool CanHost(SaveData s) =>
            s != null && s.campaign >= 0 && s.campaign <= (int)Campaign.Supernova && !s.hardcore && string.IsNullOrEmpty(s.modCampaign);

        /// <summary>The co-op campaign's economy (NetSession.Economy): a continued save keeps its own (SaveGame.SaveEconomy,
        /// Android before save version 10), a new game plays the one the host picked.</summary>
        public static Economy HostEconomy(SaveData save, Economy newGame) => save != null ? SaveGame.SaveEconomy(save) : newGame;

        /// <summary>A guest's game in a co-op session before its profile (an empty one keeps this): the story from the start,
        /// the leader's own ship and loadout, then caught up to the leader's step (every step's side effects).</summary>
        public static void PrepareGuest(State s, Database db)
        {
            Session.FreePlay = false;
            Session.CompletedWorld = false;
            Story.StartNewGame(0);
            // The campaign's start (the Phantom, no credits) rather than the multiplayer pilot's Betty and 10000 (#229); the
            // leader's kit replaces the ship and loadout below. A guest joining past the rescue keeps the free-play credits
            // (a catch-up pays no rewards).
            long credits = Session.Credits;
            Session.ResetStartShip();
            if (s != null && s.index > 1) Session.Credits = credits;
            if (s == null) return;
            Session.Campaign = (Campaign)Mathf.Clamp(s.campaign, 0, 2);
            if (s.station >= 0 && s.station < db.Stations.Count) Session.StationIndex = s.station;   // docked where the leader last docked
            Session.LaunchedFromStation = Session.ArrivedByTravel = false;   // (the prologue: in the belt like the leader)
            SetSettings(s.strength, s.spawns, s.splitRewards);
            SetCrewLimit(s.crewLimit);
            KaamoOwned = s.kaamo;
            GrantKaamo();
            leaderState = s;
            appliedFailSerial = s.failSerial;
            CatchUp(s, db);
            if (Story.Index == s.index) Overwrite(s);
            // The leader's kit after the catch-up: its steps' changes to the ship (10 swaps the drill for an IMT Extract, 78
            // takes the Khador Drive) are in the kit already and took a better drill from it. A loaner flown: the kit parked.
            if (s.kitShip >= 0 && db.Ship(s.kitShip) != null)
            {
                var kit = new List<ItemStack>();
                if (s.kit != null) foreach (var e in s.kit) if (e != null && db.Item(e.item) != null) kit.Add(e.Clone());
                var parked = Session.ParkedShip;
                if (parked != null && string.IsNullOrEmpty(parked.lentBy)) { parked.ship = s.kitShip; parked.equipment = kit; }
                else { Session.ShipIndex = s.kitShip; Session.Equipment = kit; }
            }
        }

        public static void ConvertHostSlot(SaveData save)
        {
            if (save?.campaignMission == 13 && save.storyMission?.type == StoryType.FreelanceCount)
                save.storyMission.value = Story.StepThirteenMissions;
        }

        /// <summary>A co-op profile (SaveGame.ApplyProfile): the campaign's world, not the finished one.</summary>
        public static void AfterProfile(Database db)
        {
            Session.FreePlay = false;
            Session.CompletedWorld = false;
            GrantKaamo();   // a profile (the host's save, a returning guest's) without the club gets it too
            if (Guest && leaderState != null)
            {
                Session.Campaign = (Campaign)Mathf.Clamp(leaderState.campaign, 0, 2);   // the crew's (a profile from another one)
                appliedFailSerial = leaderState.failSerial;
                if (Story.Index > leaderState.index) ForceTo(leaderState);
                CatchUp(leaderState, db);
                if (Story.Index == leaderState.index) Overwrite(leaderState);
            }
        }
    }
}
