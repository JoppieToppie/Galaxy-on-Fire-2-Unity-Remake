# Multiplayer: progression, the world director, playing together

The multiplayer progression rework (the user's request 2026-11-29: "players stopped as the main progression is just
earning money and better ships"; also "a better feel of multiplayer", "more ways to play together", "chat via radio",
"player profiles", "server-wide events", "long-time events", "content the community can make", "travel together").
Research behind it: Elite Dangerous (Pilots Federation ranks, engineers, community goals, prestige ranks), EVERSPACE 2
(player perks every few levels, respec while docked), Star Citizen / X3 / Pardus (reputation and rank gating), Guild Wars
2's weekly reward rhythm (a missed day costs little), The Division 2 (free reward tracks).

## Multiplayer (remake-only)

- **Career** (`Data.Career`, `Career.cs` / `CareerPerks.cs` / `CareerContracts.cs`, saved as `SaveData.career` =
  `CareerSave`, so a server profile keeps it; reset in `Session.ResetNewGame`, read by `Career.Load`): **renown**, earned
  only while a session runs (`Career.Active` = `NetSession.Active`; single player is the original), never capped.
  `Career.Note(Deed, amount, renown)`: Kill 10 (a Most Wanted 60, a capital ship 50, a pirate event's ship 10 + 8 x tier,
  `TrafficToll.KillRenown`; a remote kill credit 10, `NetProxy.KillCreditRpc`), Assist 5, SquadKill 3, Ore 1 a ton, Core 6,
  Mission 60 (`Freelance.Succeed`, `EventMissions.OnEnded`), SquadMission 30 (`NetMissions.OnResult`), Visit 20 (a new
  station, `StationLevel` -> `Career.Docked`), ArenaWin 80 / ArenaMatch 20 (`NetArena.End` -> `NetState.GrantDeed`), Siege
  100 (+ a reward, `NetFactionsSieges.EndSiege`), Distress 40 (arriving beside a caller, `NetDistress.ArrivalNear`), Bounty
  50 (`PirateBountyRpc`), Wingtime 4 a minute flown beside a squadmate (`NetCareer.Tick`), TradeProfit 1 per 1 500 cr of
  profit over the item's average cost (`Hangar.Buy` / `Sell` -> `Career.Bought` / `Sold`; mined or looted goods have no
  cost and earn nothing here). **Wing bonus**: +10 % per squadmate in the same orbit (3 at most, `GameHooks.WingmatesNearby`
  = `NetCareer.MatesInOrbit`), the Wingman perk +5 % a level on top; the **server's victory bonus** (`GameHooks.RenownBonus`
  = `NetWorldClient.RenownBonus`) multiplies too; contracts' and the goals' renown takes no bonus.
  - **Ranks**: 200 + 60 r renown from rank r to r + 1 (`RankStart`, `RankOf`), a title every 5 ranks (Recruit, Pilot,
    Flight Officer, Lieutenant, Commander, Captain, Major, Colonel, Commodore, Rear Admiral, Vice Admiral, Admiral, then
    "Legend N"), 5 merit tokens a rank; `Career.RankUp()` the notice once (the HUD's message plate, the station's toast;
    `CareerSave.rankSeen`, like `UI.PlayerLevel`). The original's level (XP, max 20) stays as it was beside it.
  - **Ship mastery**: the renown earned flying a hull (by `Session.ShipRef`) masters it, levels at 400 / 1 200 / 3 000 /
    6 000 / 10 000, +1 % hull and shield a level (`Career.MasteryFactor`); a server's reward doesn't master a hull.
  - **Perks** (EVERSPACE 2's): a point every second rank, 15 perks of 3 levels in five groups (Combat: Gunnery +4 %
    primary damage, Rapid Loader -3 % reload, Fast Lock -8 % lock time; Defense: Shield Tuning +5 % capacity, Shield
    Recharge -6 % recharge time, Reinforced Hull +5 %; Flight: Afterburner -8 % boost recharge, Thruster Tuning +3 %
    handling, Long Boost +8 % duration; Commerce: Cargo Expert +5 % hold, Contractor +8 % mission pay, Navigator -10 %
    energy cells (never below 1); Industry & squad: Prospector +6 % drill yield, Steady Hands +8 % drill steadiness, Wingman).
    Applied where the stat is worked out: `PlayerHealth.Setup` / `RefreshLoadout`, `WeaponSystem.Setup`, `CombatRadar`,
    `Career.ApplyFlight` after `Database.BuildFlightStats` (`SpaceLevelWormholes`), `Shop.MaxLoad`, `Freelance.Succeed`,
    `GalaxyMap.EnergyCells`, `Mining.StartMinigame`. Reset is free while docked; changes take effect on the next launch. A
    buy / sell price perk was left out on purpose: buying and selling at one price, any asymmetry is a money machine.
  - **Session rules** "careerperks" (`-nocareerperks`, `Settings.CareerPerks`; off = perks and mastery change nothing, for
    even PvP) and "medals" (`-nomedals`, `Settings.SessionMedals`): **medals are awarded in sessions** now
    (`Achievements.Enabled`), kept in the profile; off = the old rule.
