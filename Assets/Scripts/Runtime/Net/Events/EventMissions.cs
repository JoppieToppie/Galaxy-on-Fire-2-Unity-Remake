// EventMissions.cs
// Remake events: the event graphs as bar missions. An event graph whose Start node has a Mission title (EventRunner'
// "mission" lines: title, offer, client, reward, players, stations) is offered in the Space Lounge of its stations (every
// station when it names none) by a visitor: the client (a story character, a race and a name like /dialog's speakers, else a
// generated face of the system's race). The docking player's game asks the server for the offers of its station
// (RequestOffers, from StationLevel.BuildBar); each one becomes a visitor (StationLevel.AddVisitor, on a free slot) whose chat
// (LoungeChat, AgentOffer.EventMission) shows the offer text, the reward and the players it needs; Okay asks for the squad
// (the whole squad docked here, like NetMissions.AcceptRefusal, and within the mission's player count) and the server starts
// the event for that team (EventRunner.StartMission: its selectors, counts, triggers and scoreboard cover only the team).
// Every team member then holds it (Active: the Missions window shows it, the pause menu's too); the others than the one who
// took it get the mission card (EventScreen.ShowMissionCard: the mission, who took it, the client, the reward). The event's
// Mission Complete / Mission Failed nodes end it (every pilot the reward, +10 % per squadmate: EventRun.SquadFactor), so does the
// team leaving the session.
// Not every bar offers one: its "mission chance" (the Start node's Offer chance, default 35 %) decides per station, for 30
// minutes (Offered: the same answer for everyone docking there and for a player docking again, so re-docking doesn't roll it
// anew); a station whose mission was taken doesn't offer it again until 30 minutes after that (Taken), so a team can't take
// the same job over and over ("mission takers": one squad in the universe, the default, offers it nowhere while a team is on
// it and a visitor still showing it refuses (EventRunner.StartMission); one per station only takes it out of that bar; any
// number never takes it out). When the run ends the team's games show the client's message like a freelance mission's
// (Finished: 373-377 + 216 on success, 384-388 + 392 on failure, the client's face and voice).
// Single player (no session) offers them the same way, one pilot only: the run is the player's one mission (next to no
// freelance mission), lasts across scenes and saves (Session.GraphQuests, EventRunner' checkpoints), shows in the Missions
// window's Freelance panel with Discard, and a success counts like a freelance mission's (missions +1, standing +5).

using System;
using System.Collections.Generic;
using System.Globalization;
using GoF2Remake.Data;
using GoF2Remake.UI;
using UnityEngine;
using GoF2Remake.Multiplayer;

