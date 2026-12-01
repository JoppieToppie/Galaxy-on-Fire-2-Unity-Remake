# Multiplayer: co-op campaign

The story for a crew of players, 4 by default (remake-only, 2026-11-01). Code: `Game/CoopCampaign.cs` (the rules, plain C#, tested by
`CoopCampaignTests`), `Net/Multiplayer/NetCoop.cs` + `NetStateCoop.cs` (the session), `Space/World/CampaignLevelCoop.cs`
(the story levels), `CoopCameraMirror`, `CoopLevelState`; hooks `GameHooks.Coop*` / `SpaceHooks.Coop*`.

## Co-op campaign (remake-only)

- **The Co-op campaign screen** (2026-11-01, the user's request: the World switch's Co-op segment was easy to miss): the
  main menu's own **Co-op campaign** button (after Start new game) opens the multiplayer panel as the co-op screen
  (`MainMenu.coopPanelMode`, `SetPanelMode` / `ApplyPanelMode`): its title and intro, the browser's "Open campaigns" (co-op
  listings only, `NetLobby.Entry.coop`), "Host a campaign" with a line under it on where the host's game comes from
  (`mpCoopSaved`), the co-op settings rows instead of World / Combat, its own Max players (below), "Host campaign".
  The Multiplayer button opens the plain screen (World: Fresh / Persistent, every listing). The menu reopens the screen
  the last session came from (`NetCoop.LastSessionWasCoop`); Back returns to the button that opened it. Checked with
  `UiShots` at all ten sizes (main menu and both screens).
- **Hosting**: from the Co-op campaign screen (`NetGame.HostWantsCoop` while it is open); Host campaign then asks
  Continue a save or New game (2026-11-01, the user's request: the host plays its own single-player game; with no save
  that can be hosted, straight to New game). Continue a save opens the Load panel as a picker (`MainMenu.coopSlotPick`,
  `OpenCoopSlots` / `PickCoopSlot`, `ApplyLoadPanelMode`: title "Host a save", no import / export rows, Back to the co-op
  screen): a slot hosts with `NetGame.CoopSlot` (`CoopNewCampaign` -1), after the Load's warning when the save has mods the
  session won't run (not on, or the Host card's Mods off). `CoopCampaign.CanHost` refuses a hardcore save (a death in a
  session ends nothing) and a mod's campaign. New game asks the campaign (Galaxy on Fire 2, or Add-ons: Valkyrie /
  Supernova; `NetGame.CoopNewCampaign`), then the economy (below). Max players is the co-op
  screen's own (`NetGame.CoopMaxPlayers`, PlayerPrefs `mp_coop_max_players`, 4 by default, up to the session limit of 100;
  until 2026-11-01 capped at 4), which `NetGame.MaxPlayers` returns while co-op is hosted (so Relay's allocation and the
  approval agree); the leader's State carries it (`CoopCampaign.CrewLimit`: the lobby's "crew N / limit"). Bigger crews
  scale too: the hull and gun factors and the shared credits count every player in the session (up to 100), the
  prologue's spots go on in rings of six around the leader's line (`IntroCutscenes.Slot`), the regroup after a cutscene
  in rows of four. Listed with a CO-OP tag (lobby key `coop`).
  Not on a dedicated server.
