# Native mod features: infrastructure, combat and configuration

This reference supplements [the main modding guide](README.md). Use native data fields instead of Lua method patches for functionality already exposed by the game. A feature described here is a capability of this branch, not an instruction to enable it in every mod. Server and clients must use compatible builds and gameplay data. Always validate in the builder and test a fresh multiplayer session when changing gameplay rules.

## Manifest gameplay settings (mod.json)

These keys belong at the top level, alongside `id` and `version`; they are not item stats.

| Key | Default | Meaning and accepted values |
|---|---|---|
| `multipleSecondaryMounts` | false | Allow one secondary item on multiple hardpoints, sharing its ammo pool. |
| `squadFriendlyFire` | false | Removes squad-specific damage immunity where normal PvP rules allow combat. See SQUAD_FRIENDLY_FIRE.md. |
| `fighterNpcShields` | false | Opt ordinary fighter NPCs into rank- and difficulty-dependent shields. Early encounters are not guaranteed shields. |
| `shieldRechargeDelayMs` | omitted | Delay before recharge after damage, milliseconds. Values clamp to -1..60000; -1 selects the default, 5000 with NPC fighter shields enabled, otherwise 0. Explicit 0 requests no delay for this mod. |
| `scannerClassDetectionPercent` | stealth_fighter 50, stealth_bomber 60, all other classes 100 | Map canonical target class IDs to integer percentages 1..1000; only finite sensors use these modifiers. |
| `scannerGeneratorDetectionPercent` | 80 | Passive cloak-generator signature multiplier; explicit integer 1..100, 100 disables the equipment bonus. Omit to retain defaults. Dedicated stealth classes do not stack the generator bonus. |
| `npcScannerDetection` | false | Enables native NPC sensor rules. |
| `npcScannerRangeUnits` | {} | Map canonical observing NPC classes to positive integer game-unit ranges; supplying any entry also enables NPC sensors. Default baseline is 240000 units (12 km), and explicit scripted detection ranges take precedence. |

Boolean opt-ins accumulate across active mods; a false in a later mod does not cancel another mod's true. The largest effective shield delay across mods wins. Later class map entries override earlier entries for the same class. The last explicit generator percentage wins. See SCANNER_DETECTION.md for contacts, turrets, network behavior and tests. Gameplay rules are not merely cosmetic multiplayer exceptions.

Example manifest fragment (add your own id/name/version):
```json
{
  "multipleSecondaryMounts": true,
  "fighterNpcShields": true,
  "shieldRechargeDelayMs": 5000,
  "scannerClassDetectionPercent": {"stealth_fighter": 50, "carrier": 180},
  "scannerGeneratorDetectionPercent": 80,
  "npcScannerDetection": true,
  "npcScannerRangeUnits": {"cruiser": 400000}
}
```

## Native item attributes (items.json)

> **Attribute compatibility:** The existing native attributes retain IDs 191–195. Mining `coreYield` retains 189 and `structuralDamage` uses 208. The twelve per-axis equipment flight bonuses now use 209–220 (formerly 191–202). IDs 196–207 are not assigned to these mechanics. Named `stats` entries migrate automatically when the mod is loaded by the updated game; no JSON rewrite is needed. Lua or external tools using the former numeric IDs must replace them **according to the intended mechanic**, not by globally replacing numbers. The `attributes` JSON object only accepts 0–99; use named `stats` for remake attributes. Rebuild clients and servers together.

Place these integer values inside an item entry's `stats` object. The attribute column is the runtime ID for scripts and tools; remake stats above 99 must be set by name in JSON. Do not set an unrelated attribute just because its name resembles the mechanic. Distances normally use 20 game units per metre; milliseconds are not seconds. Original stat-list aliases are accepted by ItemStats.IdOf, but the readable names are recommended.

| Stat | Attribute | Behavior |
|---|---:|---|
| `beamAimTolerancePercent` | 97 | Beam auto-aim window as a percentage of the original, default 100, clamped 0..1000; 0 disables snapping. This is an integer percentage, not a fractional angle. |
| `projectileSpread` | 98 | Nonnegative integer spread error, 0 perfectly straight. Omitted: autocannon/scatter gun 2, thermo 20, others 0. Not a degree value. |
| `beamReach` | 176 | Explicit positive beam reach in game units; default unconfigured visual reach 30000 (1.5 km). Explicit reach caps ordinary beam target selection; see beamRadius for wide beams. Projectile lifetime/speed are separate. |
| `damageType` | 190 | 0 legacy/unclassified, 1 energy, 2 ballistic. |
| `energyResistance` | 183 | Shield energy resistance, percent 0..100. |
| `ballisticResistance` | 184 | Shield ballistic resistance, percent 0..100; the penetration rule is distinct from energy resistance. |
| `structuralDamage` | 208 | A positive value permits damage to player-built structure integrity (nukes qualify independently); EMP effects apply independently of this weapon eligibility. |
| `strictShipClass` | 191 | 1 applies equipment class allow-lists even to an unclassified hull. Requires the applicable class restrictions; not a standalone class list. |
| `fixedBeam` | 192 | Nonzero disables beam target snapping; aim along the actual firing direction. |
| `turretDefenseRole` | 193 | Per-mount defense role: 0 legacy, 1 offensive, 2 balanced, 3 dedicated. |
| `scanClass` | 143 | 1 adds the locked ship's class label independently of hull, health and weapon readouts. |
| `scannerRange` | 194 | Maximum sensor range in game units; absent/0 keeps unlimited legacy detection. |
| `scanLead` | 195 | Positive enables predictive primary weapon PIPs; default off. See PIP_LEADS.md. |

