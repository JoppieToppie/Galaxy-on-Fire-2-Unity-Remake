# Random events

Rare, unscripted, large-scale events in free flight (players' feedback 2026-12-01: "players really liked the large scale
capital ship battle, can we add more rare large scale unscripted events?"). One per orbit at most, in single player and
multiplayer, under the save / session rule **Random events** (was "Pirate outposts and bosses"; it still keeps the
pirate outposts and bosses, capital-ships-and-pirates.md "Pirate events").

## Handoff: debugging on the PC (read first)

**Status: written on homelappie without Unity (2026-12-01).** Nothing here has been compiled or run; every changed
file passed a tree-sitter syntax check only (`/opt/data/work/cscheck.py` on homelappie; DedicatedServer.cs and
NetRulesTests.cs show the same false positives on the untouched HEAD). Expect compile errors and tuning on the first
Unity load. This section is for the Claude session on JoppieDesktop: fix, test in the editor, then delete this section
and keep the rest as the area's notes.

What the user asked for (Joppie, 2026-12-01), as decisions:
- All the brainstormed events plus more ideas, in single player **and** multiplayer, with multiplayer extras.
- Under the pirate-events rule, renamed **"Random events"**, the id renamed too: save rule `randomEvents`, session
  rule `randomevents`, server flag `-norandomevents`. Default unchanged. An older save's `pirateEvents` loads as
  `randomEvents` (`SavedGameRules.Renamed`, called by `SaveGame.RulesOf`). An old server settings file's
  `pirateevents` key is migrated when `randomevents` is absent.
- About **1 in 50 orbit entries** (`RandomEvents.Chance`); the pirate outposts / bosses keep their own odds.
- **Opt-in**: an event sits 110-150 km (game units 110 000-150 000, 5.5-7.5 km in Unity) beyond the station, is
  announced by radio, a HUD marker and the star map; nothing in it targets a player until someone joins it.
- Multiplayer: the orbit roll (run by the orbit's authority) **and** server world events (kind `random`).
- Straight to `main`; the user tests in Unity himself.

First checks on the PC:
1. Compile. Likeliest trouble spots: `TrafficPlanRandomEvents.cs` (local functions, the `switch`), `TrafficRandomEvents.cs`
   (Traffic partial: uses `waiting`, `storyOrbit`, `systemIndex`, `db` of Traffic), `NetStateMissions.cs` (three new
   RPCs; `ulong[]` param as in `DefenseReportRpc`), `NetOrbitWorld.SpawnScenario`, `CheatsCatalog` (the Choice/Button).
2. EditMode tests: `Npc/RandomEventsTests` (new), `Npc/PirateEventTests`, `Interface/SettingsTests`,
   `Interface/OptionsCatalogTests`, `Multiplayer/NetRulesTests`, `Story/PirateReportsTests`,
   `Interface/LocalizationDataTests` (the renamed `randomEvents` / `randomEventsHelp` keys).
   `NpcTestBase` sets `RandomEvents.Rolls = false` so traffic tests never roll one.
3. Debug panel > spawn page: "Random event" choice + "Spawn random event" (`DebugSpawner.SpawnRandomEvent`, 7 km ahead).
   Go through every kind in a free-play save: the call, the ⚔ marker, staying neutral until you fly within 2.5 km or
   shoot, the end text and the pay / crate.
4. Multiplayer (host + client in one orbit): the "⚔ ... out beyond ..." notice, the client joining (its position or
   shot must flip the hostiles on the host), the pay split notice on both, `/world start re_convoy now` etc.
5. An old save with "Pirate outposts and bosses" on must show "Random events: On" (Saves window, New Game toggles).

Things that need tuning, not fixing (numbers are first guesses): ally hulls (x2 freighters, x3 survey ship) vs how fast
the attackers kill them before the player arrives; enemy counts by rank; `RandomEvents.Pay` (4000 + 1500/rank x kind
factor 1-3); the hold times (120 / 150 s); whether the station police fly out and finish an event first.

## The rule

- `Settings.RandomEvents` (`SettingsGameplay`), `SavedGameRules.RandomEvents` ("randomEvents"),
  `SessionRules.RandomEvents` ("randomevents"), `NetRules` flag `-norandomevents`, label "Random events". UI ids
  `randomEvents` (New Game toggle `randomEventsToggle/Label/Desc` in MainMenu.uxml, Saves, session settings); texts
  `randomEvents` / `randomEventsHelp` in every `extra_<lang>.json`.
- Old PlayerPrefs key `pirateEvents` stays as is in the legacy migration lists (`Settings.ExperienceKeys`,
  `LegacySaveRules`): it is the old option's stored value, not the rule's name.

## Where and when (`RandomEvents.Allowed` / `Fits` / `Roll`)

- The rule on, rank 2+, campaign index 0x10+ in a story; not the special orbits (10, 100-104, 108), systems 15 (Mido),
  25 (Loma), 27 (supernova), 32 / 33 (loot orbits), a mod's pirate hideout or mods-only system, a pirate base's system,
  the Kaamo siege, a storyline's station, volatile goods aboard (as the pirate events, `PirateEventRules`).
- `TrafficPlan.Build` skips it when the orbit already has a fleet battle, a Most Wanted criminal, an Informer's spy,
  the late-campaign Specters or is a quiet / base orbit; with one, no unannounced pirate event either.
- The roll uses its own `System.Random`, so the traffic's `UnityEngine.Random` draws are the same with or without it.
- Each kind: the systems' races, the campaign step it may start from (lore), whether Secure systems may have it, and
  the Capital ship enhancements rule for the capital ones. The finished world (`Session.CompletedWorld`) has them all.
- **Known events** (`RandomEvents.Seen`, single player and the authority's game): an event called stays for
  `KnownMinutes` (25, real time, not saved) on the star map (orange ⚔ after the system name, "⚔ title" info line,
  `StarMapOverlay`) and is rebuilt on the next visit; won or lost removes it.

## Stock catalogue

Mods can add, override or disable scenarios with [`random-events.json`](../../Modding/README.md#random-orbit-encounters).
Stock network IDs stay fixed. Custom IDs derive from their scenario keys.

Sides (`SpawnSpec.eventSide`): Hostile, Boss, Helper (fights beside the player), Protect (all lost = event lost; the
pay x0.5..1 by how many live), Third (nobody's: the brawl's fleets, the salvage wrecks), Trigger (the ghost wreck).

| key | from step / races | ships | win / lose |
| --- | --- | --- | --- |
| armada (capital) | 0x10, Terran | Terran battleship (Protect) vs a pirate-crewed carrier (Boss, `AddPirateCapitalAt`, shared with Recapture) + 4 + rank/4 pirates | carrier and wing down / battleship lost |
| brawl (capital) | 0x68, Terran / Vossk | `AddFleetBattle` (Third) + Raid Leader (Boss) + 7 + rank/3 pirates | pirates down |
| crippled (capital) | 0x10, Terran / Vossk, Secure ok | capital ship of the system's race at 40 % hull + escorts, 5 + rank/3 raiders | hold 120 s after joining: it jumps away (Khador fx) / lost |
| salvage | 0x10 | 2-3 hackable derelict wrecks (Third), 4-7 loose crates (spawned by Traffic), 3 + rank/4 scavengers | scavengers down |
| convoy | 0x10 | 3-4 freighters (Protect, x2 hull), 3 local escorts, 5 + rank/3 pirates | pirates down / all freighters lost |
| rift | 0x18 | 4 + rank/5 Void, then 2 more waves of 5 + rank/4 as each falls | all waves down (+ Void Crystals) |
| specters | 0x65 | 2-3 Nivelian freighters, 3 + rank/6 Specters (Traffic.ConnectPlayers lets these hunt NPCs) | Specters down / freighters lost |
| ghost | 0x18 | one hackable derelict (Trigger); hacked: 4 + rank/4 Void (Specters from step 0x65) | ambush down |
| refugees | 0x59, Midorian, Secure ok | 3-4 Midorian transports, 2 escorts, 4 + rank/3 pirates | as convoy |
| science | 0x18, Terran, Secure ok | "Deep Science Survey" freighter (x3 hull), 2 escorts, Void; 2 + rank/8 more Void every 30 s while held | hold 150 s (+ Void Crystals) / ship lost |
| hunt | 0x30, Vossk, Secure ok | thief in a K'Suukk (ship 41, Boss, flees 160 km out), 4 Vossk (Helper), 2 + rank/8 pirate escorts | thief down / at 150 s it jumps away |
| warband | 0x43 | Skavac Warlord (Boss: x5 hull, x2.5 gun, best missile, tier-4 gear) + 5 + rank/3 strong pirates | all down |
| claim | 0x86 | 2 ore haulers (Protect), 2 locals, 4 + rank/3 claim jumpers | as convoy (+ 8-20 t ore) |
| breakout | 0x10, Terran / Nivelian / Midorian, Secure ok | 2-3 convicts in pirate boss hulls (Bosses) running different ways, 4 police | at 150 s the ones flying jump away: pay by the share stopped, all away = lost |

More pilots in the orbit at the roll (multiplayer): hostile counts x (1 + 0.5 per other pilot, up to 6).

## How one runs (`Traffic`, `TrafficRandomEvents.cs`)

- Found among the orbit's ships (`randomEvent` set, `eventTag` 0), once all are spawned; the newest event if several
  (a debug spawn). Centre = their average position.
- **Call** 6 s in (a debug spawn at once): the radio (`RaceRadio`, the kind's `callRace`, -1 = the system's race), the
  HUD line "⚔ title", a `Navigation.Kind.Marker` at the centre, `RandomEvents.Seen`; multiplayer:
  `SpaceHooks.RandomEventSpotted` -> `NetState.RandomEventSpottedRpc` -> a notice to everyone.
- **Neutral until joined**: hostiles spawn `alwaysNeutral` (they fight the event's other ships by race,
  `Standing.RacesHostile`, never the player). Their target pick is the nearest race-hostile ship within the event's
  area (`Traffic.RandomEventArea`, `ShareM` 8 km; `NpcShipTargeting`, like a fleet battle's leash), so they don't fly
  off to the station's patrols. `NetProxy` no longer flags a neutral pirate / Void / Specter copy AlwaysHostile.
- **Join**: any pilot (this one or `NpcShip.RemotePlayers`) within `JoinM` (2.5 km) of the centre, or any of its ships
  with `Target.lastPlayerWeapon` set (a remote hit sets it too, `NetProxy`). Hostiles: `alwaysNeutral` off,
  `alwaysEnemy` on, woken. Pilots within `ShareM` while it runs are noted for the pay (`IOrbitPeer` on the remote
  player's Target).
- **End**: won / lost texts; a win after joining pays `RandomEvents.Pay` x share and drops a crate of 3-6 loot rolls
  (+ the kind's extra); single player `PayBounty` + `Career.Note(Bounty)`; multiplayer `SpaceHooks.RandomEventDone` ->
  `NetState.RandomEventDoneRpc` (checked: the sender runs that orbit, pay <= the kind's at rank 20, <= 16 pilots, each
  still in the orbit) -> each pilot `RandomEventPayRpc` (pay x (1 + 0.1 per extra pilot, at most x1.5)) and a server
  notice naming them. A win nobody joined pays nothing (radio line `re_overUnjoined`).
- A takeover (a new authority) rebuilds the event from the adopted ships (`ProxySpec` version 3 carries
  `randomEvent` / `eventSide`); joined state restarts (neutral again until someone is within 2.5 km).

## Multiplayer world events (kind `random`)

- `WorldEventDef.scenario` = a kind with `worldEvent` set (armada, brawl, convoy, rift, specters, refugees, warband);
  `NetWorldDefs.Check` refuses others. `WorldEventPublic.scenario` carries it to the authority.
- `NetOrbitWorld.SpawnScenario`: the kind's ships at the battle zone (3 km in front of the station), hostile at once,
  tagged Boss -> BossTag, Hostile -> EnemyTag, Helper -> AllyTag, Protect -> AllyCapitalTag, Third untagged (and its
  `randomEvent` cleared so Traffic leaves it alone); then fighters of the def's race until `budget` is destroyed.
- `NetWorldEvents`: won when `killed >= budget` and no boss flying; lost when the allied capital ships (the protected
  ships) were seen and none flies.
- Built-ins (`Resources/GoF2World/builtin.json`): re_armada, re_brawl, re_convoy, re_rift, re_specters, re_refugees,
  re_warband (weights 2-4). `/world start re_<key> [station] now` to test.

## Code map

- `Game/RandomEvents.cs`: catalogue, rules, roll, known events, pay.
- `Space/TrafficPlanRandomEvents.cs`: `AddRandomEvent` (Build's hook), `RandomEventSpot`, `AddRandomEventShips`,
  `AddPirateCapitalAt` (Recapture's `AddHijackedCapitalShip` now calls it).
- `Space/TrafficPlan.cs`: `SpawnSpec.randomEvent` / `eventSide`, the Build hook before `AddPirateEvent`.
- `Space/World/TrafficRandomEvents.cs`: the runtime above; `Traffic.Update` calls `UpdateRandomEvent`;
  `Traffic.Carried` leaves event ships out of the arrival's stand-ins; `ConnectPlayers` lets event Specters hunt NPCs.
- `Space/World/NpcShipTargeting.cs`: the event leash. `Space/ProxySpec.cs`: version 3.
- `Space/World/SpaceHooks.cs`: `RandomEventSpotted`, `RandomEventDone`; `Net/Multiplayer/NetHooksInstaller.cs` fills them.
- `Net/Multiplayer/NetStateMissions.cs`: the three RPCs. `NetProxy.cs`: AlwaysHostile only when not neutral.
- `Net/Multiplayer/NetOrbitWorld.cs`, `NetWorldDefs.cs`, `NetWorldState.cs`, `NetWorldBoard.cs`, `NetWorldEvents.cs`:
  kind `random`.
- `App/UI/StarMapOverlay.cs` (⚔), `App/UI/CheatsCatalog.cs` + `Space/World/DebugSpawner.SpawnRandomEvent` (debug).
- Tests: `Tests/EditMode/Npc/RandomEventsTests.cs`; `NpcTestBase` turns the roll off.

## Left out on purpose

- Station lockdown, jumpgate blockade, bounty hunters on the player, gas storms and gamma flares: each forces itself on
  a player who didn't opt in (refused docking, a blocked gate, being hunted, an orbit-wide hazard).
- The Void rift has no wormhole model (multiplayer turns the wormhole off); the marker and the radio stand in for it.
- Valkyrie loyalists' battlestation: its model / collision as a spawnable enemy was not checked.
