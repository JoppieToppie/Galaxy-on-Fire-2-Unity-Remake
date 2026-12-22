# Bar and freelance

Notes moved from `CLAUDE.md` (its index lists every notes file). Code comments citing `CLAUDE.md "<section>"` mean the section or bullet of that name here.

## Bar and freelance (agents, chat, missions, blueprints, wingmen, Status)

Research: `Reference/research/freelance_missions.md` (agents, offers, mission generation, chat texts, missions in space,
delivery), `lounge_ui.md` (the HD lounge UI, portraits, lounge voices, ticker, Missions and Status windows, medals),
`blueprints_mods.md` (+ `Reference/tools/blueprints/blueprint_table.py`), `wingmen_wanted.md` (+
`Reference/tools/wingmen/wingmen_wanted.py`); `Reference/tools/missions/mission_tables.py` (Python port of the
generator).

- **Agents** (`Agent`, `AgentGenerator`): `Generator::createAgents` per station when it isn't among the last 3 visited,
  kept on `StationStock.agents` and saved: 3-5 visitors (story agents from `agents.json` once campaign > 16, generic
  ones: 20 % any of 8 races, offers mission 46 % / small talk / item / purchase / wingmen, one wingman offer per bar, 35
  % diplomats for hostile races, 1 % a 10x mission; the 10x and the step-23 AB-1 seller are the Android build's, the
  iOS 1.1.19 build has neither, so the Default economy skips them), names from `names.json`, portraits `ImageFactory::createChar` (the
  generic sets draw through `Portrait.Show`). Nobody in the supernova system's lounges (`Status::inSupernovaSystem`,
  system 27 before campaign 0x9e: the evacuated Ginoya stations; a save's kept visitors there are cleared on docking,
  `Shop.EnterStation`); remake, the same stations (`StationLevel.Evacuated`) have no parked ships, hangar traffic or bar
  flybys either. At index 24, launching from Thynome (10) leaves index 23's AB-1 Retractor seller with nothing to sell
  (`ModStation::OnTouchEnd`: setEvent(1) + setOfferAccepted, 858; `StationLevel.Launch`). Missions: `createMission`
  (target rules, every type once before repeats, difficulty, reward `(int(d/10*5500)+1500)*(dist/1200+1)` per type +
  `10*level^3`; remake mods, a Discord report 2026-12-01: `GenerateStationIndex` never picks an orbit without docking,
  stations.json orbit `"station": false` / `"nodock"` like the GoF3 systems' planets, nor a mobile station; a passenger
  mission from a roaming station's bar in such a system sent the player to a planet with nothing to dock at; standing
  bonus recomputed at every chat; the taken mission pays the bonus its chat promised, whatever
  the standing is by then, like the original's stored Mission bonus: `FreelanceMission.promisedBonus`, set by
  `Freelance.Accept`, a player's report; older saves recompute).
- **Lounge** (`LoungePanel`, `UI/Station/Lounge.uss`): one visitor billboard per agent; plates over them (race until
  talked to, then name + role; remake: always shown) and a visitor list (remake, for keys / controller); tapping opens
  the chat (`LoungeChat`): the original's texts (greeting, intro, offer, reward line, question), HD answers (green Okay
  / red No thanks + Let me see it or Show it on the map + What's the risk?; No thanks closes; a single Okay for closing
  lines), deals: the original asks again in a ChoiceWindow (865 / 866-873 / 885); remake: Okay is the deal, the station
  dialog only asks when it warns (864 the current mission discarded, the Extreme up-front costs, the multiplayer squad;
  `LoungeChat.ConfirmWarning`; the dialog is opaque: the 0.93 panel let the chat text read through it), checks 337 / 338
  / 203 / 785 as messages, one lounge voice greeting per chat (`LOUNGE_eng/deu` in the story assets;
  `SpaceLounge::getSoundId`: the plain GENERIC greeting for an accepted offer, and remake for every opening with nothing
  left, `LoungeChat.offerSpent`: a Kaamo mechanic's upgrade is per hull, so the agent is never accepted and voiced "I
  have something special" over 858, a player's report 2026-10-24). Diplomats rehabilitate (±35), coordinate sellers
  reveal the system (the map opens on it), blueprint sellers unlock (remake, free play only: the blueprints only story
  steps unlock, Khador Drive / Disruptor at Var Destro 105 and Gamma Shield II / Chromo Plasma at Quineros 107, are sold
  by a generic visitor at 1.5x the item's max price until known, `AgentGenerator.AddStoryBlueprintSellers`; remake: a
  seller whose blueprint is already owned, e.g. Sao Perula's Liberator after step 58, has 858 "nothing left" instead of
  selling it again for nothing like the original, `AgentGenerator.StoryAgent`), mod sellers mod the hull.
- **Freelance** (`Freelance`, one mission at a time, `Session.FreelanceMission`): Courier loads Secure Containers (116,
  unsaleable), Passenger needs cabins; docking delivers Courier / Passenger / Purchase / Stolen goods / Informer (the
  client's message, payout with the 1 000 001 guard, standing +5, missions completed +1, sound 36). The target orbit of
  a space mission is built by `FreelanceOrbit` instead of the traffic: Defense, Protection, Recovery / Salvage (EMP the
  Hijacker: its container drops for the tractor beam, then deliver it; the Hijacker's and the Informer's lock plate
  reads their name alone in red, like a Most Wanted criminal's, `Target.plateRed`, `Radar::drawCurrentLock`'s 0x64b /
  0x67f), Pirate hunting, Wanted, Junk removal (121 s, HUD countdown; gone once the mission is over, #46), Escort,
  Intercept, Challenge (score vs the rival; an odd number of pirates, i + 3 or i + 4, so the kills never tie: a tie is
  the rival's; remake, a player's suggestion 2026-10-30: the rival remembers the result, `Agent.challengeResult` set by
  `Freelance.RecordChallenge`, and at the bar says one of four lines about it, `challengeRivalLost0-3` /
  `challengeRivalWon0-3`, where the original repeats 859 "See you outside" after the contest too); briefing, success / failure messages; remake waypoint to the enemies (lockable, its own marker on the
  lock plate; it blocks no other lock). A mission orbit (the level mission Status+400) refuses docking, the gate, planet
  jumps (the autopilot's too) and the Khador Drive with 525 until the mission is won or failed, except Courier
  (`Freelance.BlocksTravel`, `MGame::dockEvent` / `Radar::draw` / `MGame::UseKhadorDrive`); the story's level missions
  refuse the gate too. Informer orbits skip the "He's back!" alarm and the remake's pirate events (a player's report: a
  pirate's death there spoiled the mission; their ships, `SpawnSpec.pirateEvent` incl. `EventGuard`, never count in
  `Traffic.OnShipDied`) (`TrafficPlan.InformerOrbit`; a spoiled Informer gets the normal traffic). Killing the spy
  alarms its race like any friendly fire (the original). Options > Gameplay "Informer missions"
  (`Settings.InformerOriginalRule`): Remake (default) = other deaths after the spy's no longer count; Original = any
  other death before docking fails it (`PlayerFighter::update` 0xf1c8c checks only +0xf1). Stolen goods' markers
  (`Freelance.MarkedStation` / `MapStation`: the star map, Show on map, the HUD): only the system until the documents
  are aboard, then the client's station (the original marks the documents' station from the start). Escort attackers
  (case 9) are always-enemy at a random waypoint of the route, the freighters of the client's race (Terran past race 3);
  without it they showed as friends while killing the convoy. **Sleepers** (`NpcShip.UpdateSleep`,
  `PlayerFighter::update` 0xf19b8 / 0xf2750): a hostile one wakes only on the player (or the steered Liberator) within
  +-25 000, or within +-detectRange (default 50 000) unless the player is cloaked; other ships never wake it (the rival,
  the convoy and wingmen woke them early); a non-hostile one on its target within +-detectRange; fixed objects and
  freighters on any enemy within +-50 000 (`PlayerFixedObject::update`). Courier / Passenger cargo draws pirate escorts;
  the Informer orbit has its spy (1663). Story step 13 is completed by three freelance missions (remake, #196,
  `Story.StepThirteenMissions`, as players remember the original; the binary's `nextCampaignMission`: one). EMP
  weapons now drain NPC EMP.
- **Stolen goods** (#113): the original marks the agent's station from the start (`Mission::getTargetStation`), and players
  went back there looking for the documents; remake: no marker until the documents are aboard, then the client's station
  (`NavigationView.IsFreelanceTarget`, `Freelance.HasDocuments`), and the target's shop gets no new set while they are
  aboard. A mission orbit's waypoint goes as soon as its mission ends however it ends (discarded, another taken, the
  squad), not only through its own dialogs (#48, `FreelanceOrbit.routeCleared`).
- **Recapture missions** (remake, a Discord suggestion "Capture missions", 2026-12-01; `Data.Recapture`, type 16
  `MissionType.Recapture`): pirates hold a hijacked capital ship in the target orbit; shoot down every turret and its crew
  takes it back. A per-game rule of its own, one of the remake extras (`SavedGameRules.Recapture` ("recapture"),
  `Settings.RecaptureMissions`, "Recapture missions" on the new game's rules page and the Saves page; the user's rule
  2026-12-01: off, the game plays as the original: no type 16 and not one draw more in the freelance roll,
  `RecaptureTests.WithItsRuleOffTheFreelanceRollIsTheOriginals`), checked in `Recapture.Offered` from
  `AgentGenerator.CreateMission`. Offered only with it and the Capital ships rule (`Settings.CapitalShips`, its turrets
  and escorts), in single player, from campaign 0x20 (the original's big battle step): `Recapture.OfferPercent` 10 % of the generated missions
  (`AgentGenerator.CreateMission`, outside the used-types rotation). The ship (`FreelanceMission.good` = SpawnSpec's
  capital kind): the Terran battleship; the carrier past step 0x67 at level 6+, the Vossk battleship past 0x8c at level 12+,
  each allowed one equally likely (`Recapture.Kind`). Reward 60 000 (x1.25 carrier, x1.5 Vossk) + the usual 10 x level^3,
  no distance factor, the standing bonus as usual; difficulty 8 / 9 / 10 (the risk line). The orbit (`FreelanceOrbit`
  case 16, `TrafficPlan.AddHijackedCapitalShip`): the enhanced capital ship in its usual box in front of the station,
  hull, turrets and escorts all pirates (one race, so `ConnectPlayers` sets none against another) and always enemy, the
  escorts pirate fighters (the Vossk battleship's turrets then fire the non-Vossk turret gun, NpcShipTurrets' race rule).
  Won when every turret is dead with the hull standing: the hull gets its race back and turns neutral (`alwaysNeutral`),
  its crew radios (`Traffic.RaceRadio`, `recaptureRadio`), then the usual success dialog and payout. Failed when the hull
  dies, or when the orbit is left first: no travel block for this type (`Freelance.BlocksTravel`), the orbit's OnDestroy
  marks the mission `failed`, the next docking shows the failure (`Freelance.CheckDocked`) and a return builds nothing.
  Texts `missionRecapture`, `recaptureOffer` / `Briefing` / `Radio` and the three ship names. Debug page (Cheats):
  "Take a recapture mission here" (each press the next ship; turns both rules on), then launch. Not in
  multiplayer (the hijacked ship isn't a squad's mission ship). Tests `RecaptureTests`.
- **The remake's own bar missions in single player** (#432, 2026-12-22: a 40 000 job in the first lounge beside the
  original's 2 000 ones, eight visitors where the original has 3 - 5): `EventMissions.Offers` offers a GoF2Base mission
  (`MissionInfo.baseContent`) only once its reward is within `EventMissions.ProgressCap` (4 000 + 20 x rank^3 before
  campaign 16, 15 000 + 20 x rank^3 from then on and in free play: none in a new game, 35 000 at rank 10, nearly all at
  rank 20), and at most `MaxRemakeOffers` (2) of them in a bar, the pick kept per bar for `OfferSeconds`; a contact (one
  visitor, `ContactPicks`) has the reward gate only, the mission running now is always offered. Mods' missions keep their
  own "starts"; multiplayer is unchanged. Tests `EventBarMissionOfferTests`.
- **Missions window** (`MissionsWindow`): Story and Freelance side by side, Show on map (`StarMapMode.Mission`: view
  only, centred on the target, story / freelance icons; like the original it doesn't program the autopilot: the
  station's Map does), Discard (418). The story text is every step's objective (`MissionsWindow::init` 0x17a604:
  DAT_00258f68[index] below 0xa4), hidden and empty missions too (step 13's "find work in the Space Lounge" before the
  convoy); the map button only for a visible mission with a target. The pause menu's Missions page the same. Remake: a
  "Pirate activity" tab beside Most Wanted (see "NPCs and combat", Pirate activity board). Remake (a player's suggestion
  2026-11-03): on those two tabs Show on map sits right under the details' text at its left edge
  (`.missions-scroll--fit` / `.missions-footer--under` in Lounge.uss), not in the panel's bottom-right corner; a long
  text still scrolls with the button in view. The Missions tab keeps its buttons bottom-right.
- **Blueprints** (`Blueprints`, the hangar's Blueprints tab 272): 25 products keyed by item (items.json ingredients),
  paid autocomplete is opt-in through Options > Gameplay "Blueprint autocomplete" (`Settings.BlueprintAutocomplete`,
  off by default, reset with the Gameplay tab). `Blueprints.CanAutocomplete` gates its row and activation; a mod's
  `autocomplete: false` still forbids it even with the option on. Prices and manual ingredient supply use their existing rules.
  per-ingredient progress, production station (first investment; 212), 200 $ per unit shipping from another station
  (288; volatile 204 / 209 refused, 289), 210 / 223 need gate routes (528), Autocomplete `int(qty*maxPrice*1.25)` (iOS 1.1.19, the Default economy: `int(max(remaining value, qty*maxPrice)*1.4)`; 210:
  2 000 000 + the rest's value), a finished run to the hold (211) or waiting at the production station (210, collected
  on docking, 213; remake, a player's report: a finished run left the old Autocomplete row selected on the Shop tab,
  and A autocompleted 'blueprint -1' for 0 $ into an '#item-1' in the hold; selecting no longer commits, below).
  Unlocks: lounge sellers, campaign steps 34 / 58 / 72 / 104 / 141 with pre-invested ingredients. Remake (a player's
  suggestion): a run finished or autocompleted at its production station whose product has a free slot
  (`Hangar.OffersMountAfterBuild`: no swap, no commodity, not a secondary that joined its mounted stack) asks 211 +
  "Mount it now?" (`HangarWindow.Finish`); Yes mounts it (208) and shows the Ship tab, No leaves it in the hold.
  - **Making blueprints** (PR #166, a contributor's rework, fixed 2026-10-28): at the production station (or the first
    unit, after 212) ADD puts the units in at once; at another station they wait with a FREIGHT badge (`bpFreight`)
    and are shipped (288) on FREIGHT, Complete, a tab switch, Back or closing the hangar (`ReadyToClose` asks as the
    original's readyToClose did). A refusal (289, too little money) or No puts them back in the hold, so the next tab
    switch doesn't ask again. A full blueprint waits for Complete (`bpComplete`); the view stays on the blueprint for
    another run (it went to the Shop tab / the blueprint list). 211 / 210 stay the original's dialogs.
  - The actions under the ingredients: 185 Shop (186 at the owned club: that tab, the recipe's goods with a cyan edge
    and their recipe amount `bpRecipeAmount`), Autocomplete (195) and Complete. Each is a row of its own
    (`RowKind.ShopLink` / `Autocomplete` / `Complete`): up / down reach it, Enter / A does it, a click selects and does
    it (the PR's click-only labels left controller players unable to finish a run). X / the left arrow is TAKE; the
    hint row says TAKE / ADD in the ingredients view (`HangarWindow.EditingBlueprint`).
  - **TAKE** (`Blueprints.Withdraw`, remake only: BluePrint has addItem and complete, nothing that removes): staged
    units first, then at the production station only the player's own (`BlueprintState.playerUnits`, counted by
    `Invest(..., byPlayer: true)`), never the story's pre-invested goods (the owner's decision: thousands of plasma at
    112, 50 Void Crystals, 10 Hypanium, 5 Microchips could otherwise be taken out and sold). moneySpent goes down by
    what those units added (`playerSpent`), not today's price, so it can't reach 0 while goods are still in; all taken
    out, the blueprint is unstarted again (station -1). Saved with the game; a save from before has 0 per slot. The
    200 $ shipping is not refunded. Produce / ResetAtStation clear the share (`BlueprintWithdrawTests`,
    `BlueprintSaveTests`).
  - **At the owned Kaamo Club** (remake, a player's wish, 2026-10-18: no trips to the Store tab and back): ADD takes an
    ingredient from the hold, then from the storage (`Hangar.BlueprintSupply` / `TakeForBlueprint`); the row's left
    amount and the trade box ("SHIP + STORE") count both, the badge reads "STORE | n t". TAKE still goes to the hold;
    staged units a freight refuses go back to the hold and, without room, to the storage (`ReturnFromBlueprint`).
    Add all is the held ADD arrow (`HeldTrade`, the owner's choice of 2026-10-21 over separate buttons).
- **Wingmen** (`Wingmen`, `Traffic.SpawnWingmen`, `NpcShip` wingman mode): spawned next to the player in every orbit
  (model seeded by the name length, 600 hull, unarmed in a Challenge), formation slots, attack the first hostile ship;
  the flight menu's Wingmen entry (306) gives the commands 307-311 (fire at will, attack my target, secure next
  waypoint, laser / EMP blaster); a dead wingman leaves the contract; the 10-minute contract runs while flying, goodbye
  313 at the next docking. Remake mods (2026-11-05, after GoF3's wingmen): a mod crew's ships (wingmen.json,
  `Session.WingmanShips`), a hull's wingman device and the crew's radio lines: docs/notes/mods.md "Mod wingmen".
- **Crew** (remake, the user's design 2026-11-29, per-game rule `SavedGameRules.Crew` "Crew", off = the original's bar
  wingmen only; a Remake extra on the New game page; in a session the session rule "crew" instead, on by default, `-nocrew` (2026-11-30, the
  user's request: the crew fly as the player's wingmen, which every game already sees)): pilots
  kept from the bars (`Data.Crew`, `CrewMember`, `Session.CrewMembers`, saved `crew` / `crewLost`).
  - **Places**: `Crew.MaxSlots` 3, the original's most (Level::createWingmen: an agent and 0-2 friends), shared with the
    hired guns (`Session.Wingmen`; their offer is refused without room, `crewFull`).
  - **Bars**: `AgentGenerator.AddCrewOffer`, in about one bar of four from step 16 (not the Kaamo Club), a visitor
    `AgentOffer.Crew` (13) in a small talker's place, level = the player's minus 0-3 (`Crew.OfferLevel`), price
    `Crew.HirePrice` (15 minutes' wage + the first 30 minutes). "Let me see it" shows their ship; `Crew.FromAgent` builds
    the same pilot from the agent each time (seeded by name, station, level): skills 1 each + 2 + level / 4 points, a hull
    of 10 000-60 000 credits (or a mod crew's, wingmen.json `crewChance`), one gun of tech 2 + level / 6 (two from level 6,
    E2 Exoclad from 10).
    Cached bars from older saves or before enabling Crew receive their one eligible roll too (#403), without replacing
    their other visitors. `StationStock.crewOfferChecked` persists a losing roll as well, so loading cannot farm recruits.
  - **Pay** by flight time only (`Crew.Tick` from `Traffic.TickCrew` in `SpaceLevel.Update`): `WagePerMinute` =
    (81.6 + 0.128 L^3) x difficulty (0.8 / 1 / 1.25 / 1.6) x (1 - loyalty: 2 % an hour flown together, at most 25 %),
    ~8 % of an hour of missions at that level (`Reference/tools/crew/crewsim.py`); contract extensions of 60 / 120 minutes (10 % off).
    Unpaid, they stay off the flights and wait `GraceMs` (2 h of flight), then leave at a docking (`Crew.Leave`: the ship
    to the Kaamo Club when owned and none of its type is there, else ship and gear sold at half price);
    `StationMenu.CheckCrew` says it (and "a few minutes left" under 5).
  - **Levels** on the player's scale (`Session.RankStartXp`), never past the player's: a kill +1, the player's kill while
    they fly +0.5, a flight minute +1/4. Each level: a skill point to the skill used most since the last (kills /
    hits taken / break-offs) and one at random, each skill at most `SkillCap` 3 + level / 2 (10 from 14), so a pilot
    raised from level 1 ends near 10 / 10 / 10 while a bar hire of the same level has a few points. Titles by time
    together: Unknown, Rookie (1 h), Regular (3 h), Veteran (8 h), Old friend (20 h).
  - **In flight** (`Traffic.SpawnWingmen` after the hired guns, `NpcShip.MakeCrew`, NpcShipCrew): their own ship;
    hull `Crew.Hull` = an NPC hull of their level + 2 x (the ship's armour + the plating) x piloting (up to 1/0.75), at
    least 300; shield 2 x the mounted one's; one gun of the best mounted primary's look with the sum of the primaries'
    damage a second at gunnery's 50-80 %, the first secondary likewise; nerve 3+ breaks off below 15-45 % of the hull and
    mends 1 %/s to 60 % (`crewAway`). A fourth formation slot below the player. A weapon mod (28, Overdrive /
    Overcharge) scales their primaries as the player's (`Crew.Primary`); their turret items (8) sit on their ship's
    turret mounts (`Crew.Turrets` -> `SpawnSpec.turretItems`, `NpcMountedTurrets`, aiming at what is hostile to the player
    while they don't hold fire, break off or haul). Their other equipment: see "Their equipment" below.
  - **Holds** (the user's choice 2026-11-29, after a shared hold: each ship's own): `CrewMember.cargo` (saved), its size
    `Crew.HoldOf` (the ship's cargo, hold upgrades, compression). What they mine or collect goes in (`Crew.AddToHold`,
    `Crew.TakeLoot`: a crate's loot as far as it has room, the crate's race minding as for the beam), their launcher
    reloads from it; when they die it drops by the Gameplay option "Crew cargo on death" (`Settings.CrewCargoDrop`: all
    as crates, half of each stack rounded up (default), or destroyed; `Crew.Dropped`, `NpcShip.SetLoot` then
    `DropCrate`: a crate a kind), the rest lost (`Crew.Died` returns those tonnes: "Lost with {name}: n t"); leaving, it goes to
    the Kaamo Club storage with the ship, or is sold at half price. The player's hold (`Shop.MaxLoad`) stays their own.
    Moving goods: the Crew screen's HOLD opens the hangar's Store as their hold (`HangarWindow.BeginCrewHold`,
    `Hangar.TransferTo`: a storage, TAKE to the player's hold, STORE to theirs as far as it has room,
    `Hangar.Result.HoldFull`; the only tab; closing returns to the Crew screen). Its "With" button (more than one pilot)
    steps the other side through the player's hold and each other pilot's: `Crew.SwapCargoWith` puts that pilot's hold
    in `Session.Cargo` meanwhile (`Shop.MaxLoad` = theirs, `Hangar.Buy` minds its room), `EndCargoSwap` on closing,
    launching or a save (`Crew.WithPlayerShip`) puts the player's back.
  - **Missiles**: their mounted launcher's rounds (`ItemStack.amount`) count down per missile (`Gun.Fired`,
    `NpcShipCrew.CrewMissileFired`), reload from their hold (`Crew.ReloadSecondary`), and with none left they fire no
    more this flight ("{name} is out of {item}."). The flight menu's "Crew: hold missiles" / "use missiles"
    toggles the pilot's `CrewMember.holdMissiles` (saved; Steer then fires the gun instead).
  - **Orders**: they are wingmen, so the flight menu's Wingmen entry (306) commands them with the hired guns (307-311);
    with crew flying it also has their own (`Crew.OrderFormUp` / `OrderMine` / `OrderCollect`, commands 4-7; hired guns
    keep their order): Form up (formation, no attacks), Mine asteroids (needs a drill on their ship, `Crew.Drill`, else
    "{name} has no drill mounted."; the nearest rock within 2.5 km of the player, one pilot a rock, slowing in and holding
    still at `scale x 2500` units + 60 m (`crewPace`, Steer's top speed), a tonne of its ore into their hold every
    `Crew.MineTickMs` (4 s - 250 ms per drill tech level, at least 1.5 s), `Crew.RockTonnes` (D 6 .. A 15 t) then it breaks
    up as a mined rock (no crate), +1 XP; not counted as the player's ore) and Collect cargo (the nearest free crate within
    2.5 km, reached within 90 m: its loot into their hold, `Crew.TakeLoot`; not a steal's or a mission's). An enemy within 1.5 km: they fight first, then go back to work;
    their hold full or nothing left: they form up and the HUD says why (NpcShipCrew.UpdateCrewTask).
  - **More orders** (the user's request 2026-11-29 "add all"; `NpcShipCrewOrders`, commands 8-14). The menu starts with
    a row a pilot: "All crew", then "name · what they do · load / max t" (`NpcShip.CrewStatus`); a row picks the
    addressee (`Crew.OrdersTo`, not saved; "› " marks it), the orders below go to that pilot alone (Traffic.CommandWingmen).
    The lock plate shows a locked crew ship's doing too (`Target.PlateStatus`). The lock fills an order where it fits
    (`StartCrewOrder`): Cover (a locked friend, another crew ship or a freighter, else the player; the menu says "Cover
    {name}" / "Cover me"): the hostile ships going for it first (`Threat`: their `target`), else any within 1.5 km of
    it, else formation on it (`FormUpOn`). Guard (a locked friend or object, else the player's spot at the order): hostile
    ships within 2.5 km of it, else waiting 400 m off it. Fall back (behind the player or the locked friend at 2.5x the
    slot's distance, no fighting, mending 1 %/s to full, then "patched up" and formation). Mine takes a locked asteroid
    first. Salvage: a derelict (`Settings.DerelictWrecks`; the locked one, else the nearest in the orbit), at it for
    `Crew.SalvageMs` (40 s - 2 s a piloting point, at least 12 s), then `WreckField.DerelictLoot` into their hold, what has
    no room in a junk crate; no blueprint (the hacking game's). Haul ("Sell their cargo at the station", only with a
    station, `Traffic.HasStation`): to within 1.5 km of the station's centre, "docked" there (hidden, invulnerable,
    untargetable) for `Crew.HaulDockedMs` 15 s while `Crew.SellHold` sells their commodities for the player as the
    hangar's SELL ALL CARGO (their missiles and gear stay; the owned Kaamo Club stores them), then back out to the order
    before. Mining with a full hold hauls by itself and goes back to mining. Docked, they take no orders; flying in, any
    order calls them back. Toggles, each pilot's own (`CrewMember.holdFire` / `holdMissiles` / `holdGear`, saved;
    `Crew.Toggle`: all hold unless all already do): hold fire (no attacks, formation, whatever the order), missiles,
    equipment.
  - **Their equipment** (the user's request 2026-11-30: "as if the player is using them, also make it visible";
    `SetupCrewGear` / `UpdateCrewGear`; held by the equipment toggle, a haul's docking or death, but the repair bot):
    the repair and transfusion beams (37 / 41) are the player's `RepairBeam` on their ship (`AttachCrew`): attr 55
    slots re-picked every 2.5 s within attr 53, the repair beam on the most damaged friendly ships, the player and the
    other crew ships among them (never their own), the transfusion on hostile ships while their own shield isn't full,
    filling it, its kills theirs (`CrewBeamKill`); beams 19092 / 19093 drawn from their ship, the loop heard from it
    (`Sfx.Place`: the one-shots' distance and side). Shield injector (43): attr 59 t Blue Plasma from their hold, 0.15 a
    ms, sounds 2258 / 2257 / 2259 from the ship. Emergency system (27, `Target.SaveFromDeath` = `CrewEmergency`): 1 hull,
    attr 41 ms out of harm in the player's `EmergencyBubble` with loop 1115, used up. Cloak (21, else the ship's
    integrated one): the player's `Flight.Cloak` rules (attr 38 Energy Cells from their hold, charge attr 36, attr 35 ms
    with the fades, the difficulty's cooldown, an EMP breaks it) and the Specters' look (`NpcCloak`, sound 30), engaged
    while a hostile ship is going for them (`Threat`) and they break off, fall back or are below 35 % hull (cloaked:
    off the radar and the lock, NPCs hold fire). Repair bot (15): `Hitpoints.Repair` at the player's rates. Not taken:
    the time extender (it slows the whole world), boosters and thrusters (NPCs boost on their own rules), scanners,
    tractor beams, gamma shields, collectors, mod devices. Tests `CrewTests.TogglesAreEachPilotsOwnAndFlipTogether` /
    `HaulingSellsTheirCommoditiesForThePlayerAndKeepsTheirMissiles` / `TheirWeaponModAndTurretsWorkAsThePlayers`; in
    flight the play-mode `CrewEquipmentFlightTests` (beams drawn, injector, cloak, bubble; screenshots `Temp/crew_gear_*.png`).
  - **Death** for good (`Crew.Died`, `CrewLost`): a cry at once over the radio, then a static line with a made-up hiss
    (`Traffic.CrewDeath`, `Chatter.now` / `hiss`, `UI.RadioHiss`), another crew member may mourn.
  - **Radio** (`Crew.Line`, `crew_<kind><i>`): kill, help, thanks, warn, level, mourn (each pilot two thirds of each
    kind by `voice`), death (8), static (4); one in three events (`Crew.Chance`), at most one every 45 s
    (`Traffic.CrewSay`), never over another line. A mod crew's ship speaks its wingmen.json lines first.
  - **Crew screen** (`CrewScreen`, `Crew.uss`; the user's layout 2026-11-29, replacing a hangar tab): the station button
    Crew under Status (with the rule on, enabled once the bars open), the root's `crew-open` hiding the side panel,
    Launch and the ticker. The places in a list on the left; a picked pilot's ship takes the pad (`Crew.BeginEdit` puts
    their ship, gear and mods in the flown ship's place; a hired gun's: a stand-in with nothing mounted), framed in
    the middle by Inspect ship's camera (`StationLevel.BeginInspect`, a fresh orbit per hull; no Inspect overlay or
    controls meanwhile), and their card stands on the right, clear of it: the pilot's (face, title, level bar, skills, kills, time together, pay and wage),
    then a SHIP section apart (its name, the hangar's ship rows without the price or empty slot kinds, the armour with
    the plating `Crew.ShipArmor`, its shield and fire power, the gear). A drag on the open middle turns the orbit, the
    wheel zooms (`crewDrag`, under the top bar).
    EQUIP SHIP (`StationMenu.EquipCrewShip`, `HangarWindow.BeginCrewEquip`): the hangar's Ship tab on their ship (mount
    from the player's hold; `Shop.MaxLoad` stays the player's hold, `Crew.Editing`), the Store sells to the hold and buys
    ships for them on trade-in; with the Kaamo Club owned (the user's wish 2026-11-29) "Keep" sends their old hull
    there too (not "Buy to Kaamo": that's the player's), and at the club the Store's stored hulls are theirs to take
    (`Hangar.UseStored` on their ship: their old hull, with its gear, takes the row; the player's passengers don't stop
    it; a hull of a type stored already can't take a row, 328, `Result.AlreadyStored`); Back / closing the hangar returns
    to the Crew screen. SWAP SHIPS WITH YOU (`Hangar.SwapWithCrew`, asked first): the player takes their hull with its
    mods and gear (the story's unsaleable items stay the player's, mounted first, SwitchTo's overflow to the hold;
    repaired), they take the player's with its saleable gear; each hold's cargo stays put. Refused with passengers
    (336), a lent ship (`Session.ParkedShip`), the same type, or a hold whose cargo wouldn't fit the other ship's
    (`CanSwapWithCrew`). So "give them my ship when I upgrade": swap, then buy the new one trading in their old hull.
    Tests `CrewTests.ACrewShipTakesAStoredKaamoHullAndLeavesItsOwnInTheRow` / `ThePlayerAndAPilotSwapShipsEachWithItsGear`.
    EXTEND: their contract, 60 minutes at once (its price on the button), paid time capped at `Crew.MaxPaidMinutes`
    (5 h, the user's choice 2026-11-29: no buying hours ahead at a low level's wage; the last press buys only what fits,
    then "FULLY PAID"); DISMISS asks once and refunds the unused paid time as paid (`CrewMember.paidValue`, shrinking as
    it is flown, `Crew.Refund` in `Crew.Leave`; the hire's first half hour counts, the signing fee doesn't; a death
    refunds nothing). Test `CrewTests.PaidTimeIsCappedAndTheUnusedPartRefundedOnDismissal`. Closing the screen, the hangar or launching
    puts the player's ship back; a save meanwhile writes the player's (`SaveGame.Capture` via `Crew.WithPlayerShip`).
  - **Mods**: wingmen.json `crewChance` and the radio kinds death / static / level / mourn; scripts' events `crewHired`,
    `crewLevelUp`, `crewDied`, `crewLeft` (the `CrewMember`); every `Crew` method can be patched.
- **Station extras**: the news ticker on the main view (`NewsTicker`: the campaign window's story news + 2 random items,
  tokens, 50 px/s; a press holds it and it follows the pointer 1:1, no inertia, `NewsTicker::OnTouchBegin` /
  `OnTouchMove`; remake: the full width of the UI along its bottom edge, repeated so it is never empty, and it keeps
  scrolling under dialogs; not at 101 / 108 / Loma); the Status window (`StatusWindow`: pilot, ship, reputation bars,
  statistics, 45 medals by grade with hints; `Achievements` checks on docking, "New medal!" 353; with all base medals
  the wingman fans pay you).
- The Most Wanted board (Missions window tab): see "Supernova add-on".
- **Medals** (`StatusWindow`, `TouchButton::draw` style 4, images from **Build HUD Images**: `GoF2Hud/medal_plate_*`,
  `medal_00..44`, `medal_pressed`): the plate by grade (elite 36-44 their own), the 54 px symbol at (114, 41) tinted by
  grade (DAT_00252060 / 50), the pressed overlay on the selected medal, the name in white under it; the elite medals
  react at grade 0 too. Counters: 8 Personal Need = the booze tonnes gained per hangar visit (`Session.BoozeBought`,
  `ModStation::OnKeyPress` / `OnTouchEnd`), 9 Barkeeper = the booze types (132-153) bought / sold / from the lounge /
  from non-Void crates (`BoozeTypes`; its silver hint lists the missing drinks), 21 Alien Hunter = tonnes from Void
  crates (`AlienRemainsCollected`); save v8. `checkForNewMedal`'s strict medals (5-8, 10, 16, 18, 20, 21, 26, 27, 29,
  31-34, 36) need more than the threshold; 36 counts `Ship::getMaxLoad`. 22 = no weapon or equipment from campaign 8,
  the loadout docked with (`Session.ArrivedWithoutGear`, taken as the station loads: stripping the ship before the check
  earned it, #46); the elite medals 38 / 40 / 41 / 42 / 44 (`Session.EliteFlags`, `Achievements.Elite`): the Ore Athlete
  streak (`Session.OreStreak`, reset on docking and a lost mining game), 40 kills without a scanner (`BlindKills`), 41
  asteroids by rockets in one flight, 44 asteroids by the Liberator; save v9 (also the Loma flags).
- **Supernova medal progress in flight** (`Achievements.Progress`, `Hud::hudEventMedal` 0x18f36c; a player's report
  2026-10-26): "name: n%" on the HUD message plate (`GameHooks.FlightMessage`) while the medal isn't earned, n = the
  counter against the gold threshold (remake: at most 100), when the counter's caller shows it: 38 from 30 % at each
  10 %, 39 at every kill below twice the threshold, 40 at each 10 %, 41-44 once reached; none in multiplayer. Test
  `AchievementsTests.SupernovaMedalProgressShowsInFlightAsTheOriginalDoes`.
- **The player's level in view** (remake, the user's request 2026-11-29; the original shows it only in the Status window
  and announces nothing, `Status::checkForLevelUp`): `UI.PlayerLevel.Line` ("Level 7 · 12 XP to level 8") in the station's
  funds under the cargo (`fundsLevel`; the lounge drawer moved down to 284 px) and the Status window; `PlayerLevel.LevelUp`
  (`Session.LevelSeen`, -1 after a new game or a load so neither announces) gives a toast in the station and the HUD's
  message plate in flight (checked every 30 frames).
- **Medal progress in the Status window** (remake, a player's request 2026-11-02; `Achievements.NextGrade` /
  `NextGradeOf` / `Earned`, `StatusWindow.ProgressBar`): "n of 45 medals earned, g of them gold" above the grid
  (`medalsEarned`); under each medal short of gold a bar toward its next grade (none -> its lowest grade, bronze or a
  one-grade medal's gold; then one up), filled in that grade's tint, with "count / target"; a strict medal stays short
  of full until it passes the threshold. No bar for 0, 1 (Survivor's "at most"), the one-off 22 / 28 / 30 and the elite
  streaks 38 / 40-42 / 44 (they live in one flight); 35 Champion counts the other base medals. Every medal now
  reacts: a missing one's hint gives its next grade's threshold, plus "Progress: n / t" (`medalProgress`); the
  Barkeeper's missing drinks show at every grade short of gold (the original: silver only), below silver as one
  paragraph (up to 22 lines pushed the grid out of the window). Tests `AchievementsTests`.
- **The Supernova medals pay too**: `ModStation::checkMedals` pays `DAT_00251ff0[grade]` = {0, 5000, 2500, 1000} for
  every new medal of the 45 (none on Hardcore), and the elite medals only have a gold grade (thresholds [t, -1, -1]), so
  each pays 5000 in the original as well; its medal window just never shows the amount (`ChoiceWindow::setMedal`: the
  name and the hint), the remake's toast does. Kept (a player's report 2026-10-25 thought they paid nothing).
- **A game without medals** (remake, a player's request on Discord 2026-11-04; `Session.NoMedals`, the new game's
  "Medals: On / Off" toggle, see docs/notes/saves.md "Hardcore"): `Achievements.Enabled` is false, so `Check` awards none
  (not even the preset Veteran), `Elite` sets no flag, no HUD progress, no toasts or rewards, the Status window hides the
  medal column and the Medals tab (`StatusWindow.MedalsShown`), the add-on starts give no 23 / 30 and New Game+ carries
  none in. The counters still count (the statistics). What the medals open comes from the story instead
  (`Achievements.VoidXUnlocked` / `SupernovaUnlocked`, medals or story by the flag, never in free play): Thynome's VoidX
  (`Shop.GenerateShips`, `Story.OnDocked`) once the main story is won (`Story.GameWon`, so a Valkyrie / Supernova start
  has it at once), the fireworks blueprint 232 and Katashán's Specter (44, hint 0x3a / 3233) once the Supernova story is
  finished (index 162). `StationMenu.CheckMedalHints` skips the medal-specific 649 notification and tells
  the VoidX and fireworks in texts of its own without medals (`noMedalsVoidX`,
  `noMedalsFireworks`; 650 / 651 congratulate on the medals). The event conditions `medals(allgold | allsupernova)` read
  the same gates, so mod content behind them stays reachable; `medals(gold ...)` counts 0. Save v18 (`noMedals`; older
  saves have medals); the slot rows say NO MEDALS. Tests `NoMedalsTests`.
- **Mods' medals** (`Modding.ModMedals`, medals.json, 2026-11-13) come after the 45 in the grid, the toast and the
  conditions, with tiers of their own: see docs/notes/mods.md "Mod medals".
- Type 15 Ore Mining (unreachable in the original's generator) is only rolled in multiplayer sessions (see "Multiplayer").

- **Bonus percentage** (767 "#P %"): `(int)(getMissionBonus x 100f)` (SpaceLounge::startChat 0x19a582,
  Globals::getAgentMissionText 0xfbd62; the decompile drops the x 100), cut, not rounded: standing 53 reads 52 %, 59 reads
  58 % (the only two from 0 to 100 that differ). `LoungeChat` rounded it until 2026-11-15.

- **Fan wingmen without medals**: `Achievements.WingmenPayPlayer` uses main-story completion with medals off,
  and all base medals at any grade with medals on. Offer text, confirmation and credit transfer share this gate.
  Before that milestone the player pays the normal fee; afterward the crew pays that same fee to the player.
  Free play does not gain this story reward merely from its story index. Fireworks still unlocks after Supernova.
