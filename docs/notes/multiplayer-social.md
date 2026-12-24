# Multiplayer: squads, arena, trades

Notes moved from `CLAUDE.md` (its index lists every notes file). Code comments citing `CLAUDE.md "<section>"` mean the section or bullet of that name here.

## Multiplayer (remake-only)

- **Arena matches** (`NetArena` server, `NetArenaClient` player, `ArenaView` HUD panel; chat commands, answered
  privately): `/duel <name> [voids]` (both docked; `/accept` / `/decline` within 60 s; first to 3 kills or 5 min) and
  `/ffa [voids]` (a queue per option, docked; starts 30 s after the 2nd pilot or at once with 8; first to 15 kills or
  10 min), `/leave`, `/arena`,
  `/top` (the profiles' leaderboard: wins, kills / deaths, `NetProfiles.AddArenaStats`). A match is a private copy of
  the Void's home orbit (`NetArena.Template` = `Session.VoidOrbit`: its sky, fog, music, Void crystal asteroids): its
  own orbit id `NetArena.OrbitBase` (100000) + the match, which
  `SpaceLevel.NetOrbitId` gives NetPlayer / NetOrbit, so the same-orbit checks keep it to its players (asteroids seeded
  by that id). SpaceLevel's arena mode: no station or gate (no docking, no jumps: `JumpsBlocked`), no traffic (passive)
  unless the match has the Void fighters (`voids`: the orbit's own traffic, run by the first player in the match's
  orbit like any orbit's NPCs, the dead ones back every 45 s by `Traffic.UpdateAlienAttackers`; a Void kill scores
  nothing, dying to one is a respawn), no wingmen, no mission / siege / spy, the asteroids at the centre, the player on a ring of 8 spawn points 2 km out
  facing the centre (a duel's two opposite; a respawn the point farthest from the others), no mining (`Mining.UpdateLock`).
  Flow: `ArenaStartRpc` (the profile uploaded, the equipment noted, the take-off, the arena loads) -> `ArenaReadyRpc`
  (all in, or 20 s: the missing ones sent home) -> 5 s countdown (controls and guns locked by `NetArenaClient.Tick`) ->
  the fight (`ArenaStateRpc`: phase, time left, kills, a kill-feed line; kills from `DestroyedByRpc`) -> the end
  (`ArenaEndRpc`: winner or draw and everyone's kills / deaths, shown 6 s) -> docked where the match began. Destroyed:
  no game over, the arena reloads 3.5 s later (repaired, the equipment and ammo as at the start). Nothing is at stake:
  no uploads during a match (`NetProfileClient.Upload`), the loadout and the cargo (Void loot) restored at the end. Leaving / disconnecting: out;
  a duel goes to the one who stays, a free-for-all ends below 2 players. Server console `arenas`; `list` shows
  "in arena match N". Not tested in a build yet.
- **Squads** (`NetSquad`, the host's `NetPlayer.SquadId`, NetState's RPCs): the station's pilot list (players docked
  there, the local player first as "(you)") has Invite; the invited player gets an Accept / Decline popup (45 s); accepting joins the inviter's squad (a new
  one if needed, leaving the old one); squads form only in a hangar (the popup shows only while docked, and the host
  refuses an acceptance unless both are docked at the same station); joining abandons the joiner's own bar mission (the
  popup warns, `NetMissions.AbandonWarning`) and the squad's active one (the inviter's, else a member's,
  `NetPlayer.MissionHeld`) is sent to them; Leave in the squad window; a squad of one dissolves (also after a disconnect).
  Squadmates are green markers; the players' weapons don't affect a squadmate (`Target.playerProof`: no damage, and their
  bullets pass through, `Gun.Ignores`; a squadmate's replayed shots pass through the squad too). UI: `SquadView`
  (`Resources/GoF2Net/Squad.uss`) in the flight HUD and the station menu: the collapsible squad window (right side, only in
  a squad: each member, where they are, a shield bar and a hull bar with the armor over it like the HUD's), the station's
  collapsible pilot list (at most `SquadView.MaxPilotRows` 6 rows, then "+N more": a busy hangar filled the screen), the
  invitation popup. On a small screen (`UiScale.Large`) both panels start folded and the panel is narrower
  (`.squad--large.squad` 26 % / 360 px): open, they took most of the right side, over the lounge's own lists. Docked the
  panel starts at 284 px (`.squad--station`, under the credits / cargo / level column, like the lounge's lists: at 26 % the
  level line ran over the pilot list), and each squad member is a card (a line between them) with its buttons in one
  wrapping row under the bars (`.squad-actions`; 2026-11-30, the user's report: compact, bad margins). The
  invitation and trade popups (only while docked) are the interface rework's panel shape (docs/UI-DESIGN.md "Shapes":
  the panel fill with its cyan left edge, a `.panel-title` with the `.panel-accent` under it, the message as running
  text at `--text-body`, and the two answers as the shared button kinds, Accept primary, each with the controller's A /
  B inside it as a dialog's answers have; `SquadView.Popup` / `PopupButton`) and are the only squad buttons that take
  the focus: while one shows it is
  the station menu's navigation (`SquadView.PopupOpen` / `PopupButtons` in `StationMenu.OnNavigate`, like a dialog's Yes /
  No), its Accept takes the focus as it appears with keys or a controller (tried again over `PopupFocusTries` frames: the
  popup is laid out a frame after it shows and a focus set before that doesn't take) and the menu's selection comes back
  when it is answered, and Esc / B is its Decline (`SquadView.DeclinePopup` in `StationMenu.Back`); before, an invitation
  could only be answered with a mouse or a finger. Verified in a session (the Editor hosting, a Windows build joining on
  127.0.0.1, the client's invitation): the popup focused on Accept, left / right between Accept and Decline, Enter / A
  forming the squad, Esc declining; and in the window, the tab row walked, the Squad tab's Accept reached from it and
  pressed into a squad.
- **Trades between players** (remake, `NetTrade` on the server, `NetTradeClient` on each game, RPCs in `NetState`, rate
  kind `PlayerTrade`): only while both are docked at the same station. A request (the station pilot list's Trade, the
  Multiplayer window's Trade tab, `/trade <pilot>`) waits 60 s for Accept / Decline (a popup like the squad invitation's,
  `/trade accept | decline`); the trade then opens in the Multiplayer window's Trade tab for both: each side's offer is
  credits and cargo items (no ships, no mounted equipment, no story items `Session.Unsaleable`, no Courier containers or
  cabins 116 / 117; at most 16 kinds), sent whole 0.3 s after the last change and kept within the hold and the wallet;
  every change makes a new version and takes back both accepts, Accept carries the version it saw and waits 2 s after the
  other side's last change. Both accepted: the server asks each game to pay its own offer (`TradePayRpc`: checked, out of
  the wallet and the hold), and only once both paid sends each the other's (`TradeDeliverRpc`); a side that can't pay,
  doesn't answer in 15 s or leaves fails it and whoever paid gets their offer back (a late payment too). Either side
  cancelling, taking off or leaving the station ends it. Goods past the hold's capacity are allowed (a warning; the
  launch refuses as for the shop).
  - **On a server with profiles** (2026-12-24; before, only the credits were checked, and a changed game could hand over
    goods it never had): both offers have to be in the saved games, credits, goods and no story items, before the payment
    starts (`NetTrade.Missing`; Accept uploads the profile first), and both sides need a profile they control. The payment
    only locks the offer in the running game; the saved games stay whole (uploads wait: `Provisional`) until both have
    paid, then everything moves in one journalled commit (`NetTrade.Settle` -> `NetPlayerStations.CommitTransfer`: both
    sides or neither, also through a crash; the recorded worth is recomputed). A failed trade or a side that left changes
    nothing on disk; an upload made between paying and the refund is turned away (`InvalidateEconomyUploads`), also when
    both sides offered the same and nothing is written. A device link ends the payments under way (`SettleBeforeSave`), and
    a payment settles or goes back only while the connection still plays the profile it was asked of (`PlaysAs`).
  - The world's host is its own server: the commit moves the goods in its running game, so its `OnPay` / `OnDeliver` only
    check and tell (`NetProfiles.ServerMovesOwnGoods`). It moves with the journal, before the files (`MoveHostGame`): a
    file that can't be written yet is retried without setting the running game back (`hostGameMoved`). Without profiles the paying game's word counts, as before.
  - Tests: `NetTradeTests` (the offers, the difference), `ServerSettlementTests` (play mode: a hosted world's commits).
- **Bar missions** (the freelance missions, `NetMissions`): a squad has **one mission**, the same for every member
  (one squad id, `FreelanceMission.netId`), with shared goals. It can only be accepted with the whole squad docked at the
  agent's station (`NetMissions.AcceptRefusal`, in `Freelance.AcceptRefusal`); every member gets it (their own mission
  replaced); the return trip of Recovery / Salvage updates it for all. Progress is shared: anyone's kills count
  (`Target.killedByRemote`, the Challenge score too) and the mission's `status` is synced (`NetMissions.AddStatus`: ore a
  member unloads at the plant, the Hijacker's container captured by any member). Containers and passengers stay with the
  member who carries them, so only they deliver Courier / Passenger / a Recovery return trip (`NetMissions.CanDeliver`);
  Purchase / Stolen goods anyone with the goods. The mission orbit is built once: by the first squad member there
  (`NetMissions.ShouldRun`, `NetPlayer.MissionRun`), whose game runs it, and shows its ships and junk to everyone there
  (NetOrbit proxies every player's own NPCs; junk as `NetProxy` junk kind in `Target.RadarObjects`); mission ships are
  never taken over (`NpcShip.MissionShip`); the orbit stops when its runner loses the mission. A squadmate arriving
  there gets `FreelanceOrbit`'s follower mode (`SetupFollower`, `Running` false): nothing built, but the briefing, the
  runner's waypoint route, Junk removal timer and Challenge score (`NetPlayer.MissionRoute` / `MissionClock` /
  `MissionScore`), the return trip's message and the result as the mission's dialog (`NetMissions.ResultView`); when
  the runner leaves (docks, jumps, respawns, leaves the squad), the member there with the lowest client id takes over
  (`Promote`): the runner's mission ships go on as its own with their role and hull (`NetProxy.RoleFlags`, `specHull`),
  so do the junk, the mining plant and a loose container; with none left they count as done (inherited), with no orbit
  ever seen it is built anew; the score and the clock go on; the runner's own copies go (`NetProxy.TakenOverRpc`). Two
  runners at once: the higher client id stands down (`Demote`). A follower's Ore Mining unloads at a hidden local
  stand-in of the runner's plant (`NpcShip.LocalOnly`), the ore counted for the squad. Loot from mission ships and junk
  (`Crate.missionLoot`, the Hijacker's container too) is
  out of reach for players outside the mission's team (`NetCrate`: claimed by another for them). They spawn out of the
  other players' view (`NetOrbit.OutOfSight`: a point in a player's 65 deg cone within 60 km, or within 1.5 km, mirrored
  to behind them). Only the mission's team gets anything from the mission: players outside it never get the mission
  (briefing, waypoint, timer, reward, notices), see its ships as ordinary ships (no mission name on the lock plate,
  `NetProxy.missionShip`) and only get the normal kill credit. A success anywhere (in space or docked) pays every squad
  member an equal share (`Freelance.Succeed` -> `SplitReward`: standing +5 and missions completed for each; solo = all
  of it) and ends the mission for all; so does a failure, and a member's Discard (the Missions window warns: it ends it
  for the whole squad, `NetMissions.Abandon`). Joining a squad abandons the joiner's own mission and sends them the
  squad's (NetState.AcceptInviteRpc: the inviter's, else a member's, `NetPlayer.MissionHeld`); leaving a squad removes its
  mission for that player (`NetState.LeftSquadRpc` -> `NetMissions.OnLeftSquad`), and a member leaving with the
  containers / passengers aboard ends it for the squad. A member who disconnects doesn't end it: what they carried
  (`NetPlayer.MissionCargo`, a captured Recovery container too) goes to a squadmate holding the mission
  (`NetState.HandOverMission` from `NetPlayer.OnNetworkDespawn`: Netcode despawns the player object before the disconnect
  callback, `NetMissions.TakeCargo`). The host checks a new squad mission too (the squad all docked at the sender's
  station, no other member's in the last 3 s: else `MissionRefusedRpc`), ends each mission once (`endedMissions`: two
  members delivering at once), and a success pays a member who never got the mission their share as well; a lost
  Challenge's wager is shared like the reward. Mission dialogs act only on the mission they were about (a squadmate may
  have ended it meanwhile). A runner dying keeps running it (a result without its dialog). Informer: the spy is spawned
  by the team member when another player built the orbit's traffic (`SpaceLevel.SpawnInformerSpy`, not with a squadmate
  here, `NetMissions.TeamHere`), and its death (or a spoiling kill) reaches the squad (status 1 / 1000). An old
  invitation from a squadmate is dropped (accepting it would drop the squad's mission). The squadmates of the one who took
  a mission see which one was activated: the mission card (`EventScreen.ShowMissionCard`, `NetMissions.ShowCard`; a box in the
  upper middle: "New squad mission", its name, "Accepted by X", the client's face and name, the target, the reward; 9 s, a
  tap closes it, the message sound), besides the chat notice.
- **Distress calls** (`NetDistress`): a squad member in space calls for help (the squad window's own row: Distress call /
  End the call, or `/sos`; `NetPlayer.Distress`, owner-written; ends on docking, after 10 min or leaving the squad);
  the squadmates get a notice with where (`NetState.DistressRpc`), a red "⚠" name and a **Help** button in the squad
  window (or `/assist <name>`, both handled in the player's own game, `NetChat.Send`). Help programs the caller's
  station (`Session.ProgrammedStation`) and goes the fastest way: another system with a Khador Drive and the cells
  (`GalaxyMap.EnergyCells`): an instant jump (`Session.InstantJump`, SystemJump charges by itself); else the autopilot
  (`Navigation.ContinueToProgrammedStation`: the planet jump, or the gate route); docked: the launch first. Arriving in
  that orbit by travel, the helper comes out 1.5 km from the caller facing them (`NetDistress.ArrivalNear`,
  `SpaceLevel.SpawnPlayer`). The star map marks the squad when it opens (`StarMap.SquadMark`): a green "●N" by a
  system, "● names" under a planet, red with "⚠" for a call. In flight the Distress call button under the Multiplayer
  button (or the unbound "Distress call" binding; not in the quick menu, where a menu key picked it by accident), and
  the quick (actions) menu (E / D-pad left / the touch quick menu button; `Navigation.ActionEntries`, kind `Assist`):
  "Help <name>" for each squadmate calling, the answer as a HUD message; and a pulsing banner at the top
  (`TerritoryView`, under a siege's) with who calls for help and where. Not tested in a build yet.
- **Following a squadmate** (`NetFollow`, the user's request 2026-11-02): Follow / Stop following on each squadmate's
  row of the squad window (flight HUD and station, `SquadView`) and the Multiplayer window's Squad tab, the quick menu's
  "Follow <name>" / "Stop following <name>" (kind `Follow`, `SpaceHooks.FollowSquadmate` / `FollowedSquadmate`), or
  `/follow <name>` (`/follow` alone stops). While this pilot is in space and free (`NetFollow.Ready`: the launch camera
  over, no jump charging or under way, no arrival warp, cutscene, conversation, docking or object docking, not between
  the systems or in an arena), each time the followed pilot is placed (in space or docked) in another orbit, this game
  sets out after them the distress Help's way (`NetDistress.TravelTo`: the Khador Drive with the cells, else the
  autopilot to their planet or the gate route) and arrives beside them (`ArrivalNear`); docked it waits, the launch then
  goes after them. One trip per place they go (`goingTo`): the autopilot switched off on the way stays off, and a planet
  jump of one's own away from them isn't undone, until they move on. Ends: Stop following, a destination of one's own
  (`Session.ProgrammedStation` set to another station, e.g. the star map's pick), the followed pilot leaving the squad
  or the game, this pilot leaving the squad, the session (`NetGame` -> `NetFollow.Clear`). Squadmates only (a stranger
  can't be trailed across the galaxy in PvP), never into an arena match, not in the co-op campaign. The rule:
  `NetFollow.Decide` (`NetFollowTests`). Not tested with two games yet.
- **Gunner seat** (`NetGunner`, `NetPlayerGunner.cs`; 2026-11-30, the multi-crew gunner of Elite / Star Citizen): a
  squadmate mans another pilot's turret, one gunner a gun turret (a ship may carry several). **Taken in the hangar** (the user's wish: switching to another ship's turret mid
  space makes no sense): `/gunner <pilot> [n]` (turret n, else the first free one) or Gunner on the pilot's row of the
  squad window (Turret 1, Turret 2 ... for each free gun turret of a ship with several) while both are docked at the
  same station (Leave turret / `/gunner` again / `/gunner` alone leaves it, only in a hangar: the server ignores a leave
  from space). The gunner then travels with the pilot: no launch of their own (`StationLevel.Launch` asks
  `SpaceHooks.GunnerHoldsLaunch`, `NetGunner.HoldsLaunch`: "you launch when they do", also NetLead's / a distress call's
  launches), launched when the pilot launches from there, docked with them when the pilot docks in that orbit; the seat
  sits once both are in space. The pilot's ship destroyed destroys the gunner's (`PlayerHealth.Kill(true)` in the
  gunner's game, also when the server ended the seat for it first).
  Aboard (seated, out of the hangar: `NetGunner.Aboard`) the gunner's own squad things wait until they dock with the
  pilot ("You're aboard X's ship", `AboardRefusal`): Leave squad (`NetSquad.Leave`, and the server's `LeaveSquad`
  ignores it), a distress call and Help, Follow, Lead, their buttons hidden in the squad window; docking and jumps of
  their own are off (`SpaceHooks.EventNoDocking` / `EventNoJumps`; the docking with the pilot passes, `autoTravel`). The server holds the seat (`NetPlayer.GunnerOf` and
  `GunnerTurret`, the pilot's slot-2 mount, server-written) and checks it at the request (both docked at one station) and every frame after (`NetGunner.Check` /
  `Refusal`: squadmates, both at that station docked or in its orbit, no arena match, the pilot alive with a gun turret
  (category 8, not a plasma collector) on that mount, nobody else on it, neither side in another seat or manned): failing,
  the seat ends (the pilot jumping elsewhere, destroyed, leaving the squad or the game). The asking game runs the same
  check for its message; a seat someone holds says who ("X is already controlling Y's turret"), and the pilot's own turret
  view skips a manned turret, and with all of them manned says "Another player is controlling this turret"
  (`PlayerTurret.Toggle` / `SetTurretView`).
  The gunner's game in space: the own ship is parked inside the pilot's every frame, hidden for everyone (its model off,
  so NetPlayer's `visible`), invulnerable, untargetable, phased and without collisions (`SpaceHooks.Gunner` in
  `SpaceLevel`), its guns silent (`WeaponSystem.TurretView`, which still reads the fire button and shows the turret view's
  HUD), its turrets and free look off. It gets **the turret view on the pilot's ship**: a copy of the pilot's turret
  (`TurretCore.ForItem` on the pilot's model, `NetPlayer.SeatModel`; the model's still turret on that mount hidden,
  `StillTurretAt`) that the stick turns at the turret's own rates (`TurretAim.Drive`, the turret view's inversion options,
  mirrored on a hanging mount), the camera on its gun as `PlayerTurret.SetTurretView`'s (6 up, 14 back, half the pitch).
  A kit's built-in turret gets an orbit camera around the ship instead (the stick turns it, 90 deg/s, pitch +-80). The
  barrel's direction and the fire button go up ~15 a second and at each press / release (`GunnerAimUpRpc`, unreliable,
  `NetRateLimit.Kind.Gunner`; the server drops a gunner without a seat and rejects an aim that isn't a finite direction,
  `NetGunner.ValidAim`) and on to the pilot's game (`GunnerAimRpc`, with the mount): its real turret on that mount turns to that direction and fires
  while the gunner holds fire (`PlayerTurret.Gunner`, fed every frame while the seat is held; a fire flag older than
  0.5 s counts as released); no auto aim and no turret view on it meanwhile, the pilot's other turrets as before. The shots, hits and kills are the pilot's. Other
  players see neither turret turn (turret aim isn't synced). Leaving in space, the gunner's ship comes out 3 radii behind
  the pilot. Both get a notice when the seat starts and ends. Tests `NetGunnerTests` (the rule, the aim check). Tested
  with two games (2026-11-30: the Editor hosting as the pilot, a development build joining; `-mpgunner`, a dev-only flag,
  takes the seat by itself in the hangar): the seat set, the gunner's ship hidden, the aim arriving fresh, the turret taken
  over, the seat ended by the pilot docking (before the hangar rule). It showed that the lead aim (Options > Gameplay
  "Turrets lead moving targets", `TurretAim.Step`) measured the yaw in the base's frame, so an item turret (its gun
  backwards in the pivot) turned to the opposite side; it measures from the barrel now
  (`TurretCoreTests.LeadAimTurnsABackwardsGunToThePoint`). Not done: a quick-menu entry, a gunner riding along through
  the pilot's jumps (the seat ends there), the pilot's secondary weapons.
- **Voice chat** (`NetVoice` on the NetworkManager's GameObject, `NetVoiceSpeaker`, `VoiceRadio` in Core; the user's
  request 2026-11-30: proximity voice with radio effects, free, none of it through Relay). Unity Vivox
  (`com.unity.services.vivox` 16.13, its own voice servers, free up to its concurrent-user cap) signed in with the same
  anonymous player as online sessions (`NetGame.SignInForOnline`): no token server, no Relay bytes. A dedicated server
  never joins; a LAN game without internet has no voice. Vivox's display name is `p<client id>`: the voice's NetPlayer.
  - Channels from the session's random `NetState.VoiceKey`: `gof2-<key>-s<station>` (everyone in that orbit or docked
    there) and `gof2-<key>-q<squad>` (the squad; a co-op crew is one squad, `NetCoop.KeepCrewSquad`), joined / left once
    a second as the player jumps, docks or changes squad. The mic transmits to one channel at a time
    (`SetChannelTransmissionModeAsync(Single)`), muted (`MuteInputDevice`) when not talking.
  - Vivox's own mix is silenced: each other voice is a participant audio tap (`CreateVivoxParticipantTap`, made at once
    in ParticipantAdded) with `NetVoiceSpeaker` after it (filters run in component order). How it sounds
    (`VoiceRadio.Mode`): both docked at one station = in person (clean, Unity's Room reverb); both in the orbit = ship
    comms panned from the speaker's ship (spatialBlend 0.55), clear to 12000 game units, weaker to 60000, silent past
    it; hangar <-> orbit = the station's relay (quality 0.75); the squad channel = long-range radio (0.95 same orbit,
    0.8 same system, 0.6 elsewhere), but in person when both are docked in the same hangar. Interference: own EMP x0.25,
    a hull under 30 % (either side) down to x0.55, a cloaked speaker down to x0.6. Quality drives the band (low / high
    pass), tanh drive, sample-and-hold crunch, drop-outs, static and crackle; a click when the link keys, a squelch
    tail 0.5 s after it goes quiet. Options "Comms effects" Light = quality 1, Off = in person without the reverb.
  - Hangar rule: the talk key in a hangar reaches everyone docked there in person and the orbit through the relay; the
    squad key reaches squadmates (in person beside you, by radio elsewhere), and other pilots in the hangar hear none of it.
  - Talking (`Settings.VoiceMode`): push to talk held / toggled, or an open mic (Vivox's voice detection, its
    sensitivity an option; the squad key still talks to the squad). Keys `GameControls.VoiceTalk` P and `VoiceSquad`
    O, read from the devices (`HeldNow`, works in the station), never while a chat line is typed; no controller
    default (every button is taken): a controller slot to bind. Touch screens: hold-to-talk buttons above the chat
    (`ChatViewVoice`, `NetVoice.TouchHeld`). Local key-up / release clicks are generated clips (`KeyClip`).
  - Who is talking: `NetVoice.Talkers` (a voice above speech level, `VoiceRadio.Speaking`, or one's own open mic), shown
    above the chat with the channel's colour, fading 1 s after silence (`ChatViewVoice`). Pilot card: Mute voice (this
    session, `NetVoice.SetMuted`). Options > Sound: voice chat on / off, mode, volume, mic volume, open mic sensitivity,
    microphone (Vivox's device list, filled after the first connection), comms effects, click sounds, the talking names.
  - Platforms: Vivox ships Windows, Linux (x86_64), macOS, Android, iOS, UWP plugins. Android: the package's AAR adds
    RECORD_AUDIO (and Bluetooth); the permission is asked on the first talk. iOS: `microphoneUsageDescription` set; UWP:
    the Microphone capability. Tests: `VoiceRadioTests` (the DSP). Not verified yet: two real clients talking (it needs
    Vivox switched on for the project in the Unity Cloud dashboard), the taps on Android / iOS / Linux builds.