For a precision beam with 14 km reach: `"stats": {"beamReach": 280000, "beamAimTolerancePercent": 5}`. For a non-snapping beam, use `fixedBeam: 1` instead. For a projectile weapon, tune `speed`, `lifetimeMs`, and `projectileSpread` separately; beamReach does not turn it into a beam. Verify close, far, hit and miss reload behavior separately. For the remainder of the stat catalogue and point-defense settings use the main guide's Stats section.

## Player-built stations and gates (playerInfrastructure.json)

One root JSON object, edited by **Player-built stations & gates** in the Mod Builder (including its JSON editor). MCP uses the `playerInfrastructure` singleton kind, or writes the root file with validation. The last active mod supplying the file provides its rules; minimum scale constraints accumulate by taking the maximum across active mods. An omitted file does not disable the feature. Field ranges below are parser validation ranges, not balance recommendations.

| Key | Default | Accepted value / use |
|---|---|---|
| `enabled`, `jumpgatesEnabled` | true | Boolean station construction and gate construction switches. |
| `includeStockStations`, `includeStockJumpgates`, `includeStockOrbitalDefense` | true | Boolean inclusion of built-in model/preset choices. |
| `minimumStationScale`, `minimumJumpgateScale` | 1 | Model scale multiplier, 1..6. |
| `stationModels`, `jumpgateModels` | [] | Up to 256 distinct nonempty string references (up to 128 characters each). |
| `stationModelImages` | {} | Up to 256 mappings from station index or stable station reference to game icon/model reference or a mod texture path. Key max 128, value max 256 characters. |
| `stationBuildSeconds` | 43200 | Construction time in seconds, 0..2592000. |
| `jumpgateBuildSeconds` | 0 | Same range; zero completes without a configured wait. |
| `moduleBuildSeconds` | {} | Map storage, refinery, factory, hangar, drydock, dockarm to 0..2592000 seconds (omitted kinds default to 0). |
| `storageCapacityPerLevel` | 2000 | Capacity per storage level, integer 1..1000000. |
| `storageItemTypes` | 64 | Distinct storage item types, integer 1..4096. |
| `stationPlotClaimPrice` | 20000000 | Credits, integer 0..2147483647. |
| `stationClaimPrice` | 25000000 | Credits, same range. |
| `stationRenamePrice` | 300000 | Credits, same range. |
| `siegeRespawnFactionOfficers`, `siegeRespawnStationAdministrators`, `siegeRespawnOriginalBuilders` | true | Boolean exceptions to siege respawn restrictions. |
| `scrapIntegrity` | 5000 | Scrapped structure integrity, 1..10000000 points. |
| `dryDockIntegrity` | 60000 | Dry dock module integrity, 1..10000000 points. |
| `refineryIntegrity` | 40000 | Refinery module integrity, 1..10000000 points. |
| `orbitalDefenseLimit` | 3 | Per-orbit defense limit, integer 0..12; 0 blocks new orders. |
| `otherOrbitalStructureLimit` | 8 | Per-orbit nondefense limit, integer 0..8. |
| `stockDefenseMaintenanceSeconds` | 604800 | Maintenance interval in seconds, 60..31536000. |
| `stockDefenseDecayPercentPerDay` | 1 | Percent decay per day, 0.001..100. |
| `stockDefenseMinimumIntegrityPercent` | 15 | Decay floor, 15..99 percent. |
| `playerIdentityEnabled` | false | Boolean permanent pilot identity feature. |
| `maxCharacterSlots` | 1 | Persistent multiplayer character slots per authenticated account, 1–10. Requires player identity. |
| `characterSwitchCooldownSeconds` | 300 | Minimum interval between character selections, 0–86400 seconds. |
| `stationRacePoliciesEnabled`, `stationRaceExemptionsEnabled` | false | Boolean station race policies and exemptions. |
| `jumpgateRacePoliciesEnabled`, `jumpgateRaceExemptionsEnabled` | false | Boolean jumpgate race policies and exemptions. |
| `stationRaceMarketLimitPercent` | 0 | Integer 0..100, market policy limit. |
| `stationRaceRevenueToOwner` | false | Boolean station race-policy revenue to owner. |
| `refineryRecipes` | stock | Up to 256 recipes; provided array replaces defaults. |
| `factoryRecipes` | [] | Up to 256 recipes. |
| `orbitalStructures` | [] | Up to 64 additional/replacement structure definitions. |

