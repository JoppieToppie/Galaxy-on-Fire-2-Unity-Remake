# Event graphs

Notes moved from `CLAUDE.md` (its index lists every notes file). Code comments citing `CLAUDE.md "<section>"` mean the section or bullet of that name here.

## Multiplayer (remake-only)

- **Where the event graphs live** (they began as multiplayer events and now run single player's quests and bar missions too):
  `Scripts/Runtime/Net/Events`, namespace `GoF2Remake.Events` (was `Multiplayer`: `NetEvents` is `EventRunner`, the `NetEvent*`
  helpers `Event*`, `NetScreen` `EventScreen`); graph files `.gof2event` (the old `.gof2netevent` is still read by the game:
  `EventRunner.LegacyExtension`, the Events folders and mods' `events/`; imported into the project, `EventGraphUpgrade`
  renames one with `AssetDatabase.MoveAsset` (its GUID kept) and rewrites its enum option types `GoF2Remake.Multiplayer.Event*`
  -> `GoF2Remake.Events.Event*`, which Graph Toolkit stores by name; the game's reader ignores them); the built-ins and the
  event audio in `Resources/GoF2Events`. The chat command layer they run (`NetCommands`, `NetAdmin`, `NetTeleport`) stays in
  Multiplayer. The enum type names carry their assembly too: graphs saved before the layered assemblies named
  Assembly-CSharp (the enums are in GoF2.Net), so Graph Toolkit couldn't resolve them and the import failed ("Type
  provided must be an Enum", hidden by cached imports until an iOS platform switch reimported them, 2026-10-17; the
  built-in graphs were then missing from Resources); `EventGraphUpgrade.FixAssemblies` writes the right assembly into
  every imported graph, and `EventGraphImporter` turns a Graph Toolkit failure into a warning (the game's own reader
  doesn't use those names). Verified: every graph re-imported without a reader / Graph Toolkit mismatch, a template
  opened and compiled by
  Graph Toolkit, an old-format graph converted on import, a mod's old .gof2netevent and the built-ins loaded at runtime.
- **Events** (`EventRunner`, `/event <name [setting=value ...] | stop | list>`, admins and the console only): node graphs run
  on the server: `<name>.gof2event` (see Event graphs below) in an Events folder (`persistentDataPath/Events`,
  or next to the game / dedicated server's executable), else a mod's (`events/`, the mods that are on), else a built-in one
  (`Resources/GoF2Events`: waves, survival, the bar mission pirate_hideout); one global event at a time (/event:
  everyone) and any number of bar missions beside it
  (each run its own `EventRunner.EventRun`: threads, handlers, questions, batches, points, scoreboard, what it turned on);
  `/event list` shows each one's settings. There are no script files: the graph compiles to an internal line form, which is
  what runs. Its lines: any server command without the "/" (run as the server, "{expression}" parts filled in), `wait <s>`,
  `wait until <condition> [timeout <s>]`, `if` / `else` / `end`, `while` / `end`, `repeat <n> [as <var>]` / `end`,
  `set <var> = <expression>`, `param <var> = <default>` (a setting), `parallel` / `end` and `every <s>` / `end` (threads, 16 at
  most; the event ends with its main flow), `on <trigger> [station]` / `end` (a handler: died, docked, launched, joined, left,
  entered, respawned, kill (an event ship destroyed, its killer), pvpkill (a player destroyed another: the killer, `%victim%`
  the other; from `NetState.DestroyedByRpc`), cleared (every spawned enemy gone), hacked (the player hacked a wreck, its name
  as `%victim%`: `SpaceLevel`'s `Docking.HackWon` -> `SpaceHooks.WreckHacked` -> `EventRunner.OnWreckHacked`, in a session
  through `NetState.WreckHackedRpc`, checked against the sender's orbit); each firing runs the block as a thread with
  that player as `@trigger` and `%trigger%`; polled every 0.25 s, `DetectTriggers`), `ask <players> <s> | [speaker :] question
  | answers` with `answer <k>` / `end` blocks (each answer runs its block as a thread for that player; the flow waits for all
  answers or the time), `vote ...` with `choice <k>` / `end` blocks (the most picked answer's block, a tie at random, `choice 0`
  when nobody voted), `startevent <name> [setting=value ...]` (ends this event, starts that one with the same starter; 5 a
  second at most), `points <players> <n>`, `record <players> <board> <value> [high]` (a records board's time or score,
  multiplayer-progression.md "Records"),
  `scoreboard on [title] / off` (every player's screen, `NetAdmin.Order.Scoreboard` -> `EventScreen`, the top 10 by the score
  mode, sent when it changes and every 5 s), `stop`, `score <kills | time | points>`, `winner [kills | time | points]` ("The
  winner is X with N kills" on screen and in the chat). Each line may end in `#@<node id>` (the live view). Expressions:
  numbers, variables, arithmetic, comparisons, and / or / not, random(a, b), min, max, floor, count(<players>) (a selector's
  players), and the state: `enemies` / `ships` (the event's living spawned ships: each spawn order gets a batch tag,
  `SpawnSpec.eventTag`, written on its NetProxy with the enemy bit, `NetProxy.EventTag`; a just-sent batch counts until its
  ships show, 6 s at most), `players`, `inspace`, `docked`, `dead`, `time`, `toppoints`, `missionstation` (where a bar
  mission was taken, -1 in an /event). Results: an event ship's killer
  (`NetProxy.Killer`: its own game's player, or the shooter of a remote hit) counts once per ship (by owner and traffic index:
  proxies are remade and Netcode reuses ids); time alive in space from the first spawn until a player's first death; points.
  Once it has spawned ships, an event ends by itself when no player has been alive in space in its ships' orbits for 3 s
  ("Event over" with the winner; `set autostop = 0` turns it off); its music, free for all, respawn points and travel
  restrictions end with it. Ticked by `NetState.Update` on the server; reset per session.
  **Questions** (ask / vote; `NetAdmin.Order.Ask` -> `EventScreen`): the Space Lounge chat's look (header with the speaker's name
  and the seconds left, the portrait beside the text, the answers as stacked station buttons; inline styles, the speaker
  resolved on the server as /dialog's, `NetAdmin.ResolveSpeaker`); answered by a click / tap, 1-4, a controller's A B X Y, Esc /
  View skips (`NetState.AnswerRpc` -> `EventRunner.OnAnswer`); while it shows `EventScreen.QuestionOpen` rests the flight controls
  (`Navigation.InputHalted`), the keys (`NetChat.Keys`) and the menus (`GameControls.BlocksMenus`).
  **Free for all** (`/pvp on | off`, admins; the Free For All node): `NetState.FreeForAll` (a NetworkVariable) makes every
  other player an enemy (`NetAggression.IsHostile`; squadmates excepted). **Respawn points** (`/respawn [players] <station
  [x y z] [spread <units>] [delay <s>] | off>`; Set / Clear Respawn Point): a destroyed ship comes back in space, repaired,
  after the delay (`EventRespawn`, `PlayerHealth` after the explosion, `NetTeleport.Respawn`; default 3 km in front of the
  station, `NetTeleport.RespawnSpot`: the launch spot is inside the bigger stations) instead of "Tap to respawn at the
  station". **Travel restrictions** (`/restrict [players] <jumps | docking | all | khador | off>`; Restrict Travel): `EventRules`,
  in `Navigation.JumpsBlocked` (planet jumps, Khador Drive), `SystemJump.GateBlocked` and `SpaceLevel.DockingBlocked` (525);
  remake (2026-11-02, a modder's suggestion: the Valkyrie's last mission) "khador" (`EventRules.Khador`, the node's No Khador
  Drive, the step's "The Khador Drive only") refuses the Khador Drive and the slipstream alone (`Navigation.KhadorBlocked`,
  `SpaceHooks.NoKhador`), the gates and planet jumps open; "docking" also refuses a station's pads outside.
  **Hand-ins** (same day): `/take [players] <item> [amount | all] [mounted]` (`NetAdmin.Order.Take` 35, `Cheats.TakeItem`: out
  of the hold, all by default; "mounted" the mounted ones too, a secondary by its ammo, never a built-in item; the story's
  unsaleable flag goes with the last one, as at step 78; a changed mount in space rebuilds the loadout, `SwapPlayerShip`);
  the step Take an item, Bring cargo's "Hand it in" (`take @a <item> <amount>` after its wait), the node Take Item.
  **Stronger spawns and NPC types** (same day): `/spawn ... hull <x> guns <x>` (0.1..50, `DebugSpawner.Scale`: the hull
  points, a fighter's gun damage through its race's gun, `SetGun`; in the order's text after '^') and `/spawn [players] type
  <key> [named <name>] [at x y z]` (`NetAdmin.Order.NpcType` 36, `DebugSpawner.SpawnNpcType`: an npcships.json type, the
  game's five keys too, so `pirate_boss` is the pirate boss by rank; its escorts carry the event batch); the steps' hull /
  guns and Spawn an NPC ship type (`spawntype`, `QuestFieldKind.NpcShip`, picker `RefKind.NpcShip`), the nodes' Hull / Guns
  ports and Spawn NPC Type. **"on pad"** (same day): docked at a station's pad outside (`SpaceHooks.PadDocked`, in a
  session `NetState.PadDockedRpc`, `EventTrigger.PlayerDocksAtPad`), the station as its orbit. **"on scanned"**
  (2026-11-14, a Discord suggestion): the player's scanner completed a ship lock (`SpaceHooks.ShipScanned`, in a session
  `NetState.ShipScannedRpc`, `EventTrigger.ShipScanned`), the ship's plate name as %victim%; see "Scanner cargo readout".
  **Make Hostile** (`/provoke [players] [race] [within <m>]`): the NPC ships around each player (NetProxy positions on the
  server) turn on that player and their squad: the ship's own game adds them to `NpcShip.aggressors` (neutral spawns too;
  `NetOrbit.HostileToLocalBySquad` counts the local player's own id). **Radio** (`/radio [players] <speaker> : <text>`):
  a line in the flight HUD's radio box (`Traffic.Say`, queued after the waiting ones), speakers as /dialog's; docked: a chat
  line. **Waypoints** (`/waypoint [players] <station x y z | off>`; Set / Clear Waypoint): `EventWaypoint`, a one-point
  `Route` through `Navigation.SetEventWaypoint` (lockable "Waypoint", on a bar mission graph its title, the autopilot menu's
  entry), a slot of its own beside the campaign / freelance route (`SetRoute`), so both show and clearing one keeps the
  other (a Discord report: the Pirate Hideout's waypoint replaced a lounge mission's and its Clear Waypoint removed both;
  `NavigationWaypointTests`), applied whenever the player is in that orbit, cleared on reaching it and at the event's
  end; the On node's Player Arrives (`on near <station> <x y z> <metres>`) fires
  when a player alive in space comes that close (server-side, NetPlayer positions). Spawned objects get collision
  (`DebugSpawner.SpawnObject`: `station_pirates` the original's volumes 1002 unrotated, others a box around the model) and
  exist only in the games they were sent to: spawn scenery for `@a[orbit=...]` at fixed coordinates.
  **Wormholes** (remake, 2026-10-23, the user's request: "wormhole spawning nodes to Missions, with variable destination";
  `/wormhole [players] <station> [x y z] to <station | void> [for <seconds>] | close`, NetAdmin order Wormhole 33,
  `NetAdmin.TryParseWormhole` (a station by number, name, key, `void` or -1, so a variable's number works; without x y z
  `NetAdmin.WormholeDefaultAt` (50000, 15000, 60000): its 2 km pull clear of the launch path along game +z, which a
  first test at (0, 0, 60000) caught every launching ship from); the mission step `wormhole`
  (station, at, to (a Station field: a variable or value node wires in) / void, seconds; no station = close; `QuestFile`
  reads the line back), the graph's Open / Close Wormhole nodes (Orbit and Destination take Get Orbit)): `EventWormhole`
  (Net/Events, like `EventWaypoint`; one per player, a new order replaces it; game-time seconds, 0 = until closed; closed at
  the event's end, `EventRun.eventWormhole`; a resumed mission runs the line again) has the `SpaceLevel` of that orbit open
  it (`OpenEventWormhole`: `Wormhole.held`, open until `Close()`, never relocated, no mission lock; its own
  `PlayerCollision.eventWormhole` pull without the story's rules, `Navigation.SetEventWormhole`'s "Wormhole" marker); inside
  it `RideEventWormhole` travels to the destination (`VoidReturnStation` set for the Void) as a stream-out arrival with
  `Session.ArrivedByWormhole`: `PlaceArrivalWormhole` puts a closing wormhole 10000 units behind the player. Tests
  `NetCommandsTests.AWormholeOrder`, `QuestGraphTests.AWormholeStepTakesAVariableDestinationAndComesBack`. Verified in Play
  mode (single player, a throwaway .gof2mission at Kepler Prime with `"to": "{dest}"`): the wormhole opening with its marker,
  the ride to Var Hastra arriving 4.2 km out facing the station with the closing wormhole behind. Not tested in multiplayer.
  **Pickups** (remake, 2026-11-05, for the GoF3 Ships mod's races after GoF3's freelance challenges; `/pickup [players]
  <station x y z [unmarked] [named <name>] | remove <name> | clear>`, NetAdmin order Pickup 38, the mission step `pickup`
  (action show / remove / clear, station, at, name, marked; `QuestFile` reads the line back)): `EventPickups` (Net/Events,
  like `EventWaypoint`) shows glowing orbs (`projectile_009_anim_add` scaled to 30 m, no collider) at game coordinates in
  an orbit, a named one with a Navigation `Marker` unless unmarked; "remove" takes every one of that name with a small
  flash, "clear" all; cleared at the event's end (`EventRun.eventPickup`) and the session's. Only shown: a mission collects
  one with an `on near` at the same point (server-side, every 0.25 s, so a radius of 100 m or more for ships at speed)
  whose steps remove it, so several players' games agree. Not replayed from a checkpoint (put the checkpoint before the
  pickups). Tests `QuestGraphTests.APickupStepShowsRemovesAndClearsAndComesBack`, `TheClientsPickupOrderIsReadBack`.
  Untested in Play mode.
  **distance(player, x, y, z)** (remake, 2026-11-05, for the GoF3 Ships mod's beacon scans after GoF3's distress call
  Errand Boy): `EventRun.NearestPilot`, game units from the nearest of the run's players alive in space to that point,
  -1 when none; any orbit (a mission keeps its team in its own; else pair it with `inorbit`). An `every 1` counting while
  it is under a radius is a "stay near" the edge-triggered `on near` can't express. No test (it needs a pilot in space);
  untested in Play mode.
  **Ship orders** (`EventShipOrders`, `NpcOrder`; NetAdmin order Npc 29, `/npc [players] <ship> <order>`; the server checks
  the text with `EventShipOrders.TryParse`, each target's game applies it to its own traffic ships of that name (Target.
  displayName, "Name N" of a numbered spawn too; proxies just mirror)): goto / route (places "/"-separated, loop), follow /
  escort (leader player | ship, offset right up forward in the leader's frame), attack (player | ship, regardless of
  standing), flee (from the player, then jump out), dock (into the station, vanish), hold (parked), resume, jump, speed,
  and on cue (2026-12-02, they leave the standing order alone; "player" as the ship name is the player's own): fire [item] [at
  ...] [for s], missile [item] [at ...], cloak [on | off], boost (the list: `EventShipOrders.Orders`);
  options speed / radius / fight / then hold | resume | vanish | jump / seconds; places through `EventCutscene.ParsePlace` /
  `ResolvePlace` (read when the order arrives; follow / attack keep their Transform / Target). `NpcShip.SetOrder` /
  `UpdateOrder` (before the freighter and targeting branches, after the story's scriptedSpeed): steering through the AI's own
  `Steer` / `Avoid` (Dock skips the landmark avoidance), `drift` cleared; a group spreads (`Spread`: 900 to the side, 600 back
  per rank); Follow aims 3000 units ahead along the leader's heading and closes the gap by speed (boost beyond 6000);
  remake: slower while facing away from the goal (x0.35..1 by alignment, not under 0.6 u/ms) so the original's fixed turn
  rate (a circle of speed / 0.00073 units) stays tight; escorts run `UpdateTargeting` and fight first. An Attack order
  sets the order's speed each frame only while the ship isn't boosting (`if (!boosting) speed = fly;`, #179, for every
  graph): before, the boost never built up, so an attacking ship never fled at 40 % hull loss nor took its 5 % boost roll.
  `NpcShip.Revive` clears the order (review of #179): a revived ship is back on its own AI. Exits by order
  (`JumpOut`, `LeaveQuietly`) set `Target.killedByNpc`, so no event credits a kill; `Traffic.UpdateOrbit` /
  `UpdateAlienAttackers` / the jumpers never revive a ship with an `eventTag`. Expressions `alive(name)` and
  `distance(name, x, y, z)` (`EventRunner.ShipState`) read `EventHost.Ship.name` / `position` (game units; NetProxy's label
  and pose in a session). Graph nodes (category Ships): Fly To, Fly Route, Follow (Escort), Attack, Ship Action
  (`EventShipThen`, `EventShipAction`; base `EventShipOrderNode`: "EventShipNode" is Change Ship's saved name). Verified in
  Play mode (single player): a pair flown ahead of the player and held, following in formation, docking (gone, no kill, not
  relaunched), a drone fleeing and jumping out, the expressions.
  **Cutscenes** (`EventCutscene`, its own DontDestroyOnLoad singleton; NetAdmin orders Cutscene 25 / Camera 26 / Fade 27 /
  Letterbox 28; commands `/cutscene [players] <start [nobars] [freeze] [invulnerable] | end>`, `/camera [players] <place [to
  place] [over s] [look place] [follow] [fov deg] [shake 0-1] | chase>`, `/fade [players] <out | in> [seconds] [rrggbb] | clear`,
  `/letterbox [players] <on | off>`; the server checks the text with `EventCutscene.TryParseShot`): places `player [right up
  forward]` (game units in the ship's own frame, unscaled), `station [x y z]` / `x y z` (orbit game coordinates), `ship <name>
  [x y z]` (a `Target.displayName` from Spawn's "named", "Name 1" numbering accepted; "quoted" names with spaces). Cinematic
  mode: `SpaceLevel.Cutscene` is also `EventCutscene.Cinematic` (the HUD's `hud-cinematic`, touch PauseOnly, no free look /
  photo mode), `Health.invulnerable` with "invulnerable", the player's `inputLocked` and `Weapons.Blocked` (released only when
  it set them and the launch camera is over), "freeze" = `externalControl` at speed 0, the autopilot off once; it survives a
  scene change (re-applied to the new level), a shot doesn't (bound to the scene it was sent in). The shot runs in LateUpdate
  (`DefaultExecutionOrder(5000)`: after the chase camera, before `VrRig`) with the ChaseCamera off (`scriptCamera`): position
  lerped from / to with smoothstep over the seconds, LookRotation to the look place every frame (world up), FOV through
  `Aspect.VerticalFov`, shake = look-point jitter × `Settings.CameraShake` + `Haptics.Rumble`; `camera chase` / `cutscene
  end` snap the chase camera back. Fade and bars (11 % of the height each, 0.6 s, smoothstep) on a panel of their own at the
  shared panel settings' sorting − 1, under the HUD, so the radio and conversations show over a black screen; docked too.
  All of it is cleared when `EventHost.ScreensActive` goes false; a run that sent one (`NoteCutsceneSet` / `NoteFadeSet`)
  sends `cutscene end` / `fade clear` at its End. Graph nodes (category Cutscene): Start Cutscene (Letterbox, Freeze ship,
  Invulnerable), Camera Shot (From / To / Look At text, Seconds, Fov, Shake, Follow; the compiler quotes a ship name with
  spaces, `EventGraphScript.Place`, and reports a bad shot on the node), Chase Camera, End Cutscene, Fade (`EventFade` Out /
  In / Clear, Seconds, Colour: the "#" is dropped, it starts a comment in the line form), Letterbox. Verified in Play mode
  (single player, line-form runs): the bars, the hidden HUD, the fades, a moving followed shot around the player, a station
  shot, a shot on a spawned "Pirate Boss", freeze and invulnerable, everything restored at the end; the nodes through
  `EventGraphScript.Compile` on an in-memory graph.
  **Sound and music** (`/sound [players] <sound>`, `/music [players] <track | stop>`, admins; the graphs' Play Sound / Play
  Music / Stop Music): `EventAudio` (`Resources/GoF2Events/EventAudio`, **GoF2 > Build > Event Audio**, the original FMOD
  events: alarm 162, warning 35, success 36, explosions, jumpgate, Khador...; tracks battle, boss 151, void, specters, intro,
  outro, the race themes...); a track loops on `EventScreen`'s own source and the scene's music fades out meanwhile
  (`EventScreen.SceneMusic` in `Traffic` and `StationLevel`).
  **Event graphs** (`.gof2event`, Unity's Graph Toolkit module, built in since 6000.4; Editor side in
  `Scripts/Editor/Events`): the only form of an event. Assets > Create > GoF2 > Event Graph, or Event Graph From Template
  (King of the Hill, Boss Fight, Free For All, Pirate Base, Pirate Hideout (a bar mission), Quiz, Race, Vote For The Next
  Event, Waves, Survival in
  `Scripts/Editor/Events/Templates`: copied with every graph / node /
  variable id renewed, `EventGraphMenus.NewIds`: a plain copy keeps Graph Toolkit's ids). Nodes: Flow (Start, Wait, Wait Until,
  Wait Forever, If, While, Repeat, Run In Parallel, Every, Random Branch with weights, Ask, Vote, Set Variable, Stop, Comment),
  Triggers (On: no flow in, its Do runs on each firing; Orbit limits it; Player / Name / Victim outputs into Players / texts),
  Event (Score, Winner, Add Points, Scoreboard, Mission Complete, Mission Failed, Start Event (with a picker of the project's
  events), Free For All, Set / Clear
  Respawn Point, Restrict Travel, Make Hostile, Set / Clear Waypoint), Commands (one per event command, e.g. Standing for
  `/standing` (2026-10-28, `EventStandingNode`: Toward a race word or a mod race's id, Amount, Set; the quests' Standing
  step writes the same line, `QuestFile` reads it back), Radio, Play Sound /
  Music, Stop Music, Command for any other line), Ships (Fly To, Fly Route, Follow, Attack, Ship Action), Cutscene
  (Start / End Cutscene, Camera Shot, Chase Camera, Fade, Letterbox),
  Players (Get Orbit: a station by number, name, void or a wired number -> Get Players (who, optionally in that orbit) -> any
  command's Players, written as `@alive[orbit=Var Hastra]`; Count Players), values (Game State, Math, Random, Floor, Compare,
  Logic, Not, Expression), the blackboard's Number variables (set to their defaults at the start; Input ones are the event's
  settings). Local sub-graphs (Graph Toolkit's "Create Local Subgraph"; stored in the same file) are inlined where their node
  is: give them Flow input / output variables (the flow enters by an input, goes on after the node from the output it
  reaches) and Number inputs (what is wired into or typed on the sub-graph's node); asset sub-graphs can't run on a server
  ("Unpack To Local Subgraph"). Name pickers under Spawn / Give Item / Reward / Change Ship / Get Orbit / Teleport
  (`EventGraphPickers`, NodeViews with searchable lists of the server's names, `EventNames`); typed names the server wouldn't
  know are warnings on the node. The live view (`EventGraphLiveView`, Play mode): the running event's graph (by name) shows
  each flow's current step (Graph Toolkit's GraphVisualization: an animated accent, a wait's progress as the fill) and the
  variables' values on their nodes (`EventRunner.ActiveSteps` / `Variables`). The server reads the file itself:
  `EventGraphFile` (a small reader of Graph Toolkit's serialized model, Unity YAML: nodes with their port / option values,
  wires, variables (m_Modifiers 0 local / 1 input / 2 output), local sub-graphs; node ids as Graph Toolkit's Hash128) and
  `EventGraphScript` (the one compiler, graph -> the line form above; the Editor's checks and Run In Play Mode feed it the
  live graph through `EventGraphCompiler`). The importer depends on the GoF2Data JSON files `Database.Load` reads
  (`ctx.DependsOnArtifact`: in a fresh Library the
  graphs were checked against empty tables) and keeps the file's text as its TextAsset (so `Resources/GoF2Events`
  graphs are the built-ins) and reads every graph both ways, warning if the game's reader disagrees with Graph Toolkit (a
  Unity update changing the format), and about a name with spaces (/event takes one word). Node kinds, port and option names
  are the Editor classes' (`EventGraphNodes`), the option enums the game's. The right-click "Event" menu (and Assets > GoF2 >
  Event Graph): export the graph (a file or the game's Events folder), run it in a hosted Play-mode session
  (`EventRunner.StartText`, server only). Graph Toolkit's toolbar API isn't public, hence the right-click menu.
  Admins: the host's own player, or players the host or the
  dedicated server's console made admins (`NetPlayer.IsAdmin`, server-written, for the session only: names aren't
  verified). Players are named whole, any case (the longest name the arguments start with), by a client id as the first
  word, or by a Minecraft-style selector (`NetCommands.FindTargets`): @a everyone, @s yourself, @p the nearest other player
  (same orbit by distance, else the same station), @r a random other player, and by state @alive (in space, not
  destroyed), @space, @docked, @dead, @survivors (an event's players never destroyed since its fight began,
  `EventRunner.Survived`: "reward @survivors {wave * 1000}"), each narrowed to one orbit by `[orbit=<station>]` (in its
  space or docked at its station: `@alive[orbit=78]`, `@r[orbit=Var Hastra]`), and by **role** `[role=N]` (2026-11-30,
  missions' jobs: the running event's roster, `EventRunner.Roster`, the pilot who took it first, then by client id; role N
  is pilot ((N - 1) mod pilots) + 1, so alone every role is yours) or `[role=!N]` (everyone else), combinable
  (`@alive[orbit=78,role=2]`); `distance(<selector>, x, y, z)` the nearest pilot it finds; `distance(<ship>, player |
  <selector>)` ship to the nearest pilot in its orbit (`EventRun.ShipToPilots`); `scanned(<ship>)` the team's locks of that
  named ship (`scannedShips`, from `OnShipScanned`); `spawntype` `hull` / `guns` (the NPC-type order's b / c in hundredths,
  `DebugSpawner.SpawnNpcType` scales the type's own ship only); a command on several players runs for
  each
  ("/tp @a Player1", "/kick @r"); a destination is one player. Tab offers the selectors too. Typing "/" lists the
  matching commands over the line, after a command that
  takes a player the matching players; Tab completes the first and cycles through them (Shift+Tab back, "/" alone cycles
  all; before the channel key, Tab by default; `ChatView.Complete`, `NetCommands.Completions`);
  `/netstats` shows / hides the network stats (`NetStats`, PlayerPrefs `mp_netstats`, top left in the flight HUD, the
  station menu's top right under its Menu button, `ChatView`): host / client (dedicated server), Relay or direct, the client's ping, jitter and packet loss
  (Unity Transport's `GetConnectionStatistics` on the host connection), the host's ping per player (the first 3, then "+N more"), the data in / out per
  second and in all (`NetTransport`, UnityTransport counting Netcode's payloads, without the transport's / Relay's
  headers) and the players. While typing the game's keys
  are off: the code-made InputActions are disabled and the direct keyboard reads go through `NetChat.Keys` (null then;
  FlightHud, ShipController, Mining, SpaceLevel, StationMenu, PauseMenu), the station menu's navigation too.
- **Event graph quests** (single player; `EventHost`, `LocalPilot`, `LocalEvents`, `Session.GraphQuests`; later the main and
  add-on stories are to become graphs too, so quests behave like the story): the event system runs without a session through
  `EventHost` (`IPilot`: NetPlayer in a session, the one `LocalPilot` (id 0, Keith T. Maxwell, `%player%`) without;
  orders applied at once with `NetAdmin.Apply`, the local traffic's ships as `EventHost.EventShips`, notices as a HUD
  message / station toast, a clock that stops while the game is paused) and `LocalEvents` (DontDestroyOnLoad, made after
  the first scene) ticks it. The Start node's **Kind** (`EventKind`: Event, Bar Mission, Quest; "mission kind" line; old
  graphs = Event, a bar mission when titled) and **Starts when** ("mission starts <expr>"; empty = at once, "never" = only
  `startquest`). Quests start by themselves in a game scene (Space / Station, not a session's game, not the ending; while
  not paused) once their condition holds (`EventRunner.CheckQuestStarts`, every second; not the built-in graphs, which are
  multiplayer examples). The graph list it reads (`AllGraphs`) is compiled once and again only when the mods change or,
  looked at every 30 s, the Events folders' files do (`FolderStamp`: names, sizes, write times). Compiling every graph
  each 30 s stalled an iPhone for 0.75 s (#275), and the mods' revision taken before `List()` (whose scan can bump it)
  made the list stale at once, so it was compiled again every second. Quests are lasting runs: a `GraphQuestState` record (save v13 `graphQuests` / `graphQuestsDone`)
  written at the start and at each `checkpoint <name>` (top level only, `Step.depth`; the variables, objective, target, quiet
  orbits), restored after a load from its last checkpoint (`EventRunner.RestorePending` → `RestoreLocal` →
  `EventRun.Resume`: the top-level handlers and parallel / every blocks before it again, the music / waypoint / respawn /
  restrict commands before it again). New lines: `objective [text]`, `target <station | off>` (the gold story icon on the
  map and the HUD: `EventRunner.IsQuestTarget`, the Missions window's Show on map), `questorbit <station> [off]` (no normal
  traffic there: `SpaceLevel` passes it as a story orbit), `startquest <name>`; nodes Checkpoint, Set Objective, Quest
  Orbit, Start Quest. `complete` in a quest pays and marks it done (`Session.GraphQuestsDone`); `fail` is the story's
  failure (`EventHost.QuestFailed` → `StorySpace.FailQuest` / the station dialog → the auto-save). The Missions window's Story
  panel lists the quests (title + objective) after the campaign's objective (`EventRunner.Quests`). Expressions gained this
  game's state (after the variables): campaign, credits, rank, station, system, ship, kills; cargo(item), has(item),
  visited(station), quest(name). `Session.ResetNewGame` ends single player's runs (`EventRunner.ResetLocal`).
  Single-player bar missions: `EventMissions.RequestOffers` builds the offers locally (mods' / Events folder graphs for
  one pilot, not the built-ins), Okay starts a lasting run (`AcceptLocal`, record kind Mission with the offer); it is the
  player's one mission (`Freelance.AcceptRefusal` refuses a freelance mission meanwhile and vice versa), shows in the
  Missions window's Freelance panel (client, offer, objective, Show on map for its target, Discard =
  `EventRunner.AbandonLocalMission`), a success counts like a freelance one (`OnEnded` success flag: missions +1, standing
  +5). Verified in Play mode: a mod quest starting after a load (Keith's dialogue with a mod voice clip), the Missions window,
  a save at its checkpoint restored without repeating the dialogue, docking at the target completing it (+5000, done); a mod
  bar mission offered, accepted, saved, restored and discarded; a mod's replacement station theme and a new track by
  /music; hosting and /event waves after the refactor.
  **Random encounters** (2026-11-30, the user's request "a whole bunch of random encounters that just happen when doing
  no other mission, in space or in the hangar / bar"; `EventRunnerEncounters.cs`): a `.gof2mission` of kind `encounter`
  (`mission kind encounter`, `MissionInfo.IsEncounter`, kind 3) with `where` space / docked / any, `weight` (the pick),
  `repeat` (minutes before the same pilot gets it again, default 45), `startsWhen` (single player), `players`. Every 2 s
  (single player: `LocalEvents` in a game scene; a session: the server in `EventRunner.Tick`) a pilot settled 30 s in one
  place (an orbit, or docked) whose timer is due (Options > Gameplay "Random encounters": Rare 25-40 min, Normal 12-20,
  Often 6-10, Off; in a session the host's) and who is free (`FreeForEncounter`: no mission run, not the original's
  freelance job, not a story or special orbit, not the co-op campaign or an arena match) gets one that fits, with the
  free squadmates in the same place as its team (`StartMission`: a bar mission's run, unsaved). The base content's
  are `Resources/GoF2Base/events/enc_*.gof2mission.bytes` (BaseMissionTests compiles them).
  `spoofed` (2026-12-01, shop.md "Cargo spoofer"): a customs scan of the run's pilots, 1 when every one in scope is fooled,
  each rolling their own spoofer's chance (`IPilot.CargoSpoofChance`: LocalPilot from the equipment, NetPlayer's
  owner-written `spoofChance`), rolled at each read. Random Inspection (`enc_deal_customs`) takes the Drugs only when
  `spoofed == 0`; The Smuggler's Run's "Show the forged papers" passes when `spoofed == 1`, else its 2:1 roll. A squad is
  scanned as one: one pilot without a spoofer and everyone's hold is searched (shortcut: per-pilot `take`s would need a
  selector filter).
  **Repeatable** story missions: `.gof2mission` `"repeat"` minutes (`mission repeat`, `MissionInfo.repeatMinutes`; the
  Start node's RepeatMinutes, the builder's `ProjectQuest.Repeat`): `EventRunner.QuestDone` puts it in
  `Session.GraphQuestRepeats` (name -> `PlaySeconds` it may start again; saved as `graphQuestRepeats` "name|seconds", no
  version bump) instead of `GraphQuestsDone`; `CheckQuestStarts` starts it again once that time has passed and its
  condition holds; `quest(name)` reads 2 meanwhile and StartQuest refuses it. Mission tools for roaming encounters:
  `randomstation()` (`EventRunner. RandomStation`: a station of a visible system, not the player's, 10 / 100-104 / 108,
  systems 25 / 27 / 32 / 33, a pirate base system, an empty orbit, `PirateEventRules.InStoryline`, a mobile or missing
  mod station; -1 none) and the text fills `{stationname(x)}` / `{systemname(x)}` (`Fill`, `PlaceName`;
  `QuestFile.StateWords` keeps them).
- **Lua step** (2026-11-21, the user: "a lua node for the graph so it can also run code"; tests `EventLuaStepTests`): the
  graph Editor's **Lua** node (Commands, `EventLuaNode`: Code, a text area, and Result) and the Mod Builder missions' `lua`
  step (`QuestSteps`: code, result) both write `lua <variable | -> <code as base64>` (the code has line breaks, braces
  and `#`, which the line form reads as its own). `EventRun.RunLua` runs it in the scripts of the mod the event came
  from (`EventRun.mod`, set by `Start` from `Load`'s `from`: a mod's id; an Events-folder file or a built-in can't run
  code) through `ModScripts.RunCode`: the chunk (cached per code text) gets the table `event` (`name`, `get(expr)` =
  the run's `Eval(Fill(expr))`, `set(var, n)` = `SetVar`) and a returned number / boolean goes into the variable; a
  failure is the step's error (the event's log line). `lua` is caught before `NetCommands.RunOnServer`, so it is never
  a chat or console command. A mod with a Lua step is a script mod: `ModScripts.HasScripts` counts `LuaEventFiles`
  (events/ files naming the step), and the approval's `ScriptHash` covers every events/ file that mentions "lua" once
  the mod runs Lua, so changed code asks again. It runs where the event runs: single player, the host / server in a
  session (scripts run on every game, so the mod's state is there).
- **Event graph bar missions** (`EventMissions`): an event graph whose Start node has a Mission title (its Mission
  settings: offer text, client (a story character or "race name" like /dialog's speakers; empty: someone of the station's
  race), reward, offered at (stations; empty: every one), min / max pilots, offer chance % (`mission chance`, default 35,
  `MissionInfo.DefaultChance`; players' report 2026-10-23: the Pirate Hideout sat in every bar and could be taken again at
  once); compiled to `mission <key> <value>` lines) is offered in the multiplayer Space Lounges (not every bar: the server
  rolls each mission per station for 30 minutes, `EventMissions.Offered` / `OfferEntry`, keeping the offer, so re-docking
  rolls nothing and a generated client keeps its face; Who can take it, `mission takers universe | station | any`
  (`EventMissionTakers`): one squad in the universe, the default (offered nowhere while a team is on it and
  `EventRunner.StartMission` refuses a second, `MissionTaken`, Extra `mpEventMissionTakenBy`), one per station (taken out of
  that bar for 30 minutes, `Taken`; the universe mode does that too), or any number (never taken out); the
  visitor's plate names the mission only once talked to, like a freelance agent's, `LoungeChat.Plate`,
  `EventMissions.MarkTalked`; the end sends `Outcome` Success / Failure / Stopped and the team's games show the client's
  freelance-style message for the first two, 373-377 + 216 or 384-388 + 392 with the client's face and voice,
  `EventMissions.Finished`): the docking game asks the server (`NetState.RequestEventOffers`, from
  `StationLevel.BuildBar`) and each offer becomes a visitor on a free slot (`StationLevel.AddVisitor`; `LoungePanel` rebuilds its
  plates; `AgentOffer.EventMission` = 11 in `LoungeChat`: the offer, the reward, the pilots; Okay checks the whole squad docked
  here and the pilot count, confirms, `NetState.AcceptEventMission`). The server checks again and runs the event for that team
  (`EventRunner.StartMission`, the run's `team`: while it ticks `NetCommands.Scope` limits every selector to the team, @team names
  them; its counts, triggers, scoreboard and notices cover only them); every member holds it (`EventMissions.Active`: the
  Missions window's left panel shows it in a session), the others get the mission card. Mission Complete (`complete [reward] [|
  title]`: the reward (else the mission's) for every pilot of the team, +10 % per squadmate since 2026-11-30
  (multiplayer-progression.md "Squad missions"; a global /event still splits it evenly), in the reward box) and Mission Failed (`fail [title]`)
  end it; so do the team leaving its ships' orbits for 3 s (failed) or the session. One mission per player at a time.
  Verified in Play mode (hosted, solo): the offer at Var Hastra, the chat, accepting, the hideout's pirates, the reward.
  Stolen goods: the documents are only in the team's shop (not the shared stock); one member buying them takes them for
  the squad (the status). The host relays the results to the squad and anyone holding
  that mission (`NetState.MissionTeam`). In sessions the generator also rolls **15 Ore Mining** (never rolled by the
  original's generator, freelance_missions.md 2.3 / 4.1; offer text 801): one of the offering station's top 3 asteroid
  ores, 30-119 t; the orbit has int((int(0.2d)+1)hc) enemies of the client's enemy race on a route, the mining plant
  (`Traffic.MiningPlant`, docking type 1) and 2 client-race haulers looping 30 km that never fire; docking at the plant
  unloads the ore (`ObjectDocking`, 1 t per second, counted in the mission's `status`); won at the amount. Remake
  (players' feedback, 2026-10-17: 5-6 km in front of the station it felt out of place): all of it at a remote site 9-11 km
  out (`MiningSite`, plain C#: from the mission's seed, `MiningSite.Seed` = the orbit's shared seed with the squad's
  `netId`, else the mission's own values, so every game of the squad builds the same; first 40-60 km, too long a flight
  with a session's fast-forward at x1; the direction is drawn again until its field keeps 140 000 units from the orbit's
  field and the plant 50 000 from a jumpgate), with an asteroid field of its own
  beyond the plant (`OrbitBuilder.SpawnField`, `FreelanceOrbit.SiteAsteroids`: 5-7 big + 18-25 small rocks, all of the
  mission's ore, none within 15 000 units of the plant or 9000 of the way in) built in the runner's and the followers'
  games (`BuildSite`); the enemies asleep beside it (awake from afar they blocked the fast-forward all the way there); the
  player's route is the lockable "Mining site" waypoint 12 000 units short of the plant (`Route.name`, which the HUD, the
  autopilot menu and its "Target:" notice show instead of 548 / 573), and the briefing names it (Extra
  `miningSiteBriefing`). The site field's asteroids are indexed from `MiningSite.IndexBase` (1000 + 100 per slot, past the
  orbit's own field: `NetOrbit.AddField`), so NetState's destroyed lists and the drilling / landed indices keep them apart;
  players outside the team don't have the field and ignore those indices. A follower's stand-in plant and a takeover
  (`Promote`) use the site's own plant position.
- **Station scale** (space-scene.md "Station scale"): an event's positions stay the original's game coordinates; where
  they become Unity (cutscene / order places, pickups) they go through `OrbitScale.ToUnity`, and what scripts read back
  (`EventHost.ToGame`, `distance(...)`, `on near`) is unmapped with `OrbitScale.ToGame` / `UnplaceUnity`, so a graph
  written for the original layout works at any scale (the identity in multiplayer).
- **Movie mode** (remake, 2026-11-28, the user: "many people want to make movies ... a timeline where you can move /
  spawn / call anything based on time so can set up full scenes"; `UI.MovieMode`, `Events.MovieTimeline`; tests
  `MovieTimelineTests`): the pause menu's Recording > "Movie mode" (single player in flight, not in a cutscene:
  `MovieMode.Available`) closes the menu and holds the world (`Navigation.PauseMenuOpen`) under the photo tools' free
  camera and Camera settings (a `PhotoTools` of its own; `PhotoSettings.Free` kept on, no orbit hint, given back on
  leaving) and a timeline
  panel along the bottom (FlightHud.uss `.movie-*`): lanes Camera keys / Shots & screen / Ships / Text & radio / Sound
  & music / Other (`MovieTimeline.TrackOf`, by the command word), a ruler, a playhead (click / drag the lanes, `,` `.`
  step 0.1 s, Shift 1 s, Home / End), diamond markers dragged to retime (0.05 s steps). **Cues** are any event command
  line at a time (`/` and line breaks dropped): typed in the inspector (Test runs it at once through
  `NetCommands.RunOnServer` and shows the answer; a tested spawn isn't the take's and stays) or started from the
  Add cue buttons (spawn the player's hull `named ShipN at` 250 m where the camera looks, `npc ... goto` there,
  `attack player`, a followed `camera` shot, fade, letterbox, title, radio as player, music, sound). **Camera keys**
  (K; at the playhead an existing key is updated): the camera's pose in orbit game coordinates (`OrbitScale.ToGame`),
  its Unity rotation with the roll and its field of view; a take flies a uniform Catmull-Rom path through them, the
  rotation slerped, held before the first / after the last; an end key stands in for its missing neighbour (the path
  eases out of it) and a "cut" key jumps at its time (the camera holds the key before it). View: Keys (V) previews the
  path at the playhead while set up. **Set start**: the player's ship is put there before each take. **Play** (F5, the
  controller's Start): `MovieTimeline.Script()` (`set autostop = 0`, the cues sorted with `wait`s between, ties in the
  list's order, a wait to the length) checked (`EventRunner.Check`) and run as the global event "movie"
  (`EventRunner.StartText`; refused while another global event runs, quests aren't global); the last take's ships
  (its spawn batches, `EventRunner.BatchTagsOf`, `NpcShip.Vanish`) and objects (new "Debug ..." `Obstacle`s and their
  markers) go first; the world runs, the HUD hides (`hud-cinematic`: radio, fades, titles and dialogue show), the
  player flies; with camera keys the chase camera is off and `MovieMode.LateTick` (FlightHud's LateUpdate) places the
  camera, a `camera` cue's shot (EventCutscene, order 5000) wins while it runs; without keys the chase camera and the
  camera cues film. Esc / Start or the length stops it (`EventRunner.StopText`, quiet; the run's End sends cutscene
  end / fade clear) and the world stands where it was, the free camera there. Recording is left to screen recorders
  (OBS, Game Bar, ShadowPlay): nothing of the editor shows in a take. The timeline is kept for the run (static) and
  saved / opened as JSON `<data>/Movies/<name>.gof2movie` (`MovieTimeline.Save` / `Load` / `List`; NEW / OPEN with
  unsaved changes ask a second press; a movie made in another orbit warns: its places are that orbit's). Not done:
  multiplayer takes (no world hold; `@a` would film everyone), the controller can't reach the panel's buttons,
  hackable wrecks a take spawns aren't cleared. Verified in Play mode (`MovieModeFlightTests`, and by hand
  through eval: the panel, a take with letterbox and title and no HUD or editor on screen). What the next bullet
  changed since: the path's curve, the length, the Add cue buttons, the recording.
- **Movie mode's polish pass** (2026-12-02, the user: "it should be able to make full (short) movies using these
  tools", "easy to use and powerful", and during it: object tracks "like the timeline in unity / unreal", ships that
  "spawn / leave", "not a set length", a collapsible timeline, a cue list, a main menu entry; partials
  `MovieModeEditing.cs` and `MovieModeObjects.cs`, `MainMenuMovie.cs`). Looked up first, what other games' movie tools
  are relied on for and complained about (Rockstar Editor, Minecraft Replay Mod, TrackMania's MediaTracker, HLAE,
  Fortnite and Halo's theatre): speed keys with ramps, look-at / attached cameras, a path preview, a fixed-step
  render, undo; complaints: splines that stall or overshoot with unevenly timed keys, speed that steps.
  - **The path** (`MovieTimeline.PathAt`): a cubic Hermite through the keys with tangents from the keys' times (a
    Catmull-Rom by time: unevenly timed keys keep their speed through a key), the rotation's four numbers and the
    field of view on the same curve; an "ease" key is a stop, a "cut" key a jump; "Looks at" (`look`: "player", a
    ship's name) aims the camera at that ship from the path; "Moves with" (`attach`) keeps the key's place and view in
    that ship's frame (`KeyPose` / `Attach`; "Follow my ship" makes new keys such, on by default: in the first test
    movie the ship had flown out of every world-space shot); a key made with the depth of field on Manual pulls the
    focus. A key whose ship isn't there gives no pose (the camera stays), never the ship frame's numbers.
  - **Object tracks** (`MovieObjectTrack`: `target`, `spawn`, `leaves`, keys of the camera's type): a lane per object
    under the cue lanes. From its first key to its last the object is on the path (`ObjectAt`; set in Tick and again
    in LateTick, after the ships' own flying and before the camera reads them: ships move by their transforms);
    outside them it flies itself; one key parks it. A track with a `spawn` (the /spawn command's words, by default
    the player's hull, neutral) makes its ship at its first key (`NetCommands.RunOnServer("spawn", "... named <target>
    at ...")`) and with `leaves` takes it away after the last (`NpcShip.Vanish`); `MovieTimeline.Wanted`. The same
    while editing: `DriveObjects(playhead)` every frame, so scrubbing shows who is in the scene and where. A take
    removes the tracks' ships first and spawns each once (one shot down stays down); leaving Movie mode removes
    them. Unticked, the name is an object already there: "player", a cue's spawn, or any scene object by name
    (`EventCutscene.FindShip`, else `GameObject.Find`). O puts a key's object a few lengths ahead of the camera
    facing the way it looks (`PlaceDistance`), Shift+O where the object is now. A cue naming a track's ship shows on
    that ship's lane. The inspector of a track: its object, "The track spawns it", the ship stepped with arrows (the
    scene shows it at once), "Leaves after its last key", Remove track.
  - **Speed keys** (`MovieSpeedKey`, `SpeedAt`): the world's speed from a time on, reached over a ramp
    (`Navigation.MovieScale`, multiplied into the time scale); the timeline's clock is the clip's (`EventHost.DeltaTime`,
    as the cues' waits), so keys and cues stay where they were put.
  - **The end** (`length`, `endSet`, `FitLength`, file version 2): two seconds after the last marker, until its mark on
    the lanes is dragged or typed (the inspector's "Right after the last marker" gives it back); a version 1 movie
    keeps its typed length. The lanes aren't bound to it: the wheel zooms, Shift + wheel or a right / middle drag
    slides, Fit; the playhead goes anywhere and a marker placed past the end moves the end.
  - **Editing**: undo / redo (the whole movie as JSON, 100 steps), Duplicate, Preview (P: the camera path with the
    world held), the camera's path (orange) and the tracks' (blue) drawn in the world (`DrawPath`, Painter2D) with a
    dot per key that is picked and dragged across the view (`TickKeyDrag`), the arrow at the panel's top right or T
    folds the timeline away to the transport and key buttons, cue lanes without a cue aren't shown, Add cue opens a
    list instead of a row of twelve buttons, Help (F1) replaced the footer line. Buttons blur a focused field first
    (the inspector showed a stale marker). In Movie mode P is the preview only (it was also the photo tools' second
    shutter key) and Ctrl keeps the free camera still (Ctrl+Z moved it down).
  - **Main menu > Extras > Movie mode** (`MainMenuMovie.cs`, styles `.movie-menu*` / `.movie-pick-*` in MainMenu.uss;
    under Extras since 2026-12-02, "Mod Builder" in mod-builder.md): a wide
    panel with the systems (the owner's emblem and name) and the picked system's stations (tech level) as grids of
    tiles (first also the ships, their shop icons: taken out the same day, the editor's Ship type lists pick ships),
    the picked one framed (the user: "a grid select, not arrows, like the mod
    builder"; the Mod Builder's picker look, `.mbv-tile`); a line with what is picked, then Start, Recorded clips
    (`ScreenRecorder.ShowClips`: the clips manager, "a button to show and manage recordings") and Back. It opens with
    nothing picked (2026-12-02, the user: "no stations should be shown when no system is selected"; it opened on the
    loaded game's station before): no stations, no summary line, Start disabled and the first system's tile focused;
    a system's tile shows its stations and picks the first; what was picked earlier in this run stays picked. Start: a
    throwaway free-play game (`Session.MissionSelectGame`: no saves) straight into the editor on the level's first
    frame (`MovieMode.EnterOnLoad`, FlightHud), without the launch fly-in (`Session.LaunchedFromStation` off; the
    user: "dont show the fly in animation, just jump straight into space with the movie ui"). The orbit is empty
    (`Session.MovieStudio`, 2026-12-02, the user: "make sure traffic is off with movie mode as i saw some other ships
    before"): SpaceLevel counts it among the quiet orbits (`ownPassive`, like the benchmark's: no planned traffic, gate
    traffic, relaunches, raider waves, random events or cruise encounters) and builds no Kaamo siege or pirate hold
    there, so only the movie's tracks and spawn cues put ships in it. The pause menu's entry stays for a movie in the
    player's own game, with the ships that fly there. The
    lists are `Database.Shared`'s, so the active mods' systems, stations and ships are in them (the user: "mod
    systems/stations/ships should also be shown"); the placeholders of mods that are off are not
    (`ModWorld.IsMissingSystem`, `ModContent.IsMissingShip`), nor the ship rows without a model. A mod that is
    installed but off shows nothing: switch it on in Mods first. Not done: a search line, opening a saved movie from
    here (a movie doesn't store its orbit).
  - **A movie without a player ship** (the user: "you might not even need a player ship ... someone just wants to
    film a large battle of npcs"; the only way from the menu since the ship grid went, see the second pass below):
    the ship grid's first tile, "No ship", was the default (`MovieMode.WithoutShip`,
    handed to `Enter(level, withoutShip, leaveToMenu)` and cleared). The level still has its ship (`MovieMode.Available`
    and the free camera's range need one), so `HideShip` puts it out of the picture at Enter and at each take: its
    model off, `externalControl` with speed 0, guns blocked, invulnerable and `untargetable`. The bar has no Follow
    my ship / Set start (`.movie-ship-only`), new camera keys aren't attached to "player", a take without camera
    keys is filmed by hand (the free camera stays live in the take instead of the chase camera), and Back / Esc
    (`Leave`) go to the main menu: there is no flight to return to. The movie's ships come from its object tracks
    and cues. Test: `MovieModeFlightTests.AMovieWithoutAShipKeepsThePlayersShipOutOfThePicture`. Not checked: the
    ship's engine sound, NPCs flying into the unseen hull.
  - **Record takes** locks the game to the clip's frame rate ("Screen recorder" in platforms.md).
  - Tests: `MovieTimelineTests` (the curve, ease, look, attach, focus, speed, object tracks, the end, old files).
    By hand in Play mode (2026-12-02): two test movies built through the editor's own methods and recorded; the
    second (a spawned ship on a track that leaves, the player's ship on a track, keys attached to both, a cut, slow
    motion, cues) gave a 1080p clip with picture and sound within 0.1 s; the menu entry; the panel in screenshots.
    Not verified: dragging a key's dot, the cue list, the fold arrow and the help page with a real mouse (their code
    ran, nobody clicked them), a controller.
  - Not done: keyed properties other than the pose (the cues do those), a gizmo for the third direction and for
    turning a key, trimming or joining clips, moved objects put back when Movie mode is left, the controller on the
    panel, multiplayer takes.
- **Movie mode's second pass** (2026-12-02, each asked for by the user while watching test movies; partial
  `MovieModePicks.cs`, `MovieEffects.cs`, `MovieCueWords.cs`, `MissileWatch.cs`):
  - **Effect keys** (`MovieEffectKey`, the Effects lane, `MovieEffects`: "effects over time on the timeline"): a key
    holds the photo tools' numbers and modes by their place in `MovieEffects.Values` (append only: a key with fewer
    leaves the rest alone); between two keys the numbers blend (`EffectAt`, the later key's `tween`), a key with
    `blend` off switches at its time. **Camera shake** is value 15 (`ShakeIndex`, 0..1: `ShakeTurn`, 3 degrees at
    full, noise by the clip's time, put on the pose just set so it never adds up). It doesn't follow
    `Settings.CameraShake` (a film's shake is the film's), and isn't applied to takes filmed by the chase camera or to
    a camera cue's shot (that has its own `shake`).
  - **Many tracks**: the lane list is `MaxLanesShown` (6) lanes high and scrolls (`trackScroll`); the ruler stays.
  - **Missiles as subjects** ("following/looking at items like missiles"): "Moves with" / "Looks at" take `missile`
    (the newest one flying) and `missile of <ship>` (`MissileWatch.Newest`, a shot known by its pooled slot's
    `shotGeneration`); before it is fired an attached key sits at `MissileSeat` behind the shooter; a subject that is
    gone keeps its last pose (`Where`, `lookLast`), so the camera doesn't swing away.
  - **Weapons and equipment on cue** ("make any ship use any weapon/equipment etc on cue"): the ship orders fire /
    missile / cloak / boost ("Ship orders" above; `NpcShip.CueFire` / `CueMissile` / `CueCloak` / `CueBoost`), for the
    player's ship too (`npc @a player ...`: what it has mounted). A cue shot hits its `at` target; a cue missile does
    its item's damage. Boost does nothing for a ship on a goto / follow order or on a track (they set its speed).
    **Which gun, which missile** (the user: "different missiles as different equipment can look different"): the
    number after the order's word, `fire 229 ...` / `missile 214 ...` (`Parsed.item`; `CueFire` mounts the gun item
    with `SetGun`: its look and sound, the ship's own damage; it stays mounted). In the editor a cue's "Weapon" list
    (`MovieModePicks.Weapons`: categories 0-3 for fire, 4 / 5 / 40 for missile, "Its own" first; `MovieCueWords.NpcItem`
    / `WithNpcItem`); not for the player's ship, which fires what it has mounted. Left out of the list: scatter guns,
    EMP bombs, nukes, mines, turrets (an NPC's launcher only flies rockets and missiles, `NpcShip.MakeGun`). A mod
    item's number is this player's (`ModRegistry`), so such a movie file isn't portable.
  - **Lists of game items show their shop icons** (the user: "more visual with the item icon ... just like ships and
    other in game items"): `ChoicePopup.Open(..., icon)` gives each row a picture in a higher row
    (`.choice-popup-icon`, GoF2Common.uss); Movie mode's Weapon list (`ItemInfo.ItemIcon`) and Ship type lists
    (`ItemInfo.ShipIcon`) use it.
  - **No ship grid in the menu's panel** (the user: "remove the ship select at the start, users can select a ship in
    the movie editor already"): the panel is the systems and the stations side by side, the clip settings, Start; a
    movie from the menu is always without a player ship (`MovieMode.WithoutShip`), its ships are its object tracks'
    (their Ship type list). A movie with the player's own ship: the pause menu's entry, in their game.
  - **Lists instead of typing** (`Pick`, `PickName`, `ChoicePopup`): Moves with / Looks at / a track's object list the
    ships there are (`ShipNames`: the player, the tracks' targets, the cues' `named X`; `TargetNames` adds the
    missiles), with "Other (type a name)..." for a scene object; a spawn's ship type and side (`SpawnPicks`,
    `ShipTypes`: the menu's filter), an npc cue's ship / order / target and its cloak tick (`CuePicks`, built on
    `MovieCueWords`: one part of the command line changed, the rest kept; the line itself stays editable under them).
    Lists longer than 8 rows show a scroll bar (`ChoicePopup`); Add cue is such a list, opening above its button.
  - **Tweens** (`MovieTimeline.Ease`: Smooth, Linear, Ease in, Ease out; `tween` on speed, effect and rotation keys,
    "Transition" in the inspector): how the key's number is reached from the one before.
  - **Object sub-tracks** ("like unity/unreal timeline"): an object's row is a read-only summary (dim markers,
    `movie-marker--summary`, not pickable) and folds (`open`, the fold arrow `movieFold`); under it Path (its keys),
    Speed (`MovieObjectTrack.speeds`: its pace along the path, `PathTime` sums it in 20 ms steps from the first key,
    0 stops it; so with pace keys it reaches its last key later than that marker shows), Rotation (`turns`,
    `MovieTurnKey`: degrees nose up / to the right / roll, on top of the path's heading, `TurnAt`) and Events (the
    cues naming it, `TrackNaming`; Add event lists the orders). Speed / Rotation / Events lanes show once they have a
    marker. The **Camera** row is the same: Path (camera keys) and Time scale (the world's speed keys; "move slow
    motion (timescale) to a sub track of the camera"), `cameraOpen`. Effects stayed a lane of its own.
  - **Frames**: markers and the playhead snap to the frames of the clips' frame rate (`Snap` = 1 /
    `Settings.RecordFrameRates[RecordFrameRate]`; `,` / `.` step one), dim lines per frame once they are 4 px apart,
    else every 2 / 5 / 10 / second (`DrawFrames`); the time label shows the frame. Frame rate, resolution and shape are
    three lists in the menu's movie panel (`movieFrameRate` / `movieResolution` / `movieAspect`) and in the editor
    under MOVIE > Clip settings (`ClipPicks`, `clipSettings`: in the inspector until something is selected; first
    shown whenever nothing was selected, then the user: "settings you normally just set once, so they dont have to
    be there"); another frame rate moves every marker to its frames (`SnapTimes`). An older movie's markers stay off the frames until then or until they are moved.
  - **The bar**: transport (Play, Preview, Record takes, time, zoom, Fit, View), then three lists, ADD KEY (camera
    key, cut, slow motion, effects key, object track, object key, set start, follow my ship), ADD CUE, EDIT (undo,
    redo, duplicate, delete), then the name, Save and MOVIE (new, open, recorded clips, clip settings, help, back)
    (`Menu`).
  - Tests: `MovieTimelineTests` (tweens, pace and turn, the cue words, `SnapTimes`), `MovieModeFlightTests`. Not
    done: Effects as a camera sub-track, a search line in the ship list, translated order / side words in the lists
    (they are the commands' own words).
  - **A photo of the scene** (2026-12-02, the user: "i see the screenshot button is still there for the photo mode.
    lets make it usefull in movie mode as well so someone can set up a scene and then make a photo with no ui in the
    image"): Enter / A (the hint at the top right) already took one in the editor through the photo tools
    (`MovieMode.Capture` > `PhotoTools.Capture`: the overlay, the path and the question off, the Screenshot size and
    frame of Camera settings, saved to Pictures/Galaxy on Fire 2); the editor's first row now has a SCREENSHOT button
    for it and the saved notice sits above the timeline (`PhotoTools.BottomTaken`; it lay over the lanes, and the
    editor's own "Screenshot saved." under it is gone: only a failure is said). A scene with action in it: run a take,
    Esc at the moment (the world stops as the take left it, its ships stay until the next take), fly the camera,
    Enter. Not during a take (the editor's keys are off there).
  - **Sizes and shapes** (2026-12-02, the user: "check if the movie ui works with all resolutions and aspect
    ratios"): checked in the Editor at 16 sizes (16:9 at 720p / 768p / 1080p / 4K, 16:10, 21:9, 32:9, 4:3, 5:4, 1:1; the
    handheld, phone and TV classes through PlayerPrefs `debug_ui_device`; Interface size 80 % and 150 %), the editor in
    five states (the AI tools box; a cue + the help page; a camera key + the Open list; an effect key + Camera
    settings; a ship track's key) and the main menu's Movie panel: every button, label and field's `worldBound`
    against the panel's root, and a picture of each. The timeline (its rows wrap), the boxes and the menu's panel (its
    lists scroll) fit everywhere. Two things didn't, both fixed: Camera settings (the photo tools' panel, `bottom:
    130px`) lay over the timeline's first buttons at every size, so `MovieMode.Tick` now tells the photo tools what the
    timeline takes (`PhotoTools.BottomTaken`: the settings and the saved notice end above it, the settings scroll);
    and the help page ran off the screen's bottom on a handheld, a TV and at Interface size 150 % (its steps are in a
    ScrollView now, given its steps' height as a ScrollView takes none from its content, the page at most 84 % high)
    and at 1280 x 720, where two steps of `width: 50%` passed the row by a rounded pixel and the page became one long
    column (`.movie-help-step` 49.5 %). Left as it is: the AI tools box, the
    question and the help page lie over the key hints at the top right while open (they are opaque and on top), and
    on narrow screens the hints take three rows. How the Game view was sized from `unity command script eval`:
    `UnityEditor.PlayModeWindow.SetCustomRenderingResolution(w, h, name)` with a new name each call (a name used
    before didn't always select its size again), then the "mvchk" sizes removed from the Game view's list.
  - **AI assistants** (MCP, 2026-12-02): the Mod Builder's MCP server also runs in Movie mode and offers `movie_*`
    tools (the movie as JSON, stills, takes with pictures, recording); MOVIE > AI tools switches it on. See "Movie mode"
    in mod-builder-mcp.md; `MovieModeMcp.cs` holds what the tools call, `MovieModeLanes.cs` the timeline view.