- **Difficulty and credits** (the host's settings, in the published State so every game uses them): enemy strength per
  player past the first (the Host card's "Enemy strength per player" Off / +25 / +50 / +100 / +150 / +200 %, PlayerPrefs
  `mp_coop_strength`, 50 by default; `CoopCampaign.Strength`; +150 / +200 added 2026-11-02, the user's request; its row
  takes the switch grid's whole width, first, `.mp-debug-row--wide`: six choices in half a row overflowed): story level
  enemies' hull x (1 + s x (players - 1)) (`HullFactor`), every hostile NPC's guns in a co-op session
  x (1 + s / 2 x (players - 1)) (`DamageFactor`, `NpcTables`' gun damage; not friends or wingmen).
- **Enemy ships** (2026-11-06, the user's request: strength and spawning as two settings instead of one): the Host card's
  "Enemy ships per player" (the row under strength, the same six choices, PlayerPrefs `mp_coop_spawns`, Off by default
  so a crew plays the story's own numbers unless the host asks; `CoopCampaign.Spawns`, the State's `spawns`, a State
  from before it reads Off): a story level's hostile ships x (1 + p x (players - 1)) (`SpawnFactor`). The leader's
  `CampaignLevel.SpawnShip` adds the copies (`ExtraSpecs` / `SpawnExtras` in `CampaignLevelCoop`; `ExtraShips` keeps
  the fraction across the level's spawns, so +50 % with two players adds one for every second ship) beside each plain
  hostile fighter (`Copyable`: hostile race or alwaysEnemy, a Raider with a stock model; never a named character, an
  unkillable one, a freighter, a fixed object, a turret, a capital ship or its parts, a mission crate's carrier, steps
  0 / 1's choreography). Copies are not in `Ships` (the scripts' indices, radio triggers and objectives stay the
  original's) and count for no kill objective (`OnShipDied`); hull x `HullFactor` like the rest. Each copy mirrors its
  original every frame (`MirrorExtras`): woken by the script (or the crew close by) it wakes too, put beside the original
  when it was parked far away (the waves waiting at -500 000); deactivated, hidden, frozen, holding fire or turned enemy
  likewise; the hold freezes them too. Once the original dies the copy fights on. Waves the scripts spawn later get
  their copies at that moment; ships a script spawns straight through the traffic get none. `/coop spawns <n>` counts
  from the level's next spawn. Not tested with two games yet (the rules by `CoopCampaignTests`).
- **Story credits** (the Host card's "Story credits" Shared / Each in full, `mp_coop_split`, shared by default;
  `CoopCampaign.Share`): a step's reward (docked or in flight) and the game-won bonus of 45 are divided by the
  players in the session, rounded up, each game paying its own share; bar missions split as squads always do. The
  host changes the three while playing with `/coop strength 0|25|50|100|150|200` / `/coop spawns 0|25|...|200` /
  `/coop rewards shared|full` (no argument shows them; announced to everyone, kept for the next session). The player
  count is the session's at the moment: hull and extra ships when a level spawns its ships, guns when a ship gets them,
  a reward when it is paid. A catch-up pays no step rewards.
- **Kaamo Club** (2026-11-30, a Discord request: "enable the Kaamo DLC for co-op"): the Host card's "Kaamo Club" row
  (Owned from the start / Buy it in-game, `NetGame.CoopKaamo`, PlayerPrefs `mp_coop_kaamo`, on by default like single
  player's new-game option; the new game's texts 78 / `kaamoOwned` / `kaamoNotOwned` / `kaamoDesc`). On: every crew
  member's game owns the club (`CoopCampaign.KaamoOwned`, the State's `kaamo`, `GrantKaamo`: state 3, its storage kept):
  the host's new game (`PrepareHost`), its continued save and a returning guest's profile (`AfterProfile`), a new guest
  (`PrepareGuest`, `ApplyLeader`). Off: each breaks the siege and buys it (until then always so: `NewCampaign` left state 0).
  Each player's club and storage stay their own (`NetStock.Shared`). Tested by `CoopCampaignTests`; not with two games.
- **Persistence** (2026-11-01: the host's game in the save slots; until then the host's profile in CoopFolder and a
  coop.json summary for a Continue): the host's game is its single-player game. `NetCoop.PrepareHost` reads the slot
  (its campaign for `CoopCampaign.NewCampaign`), `LoadHostSave` (after `NetMods.BeginHost`) puts its modded items right
  for the session's mods (`ModSaves.Fix`, as Load does) and checks it (`SaveGame.TryParse`; a failure ends the start with
  `NetGame.Status`), and the host's own sign-in gets it as its profile (`NetProfiles.SendProfile`: `NetCoop.HostSave`, ""
  for a new game; never the host's profile file), applied by `SaveGame.ApplyProfile` (the story's world:
  `CoopCampaign.AfterProfile`, not `UseCompletedWorld`; its freelance mission and passengers dropped as for any profile).
  While the session runs `SaveGame.HostSaves` lets it save as in single player: the auto-save on docking (slot 0, also
  for a new game, which overwrites it as a single-player new game does), the station's Save game (shown for the host
  only), and the auto-save when the host leaves docked (`NetProfileClient.SaveHostNow`; in flight nothing, saves are
  docked only); never its profile (`NetProfileClient.Upload` returns). Each save keeps the slot's own difficulty and
  economy (`BeginHostSaves`; a new game Normal and the economy picked): the session plays Normal on the game's economy
  ("Economy" below). The guests'
  profiles stay a persistent hosted world in its own folder (`NetGame.CoopFolder`, persistentDataPath/CoopCampaign;
  `NetGame.CoopSession` makes `PersistentHost` true), kept across hosted saves (a guest ahead of the host's step is set
  back to it, `AfterProfile`); a New game moves it to `CoopCampaign.old` (the crew starts again too).
- **Economy** (2026-11-05, a Discord player's question: "will co-op get the PC economy?"): a co-op campaign plays the
  host's game's economy (`NetSession.Economy`, `CoopCampaign.HostEconomy`): a continued save its own
  (`SaveGame.SaveEconomy`, Android before save version 10), a new game the one the host picks after the campaign
  (`MainMenu.AskCoopEconomy`: Default economy or Android economy with single player's two descriptions,
  `NetGame.CoopEconomy`). `NetCoop.PrepareHost` sets `Session.Economy` before the campaign's tables load; NetState
  carries it in its spawn data (the `economy` byte, `NetSession.EconomyCode`: 0 Android, the variable's default, 1
  Default), and a guest's `OnNetworkSpawn` sets it before the session's mods, `NetCoop.OnJoined` and its profile, so
  every game loads the same item and ship tables: prices (each game prices its own windows, `Shop.PriceList`), stats
  and the Loma price match on every machine. No approval check is needed: the exact-version check already refuses another build, and the
  guest takes the session's economy whatever its own. `SaveGame.ApplyProfile` applies a profile under the session's
  economy (no more always Android), so a guest's persistent profile in CoopFolder keeps working across campaigns of
  either economy (the item numbers are the same; credits and items carry over, blueprint progress through
  `Blueprints.Fit`). `NetGame.Db` loads again when the economy changes after its first use. The lobby dialog names the
  economy, and the Open campaigns list tags each campaign with it (lobby key `economy`; none for a listing from before).
  Free roam stays Android (docs/notes/shop.md "Economy" says why). Tested by `CoopCampaignTests` (the pick, the byte,
  a guest's tables, a profile across economies); not with two games yet.
- **Lobby** (a new campaign): the session opens with `NetState.CoopStarted` false (`NetCoop.LobbyWanted`), so
  `NetGame.EnterWorld` waits (`NetGame.InLobby`) and every game stays in the main menu, whose dialog lists the crew in
  slots (2026-11-30, `MainMenu.UpdateLobbySlots`: one row per place up to `CrewLimit`, `NetCoop.Crew` the host first,
  HOST / YOU tags, the rest "Open slot"; two columns past 8 places, open rows only up to 16, a plain element since a
  ScrollView here doesn't grow with its rows), the economy and the host's join code under it, kept current every 0.5 s
  (`MainMenu.CoopLobby`; rows rebuilt only when the crew changes). The
  host's Start (`NetCoop.StartCampaign`) sets the flag and everyone enters the world at once (`OnStarted`); Leave ends the
  session for that player (the host's: for all). A player joining after the Start enters at once; Continue has no lobby.
- **Starting**: the host's game is `CoopCampaign.NewCampaign`: resetGame's Phantom and no credits (`Session.ResetStartShip`,
  replacing the multiplayer pilot's Betty and 10000 so step 1's docking still gives Betty with Gunant's Drill), the main
  game at step 0, the prologue in flight in the
  Dareius belt (`NetCoop.StartsInFlight`: EnterWorld loads Space, not Station), the add-ons docked; a saved campaign's
  host profile replaces it. A joining guest (`NetState.OnNetworkSpawn` -> `NetCoop.OnJoined` before its profile): a new
  game caught up from step 0 to the leader's (`PrepareGuest`: every step's side effects), the leader's own ship and
  loadout (the kit; its parked ship while it flies a loaner), where the leader last docked (in the belt at step 0); a
  returning guest's profile then replaces it.
- **The prologue and the rescue together** (steps 0 / 1, `IntroCutscenes`): the leader's game runs them as in single
  player, its three pirates and Gunant's salvager the crew's ships. A guest's level there is a follower that runs the same
  cutscenes and camera around its own Phantom (unkillable like the leader's), spawning nothing, a little beside the
  leader's (`IntroCutscenes.Slot`: left, right, below, then rings), paced by the leader's radio lines (its radio is the leader's), so
  everyone watches the same story from their own ship and fights the leader's pirates together; the follower can't skip
  (the leader's skip moves everyone). The leader's 4 Hz state carries its latest radio line (`CoopLevelState.radioLine`):
  a follower that missed lines (it loaded later, a line sent before its level was up) takes it at once and counts the
  earlier ones as shown (`Radio.CatchUp`); until 2026-11-12 it waited for them for good, with no controls for the fight
  and no hyperdrive scene (a Discord report). Step 5 waits for its own line 13 there before 6, so the hyperdrive's
  explosion and slowdown play even when the leader's 14 arrives early. At the prologue's end the follower waits under the black until the leader's step 1
  reaches it, then loads the rescue (`CampaignLevel.FollowIntroOn`, `SpaceLevel.Reload`); the rescue's end docks everyone
  at Var Hastra (Gunant's conversation and Betty for each), the leader's docking taking the crew along.
- **The leader owns the story** (`CoopCampaign`): the host's step, mission and the step's shared counters (mission value,
  `StoryCounter`, step 59's `StoryTargets`, the Void invasion's station, step 13's crew missions, a fail serial) are
  published as JSON in `NetState.coopStory` whenever they change (`LeaderTick`). Every game still advances its own story
  (`Story.Advance`), so loaner ships, blueprints, revealed systems, cargo changes and rewards reach each player.
  - A guest behind the leader catches up silently (`CatchUp`: Advance without conversations), but stops at every step won
    here or by the crew whose success conversation it hasn't shown (`crewWon`: the leader's won steps are kept even when
    the guest is still on an earlier one; 120 s at most per step, the clock starting again while a docked window, the
    hangar or the star map keeps it from opening, `ConversationDelayed`). Until 2026-11-05 only the step one behind
    waited, and a win arriving while the guest was a step behind was dropped: step 6's weapons conversation never opened
    for a guest still reading step 5's (a player's report). While that conversation is open (`SuccessOpened`, in flight
    from the success pause) nothing catches up but the leader's moves (`CatchUpTo`); its close then advances only if the
    step is still the one shown (`SuccessClosed`, else the reward alone): closing it advanced a second time, the leader
    followed that "own advance" and skipped step 11, getting step 12's conversation as it left Kernstal (the same report).
    One ahead (it closed that conversation first) waits and finds no step complete meanwhile (`AheadOfLeader`, docked
    and in flight); ahead for over 120 s it is set to the leader's step. After a catch-up the docked station swaps the
    turntable ship and the menu's story locks (`CatchUpSerial`, `StationMenu.CheckStory`).
  - A guest's changes to the shared counters go to the leader as a `Progress` (`GuestTick`'s `Diff`) and come back merged
    (`Merge`: OR for the bit steps 116 / 125 / 148, else added; convoy targets marked done).
  - **Any crew member completes a step**: its game's check (`StationMenu.CheckStory` docked, `StorySpace.CheckSuccess` in
    flight) calls `CoopCampaign.ReportWon`; the host checks the step and tells everyone (`CoopStepWonRpc`), and each game
    opens that step's success conversation where it is (`RemoteWon`) and makes the step's moves (a launch into the story
    orbit, a reload, docked at Alioth...). So a guest docking at the target wins it for the crew.
  - A guest's own advance that wasn't a won step (the Khador misjump at 78, a level script, step 148's broker setting 151)
    goes to the leader, who follows it (`FollowGuestAdvance`) unless it won that step itself.
  - Step 13's three freelance missions count the crew's (`CrewMissions`; a squad mission once, by its `netId`).
  - Step 43, the ending, for everyone: each crew member's own success conversation of 43 (docked: `StationMenu`; in
    flight: `StorySpace` -> `SpaceLevel.PlayEnding`, which docks them at Thynome afterwards) loads the main menu scene with
    `Session.EndingPending` without leaving the session (`BackToMenu` would end it): the credits (`EndingCredits`) play
    over the menu's backdrop while the session runs on (`NetGame.OnMainMenu` leaves an active session alone; the menu
    shows only the credits), then the station and Keith's epilogue (44). A guest still in the credits when the leader's
    step reaches 44 catches up after 120 s and doesn't advance again; a session lost mid-credits clears the pending ending
    (`NetGame.SessionEnded`), so the menu opens normally.
- **The crew is one squad** (`NetCoop.KeepCrewSquad`: every player joins the host's, `NetState.RestoreSquad`; Leave is
  refused, "coopNoLeave"): no friendly fire, green markers, NPCs hostile to one are hostile to all, shared bar missions
  (taken with the whole crew docked at the agent's station, squad rules), distress calls.
- **Story orbits**: the leader runs the story level as in single player (`CampaignLevel.Setup`); its ships are
  `NpcShip.StoryShip` (shown to the crew like a freelance mission's ships, `NetProxy.StoryRole` in the role flags; never
  handed over: when the leader leaves the orbit the server despawns them, `NetState.HandOver`; never dropped with the orbit
  authority), hostile ones' hull x `CoopCampaign.HullFactor` (the Strength setting above), their copies by the Spawns
  setting ("Enemy ships" above). Another player's kill
  counts as the player's (`Target.killedByRemote` in `CampaignLevel.OnShipDied`).
  - A guest's level is a **follower** (`SpaceLevel`: `CoopCampaign.Guest` -> `CampaignLevel.SetupFollower`): nothing
    built or scripted; the leader sends 4 times a second its state (`CoopLevelState`: cutscene, invulnerable, hold, mission
    clock and time limit, route waypoint, fade; to that orbit's players, unreliable), its route (when it changes and every
    2 s), each radio line as it shows (`Radio.Shown` -> the follower's `Radio.ShowRemote`; a follower's radio tests no
    triggers, `Radio.Remote`), and during a cutscene its camera 10 times a second (`CoopCameraMirror` eases the follower's
    camera onto it, with the HUD and controls off through `SpaceLevel.Cutscene`); after the cutscene a follower over 2.5 km
    from the leader is put beside it. A guest arriving before the leader gets "coopWaitLeader" every 20 s. While the
    leader isn't running the level there (`CampaignLevel.LeaderAway`: no state for 2 s) the step's mission doesn't lock the
    follower's orbit (`SpaceLevel.StoryLocked`): until 2026-11-12 a guest left there after the leader docked got "Not
    possible on a mission." at the station, the gate and the jumps (a Discord report).
  - **What else a follower sees** (a Discord report 2026-11-17: the second pilot saw no wormhole at step 40, the arrival's
    at 42, Errkt's freighter not burning and the mother ship standing through the leader's cutscene of its blast):
    the level's wormhole goes with `CoopLevelState` (shown, place, timer): the follower's `Wormhole.Mirror`s it, with none
    of its own opening, closing or moving (`StopMirroring` while the leader is away). The fires a level lights on its
    ships (`NpcShip.StoryBurn`, bits of `NpcShip.BurnRecords`) go with the ship's copy (`NetProxy` role flags above
    `StoryRole`, `StoryBurnShift`): Errkt's freighter at 41 / 42, the plasma array at 158. One-off effects go as
    `SpaceHooks.CoopFx` (`CampaignLevel.CoopFx`, reliable): 42's mother ship blast (`MainCampaignLevels.FollowBlast` /
    `FollowTick`: the meshes, sound 154 and the station and asteroids shrinking into it; the camera, fade and ride are
    the leader's). 80 / 81's and 157's scenery: "Story scenery" below. Not yet sent:
    78's unfolding station and hyperdrive, the evacuation's beam, 29's probe, 145's array blast. Tests
    `CoopLevelMirrorTests`. The kill count goes with `CoopLevelState` too (`playerKills` / `npcKills`, one int in the
    RPC): step 36's wager with Errkt read 0 : 0 on a follower's HUD (a Discord report 2026-11-17).
  - **Moves**: the leader's level-driven moves (`SpaceLevel.TravelTo`, `RideWormhole`, `Dock(false)` while it runs a story
    level, `CoopLeaderMoved`) take the followers in that orbit along (`CoopTravelRpc` with the leader's step: the follower
    catches up first, `CoopCampaign.CatchUpTo`, so the next orbit is built as the story's).
  - **Hold**: while any crew member in the orbit has a story conversation open (`StorySpace.Open` -> `SpaceHooks.CoopDialog`,
    the server's `coopDialogs`, 180 s at most, cleared when a scene change cuts it off) the leader's level holds
    (`CampaignLevel.Held`: no clock, script or radio, its ships `frozen`, the crew invulnerable), as single player
    pauses the game. Not during a cutscene.
  - **Deaths and failure**: a guest destroyed there comes back 3 km behind the leader after 5 s (`NetCoop.RespawnDue` /
    `Respawn` beside `EventRespawn`, "Respawning in space...") while the leader lives there. The leader's death, or the
    level's fail objective, fails the crew's mission: the leader's step goes back to its checkpoint
    (`CoopCampaign.LeaderFailed` -> `Story.RepairCheckpoint`, 25 -> 24, 29 -> 28, 41 -> 39, 79 -> 78; the fail serial
    sets every guest there too), the followers there get "Mission failed!" + "coopFailBack" and dock at the station they
    last docked at (`SpaceLevel.ReturnToLastDocked`), anyone else a chat notice; the leader's game over docks it likewise.
- **Each player's own shop** (2026-11-12, a Discord report: the second pilot found Var Hastra's shop empty): no shared
  stock in a co-op campaign (`NetStock.Shared` false), each game rolls its stations' lists as in single player. The
  story stocks one set per player (Var Hastra's free starter gear before step 7, one of each; Kappa's 10 free EMP GL I
  at step 20), so the shared list gave them to whoever docked first.
  Every crew member's `Story.Advance` past step 6 or 20 gives that free gear where its ship has nothing of the kind, in
  a free slot, else the hold (`Story.CrewStepEffects`, the mission select's `PlayStep` / `EnsureMounted`): the shop
  prices it once the step is gone, and a guest whose leader launched from Var Hastra first was left unarmed with no
  credits (a Discord report 2026-11-16; a crew win advancing the step skipped it as much as a catch-up).
- **The co-op sweep** (2026-11-19, after a run of Discord reports; tests `CoopCampaignTests`, none with two games):
  - Every crew member's game, whoever won the step (`Story.CrewStepEffects`): step 50's hostile Vossk (only the
    leader's level script set it), Khador's free Cronus at 77 (only a game docked at Kothar as 76 closed got it; 77
    refuses every launch in another ship). A parked own ship is never overwritten by a loaner (`ParkOwnShip`), and a
    guest set back before a loaner step gets its own ship back (`Story.SettleLoaner` in `ForceTo`).
  - A guest ahead of the leader on a step it left through its own success conversation waits for the leader there
    (`wonLeftFrom`): the 120 s reset paid it the step again. Its unsent Progress goes before the leader's State
    overwrites the step (`SendProgress`). The add-on entry call advances once, and only from the step it opened on.
  - Guests skip the level requirement refusals (cabins, Gamma Shield II, drill, plasma kit: the leader's to bring),
    not 139's Vossk ship; 42 isn't won by a guest docked outside the Void; 79 in co-op forces the Khador Drive into
    the Void like 78 (a guest's misjump at 78 moved the crew to 79, leaving the leader no way in).
  - A guest's plain level in the orbit where the leader's story level runs is built again as its follower
    (`NetCoop.LeaderStateWithoutLevel`); a guest respawned in the Void at 42 gets a follower level there (it got a
    plain one, held by the open wormhole for good); a follower rides only with the leader's move while the leader
    runs the level (`SpaceLevel.FollowsLeadersHole`: at 24 it rode alone and advanced the leader, at 40 it died),
    and at 42 in the Void rides out by itself once the leader has gone. 42's follower radio is 41's, as the leader's.
  - The leader's story ships hurt the crew where a guest runs the orbit (`NetGuard.NpcDamageFrom`: the host in that
    orbit may relay NPC hits). A crew member's capture of a level's crate counts for the leader
    (`CampaignLevel.CrewCrateCaptured`, step 24's 3 t). A crew member's Liberator kill of a convoy freighter another
    game runs counts for step 60's bonus (`NetProxy` passes the weapon). A success the leader's move cuts off is
    paid (`StorySpace.SettleCutOffSuccess`).
  - **Story scenery** (2026-11-19, the sweep's follow-up): 80 / 81's battlestation (its volumes too: guests flew through
    the hull its turrets sat on), its laser, Kothar's laser, the station's blast and fires, the hyperdrive flashes, and
    157's Valkyrie with its gun, burning stages, blasts, beam and the sun's collapse are built and played on a follower
    too: `ValkyrieLevelsCoop` / `SupernovaLevelsCoop` (`BuildFollower` from the same builders as the leader's,
    `BuildBattlestation80` / `BuildLasers80` / `BuildBattlestation81` / `BuildValkyrie157`; `FollowTick` plays each
    moment, the same helpers as `Tick80` / `Tick81`, as the leader's script step reaches it). `CoopLevelState` carries
    the script's step (`scriptEvent`, the follower's `CampaignLevel.Event`) and 157's Valkyrie place (`sceneryAt`,
    moved on at the leader's speed between states). Steps caught up at once (a guest arriving late) show what they leave
    behind without their blasts and sounds. No camera or ships touched (the leader's). Not tried with two games.
  - Not done: 29's probe and 145's array blast aren't sent; a move the leader makes while a guest loads a scene is
    lost; the hold doesn't stop a guest's guns.
- **Not shared**: the level's own music (a follower hears the orbit's), the mining minigame, object docking / hacking and
  the scripted flights that move the player's ship (the leader does those; the crew fights alongside or watches). Not
  tested with two games yet (2026-11-01: the rules by `CoopCampaignTests`; the session, the follower view and the
  cutscene camera untested in a build).