### Refinery and factory recipes

Refinery entries contain numeric item IDs `input` and `output` (unique inputs and different input/output); `inputUnits` defaults to 10 and `outputUnits` to 1, both 1..500. Default recipes convert ore IDs 154..164 to cores 165..175, and 217 to 218 at 10:1.

Factory entries contain unique positive integer `id`, numeric item ID `output`, `outputUnits` (1..100000, default 1), and `materials`. Materials are arrays of 1..32 objects with unique nonnegative numeric item IDs `item` and integer `amount` 1..100000. These parsers accept numbers, not mod:id strings for item IDs; ensure the IDs actually resolve on the active build and avoid relying on transient numbering for custom content.

```json
{
  "stationBuildSeconds": 3600,
  "moduleBuildSeconds": {"drydock": 1800, "refinery": 600},
  "refineryRecipes": [{"input": 154, "output": 165, "inputUnits": 10, "outputUnits": 1}],
  "factoryRecipes": [{"id": 1, "output": 118, "outputUnits": 1, "materials": [{"item": 154, "amount": 10}]}]
}
```

### Orbital structure presets

Each preset needs a unique lowercase `id` (letters/digits/hyphens/underscores, max 48), `name` (max 64), and construction `materials` as above. A nondefense structure needs exactly one `assembly` or `stationModel` string, max 128 characters. A defense uses one of sn_sentry_gun_001, sn_sentry_gun_002, sn_sentry_gun_003 (invalid or missing choice falls back to the first); its model scale is fixed at 17.5, and stationModel is ignored. A custom id matching a stock id replaces that preset.

| Field | Default | Limits |
|---|---|---|
| `defense` | false | Boolean. |
| `modelScale` | 1 | Nondefense 0.01..10; defense fixed. |
| `hitRadius` | 250 | 10..2000. |
| `integrity` | 12000 | 1..10000000 points. |
| `buildSeconds` | 0 | 0..2592000 seconds. |
| `range` | 5000 | Defense only, 50..20000. |
| `damage` | 120 | Defense only, 1..10000. |
| `fireIntervalSeconds` | 3 | 1..120 seconds. |
| `targetPlayers`, `targetNpcs` | true for defense | Boolean. |
| `sponsorRaces` | [] | Up to 256 distinct nonempty race-reference strings; restrict availability by sponsor. |
| `maintenance` | omitted | Optional object on defense presets only. |

`maintenance` takes `intervalSeconds` (60..31536000, required in practice), `decayPercentPerDay` (0..100, default 1), `minimumIntegrityPercent` (15..100, default 15), and `materials`. No maintenance object means no configured maintenance interval on that custom preset. Stock defenses have their own default maintenance schedule.

```json
{
  "orbitalDefenseLimit": 3,
  "orbitalStructures": [{
    "id": "frontier-sentry",
    "name": "Frontier Sentry",
    "defense": true,
    "assembly": "sn_sentry_gun_002",
    "integrity": 18000,
    "range": 5000,
    "damage": 150,
    "fireIntervalSeconds": 3,
    "targetPlayers": true,
    "targetNpcs": true,
    "materials": [{"item": 156, "amount": 200}],
    "maintenance": {
      "intervalSeconds": 604800,
      "decayPercentPerDay": 1,
      "minimumIntegrityPercent": 15,
      "materials": [{"item": 156, "amount": 20}]
    }
  }]
}
```

Check exact orbital distance/scale against the live builder preview; do not assume every field named range uses the item-stat game-unit convention.

### Placement, external docking and construction

Station definitions in stations.json can supply `externalDocks` entries of `{"position":[x,y,z],"rotation":[x,y,z]}` in station-local game units and Euler degrees. Use the station editor's placement preview to verify hull-facing and attachment orientation. External eligibility is independent of the placement: a ship must have an eligible docking role/class and the station a usable exterior attachment. Do not confuse these with ordinary `pads` (position/approach/facing).

The player station management construction UI supports rotating station and gate previews and placing/rotating exterior docking hardpoints; drag colored axis rings, use manual angles/snapping, and inspect the ghost ship and undocking displacement. Red clearance warnings are conservative oriented-bounds/swept checks, not exact triangle tests. Construction transforms are authoritative on the server, survive reconstruction and rotate attached structures with their parent. Old structures without stored orientation retain their original placement. Gate travel visuals use the gate orientation. These are placement controls, not new invented JSON setting names. Test with multiple external hull classes, obstruction, undocking, gate travel, reconstruction, reconnect and older saves.

## Per-hull camera and cockpit (ships.json)