- **Contracts** (`CareerContracts.cs`): 3 daily and 3 weekly of different kinds, drawn from the pilot's seed and the UTC
  day / Monday week (`Career.Day` / `Week` on `NetSession.UtcSeconds`: the server's clock, `NetState.utcBase` + its
  ServerTime, so every game turns the day together), paid the moment they're done: daily 150 renown, 3 merits, 8 000 + 800
  x rank cr; weekly 800 renown, 15 merits, 50 000 + 4 000 x rank cr (rank to 40). Kinds: kills (the squad's kills in the
  orbit and assists count), pirates, assists, ore, cores, missions, trade profit, docking at different stations,
  minutes beside a squadmate; weekly only: arena wins, distress calls, squad missions, pirate board bounties. One daily
  may be swapped a day (`Career.Reroll`). Client-side credits, inside the profile upload check's budget.
- **Quartermaster** (merit tokens): six items a week, the same for every pilot (`Career.ShopItems(db, week)`: tech 5+,
  worth 20 000 cr or more, not banned, not a mod's), price = top price / 12 000 (4..60 merits), one of each a week, docked.
- **World director** (`NetWorld`, partial: `NetWorld.cs`, `NetWorldOperations.cs`, `NetWorldEvents.cs`, `NetWorldBoard.cs`;
  state `NetWorldState.cs`; data `NetWorldDefs.cs`): runs on the server of every free-roam session (not a co-op campaign),
  saved in `world.json` beside the profiles when the server keeps them (`NetProfiles.Enabled`), else in memory. Published
  to every game as JSON in `NetState.world` (`WorldPublic`, under 4 000 bytes; `NetWorldClient` reads it).
  - **Operations** (the long-running events players come back for): an arc of community goals at a station ("deliver"
    a commodity picked at the start, counted from the sales at that station of goods the server knows the pilot
    brought, `NetSaleLedger` in multiplayer-sync.md, `NetStateStock.StockItemRpc` -> `NetWorld.OnSold`; "kills",
    "pirates", "ore", "missions", "profit" in thousands, from the games' deed batches, `NetCareer.OnDeedReport`,
    capped per batch). A phase closes at its target or after its days (3), and pays every contributor by how far the
    server got (a tier a fifth) and their share, the top three x1.5 (`EndPhase`); milestones at each quarter. The last
    phase schedules the climax battle for the next full hour at least 45 min away; after it a 6 h rest.
    `/world op <key> | next | on | off`.
  - **World events** (battles): every `skirmishHours` (2, `/world skirmish <h>`, 0 = none) a pick by weight at a station
    (half the time in a system where a pilot is), announced 10 minutes ahead; and each operation's climax. "waves": enemies
    kept flying (alive + alivePerPlayer, maxAlive) until the budget (budget + budgetPerPlayer x the most pilots there) is
    destroyed, then the boss (an NPC ship type, `ModNpcShips`); "fleet": `TrafficPlan.AddFleetBattle`, the Vossk side the
    enemy (its capital ship the boss, reinforced while it lives), the Terran side with the players, lost when the Terran
    capital ship goes; "graph": a community event graph started through `EventRunner.Command` (won when it ends by itself in
    time). The orbit's authority builds the ships (`NetOrbitWorld`, ticked by `NetOrbit.Update`; a new authority carries
    on: the server's `bossSeen` / `enemyCapitalSeen` keep a boss from coming twice) with batch tags `NetWorld.TagBase`
    (2 000 000) + id x 4 + 0 enemies / 1 boss or enemy capital / 2 allies / 3 allied capital, which the server counts on
    the NetProxies (`EventHost.EventShips`, as the event graphs do). Points: a kill 1, the boss 10; everyone with points or
    2 minutes in the orbit is paid (credits, renown, merits by the definition, x1.5 for a win). A win gives every pilot
    +winBonus renown for bonusHours (`WorldSave.bonus`). `/world start <key> [station] [now]` (admins; "now" = in 5 s),
    `/world stop`, `/world` (anyone: what's on).
  - **Built-in** (`Resources/GoF2World/builtin.json`, 2026-11-30: 25 events, 8 operations): skirmishes Pirate Raid / Armada,
    Hijacked Carrier, Vossk Strike / Raiders (no battleship, short), Fleet Battle, Midorian Blockade, Nivelian Uprising, Void
    Incursion (race 9), Specter Haunting (race 10, tougher hulls), Battleship Mutiny (Terran mutineers, the `battleship` boss,
    loyal Terran allies), Midorian Relief Fleet (pirates against Midorian allies); The Kingpin's Fleet (elite pirate hulls and
    `pirate_boss`, weight 0: only Operation Kingpin's climax or /world start); operations Iron Wall, Black Sun, Red Horizon,
    Stolen Wings, Deep Void, Ghost Light, Loyal Guns, Kingpin. Texts English only (the definitions are data a server may
    replace).
  - **Rewards** reach a pilot online at once (`NetCareer.Reward`: credits through `NetProfiles.MoveCredits` so the upload
    check fits, renown and merits through `NetState.CareerRewardRpc`), else on their next sign-in (`WorldSave.pending`).
  - **The weekly board**: each pilot's renown this week from their card (`Career.WeekRenown`, capped at 250 000: a card
    is the player's own word), the top 10 published; a new week announces and keeps the last one's top three. Display only.
- **Making your own** (`WorldDefs`): a `.gof2world` file is JSON `{ "events": [...], "operations": [...] }` with the fields
  of `WorldEventDef` / `WorldPhaseDef` / `WorldOperationDef` (the game's own: `Resources/GoF2World/builtin.json`, 7 events,
  4 operations: the reference). Read from the Events folders (`EventRunner.EventFolders`, beside the .gof2event graphs)
  and the mods that are on (`events/`); a key already known is replaced; a broken entry goes to `WorldDefs.Problems`
  (the server log, `/world reload`). Values are clamped (`WorldDefs.Check`).
- **The station / flight window's tabs** (`MultiplayerWindowCareer.cs`; Chat, Career, World, Pilots, Squad, Trade, ...):
  Career (rank, bar, merits, perk points, the bonuses now; pages Contracts / Perks / Quartermaster / Mastery & card /
  Contacts),
  World (the operation's goal and progress with Set course, the battles with Set course, the board, the latest results),
  Pilots (travel lead, Looking for wingmen, every pilot with face, rank and title, where, ship, motto; Card / Join /
  Invite / Whisper / Fly to / Follow). Built from this game's own state; rebuilt when `LiveKey` changes.
- **Pilot cards** (`PilotCardView`): face, name, faction, rank and title, ship and its mastery stars, where, motto,
  record. The card is `NetPlayer.card` (owner-written, `Career.CardText`, every 4 s when it changed; `PilotCard.Parse`).
  The face: picked with the pilot name in the main menu's pilot prompt or in Mastery & card (race, male / female for
  Terrans, another face; `Career.MakeFace`, the original's portrait sets), saved per machine like the name
  (`Career.ChosenFace`, PlayerPrefs `mp_face`, 2026-11-30); else an older save's `CareerSave.portrait`, else made from
  the career's seed. A name in the chat opens it (`ChatView.LinkNames`: `<link="pilot">`,
  docked or with the chat open in flight, and in the window's Chat tab).
- **Chat on the radio** (`Settings.ChatOnRadio`, Options > Cosmetics > Interface, on): in flight the other players' lines
  (this orbit, the squad, the faction, whispers) also play in the radio box with their face and name at once
  (`ChatView.ToRadio` -> `Traffic.Say`, `now`); the story's radio still comes first.
- **Playing together**: assists for everyone who hit an NPC in its last 20 s (`NetCareer.GiveAssists` from the server's
  hit list, `NetState.RecentShooters`: on a remote kill credit and on a proxy's status turning dead with a killer); a kill
  shared with the killer's squadmates flying in the same orbit (`SquadKill`); **open squads**: "Look for wingmen"
  (`NetPlayer.LookingForWing`) lets anyone Join from anywhere (`NetState.JoinOpenSquadRpc`, 6 pilots by Join); Set course
  to a battle or an operation's station; Fly to a pilot (the distress Help's travel).
- **Travelling together** (`NetLead`, `NetPlayer.leading`, `/lead`, the Pilots tab): a squadmate leads; every other
  squadmate's game follows them without asking (`NetFollow` to each orbit they turn up in: planet jumps, gates, the
  Khador Drive, wormholes, a launch elsewhere), its autopilot docks when the leader docks in the same orbit, and docked it
  launches 5 s after the leader moves on. Stop following leaves the formation until the leader changes (Travel with
  them rejoins). Two leaders: the lowest client id. Not in the co-op campaign nor arena matches.
- **Squad missions** (the user's request 2026-11-30: "a lot more missions that work with co-op, also solo, push players to
  play together, larger ones, the bar missions are very short"): 29 long bar missions in the base content
  (`Resources/GoF2Base/events/<name>.gof2mission.bytes`, found by `BaseContentSource.Missions` (`Resources.LoadAll`, no
  list to keep); read through the base
  content like a mod's, so single player's bars offer them too, and a session's), 1 to 6 pilots, 15-30 minutes, several
  stages each: The Long Haul (a convoy across Mido and Magnetar, a raider chief), Siege Breakers (five waves and a pirate
  flagship at the station, garrison ships beside you, respawns), The Black Box (hack three hulks, a Vossk ambush, a
  wormhole to the culprit), The Red Baron (an ace chased through three systems, a surrender vote), The Lost Patrol (four
  pilots to find by their beacons and lead home, paid per pilot saved), Behind the Lines (burn Vossk supply freighters,
  then escape or kill the dreadnought), The Smuggler's Run (forged papers, a customs vote: papers, bribe or run, a
  double-cross), The Gauntlet (seven rounds, a scoreboard, the champion), Nest of Vipers (three defence rings, a fuel
  depot to hack, the warlord), The Envoy (an unarmed envoy flying beside you, an assassin wing, a bribe vote), Ace Hunters
  (three aces in three systems in any order: a squad can split up), Salvage Rush (eight drifting pods against scavengers
  who take one every 40 s), Rock Hounds (guard a mining barge for five minutes), Breakout (cripple a prison transport,
  scoop six escape pods, escape the warden), Hot Potato (a timed courier relay through three drops), Through the Looking
  Glass (a rift to `randomstation()`, three anomalies, the rift home), Turf War (pick a gang in a standoff; the pirates
  double-cross); 2026-11-30, twelve more: Blockade Runner (three freighters through two Vossk pickets and on to Dekato, paid
  per freighter that arrives, `saved * 15000`; a vote: the medicine to the colony or sold), Fuel Run (a tanker to a
  stranded Terran battleship, three minutes of pirate waves while it pumps, the tanker home), Eyes in the Dark (three
  survey points held within 6 km for 40 s each, in any order: a squad splits them by role; Void hunters at each, then the
  Watcher), Silent Hunter (four named freighters, one hides a Vossk spy: the team's locks, `scanned(<name>)`, unmask it,
  shooting a wrong one fails; the spy's ship runs for the jump point), Signal Fire (two relays far apart, a raid on one
  each minute for four: a squad holds one each, alone you fly between; paid per relay left), Highway Robbery (a pirate
  fence's job in Magnetar: a Terran payroll convoy, the police after two minutes, escape to Var Hastra; paid per
  freighter cracked, Terran standing -10), Pilgrim Fleet (five unarmed Nivelian pilgrim ships through three Void
  attacks, paid per ship that arrives), The Hive (a Vossk drone carrier launching more drones every 30 s while it lives,
  a bonus for a kill within 3 min of its spawn), Evacuation (four batches of shuttles from a station under a Vossk
  battleship, paid per shuttle out, a bonus for sinking it), Prison Riot (the warden's shuttle home through convicts in
  stolen fighters, then the rest of them; the ringleader's surrender is a vote: alive for standing, dead for a bounty),
  The Twins (two aces at opposite ends to kill within 30 s of each other: else the survivor runs for the jump point;
  roles split them), Ambush Alley (keep a decoy freighter alive 75 s until a hidden Navy wing springs the trap, then the
  Gutter King).
  Written by generators (`Reference/tools/missions/squad/<key>.py <events folder>`, `mlib.L` takes the
  14 languages in order), checked by `BaseMissionTests`; `GOF2_MISSION_SAMPLE=a,b` in the Editor's process makes
  `EveryMissionOpensWithoutAnError` open those instead of the day's 15. Squad design: a `fight` spawns its ships in every team pilot's game in that orbit (enemies scale with the
  squad), a one-off ship (a convoy, a boss, a hulk) is spawned for `@r[orbit=<station>]` (one random pilot there) so the
  squad shares it, hulls take `players` (`"hull": "2.5 + 0.75 * (players - 1)"`); a station variable in a condition is
  written in braces (`inorbit({st})`: a bare word is read as a station's name). The offer's `startsWhen` gates single
  player by rank. **Every pilot gets the whole reward, +10 % per squadmate** (`EventRunner.SquadBonus`,
  `EventRun.SquadFactor`: up to 8 pilots; until 2026-11-30 a mission's reward was split across the team, which paid a
  squad less than a pilot alone), and in a session renown (share / 250, at most 2 500) and merits (share / 12 000, at most
  25) by the share (`EventRun.Complete` -> `NetCareer.Reward`); the lounge says so (Extra `mpEventMissionRewardEach`).
  Texts per language inline (`{ "en": ..., "de": ... }`). **Up to 6 pilots** (2026-11-30). **Roles** (`[role=N]`,
  docs/notes/event-graphs.md): the missions give squadmates different jobs (a hacker and an escort, one pilot per lane or
  relay), always winnable alone (every role is the one pilot's; role lines guarded by `players >= 2`); `on died` lines and
  "nobody went down" bonuses where a mission has respawn points. **Squad report** (`EventRun.SquadReport`): a squad's
  mission completed, every pilot sees each pilot's score (the event's ships destroyed + its `points`, which the missions
  give for hacks, scans, rescues and role jobs) and times downed (`downs`, counted in `UpdateStats`), and the top pilot
  (best score, then fewest downs; a tie shares it) gets `EventRunner.TopPilotBonus` (10 %) of the share more. Tests `BaseMissionTests` (each compiles, the runner reads its
  script, it's listed), play mode `BaseMissionPlayTests` (Siege Breakers fought to the end solo and paid, the Long Haul's
  convoy under way, every mission's opening without a refused command). Not played with a squad yet.
- **Contacts** (`Data.Contacts`, `Contacts.cs`; the user's requests 2026-11-30: "reputation with mission givers that stay
  in a bar, higher reputation unlocks bigger missions and bigger rewards", "choose from a list with a difficulty
  estimate", "each giver a real person", "the ordinary bar agents mustn't get ignored", "not always the same missions, a
  taken one is gone, missions expire"): ten givers who keep a table in one bar, each with a file
  `Resources/GoF2Base/contacts/<id>.json` (`Contacts.Info`: id, speaker (`"<race> <male|female> <name>"`, the face
  `Career.MakeFace` seeded by `Contacts.StableHash(speaker)`, the same everywhere), name, bio, six greetings (one per
  reputation level), listIntro, noJobs, busy, farewell; translated copies `contacts/<lang>/<id>.json` with `"lang"`,
  picked by `Localization.Language`, else the English). A mission names its giver with `contact`, the level it needs
  with `replevel` and its gain with `repgain` (default 40 + 20 x level), and `difficulty` 1..5 (the writer's estimate).
  - **Reputation** per contact (`Session.ContactRep`, saved as `SaveData.contactRep`, `Contacts.Save` / `Load`, so a server
    profile keeps it): levels at 0 / 100 / 260 / 500 / 850 / 1 400 points (Stranger, Known, Trusted, Valued, Partner,
    Legend), +5 % of the reward a level (`BonusFactor`, paid on success), `rep(<id>)` in conditions. Single player too.
  - **In the bar** (`EventMissions.ContactPicks`): a contact's missions make one visitor, the contact; LoungeChat shows
    their greeting for the level, the jobs (title, ★ difficulty against the pilot's rank and squad, `DifficultyText`,
    each squadmate counting 3 ranks; reward; time left) and the picked job's offer; "Next job" cycles them.
  - **The job board** (`Contacts.Board`, `Session.ContactBoards`, saved): 3 jobs at a time (4 from Valued), drawn from what
    the reputation unlocks (higher levels likelier), each for 40-90 minutes; a taken job leaves at once (`Take`) and a new
    one fills its place at the next look; an expired one and the one done last don't come straight back.
  - **The breather** (keeping the ordinary bar agents in the game): after a contact's job they have nothing new for 30
    minutes (`StartBreather`, `BusyFor`, saved); every ordinary freelance mission (`Freelance.Succeed`, a squad's share in
    `NetMissions`) shortens every breather by 10 minutes and gives every contact already met +15 reputation
    (`WordGetsAround`).
  - **Finales for the whole server**: each contact's last job is also a world event (`contact_<id>` in
    `Resources/GoF2World/builtin.json`, kind `graph`, weight 1, at the contact's station: `WorldEventDef.station`), the
    mission run as a global event everyone joins; a graph event's presence counts in any orbit its ships fly in
    (`EventRunner.GlobalShipStations`) and its kills are points (`GlobalHasBatch`).
  - **The 100 contact missions** (`<contact>_<name>.gof2mission.bytes`, 10 per contact: two at each reputation level, rising
    from 30 000 cr / difficulty 1 to 350 000 cr / difficulty 5, items and standing beside the credits for the longer ones;
    each contact's ten tell one story arc in their voice, the last a fleet battle): Vance (Terran Navy, Mido; the lost
    battleship Resolute), Kroll (trade baron, Euclades; his ex-partner Lisk), Petrak (engineer; the carrier Meridian), Hask
    (bounty lodge; the Crowfather), Mendez (Lancer mercenaries; the Grey Legion), Vargo Ruz (Himo crime boss; the Iron
    Choir), Oyuun (Midorian surgeon, Teres; the Pale Hand), Ombra-Tal (Nivelian seer; the Hollow Choir), Kh'ressk (Vossk
    envoy), Sel-Imara (Nivelian archivist). Written by ten subagents from one brief, checked by compiling
    (`BaseMissionTests`) and every opening in play mode; not played through, alone or in a squad.
- **Money sinks** (the user's request 2026-11-30: "large money sinks, players have large amounts of money"):
  - **The war chest** (`NetWorldChest.cs`, `/world donate <credits>`, the World tab's buttons): a server-checked charge
    (`NetState.Charge` with a token from `NetWorld.TokenBase`, `ChargedRpc` -> `NetWorld.OnCharged`), 1 renown per 2 000
    cr (25 000 a week at most) and 1 merit per 250 000 cr; every 5 000 000 in the pool buys every pilot +10 % renown for
    2 hours in the sponsor's name (+50 % at most); the week's patrons listed (`WorldSave.donations`, `WorldPublic.patrons`).
    Operations may have a "fund" phase (goal kind `fund`, thousands of credits donated).
  - **Simulator training** (Career > Mastery & card): 75 000 cr x (mastery level + 1) for +250 mastery of the flown hull,
    five a day (`Career.Train`).
  - **Investing in a contact** (Career > Contacts): 250 000 cr x (reputation level + 1) for +60 reputation, once a day
    each (`Career.Invest`).
- **More for pilots together** (the user's request 2026-11-30: "check online for cool multiplayer features and see what
  would fit this game", ideas from EVE, Elite, Freelancer Discovery and Sea of Thieves; the gunner seat left for later):
  - **Nemeses** (`NetWorldNemesis.cs`, `/bounty [<number> <credits>]`): a pilot destroyed in space by anything but a player
    (the server polls each pilot's hull; a player's kill is noted by `NetState.DestroyedByRpc` -> `NetWorld.NotePvpDeath`)
    raises, 35 % of the time, three on the server at most, none where another event runs, a world event of the built-in
    kind "nemesis" (builtin.json, weight 0): no waves, only its boss (`pirate_boss`, named "<pirate>, Bane of <pilot>"),
    a day long; `WorldEventState.title` / `bossName` / `rank` / `hull` / `guns` / `bounty` override the def when published.
    Each further pilot it destroys there ranks it up (hull 1 + 0.35 x rank, guns 1 + 0.15 x rank, +25 000 cr). It comes
    back each time a pilot finds its orbit (`NetOrbitWorld`: a nemesis ignores `bossSeen`) and is won only when its ship
    is killed (`bossDown`), not when it vanishes with an empty orbit. Only its hunters are paid (points > 0), the bounty
    split by points; escaped: the bounty goes to the war chest. Bounties are charged like donations (the charge's
    `target` is the nemesis's event id, `BountyPaid`; 5 000 cr at least). The banner skips nemeses.
  - **Faction bounties** (a Discord suggestion, 2026-12-01; rules `Data.FactionBounties`, server `NetWorldBounties.cs`,
    session rule "factionbounties", `-nofactionbounties`, `Settings.FactionBounties`, on): the server counts the ships of
    each great race (Terran, Vossk, Nivelian, Midorian; not pirates, the Void, Specters or mods' races) a pilot destroys:
    every NPC kill reaches it as its `NetProxy` status turning dead with a killer (`NetWorld.NoteRaceKill`; the owner's own
    kill, or a player who hit it within 15 s; none in an arena match). With 10 kills and standing -71 or below toward
    that race (`Standing.TowardWith` on the `NetPlayer`'s synced axes and signature) the race posts a bounty: 20 000 +
    2 500 a kill + 1 000 a point below -71 (400 000 at most), +2 500 for each further kill while it runs; announced to
    everyone, told to the target, published in `WorldPublic.wanted` ("name|race|credits|end": the pilot card and the
    Pilots tab show "Wanted (race): N cr"; `/bounty` lists them after the nemeses). A player who destroys the target
    (`NetState.DestroyedByRpc` -> `NetWorld.OnPilotKilled`) is paid it (`Pay`: credits, offline later) and +3 standing with
    the race (`Order.Standing`); the bounty clears, and the kills count again from 0. It lapses after 2 h, or when the
    target's standing rises above -50 (online). No payout to the target, a squadmate, a killer the race counts as an enemy
    (-71 or below), or the same killer on the same target again within 24 h (two friends taking turns). In memory for the
    session (not in world.json). Off (`SessionRules.FactionBounties` = 33 554 432, the Session settings window's row):
    vanilla, `FactionBounties.On` false: nothing counted, posted, paid or announced, the posted ones dropped silently
    (the wanted list empties). Tests `FactionBountiesTests` (`OffIsVanilla` the off case). Not tested with two games yet.
  - **Hot cargo** (`NetWorldHeist.cs`, world event kind "heist", builtin `hot_cargo`, a skirmish pick): a pickup orb
    ("Hot cargo", `NetAdmin.Pickup` run by the server) 2.5 km from the first pilot in space there; within 150 m a pilot
    grabs it (the server keeps the carrier, `OrbitScale.ToGame(p.Position)` against the cargo's game coordinates); the
    carrier's orbit is published (`WorldEventPublic.carrierStation`, `NetWorldClient.RunningAt` finds the heist there) so
    the pirates hunting it spawn wherever it is; destroyed or gone: it floats free where last seen; docked at any other
    station: won (the carrier +20 points, squadmates +5). Players joining later don't see an orb placed before they came.
  - **Alliance bonus** (`NetWorld.EndEvent`, Sea of Thieves' lesson): two or more crews (a squad, or a pilot alone,
    `WorldEventState.squads`) scoring in the same world event: +20 % for all of them, said in the end announcement.
  - **Records** (`NetWorldRecords.cs`, `/records [board]`): an event graph's `record <players> <board> <value> [high]`
    (`NetAdmin.Record`; a `command` step) enters each pilot's time (lower wins) or score; the server keeps each board's
    ten best (`WorldSave.records`, "board|key|name|value"; in memory without profiles), announces a new server record;
    single player keeps the pilot's own best (PlayerPrefs `gof2.record.<board>`).
  - **Void rifts** (`void_rift.gof2mission`, Dr. Ines Kowal, the squads' bar mission; EVE's Abyssal Deadspace): a vote
    picks the tier (Calm I .. Abyssal IV), a wormhole into the Void, three pockets of Void ships (more with the tier, the
    pocket and the pilots; tier 1-2 healed between them) against a timer of 330 - 30 x tier s: collapsed, the squad is
    sent home (tier IV: destroyed) and the mission fails; cleared: 25 000 x tier² cr each, the time on
    `Void_rift_tier_<n>`.
  - **Time trials** (`time_trial.gof2mission`, Race Marshal Dario Reyes; a squad flies it as a relay, any of them taking
    a gate, on its own `_squad` board): one of three courses of six pickup gates
    in front of the station (game coordinates, `distance(@team, x, y, z) < 3000`), the clock from gate 1, a quiet orbit;
    a missed gate (90 s) fails; up to 30 000 cr less 100 a second; the time on `Time_trial_<course>`. No ghosts yet.
  - **Market orders** (`NetWorldMarket.cs`, `/market [sell <item> <amount> <price each> | buy <number> [amount] |
    cancel <number> | all]`, docked): sell orders kept in `WorldSave.market`; the goods and credits move through the
    trades' payment step (`NetState.TradePay` / `TradeDeliver` with ids from `NetWorld.MarketIdBase`; `NetTrade.Paid`
    hands those to `MarketPaid`; a late payment goes back). With profiles the goods and credits move in the saved games in
    one journalled commit (`NetWorld.Settle`, 2026-12-24; the paying game uploads just before it answers), so goods the
    saved game hasn't can't be listed. The orders are in the same journal (`MarketTarget`: the market after the commit;
    `WorldSave.marketCommits` makes a replay after a crash count once and leaves the rest of world.json alone). The
    seller gets 95 % in the buyer's commit, online or not (one without a saved game through `Pay`), the 5 % a money sink;
    ten orders a seller; a purchase holds its units while the buyer's game pays (20 s). Tests: `ServerSettlementTests`.
- **On screen**: `WorldBanner` (the flight HUD's top: the next / running battle with its kills; the station: also the
  operation's goal and the victory bonus), the star map's marks (`StarMapOverlay.WorldMark`: an orange ⚔ at a battle,
  a blue ★ at the operation's station), rank-ups.
- Tests: `CareerTests`, `WorldDefsTests`, `ContactsTests` (edit mode); `WorldEventSessionTests` (play mode: host, the tabs build, a battle
  built by the authority with its allies, won by destroying its enemies, paid, the server's bonus). Not tested with two
  games yet (assists, squad kills, open squads, travel lead, the radio's chat, pilot cards of others).