namespace GoF2Remake.Events
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class EventMissions
    {
        const char US = '\u001f', RS = '\u001e', GS = '\u001d';

        /// <summary>A mission graph on offer (and the one a player is on).</summary>
        public sealed class Offer
        {
            public string name = "", title = "", text = "", speaker = "", by = "";
            public int race, reward = -1, minPlayers = 1, maxPlayers = 4, station = -1;
            public bool male = true;
            public int[] face;          // a generated face (null: a story speaker, speakerId, or a mod's character)
            public int speakerId = -1;
            public string character;    // a mod's character ("mod_id:id", Modding.ModCharacters)
            public string clientName = "";
            public string entry = "";   // the offer as the server sent it (single player keeps it in the save)
        }

        /// <summary>How long a station's roll for a mission lasts, and how long a taken mission stays gone from its bar (s).</summary>
        public const float OfferSeconds = 1800f;

        // Server: per mission and station, whether its bar offers it, until when (EventHost.Now) and the offer as sent (the
        // same visitor, a generated client's name and face too, for everyone docking there meanwhile).
        static readonly Dictionary<(string mission, int station, bool local), (bool offered, float until, string entry)> rolls =
            new Dictionary<(string, int, bool), (bool, float, string)>();

        // This game: the offers whose visitor the player has talked to (their plate then names the mission, LoungeChat.Plate).
        static readonly HashSet<(string mission, int station)> talked = new HashSet<(string, int)>();

        static int offersStation = -1;
        static Func<Agent, bool> addVisitor;
        static readonly Dictionary<Agent, Offer> byAgent = new Dictionary<Agent, Offer>();

        /// <summary>The event mission this player is on (null: none).</summary>
        public static Offer Active { get; private set; }

        /// <summary>The Mod Builder's play test of a bar mission: offered in every bar while it runs, whatever its chance,
        /// stations and pilot count (ModBuilderPlay.StartQuest).</summary>
        public static string PlayTestOffer;
        static bool PlayTested(string name) => PlayTestOffer != null && PlayTestOffer == name && Modding.ModBuilder.PlayTesting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { offersStation = -1; addVisitor = null; byAgent.Clear(); jobsByAgent.Clear(); pendingJobs.Clear(); Active = null; rolls.Clear(); talked.Clear(); PlayTestOffer = null; }

        /// <summary>EventRunner.Reset (a new session, the server going): every station rolls its offers anew.</summary>
        internal static void ResetOffers() => rolls.Clear();

        /// <summary>Server: whether 'station''s bar offers 'm' now (its chance, decided for OfferSeconds per station).</summary>
        internal static bool Offered(EventRunner.MissionInfo m, int station) => OfferEntry(m, station) != null;

        /// <summary>Server: the offer 'station''s bar makes of 'm' now (Entry, kept with the roll), null: none.</summary>
        static string OfferEntry(EventRunner.MissionInfo m, int station)
        {
            float now = EventHost.Now;
            var key = (m.name, station, EventHost.Local);
            if (!rolls.TryGetValue(key, out var roll) || now >= roll.until)
            {
                bool offered = m.chance >= 100 || (m.chance > 0 && UnityEngine.Random.Range(0, 100) < m.chance);
                roll = (offered, now + OfferSeconds, offered ? Entry(m, station) : null);
                rolls[key] = roll;
            }
            return roll.offered ? roll.entry : null;
        }

        /// <summary>Server: 'm' was taken at 'station': its bar doesn't offer it again for OfferSeconds.</summary>
        internal static void Taken(string name, int station) => rolls[(name, station, EventHost.Local)] = (false, EventHost.Now + OfferSeconds, null);

        /// <summary>LoungeChat: the player talked to an offer's visitor.</summary>
        public static void MarkTalked(Agent a)
        {
            var o = OfferOf(a);
            if (o != null) talked.Add((o.name, o.station));
        }

        static string X(string key, string english) => Localization.Extra(key, english);
        static bool InSession => NetGame.Active && NetState.Instance != null && NetState.Instance.IsSpawned;

        /// <summary>A new single-player game, a load, the Missions window's Discard: no event mission.</summary>
        internal static void ResetLocal()
        {
            Active = null;
            foreach (var a in byAgent.Keys) a.accepted = false;
        }

        /// <summary>EventRunner.RestoreLocal: a loaded save's bar mission is the player's again.</summary>
        internal static void RestoreActive(GraphQuestState record)
        {
            var o = Parse(record.offer);
            if (o == null) return;
            o.entry = record.offer;
            o.station = record.station;
            o.by = EventHost.LocalName;
            Active = o;
        }

        // ---- this player's game ----------------------------------------------------------------------------

        /// <summary>StationLevel.BuildBar: asks the server for the missions offered at 'station'; each arrives as a visitor
        /// through 'add' (false: no free slot).</summary>
        public static void RequestOffers(int station, Func<Agent, bool> add)
        {
            byAgent.Clear();
            jobsByAgent.Clear();
            offersStation = station;
            addVisitor = add;
            if (InSession) NetState.Instance.RequestEventOffers(station);
            else if (EventHost.Local) ReceiveOffers(station, Offers(station, true));   // single player: this game's own graphs
        }

        /// <summary>NetState: the offers of a station (the server's Offers payload).</summary>
        internal static void ReceiveOffers(int station, string payload)
        {
            if (station != offersStation || addVisitor == null || string.IsNullOrEmpty(payload)) return;
            var parsed = new List<(Offer o, string entry)>();
            foreach (string entry in payload.Split(GS))
            {
                var offer = Parse(entry);
                if (offer == null) continue;
                offer.station = station;
                offer.entry = entry;
                parsed.Add((offer, entry));
            }
            parsed = ContactPicks(parsed, station);
            foreach (var (o, _) in parsed)
            {
                var agent = new Agent
                {
                    name = o.clientName, character = o.character, race = o.race, male = o.male, station = station, offer = AgentOffer.EventMission,
                    portrait = o.face ?? AgentGenerator.CreatePortrait(true, 0),
                };
                if (Active != null && Active.name == o.name) agent.accepted = true;
                agent.known = talked.Contains((o.name, station));
                if (addVisitor(agent))
                {
                    byAgent[agent] = o;
                    if (pendingJobs.TryGetValue(o, out var jobs)) jobsByAgent[agent] = (jobs, 0);   // a contact: their job list
                }
            }
        }

        /// <summary>Remake (Data.Contacts): a contact's missions are one visitor, the contact, with the jobs this pilot's
        /// reputation unlocks as a list to pick from (LoungeChat's Next job; the highest level first). Missions without a
        /// contact pass as they are.</summary>
        static List<(Offer o, string entry)> ContactPicks(List<(Offer o, string entry)> offers, int station)
        {
            var graphs = EventRunner.MissionGraphs();
            var result = new List<(Offer, string)>();
            pendingJobs.Clear();
            var byContact = new Dictionary<string, List<(Offer o, string entry, int level)>>();
            foreach (var x in offers)
            {
                var info = graphs.Find(m => m.name == x.o.name);
                if (info == null || string.IsNullOrEmpty(info.contact)) { result.Add(x); continue; }
                if (info.repLevel > Contacts.Level(info.contact) && !(Active != null && Active.name == x.o.name)) continue;   // not yet
                if (!byContact.TryGetValue(info.contact, out var list)) byContact[info.contact] = list = new List<(Offer, string, int)>();
                list.Add((x.o, x.entry, info.repLevel));
            }
            foreach (var kv in byContact)
            {
                var list = kv.Value;
                // A contact on a breather still sits in their bar, with nothing new until it's over (LoungeChat says so).
                if (Contacts.BusyFor(kv.Key) > 0 && !(Active != null && list.Exists(e => e.o.name == Active.name))) { result.Add((list[0].o, list[0].entry)); pendingJobs[list[0].o] = new List<Offer>(); continue; }
                // The job board: a few of the unlocked jobs at a time, each for a while (Data.Contacts.Board).
                var pool = list.ConvertAll(e => new KeyValuePair<string, int>(e.o.name, e.level));
                var onBoard = Contacts.Board(kv.Key, pool);
                if (Active != null && list.Exists(e => e.o.name == Active.name) && !onBoard.Contains(Active.name)) onBoard.Insert(0, Active.name);
                var shown = list.FindAll(e => onBoard.Contains(e.o.name));
                if (shown.Count == 0) continue;
                shown.Sort((a, b) => b.level != a.level ? b.level.CompareTo(a.level) : string.CompareOrdinal(a.o.name, b.o.name));
                result.Add((shown[0].o, shown[0].entry));
                pendingJobs[shown[0].o] = shown.ConvertAll(e => e.o);
            }
            return result;
        }

        /// <summary>The visitor's job list while the visitors are made (its representative offer -> every unlocked job).</summary>
        static readonly Dictionary<Offer, List<Offer>> pendingJobs = new Dictionary<Offer, List<Offer>>();
        /// <summary>A contact visitor's jobs and the one picked (LoungeChat).</summary>
        static readonly Dictionary<Agent, (List<Offer> jobs, int pick)> jobsByAgent = new Dictionary<Agent, (List<Offer>, int)>();

        /// <summary>The contact visitor's jobs (null: not a contact).</summary>
        public static List<Offer> JobsOf(Agent a) => a != null && jobsByAgent.TryGetValue(a, out var j) ? j.jobs : null;
        public static int PickOf(Agent a) => a != null && jobsByAgent.TryGetValue(a, out var j) ? j.pick : 0;

        /// <summary>The next job of the contact's list (LoungeChat's Next job).</summary>
        public static void NextJob(Agent a)
        {
            if (a == null || !jobsByAgent.TryGetValue(a, out var j) || j.jobs.Count == 0) return;
            jobsByAgent[a] = (j.jobs, (j.pick + 1) % j.jobs.Count);
            byAgent[a] = j.jobs[(j.pick + 1) % j.jobs.Count];
        }

        /// <summary>What a contact says in the bar: their greeting for the pilot's reputation, the jobs (difficulty, pay) with
        /// the picked one marked, then its offer.</summary>
        public static string ContactText(Agent a)
        {
            var jobs = JobsOf(a);
            if (jobs == null || jobs.Count == 0) return "";
            int pick = PickOf(a);
            string contact = ContactOf(jobs[0]);
            var info = Contacts.InfoOf(contact);
            int pilots = InSession ? Math.Max(1, NetSquad.Members().Count) : 1;
            var graphs = EventRunner.MissionGraphs();
            var sb = new System.Text.StringBuilder();
            if (info != null && info.Greeting(Contacts.Level(contact)).Length > 0) sb.Append(info.Greeting(Contacts.Level(contact))).Append("\n\n");
            sb.Append(info != null && info.listIntro.Length > 0 ? info.listIntro : X("contactJobsIntro", "Here's what I have for you:")).Append('\n');
            for (int i = 0; i < jobs.Count; i++)
            {
                var m = graphs.Find(g => g.name == jobs[i].name);
                sb.Append(i == pick ? "▶ " : "   ").Append(jobs[i].title).Append("  ·  ")
                  .Append(Contacts.DifficultyText(m?.Difficulty ?? 1, pilots));
                if (jobs[i].reward > 0) sb.Append("  ·  ").Append(ItemInfo.Credits(jobs[i].reward));
                double left = Contacts.ExpiresIn(contact, jobs[i].name);
                if (left > 0) sb.Append("  ·  ").Append(string.Format(X("contactJobLeft", "{0} left"), Career.Duration(left)));
                sb.Append('\n');
            }
            sb.Append('\n').Append(ChatText(jobs[pick]));
            return sb.ToString();
        }

        /// <summary>The mission's contact (Data.Contacts), "" for none.</summary>
        public static string ContactOf(Offer o) => o == null ? "" : EventRunner.MissionGraphs().Find(m => m.name == o.name)?.contact ?? "";

        /// <summary>The offer a bar visitor makes (null: not an event mission's visitor).</summary>
        public static Offer OfferOf(Agent a) => a != null && byAgent.TryGetValue(a, out var o) ? o : null;

        /// <summary>The offer's text in the chat: the offer, then the reward and how many pilots it needs.</summary>
        public static string ChatText(Offer o)
        {
            var parts = new List<string>();
            if (o.text.Length > 0) parts.Add(EventHost.Personalize(o.text));
            string contact = ContactOf(o);
            if (contact.Length > 0)
            {
                var info = EventRunner.MissionGraphs().Find(m => m.name == o.name);
                parts.Add(string.Format(X("repChatLine", "Your reputation with {0}: {1}. This job adds {2}."), Contacts.NameOf(contact), Contacts.Line(contact), info?.RepGain ?? 0));
                if (Contacts.Level(contact) < Contacts.MaxLevel && Contacts.Level(contact) > 0)
                    parts.Add(string.Format(X("repChatBonus", "Your reputation adds {0} % to the pay."), (int)Math.Round(Contacts.BonusFactor(contact) * 100)));
            }
            if (EventHost.Local)
            {
                // Single player: one pilot, no squad.
                if (o.reward > 0) parts.Add(string.Format(X("spEventMissionReward", "The reward is {0}."), ItemInfo.Credits(o.reward)));
                return string.Join("\n", parts);
            }
            if (o.reward > 0) parts.Add(string.Format(X("mpEventMissionRewardEach", "The reward is {0} for every pilot, and {1} % more for each squadmate who flies it with you."),
                                                      ItemInfo.Credits(o.reward), (int)Math.Round(EventRunner.SquadBonus * 100)));
            if (o.minPlayers > 1 || o.maxPlayers < 16)
                parts.Add(o.minPlayers == o.maxPlayers ? string.Format(X("mpEventMissionPilotsExact", "It takes {0} pilots."), o.minPlayers)
                    : o.minPlayers > 1 ? string.Format(X("mpEventMissionPilots", "It takes {0} to {1} pilots."), o.minPlayers, o.maxPlayers)
                    : string.Format(X("mpEventMissionPilotsMax", "Up to {0} pilots."), o.maxPlayers));
            return string.Join("\n", parts);
        }

        /// <summary>Why this player's squad can't take it here (null: it can).</summary>
        public static string AcceptRefusal(Offer o)
        {
            if (EventHost.Local)
            {
                if (Active != null) return string.Format(X("mpEventMissionActive", "You are already on the mission {0}."), Active.title);
                if (Freelance.Active) return X("mpEventMissionFreelance", "You already have a mission: finish or discard it first (Missions).");
                return RequirementsRefusal(o);
            }
            if (!InSession) return X("mpEventMissionOffline", "Not connected to the session.");
            if (Active != null) return string.Format(X("mpEventMissionActive", "You are already on the mission {0}."), Active.title);
            string squad = NetMissions.AcceptRefusal();
            if (squad != null) return squad;
            int pilots = NetSquad.InSquad ? NetSquad.Members().Count : 1;
            if (pilots < o.minPlayers) return string.Format(X("mpEventMissionTooFew", "This mission needs at least {0} pilots: invite some into your squad."), o.minPlayers);
            if (pilots > o.maxPlayers) return string.Format(X("mpEventMissionTooMany", "This mission takes at most {0} pilots."), o.maxPlayers);
            return RequirementsRefusal(o);
        }

        // Checked by the lounge for feedback and again by the authoritative server.
        static string RequirementsRefusal(Offer o) => o == null ? null : GameHooks.EventMissionAcceptRefusal?.Invoke(o.name, o.station);

        /// <summary>LoungeChat's confirmation: the server starts it for the squad (or answers why not).</summary>
        public static void Accept(Offer o)
        {
            if (o == null) return;
            if (EventHost.Local) AcceptLocal(o);
            else if (InSession) NetState.Instance.AcceptEventMission(o.name, o.station);
        }

        /// <summary>Single player: the run starts for the player as a lasting one (its record in Session.GraphQuests).</summary>
        static void AcceptLocal(Offer o)
        {
            var info = EventRunner.MissionGraphs().Find(m => m.name == o.name);
            if (info == null || !info.AllowsPilot(0) || ((!Offered(info, o.station) || !Startable(info)) && !PlayTested(o.name))) { EventHost.NoticeTo(LocalPilot.Instance, X("mpEventMissionGone", "That mission isn't offered here any more.")); return; }
            string requirements = RequirementsRefusal(o);
            if (requirements != null) { EventHost.NoticeTo(LocalPilot.Instance, requirements); return; }
            var record = new GraphQuestState { name = o.name, kind = GraphQuestState.KindMission, title = o.title, station = o.station, offer = o.entry,
                                               once = info.once ? o.name : "" };
            Session.GraphQuests.Add(record);
            string why = EventRunner.StartMission(o.name, new HashSet<ulong> { 0 }, o.station, LocalPilot.Instance, record);
            if (why != null) { Session.GraphQuests.Remove(record); EventHost.NoticeTo(LocalPilot.Instance, why); return; }
            Taken(o.name, o.station);
            OnStarted(o.entry + US + o.station.ToString(CultureInfo.InvariantCulture) + US + LocalPilot.Instance.DisplayName);
        }

        /// <summary>NetState: the mission started for this player's team ("payload": Offers' entry, the station, the taker's name).</summary>
        internal static void OnStarted(string payload)
        {
            int cut = payload.LastIndexOf(US);
            int cut2 = cut > 0 ? payload.LastIndexOf(US, cut - 1) : -1;
            var o = cut2 > 0 ? Parse(payload.Substring(0, cut2)) : null;
            if (o == null) return;
            o.by = payload.Substring(cut + 1);
            int.TryParse(payload.Substring(cut2 + 1, cut - cut2 - 1), out o.station);
            Active = o;
            Contacts.Take(ContactOf(o), o.name);   // remake: off the contact's board once it runs; a new job fills its place
            foreach (var kv in byAgent) if (kv.Value.name == o.name) kv.Key.accepted = true;
            string me = EventHost.LocalName;
            if (EventHost.Local) EventHost.NoticeTo(LocalPilot.Instance, string.Format(X("mpEventMissionTaken", "Mission accepted: {0}."), o.title));
            else if (o.by == me) NetChat.Notice(string.Format(X("mpEventMissionTaken", "Mission accepted: {0}."), o.title));
            else
            {
                NetChat.Notice(string.Format(X("mpMissionShared", "{0} accepted a squad mission: {1}."), o.by, o.title));
                var lines = new List<string>();
                if (o.clientName.Length > 0) lines.Add(string.Format(X("mpMissionCardClient", "Client: {0}"), o.clientName));
                var st = NetGame.Db?.Stations.Find(s => s.index == o.station);
                if (st != null) lines.Add(string.Format(X("mpMissionCardFrom", "Taken at: {0}"), st.name));
                if (o.reward > 0) lines.Add(string.Format(X("mpMissionCardRewardEach", "Reward: {0} for every pilot, +10 % per squadmate"), ItemInfo.Credits(o.reward)));
                EventScreen.ShowMissionCard(null, o.title, string.Format(X("mpMissionCardBy", "Accepted by {0}"), o.by), string.Join("\n", lines), o.face, o.face == null ? o.speakerId : -1, o.character);
            }
        }

        /// <summary>How a mission's run ended: its Mission Complete, its Mission Failed (or the team leaving its orbits), or
        /// anything else (Discard, /event stop, the session going), which shows no message.</summary>
        public enum Outcome { Stopped = 0, Success = 1, Failure = 2 }

        /// <summary>NetState: the team's mission ended ("name US outcome").</summary>
        internal static void OnEnded(string name)
        {
            int cut = name.IndexOf(US);
            var outcome = cut >= 0 && int.TryParse(name.Substring(cut + 1), out int n) ? (Outcome)n : Outcome.Stopped;
            if (cut >= 0) name = name.Substring(0, cut);
            if (Active == null || Active.name != name) return;
            var ended = Active;
            if (outcome == Outcome.Success)
            {
                // Like a freelance mission's (Freelance.Succeed): missions completed +1, standing +5 toward the client's race.
                if (EventHost.Local) Session.GraphQuestsDone.Add(name);
                Session.FreelanceCompleted++;
                Career.Note(Deed.Mission);
                Flight.Standing.ApplyDelict(Active.race, -5);
                // Remake (Data.Contacts): reputation with the contact, and its bonus on the pay (a level's 5 %).
                var info = EventRunner.MissionGraphs().Find(m => m.name == name);
                if (info != null && !string.IsNullOrEmpty(info.contact))
                {
                    long bonus = (long)Math.Round(Math.Max(0, Active.reward) * Contacts.BonusFactor(info.contact));
                    if (bonus > 0) { Session.AddCredits(bonus); UiHooks.RefreshStationCredits?.Invoke(); }
                    Contacts.Add(info.contact, info.RepGain);
                    Contacts.StartBreather(info.contact);
                    EventHost.NoticeTo(LocalPilot.Instance, string.Format(X("repGained", "Reputation with {0}: +{1} ({2}){3}"), Contacts.NameOf(info.contact), info.RepGain,
                        Contacts.Line(info.contact), bonus > 0 ? string.Format(X("repBonusPaid", ", reputation bonus +{0} cr."), bonus.ToString("N0")) : "."));
                }
            }
            Active = null;
            foreach (var a in byAgent.Keys) a.accepted = false;
            if (outcome != Outcome.Stopped) Finished(ended, outcome == Outcome.Success);
        }

        /// <summary>The client's message at the end, like a freelance mission's (Freelance.SuccessText / FailureText,
        /// DialogueWindow::loadContent modes 1 / 2): one of 373-377 + 216 or 384-388 + 392, with the client's face and voice.</summary>
        static void Finished(Offer o, bool success)
        {
            int textId = success ? 373 + UnityEngine.Random.Range(0, 5) : 384 + UnityEngine.Random.Range(0, 5);
            string text = Localization.Get(textId) + "\n\n" + Localization.Get(success ? 216 : 392);
            var line = new DialogueLine { speaker = -1, text = text, textId = textId, agentName = o.clientName };
            if (o.character != null) line.character = o.character;
            else if (o.face == null && o.speakerId >= 0) line.speaker = o.speakerId;
            else
            {
                line.agentPortrait = o.face;
                line.voice = GenericVoice.For(textId, o.race, o.male, o.face);
            }
            EventScreen.QueueDialog(new List<DialogueLine> { line }, null, true);   // the run is over: kept when the events stop
        }

        /// <summary>The Missions window's text for the active one (its offer and reward).</summary>
        public static string ActiveText => Active == null ? "" : ChatText(Active);

        // ---- the server ---------------------------------------------------------------------------------

        /// <summary>One offer: "name US title US text US speaker(RS) US race US male US reward US min US max".</summary>
        static string Entry(EventRunner.MissionInfo m, int station)
        {
            string speaker = null;
            int race = -1;
            bool male = true;
            if (m.client.Length > 0)
            {
                speaker = NetAdmin.ResolveSpeaker(m.client, new Dictionary<string, string>());
                var words = m.client.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                race = words.Length > 0 ? NetAdmin.RaceWord(words[0]) : -1;
                if (words.Length > 1 && words[1].Equals("female", StringComparison.OrdinalIgnoreCase)) male = false;
            }
            if (speaker == null)
            {
                // No client named: a generated face of the station's race.
                var db = NetGame.Db;
                var st = db.Stations.Find(s => s.index == station);
                race = st != null ? db.Systems.Find(s => s.index == st.system)?.raceId ?? 0 : 0;
                race = Flight.Standing.Look(race);   // (a mod race's system: its look race's client)
                if (race < 0 || race > 3) race = 0;
                male = UnityEngine.Random.value < 0.7f;
                speaker = "-1" + US + AgentGenerator.RandomName(race, male) + US + string.Join(",", AgentGenerator.CreatePortrait(male, race));
            }
            if (race < 0) race = 0;
            int reward = double.TryParse(m.reward, NumberStyles.Float, CultureInfo.InvariantCulture, out double r) ? (int)Math.Max(0, Math.Min(int.MaxValue, r)) : -1;
            string Clean(string s) => (s ?? "").Replace(US, ' ').Replace(GS, ' ');
            return string.Join(US.ToString(), m.name, Clean(m.title), Clean(m.offer), speaker.Replace(US, RS), race.ToString(CultureInfo.InvariantCulture),
                male ? "1" : "0", reward.ToString(CultureInfo.InvariantCulture), m.minPlayers.ToString(CultureInfo.InvariantCulture),
                m.maxPlayers.ToString(CultureInfo.InvariantCulture));
        }

        internal static string OfferName(string entry) => Parse(entry)?.name;

        static Offer Parse(string entry)
        {
            var f = (entry ?? "").Split(US);
            if (f.Length < 9) return null;
            var o = new Offer { name = f[0], title = EventHost.Personalize(f[1]), text = f[2] };
            int.TryParse(f[4], out o.race);
            o.male = f[5] == "1";
            int.TryParse(f[6], out o.reward);
            int.TryParse(f[7], out o.minPlayers);
            int.TryParse(f[8], out o.maxPlayers);
            // The client: "id RS name RS face" (NetAdmin.ResolveSpeaker): a generated face (-1) or a story speaker.
            if (SpeakerSpec.TryParse(f[3], RS, out var who))
            {
                bool reader = who.id == SpeakerSpec.Reader;
                who = who.ResolveLocalReader();
                int id = who.id;
                if (reader && PlayerIdentity.TryResolveRace(EventHost.LocalRaceKey, out int race)) o.race = race;
                o.clientName = EventHost.Personalize(who.name);
                if (id == SpeakerSpec.Generated) o.face = who.face;
                else if (id == SpeakerSpec.Character)
                {
                    o.character = who.characterKey;
                    var c = who.CharacterDef;
                    if (c != null) { if (c.hasRace) o.race = c.race; if (c.hasGender) o.male = c.male; }   // only explicit identity fields override the mission client
                    o.clientName = EventHost.Personalize(who.DisplayName(EventHost.LocalName));
                }
                else if (id >= 0)
                {
                    o.speakerId = id;
                    if (o.clientName.Length == 0) o.clientName = StoryTable.SpeakerName(id);
                }
            }
            if (o.clientName.Length == 0) o.clientName = Localization.Get(406 + o.race);
            return o;
        }

        /// <summary>Server: the offers of 'station' for a docking player (the missions they or their team aren't on).</summary>
        internal static string Offers(int station, bool singlePlayer = false, ulong? client = null)
        {
            var list = new List<string>();
            var remake = new List<(EventRunner.MissionInfo m, string entry)>();
            int cap = singlePlayer ? ProgressCap(Session.Rank, Session.CampaignMission, Session.FreePlay) : int.MaxValue;
            foreach (var m in EventRunner.MissionGraphs())
                if (!m.AllowsPilot(client ?? 0)) continue;
                else if (client.HasValue && (NetProfiles.OriginMissionBlocked(client.Value, m.name) || !StartableForPilot(m, client.Value))) continue;
                else if (singlePlayer && PlayTested(m.name)) list.Add(Entry(m, station));   // the builder's play test: here for sure
                else
                // Single player: the mods' and the Events folder's graphs for one pilot (the built-ins are multiplayer examples).
                if ((m.stations.Count == 0 || m.stations.Contains(station)) && (!singlePlayer || (m.minPlayers <= 1 && !m.builtIn && Startable(m)))
                    && (m.takers != EventMissionTakers.OneInUniverse || !EventRunner.MissionTaken(m.name))   // one squad in the universe
                    && (!singlePlayer || !m.baseContent || IsActive(m) || RewardOf(m) <= cap)   // #432: not before its time
                    && OfferEntry(m, station) is string entry)
                {
                    // (a contact is one visitor whatever their board holds: ContactPicks; only the reward gate applies)
                    if (singlePlayer && m.baseContent && string.IsNullOrEmpty(m.contact)) remake.Add((m, entry)); else list.Add(entry);
                }
            if (remake.Count > 0) list.AddRange(PickRemakeOffers(remake, station));
            return string.Join(GS.ToString(), list);
        }

        // ---- the remake's own missions in single player (#432) -------------------------------------------------------
        // The original's lounge holds 3 - 5 visitors (Generator::createAgents), its freelance jobs paying a few thousand
        // early on: 1 500 - 5 500 x the distance, + 10 x rank^3 (AgentGenerator's Generator::createMission). The remake's
        // own missions (GoF2Base, 8 000 - 350 000) came on top at every station from the first dock, a 40 000 job beside
        // the original's 2 000 ones and eight visitors in the lounge. Single player now offers one only once its reward is
        // within ProgressCap, and at most MaxRemakeOffers of them in a bar; mods' missions keep their own "starts".

        /// <summary>The most remake missions one bar offers at a time besides a contact (the mission running now comes on top).</summary>
        public const int MaxRemakeOffers = 2;

        /// <summary>The highest remake mission reward single player offers at this progress: 20 x rank^3 (twice the original
        /// freelance's rank term) above 4 000 before campaign 16 (where the original's jobs stay at difficulty 1 - 2) and
        /// 15 000 from then on (and in free play). Rank 0: 4 000 (none); rank 10, campaign 16+: 35 000; rank 20: 175 000.</summary>
        public static int ProgressCap(int rank, int campaign, bool freePlay)
        {
            rank = Math.Max(0, Math.Min(rank, Session.MaxRank));
            int floor = !freePlay && campaign < 16 ? 4000 : 15000;
            return floor + 20 * rank * rank * rank;
        }

        static int RewardOf(EventRunner.MissionInfo m) =>
            double.TryParse(m.reward, NumberStyles.Float, CultureInfo.InvariantCulture, out double r) ? (int)Math.Max(0, Math.Min(int.MaxValue, r)) : 0;

        static bool IsActive(EventRunner.MissionInfo m) => Active != null && Active.name == m.name;

        /// <summary>At most MaxRemakeOffers of 'offers' (the running mission always), the same pick for a bar for OfferSeconds.</summary>
        static List<string> PickRemakeOffers(List<(EventRunner.MissionInfo m, string entry)> offers, int station)
        {
            var picked = offers.FindAll(o => IsActive(o.m)).ConvertAll(o => o.entry);
            var rest = offers.FindAll(o => !IsActive(o.m));
            rest.Sort((a, b) => string.CompareOrdinal(a.m.name, b.m.name));
            var rng = new System.Random(station * 7919 + (int)(EventHost.Now / OfferSeconds));
            for (int i = rest.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (rest[i], rest[j]) = (rest[j], rest[i]); }
            int limit = picked.Count + MaxRemakeOffers;
            for (int i = 0; i < rest.Count && picked.Count < limit; i++) picked.Add(rest[i].entry);
            return picked;
        }

        /// <summary>Persistent multiplayer: evaluate the requirements against the requesting character, never the host's Session.</summary>
        internal static bool StartableForPilot(EventRunner.MissionInfo m, ulong client)
        {
            if (m.builtIn) return true; // existing built-in multiplayer events retain their behaviour
            if (!m.once && string.IsNullOrWhiteSpace(m.starts)) return true;
            if (!NetProfiles.HasMissionProgressionProfile(client)) return false;
            if (m.once && NetProfiles.StoryMissionCompleted(client, m.name)) return false;
            if (string.IsNullOrWhiteSpace(m.starts)) return true;
            var pilot = EventHost.Find(client) as NetPlayer;
            if (pilot == null) return false;
            int? rank = null;
            double Read(string name, string arg)
            {
                if (name == "rank")
                {
                    if (!rank.HasValue) rank = NetProfiles.MissionRank(client);
                    if (rank.Value < 0) throw new Exception("No accepted character save.");
                    return rank.Value;
                }
                if (name == "quest") return NetProfiles.StoryMissionCompleted(client, arg) ? 2 :
                    EventRunner.MissionInfoOf(client)?.name == arg ? 1 : 0;
                if (!Modding.ModRaces.TryResolve(arg, null, out int race))
                    throw new Exception("Unknown commissioning race: " + arg);
                if (name == "missionscompleted") return NetProfiles.RacialService(client, race);
                if (name == "standing") return (Modding.ModRaces.Is(race) ? Modding.ModRaces.Get(race)?.hostile == true : race > 3) ?
                    -100 : NetProfiles.ProfileStanding(pilot, race);
                throw new Exception("Unknown mission requirement: " + name);
            }
            bool eligible = EventRunner.ProgressionCondition(m.starts, Read, out string error);
            if (error != null) Debug.LogWarning($"Event: bar mission {m.name}'s multiplayer requirement: {error}");
            return eligible;
        }

        internal static bool Startable(EventRunner.MissionInfo m)
        {
            if (m.once && Session.GraphQuestsDone.Contains(m.name)) return false;
            string when = (m.starts ?? "").Trim();
            if (when.Equals("never", StringComparison.OrdinalIgnoreCase)) return false;
            if (when.Length == 0) return true;
            if (EventRunner.Condition(when, out string error)) return true;
            if (error != null) Debug.LogWarning($"Event: bar mission {m.name}'s start condition: {error}");
            return false;
        }

        /// <summary>Server: a player takes the mission 'name' at 'station' for their squad (or alone).</summary>
        internal static void OnAccept(ulong client, string name, int station)
        {
            var p = EventHost.Find(client);
            if (p == null || !NetGuard.DockedAt(client, station)) return;
            void Refuse(string why) => EventHost.NoticeTo(p, why);
            var info = EventRunner.MissionGraphs().Find(m => m.name == name);
            if (info == null || (info.stations.Count > 0 && !info.stations.Contains(station)) || !(OfferEntry(info, station) is string entry))
            { Refuse(X("mpEventMissionGone", "That mission isn't offered here any more.")); return; }
            var team = new HashSet<ulong> { client };
            var members = new List<IPilot> { p };
            if (p.SquadId != 0)
                foreach (var q in EventHost.Pilots)
                    if (q != null && q.IsSpawned && q != p && q.SquadId == p.SquadId) { team.Add(q.OwnerClientId); members.Add(q); }
            foreach (var q in members)
                if (!q.InHangar || q.Station != station) { Refuse(X("mpMissionSquadHere", "The whole squad must be docked at this station to accept a mission.")); return; }
            foreach (var member in members)
                if (!info.AllowsPilot(member.OwnerClientId))
                { Refuse("Every squad member must belong to an eligible race for this mission."); return; }
            foreach (var member in members)
                if (NetProfiles.OriginMissionBlocked(member.OwnerClientId, name))
                { Refuse("A squad member already knows the information from this mission."); return; }
            foreach (var member in members)
                if (!StartableForPilot(info, member.OwnerClientId))
                { Refuse("Every squad member must meet this mission's rank, reputation, service and prerequisite requirements."); return; }
            if (team.Count < info.minPlayers || team.Count > info.maxPlayers)
            { Refuse(string.Format(X("mpEventMissionCount", "This mission takes {0} to {1} pilots."), info.minPlayers, info.maxPlayers)); return; }
            string requirements = RequirementsRefusal(new Offer { name = name, station = station });
            if (requirements != null) { Refuse(requirements); return; }
            string why = EventRunner.StartMission(name, team, station, p);
            if (why != null) { Refuse(why); return; }
            if (info.takers != EventMissionTakers.Anyone) Taken(name, station);
            string payload = entry + US + station.ToString(CultureInfo.InvariantCulture) + US + p.DisplayName;
            foreach (var q in members) EventHost.EventMission(q.OwnerClientId, true, payload);
        }

        /// <summary>Server, EventRunner (the run ended): the team's games drop it (and show the client's message).</summary>
        internal static void Ended(HashSet<ulong> team, string name, Outcome outcome)
        {
            if (team == null || !EventHost.ServerReady) return;
            // The server finishes a graph once for the whole team, including a job the host did not take.
            // Step 13 reads the crew count rather than each pilot's personal mission total.
            if (outcome == Outcome.Success && CoopCampaign.Leader) CoopCampaign.CountCrewMission(0);
            string payload = name + US + ((int)outcome).ToString(CultureInfo.InvariantCulture);
            foreach (ulong id in team)
                if (EventHost.Find(id) != null)
                {
                    if (!EventHost.Local && outcome == Outcome.Success) NetProfiles.RecordStoryMission(id, name);
                    EventHost.EventMission(id, false, payload);
                }
        }
    }
}