`crosshairOffsetX` and `crosshairOffsetY` are finite metre values (positive right/up), clamped to +/-1000. Set per hull, not as player settings. First-person uses zero targeting offset; classified large ships use camera-centered free-look targeting, classified small ships do not, and unclassified hulls retain vanilla option behavior. `camera.orbitDistance` is in game units, default 3800, clamped 1500..70000; classified large hulls have an effective minimum of 50000. `cockpitModel` is an existing mod-relative GLB path or an empty string; `cockpit` is the local seat point in game units (original mount axes: +x pilot's left, +y up, +z nose).

```json
{"override": 10, "crosshairOffsetY": 12, "camera": {"orbitDistance": 50000}, "cockpit": [0, 500, 1000]}
```

Example is illustrative, not a recommended Phantom configuration. The cockpit model is separate from the exterior hull. Check both chase and cockpit aiming and target selection in free look after changing a large hull.

## NPC faction warfare, piracy and jump drives

Use the dedicated guides NpcFactionWar.md, Piracy.md, JUMP_DRIVE_RULES.md, SCANNER_DETECTION.md, PIP_LEADS.md and SQUAD_FRIENDLY_FIRE.md. They are available individually through the same in-game guide and MCP. Native APIs and JSON are preferable to global method interception; Lua hooks remain useful where the documentation explicitly exposes a hook. Do not enable overlapping patches that also replace native behavior.

Additional faction-war configuration in npc-faction-war.json: `pirateMoveMin` (600, clamp 60..3600 seconds), `pirateMoveMax` (1200, clamp min..7200), `pirateEscapeSeconds` (12, clamp 3..120), `pirateGuardCount` (0, clamp 0..24), `pirateCapitalShip` (-1, numeric ship index). The root file takes precedence over the old staged text/npc-faction-war.json path.

Additional piracy settings in piracy.json: `maximumNpcBounty` defaults to 300000 credits, `npcBountyIncrement` to 10000 credits (both positive integers, minimum 1); the actual default NPC threshold in ModPvpPiracy.Apply is 5, not the illustrative 100 in the example. Set 100 explicitly if that balance is desired.

## Player identities and origins (raceOrigins.json)

A root object configures the server-generated starting profile for a chosen permanent pilot race. Enable player identity through `playerInfrastructure.json` (`playerIdentityEnabled: true`), then opt into the origin file separately with `enabled: true`. No persistent racial stat buffs are implied. Stock races use their recognized race keys and custom races use stable mod:id keys. Void and Specters cannot be selected; a custom race is selectable only with a matching character portrait marked with `playerPortrait` set to true (boolean, default false) in characters.json. Give that character a race and portrait path. The server validates the choice; do not trust a client-created start profile.

| Root key | Meaning |
|---|---|
| `enabled` | Boolean, false when omitted. |
| `defaultStartingCredits` | Nonnegative integer up to 2147483647; omitted uses normal multiplayer starting credits. |
| `origins` | Object keyed by a race reference. Last active enabled mod supplying that race wins; unconfigured races use the normal multiplayer start. |

Each origin can contain the following:

| Key | Meaning |
|---|---|
| `startingStation` | Numeric station index or string station key; a local key resolves in the defining mod. Omitted uses the server default. |
| `startingShip` | Nonnegative integer ship index; must be a valid server hull. Omitted uses the default starting ship. Also serves as the race-specific emergency recovery hull when valid. |
| `startingCredits` | Nonnegative integer; overrides the root default. |
| `startingEquipment` | Array of numeric item indices and positive integer amounts, e.g. `[{"item":12,"amount":1}]`. Omitted keeps the normal loadout; an empty array clears it. IDs must resolve on the server. |
| `startAsPirate` | Boolean, false by default; true requires enabled piracy.json. |
| `discoverOwnModSystems` | Boolean, false by default; reveals initially hidden mod systems belonging to the selected race. |
| `discoveredSystems` | Array of numeric system IDs or string keys; invalid/missing systems cause validation failure. Starting system and normally visible systems remain visible. |
| `standing` | Object keyed by race, integer reputation -100..100. Terran/Vossk and Nivelian/Midorian are paired opposite values, so contradictory values are rejected. Mod races have independent reputations. |
| `completedMissions` | Array of mission ID strings premarked as done. |

```json
{
  "enabled": true,
  "defaultStartingCredits": 10000,
  "origins": {
    "your_mod:frontier_race": {
      "startingStation": "your_mod:frontier_station",
      "startingShip": 10,
      "startingCredits": 15000,
      "startingEquipment": [{"item": 12, "amount": 1}],
      "discoverOwnModSystems": true,
      "standing": {"terran": 20}
    }
  }
}
```

Use the root file and validate with MCP write_file or by importing the mod. Origins are for new identities/profiles, not retroactive edits to existing pilots. Use a fresh profile to test; confirm the server selects the correct station, equipment, discovered systems and portrait. Numeric hull/item indices in this schema are not interchangeable with arbitrary mod:id strings.

## Wingman groups and contracts (wingmen.json)

In addition to crew ships, radio and chance from the main guide, the root object accepts the following global rules:

| Key | Default | Values |
|---|---|---|
| `multipleGroups` | false | Boolean, permits hiring more than one group. |
| `minGroupSize` | 1 | Integer clamped 1..24. |
| `maxGroupSize` | 3 | Integer clamped to minGroupSize..24. |
| `maxTotal` | 3 | Integer clamped to maxGroupSize..48. With multipleGroups enabled and omitted maxTotal, the effective fallback is at least 12. |
| `extendContracts` | false | Boolean, enables extending contracts. |
| `extensionPricePercent` | 50 | Integer clamped 1..99 percent. |
| `extensionSeconds` | 600 | Integer clamped 60..86400 seconds. |

Rules follow active-mod order. These options do not create a custom crew by themselves: crew definitions still require valid ships. Use moderate group sizes and test contract expiry, extension and recruiting while a group already exists.

## Native fighter AI and mod flight styles

The native SMEP fighter AI is the gameplay/session option `smepFighterAi` (Settings.SmepFighterAi; default false), not an arbitrary manifest key. It enables the ES2 aim/flight model for eligible ordinary NPC fighters, independent of the global ES2 options. It excludes frigate, freighter, cruiser and carrier classes, freighter/capital specs, stationary objects, turrets and tagged event encounters. The native custom movement is disabled when the target is a protected mobile pilot; capital/freighter-class mobile players are not protected by that special case. Eligible ambient multiplayer fighters favor desktop targets, with mobile targets retained as a fallback. Ordered/mission targets and cloak/EMP restrictions retain their own rules. Test mobile and desktop players, mixed fleets, wingmen, pursuit and collision at different frame rates.

Flight style priority is event > forced multiplayer session style > ship > campaign > enabled new-game option > player setting. Per-hull `flight.rules` override global flight.json values; per-axis zero rules fall back to shared legacy values. Use the main guide's Flight styles / Flight rules sections for the tunable field catalogue. Do not confuse player options with mod content fields or add a Lua patch to intercept every frame simply to enable a native option.

## System population (systems.json)

System entries support `population`, a numeric ambient population multiplier (default 1; clamped to 0–4), and `derelictFreighters`, a boolean (default true). For example, a system entry can contain:

```json
{ "id": "quiet_frontier", "population": 0.35, "derelictFreighters": false }
```

These are native system settings, not universal limits on scripted missions or faction-war fleets. Existing systems can also be overridden. Use the normal system entry format and supply its other required fields for a new system.

Legacy mods can still supply `text/npc_population.json` with a `defaultPopulation` number and a `systems` object keyed by system identifier or display name, each containing `population` and/or `derelictFreighters`. Matching ignores case and non-alphanumeric characters. Explicit system fields win over legacy values; the legacy default applies to new systems, while existing system overrides require a matching per-system rule. The legacy custom race ID `miscallaneous` has a special vacant-system default of zero and suppresses derelicts in new empty systems unless explicitly configured. Prefer the direct system fields for new mods.

## Maintenance and verification

Source references: ModManifest.Read, ModContent, ItemStats, CombatRadar, Gun, WeaponSystem, ModPlayerInfrastructure.Parse, ModShipView, ModNpcFactionWar.Apply, ModPvpPiracy.Apply, PlayerIdentity.ValidateOrigins/CreateOriginProfile, ModWingmen.Apply, NpcShipDogfight and ModFlight. Keep their public data contracts and this reference in step. Do not expose implementation-only variables as mod fields. For any new exposed field, document its JSON location, type, default, bounds, units, effect, multi-mod precedence and multiplayer constraints, and add an example plus a validation test where useful.


### Persistent multiplayer character slots

Set `playerIdentityEnabled: true` and `maxCharacterSlots: 3` in the existing `playerInfrastructure.json` object to enable three characters on a persistent multiplayer server. Existing profiles retain their IDs and become slot 1. Additional characters have independent profile IDs, saves, race and portrait, starting assets, faction membership, station ownership and recovery records. Authentication credentials and moderation roles/bans are shared by the original account. Only one character from that account can be connected at a time (existing same-character observer/control behavior is retained).

In the station Multiplayer → Profile → Characters section, choose a slot, then disconnect normally and rejoin. The server also accepts `/character` and `/character <slot>`. Choosing an empty slot creates a new profile; its race and portrait are selected through the existing identity setup. Selection requires the controlling device to be docked and other devices to be disconnected. The configured cooldown is persisted. Lowering the slot limit prevents creating additional slots beyond that limit but does not delete existing characters. There is no deletion or reroll command. Device linking and administrative deletion/pruning of grouped profiles are deliberately restricted until group-safe lifecycle operations are implemented. Co-op campaigns are excluded. Local persistent-world hosts may select a character while docked; the current character must save successfully before selection changes. End hosting normally, then host the same persistent world again to load the selected slot. This disconnects guests. Back up the entire ServerProfiles directory (HostedWorld for a local persistent host) before deploying or rolling back this feature.


## Dedicated equipment bays

A hull can reserve empty slots for particular **equipment kinds**, separately from ordinary equipment slots and factory-installed items. Set `integrated.equipmentBays` in a ship entry to an array of existing equipment item references (base numeric IDs or stable mod item keys). Each reference identifies the item's native equipment kind, not an exact item lock. Repeated kinds collapse to one bay. Omitted values leave earlier definitions unchanged; an explicit empty array removes configured bays. Invalid/non-equipment references are rejected. For example:

```json
[
  { "override": 37, "integrated": { "khadorDrive": false, "equipmentBays": [85] } },
  { "override": 0, "integrated": { "equipmentBays": [90, 82] } }
]
```

The first example replaces an intrinsic Khador Drive with an empty jump-drive bay; the second adds a drill and scanner bay to a hull. A compatible upgrade can use the same bay. A jump-drive bay does not accept cruise drives. Empty bays add no general capacity and grant no free equipment; a fitted item occupies the bay, ordinary class/availability rules and one-per-kind restrictions still apply, and removing the item restores the original capacity. The legacy optional integrated cloak bay remains available without configuration. Explicit bays do not depend on the cloak-bay setting. Built-in equipment uses its own factory mounts rather than counting twice. The server uses the same bay accounting for recovery and loaner slot checks. Restart with matching client/server builds before enabling.

## Other native mod extension points

- `races.json`: `showReputation: false` hides a custom race's status-page reputation box only; defaults to true. Diplomacy, reputation and hostility remain unchanged.
- `npc-faction-war.json`: `blockBattleRespawns: true` prevents death respawn at active NPC faction battle orbits, including paused engagements; the normal server alternate-station resolver remains responsible. Defaults to false. `battleMusic: "factionwarfare"` selects a custom track (provide `music/factionwarfare.ogg`) in the normal encounter music selector while a live pilot is in an active faction battle. Omitted values retain earlier active configuration; an empty track clears the override.
- `game.weightLoungeSpecies(systemName, stockSpeciesId, chancePercent)`: registers a weighted stock civilian identity (0–7) at agent creation, before names, portraits and offers are generated. System display names compare without punctuation or case. Use 4 for Octopod, 7 for Grey; this does not alter custom territorial faction ownership. Weights share a single 0–100 draw; unused probability retains the normal species. Later registrations replace the same system/species, and `game.off` or script shutdown removes the registration. Distinct from `game.weightLoungeRace`, which controls custom race visitor appearance. Invalid combat-only civilian species fall back to Terran.

## Original fighter hull traffic

Original ship overrides now accept explicit `traffic.races` and `traffic.weight` for ordinary fighter selection (patrols, escorts, raiders and other native fighter rolls). For example, `{ "override": 37, "traffic": { "races": ["my_mod:grey"], "weight": 1 } }`. Race references accept numeric IDs, race words or qualified mod IDs. Weight zero disables this candidate; an empty race array clears the explicit assignment. No original hull becomes eligible merely because it has weapon configuration. Stock capital/freighter hulls and capital/freighter ship classes are excluded. A custom race uses its available candidate pool regardless of the global mod-traffic chance. Other factions' traffic and ordinary freight remain independent.


## Racial mission progression

Bar mission graphs use their existing `startsWhen` condition and `once` flag for progression. For example:

```json
{
  "format": "gof2mission",
  "kind": "mission",
  "title": "Ancient Secrets",
  "startsWhen": "rank >= 15 and standing(my_mod:grey) >= 60 and missionscompleted(my_mod:grey) >= 30 and quest(grey_recovery) == 2",
  "once": true,
  "steps": []
}
```

The Mod Builder's **Starts when** field accepts this expression. All requirements connected with `and` must hold. The usual race eligibility list is independent. `missionscompleted(race)` counts successful ordinary freelance missions only (including eligible squad members), not named graph missions, failures or abandonments. `quest(name) == 2` checks successful named graph completion; a repeating graph can satisfy prerequisites, too. Use the mission filename without extension. `once` prevents another acceptance after success; it does not prevent retry after failure. Older saves start with zero racial service because their total mission count does not identify commissioning races.

In persistent multiplayer worlds, the server filters offers per requesting character and rechecks every squad member at acceptance. Rank comes from the host's live character or the latest accepted server profile save; standing comes from the native profile reputation system. Server-owned service totals, freelance completion IDs and named graph completions are persisted in accounts.json against the character's unique profile, not supplied by the client save. Existing race-origin precompleted missions satisfy prerequisites. Dedicated and persistent hosted sessions require a controlling profile for gated missions; unprofiled sessions can still play ungated missions. Built-in multiplayer examples retain their existing behaviour. Multiplayer gating supports rank, standing(race), missionscompleted(race), quest(name), numeric arithmetic/comparisons, and boolean operators; unsupported expressions fail closed rather than evaluate against the host's character. Single-player conditions retain the existing broader expression vocabulary.

For custom factions whose civilian species differs from their borrowed visual look, add `"civilianSpecies": 7` to the race definition (stock species IDs 0–7; Grey is 7, Octopod is 4). A civilian of that species in the faction's own orbit commissions a mission on behalf of that custom faction; the visual species remains unchanged. Other visiting species count toward their own commissioning race, not the orbit owner. A generated custom commission is checked against the commissioning station's owner and configured species on the server. The ordinary freelance protocol still relies on the client's accepted mission and result reports; the new ledger prevents client-uploaded counters and duplicate recorded IDs, but does not make legacy freelance objective simulation fully server-authoritative.

## Disable optional remake features

In mod.json, `"disableStationFacilities": true` disables the stock personal station facility investment feature (including buying licences, construction, repairs, collection and demolition). Saved facilities are retained. Player-built station modules, player infrastructure and advanced economy are independent. `"disableWorldOperations": true` suppresses the world director's community operation goals (such as Operation Black Sun), their progress display and new starts, including admin starts. Existing operation records are retained; ordinary world skirmishes, individual career contracts, named missions and NPC faction warfare remain independent. Both flags default to false; an active mod's true flag takes precedence over other settings.

Alternatively, put the same two boolean fields in `text/remake_features.json`. This allows configuring a mod from older builders that cannot edit the new manifest fields. A true flag in either file wins; omit the fields or set both to false to restore the feature.


## Personal station facility balance and world operations

The optional `text/remake_features.json` file supports the following additional sections. Existing disable flags remain independent. Omitted fields retain vanilla defaults; the last active mod defining a section supplies that entire section. The two gameplay JSON files cannot be excluded from multiplayer signatures.

```json
{
  "disableStationFacilities": false,
  "disableWorldOperations": false,
  "disableBuiltinWorldOperations": true,
  "facilities": {
    "valuePerTech": 2800, "techBase": 4, "slotLimit": 6,
    "slotPrices": [150000,300000,600000,1200000,2400000,4800000],
    "choiceCount": 3, "minimumTech": 1,
    "paybackHours": 10, "storageHours": 4, "minimumProductValue": 50,
    "demolitionRefund": 0.25, "gearRate": 0.5, "creditsRate": 0.6,
    "maxUnitsPerHour": 80, "materialMultiplier": 1,
    "tierRate": [1,1.8,2.5], "tierCost": [1,1.5,2.5],
    "tierMinutes": [45,60,90], "lifeHours": [10,15,20],
    "maintenanceHours": 2, "breakdownHours": 3, "breakdowns": true,
    "kindWeights": [30,25,15,20,10],
    "allowModItems": false, "allowMobileStations": false,
    "stationProducts": { "78": ["credits",118], "my_mod:example_station": [] }
  },
  "world": {
    "skirmishHours": 2, "goalScale": 1,
    "initialOperationDelayMinutes": 1, "initialSkirmishDelayMinutes": 20,
    "skirmishAnnouncementMinutes": 10
  }
}
```

Facility tier arrays contain three values (tiers 1–3); licence prices contain six values. The slot limit can restrict new investments to 0–6 without invalidating saves with more previously acquired slots. `kindWeights` order is goods, consumables, gear, blueprint parts, credits; weights need not sum to 100. A zero material multiplier removes the construction material requirement. The stationProducts map uses original station numbers as strings or stable qualified mod keys; a list overrides the normal products, an empty list prevents new facilities. Existing investments retain their product and saved construction/breakdown timestamps. Explicit station rosters can use qualified item keys or credits, regardless of normal random product eligibility. These are personal investments, not player infrastructure modules. World skirmish interval zero disables scheduled skirmishes. Goal scale and interval, if supplied, are applied on server start; subsequent admin commands can change them for the running server.

World operations can be authored in `events/*.gof2world` or `text/world_operations.json`. Entries replace earlier definitions by key. `removeOperations` and `removeEvents` remove earlier definitions; disableBuiltinWorldOperations removes only the stock operation roster, preserving custom operations and ordinary events. For example:

```json
{
  "removeOperations": ["black_sun"],
  "operations": [{
    "key": "example_patrol", "title": "Patrol the frontier",
    "stationKey": "my_mod:example_station", "weight": 10,
    "phaseDays": 3, "restHours": 6,
    "climax": "example_finale", "climaxDelayMinutes": 45, "climaxIntervalMinutes": 60,
    "rewardTiers": 5, "topCount": 3, "topMultiplier": 1.5,
    "minimumContribution": 1,
    "creditsPerTier": 12000, "creditsPerShare": 60000,
    "renownPerTier": 80, "renownPerShare": 1500, "renownShareCap": 600,
    "tokensPerTier": 2, "tokensPerShare": 30, "tokensShareCap": 10,
    "phases": [
      {"goal":"missions","target":25,"hours":24,"rewardMultiplier":1},
      {"goal":"deliver","itemKey":"118","target":500,"hours":12,"rewardMultiplier":2}
    ]
  }],
  "events": [{
    "key":"example_finale","kind":"waves","title":"Frontier defence",
    "raceKey":"pirates","shipKeys":["25"],"budget":30,"weight":0,
    "credits":20000,"creditsPerPoint":2000,"renown":100,"renownPerPoint":20,"tokens":5,
    "victoryMultiplier":1.5,"defeatMultiplier":1,"allianceBonus":0.2,
    "presenceSeconds":120,"creditCap":400000,"renownCap":3000,"tokenCap":40,"pointsPerToken":3
  }]
}
```

The original numeric fields remain supported. Qualified references are available as stationKey (operation or event), raceKey, allyRaceKey, shipKeys and delivery itemKey. Supported phase goals are kills, pirates, ore, missions, profit, fund and deliver. An empty climax means no final battle. Phase hours zero inherits phaseDays; climaxIntervalMinutes zero schedules at the delay without rounding to the next clock boundary. Weight zero excludes automatic picks but permits manual starts. Operation payouts use configurable progress tiers plus contribution share, multiplied by top-rank and phase factors; event payouts use individual points/presence and configured caps. Unknown goals, malformed timings, out-of-range rewards and missing climax definitions are reported and excluded. These rules are distinct from NPC faction wars and racial mission progression.


## Persistent crew pilots

The existing `wingmen.json` supports a new optional `crew` object, independently of the temporary wingman contract settings (multipleGroups, maxTotal, extendContracts, and so on). The existing crewChance, ships and radio fields continue to control custom starter hulls and dialogue. Omitted fields preserve vanilla behavior; the last active mod defining a crew object supplies the section. A mod's enabled=false prevents persistent crew recruitment and flight without disabling original hired guns. It does not erase saved pilots. The server/session Crew option can still turn the feature off.

```json
{
  "multipleGroups": true,
  "maxTotal": 12,
  "crew": {
    "enabled": true,
    "sharedSlots": false,
    "maxCrew": 6,
    "maxCompanions": 12,
    "recruitmentChance": 25,
    "minimumRank": 0,
    "campaignUnlock": 16,
    "allowKaamoRecruitment": false,
    "recruitmentSpecies": [0,2,3],
    "offerRankBelow": 3,
    "maximumLevel": 0,
    "capAtPlayerRank": true,
    "hireMinutes": 30,
    "signingMinutes": 15,
    "extendMinutes": 60,
    "maxPaidMinutes": 300,
    "graceMinutes": 120,
    "lowPayMinutes": 5,
    "baseWage": 81.6,
    "wageLevelCubed": 0.128,
    "wageMultiplier": 1,
    "minimumWage": 10,
    "difficultyPay": [0.8,1,1.25,1.6],
    "loyaltyPerHour": 0.02,
    "maximumLoyalty": 0.25,
    "longBlockMinutes": 120,
    "longBlockDiscount": 0.1,
    "skillMaximum": 10,
    "skillBase": 3,
    "skillLevelsPerPoint": 2,
    "startingSkillPoints": 2,
    "startingSkillLevelsPerPoint": 4,
    "skillPointsPerLevel": 2,
    "xpMultiplier": 1,
    "killXp": 1,
    "assistXp": 0.5,
    "flightXpPerMinute": 0.25,
    "minimumStartingShipPrice": 10000,
    "maximumStartingShipPrice": 60000,
    "gunMinimum": 0.5,
    "gunMaximum": 0.8,
    "hullDamageReduction": 0.25,
    "armorMultiplier": 2,
    "shieldMultiplier": 2,
    "retreatMinimumNerve": 3,
    "retreatBase": 0.15,
    "retreatPerNerve": 0.03,
    "dismissalRefund": 1,
    "liquidationFraction": 0.5,
    "miningTimeMultiplier": 1,
    "miningYieldMultiplier": 1,
    "salvageTimeMultiplier": 1,
    "haulDockSeconds": 15,
    "radioChance": 0.35,
    "radioCooldownSeconds": 45
  }
}
```

The example gives six persistent crew slots independent of twelve temporary wingmen. Vanilla defaults are sharedSlots=true, maxCrew=3 and maxCompanions=3. With sharedSlots=true both recruitment methods check the combined capacity; maxCrew and the original maxTotal remain separate upper bounds. With sharedSlots=false maxCompanions is ignored. Limits are 0–48 per setting; old saved pilots above a lowered limit are retained, but additional hiring is refused and deployment is limited. Existing temporary contracts remain intact. Higher limits require multiplayer performance testing.

RecruitmentSpecies contains stock civilian portrait/species IDs (0–7), not custom political faction IDs. Local eligible species (including a custom faction's configured civilianSpecies) are preferred, otherwise the first permitted species is used. RecruitmentChance is the percent chance per lounge. maximumLevel=0 uses the ordinary player level ceiling (20); skillMaximum is 1–10, matching the existing skill scale. XP cannot be earned above the configured ceiling; existing XP is not removed. DifficultyPay is Easy/Normal/Hard/Extreme. Wages, signing fees, extensions and prepaid caps are enforced by native hiring/pay logic. Values are range-checked when reading the mod; malformed sections are reported as configuration errors. Gun and hull modifiers interpolate over the configured skill scale. Existing saved contracts, earned experience and equipment remain intact. The normal crew death rule and cargo-drop setting are unchanged. Multiplayer crew still uses the existing orbit-authority/client profile model; these rules do not make all crew simulation server-authoritative.
