# Advanced economy (initial native implementation)

This optional feature affects shared multiplayer NPC shop commodity rows only. Single-player,
co-op campaign, player marketplaces, owned Kaamo storage, equipment and ship stock retain existing rules.

Create `advanced-economy.json` at the root of a mod. Nothing is enabled by default.
Example (replace station and item references with valid station/commodity IDs or mod keys):

```json
{
  "enabled": true,
  "persistentInventory": true,
  "saveInventory": true,
  "simulateUnvisitedStations": true,
  "stationProduction": true,
  "stationConsumption": true,
  "tickIntervalSeconds": 900,
  "stockRules": [
    {
      "station": 106,
      "item": 101,
      "initialStock": 100,
      "targetStock": 100,
      "maximumStock": 200,
      "productionPerTick": 15,
      "consumptionPerTick": 5
    }
  ]
}
```

Each row is opt-in; unmanaged rows follow vanilla restocking including rare goods.
The target is a reference for future pricing/trade, not an automatic refill.
The host retains managed stock through vanilla shipments. With saveInventory enabled on a persistent host or dedicated profile server, balances (including zero and resale provenance) are saved in advanced-economy-stock.json in the server profile folder, with atomic writes and backup recovery. Saving is batched at most every ten seconds and attempted at orderly shutdown. A corrupt primary and backup suspend saving rather than overwrite recovery data. No offline catch-up is simulated.
Production and consumption use explicit units per tick. Stock is updated from existing
server stock transactions, and the ordinary stock broadcast carries changes to clients.
With simulateUnvisitedStations enabled, all configured NPC stations run on one economy tick, even if nobody has visited them. Otherwise only generated shops participate. No vanilla dealer lists are generated for unvisited stations. Sales over a row's
maximum follow the existing shop-cap behaviour: excess is accepted but not retained.
Unmanaged rows retain the vanilla credit transaction protocol; managed rows can opt into the server-priced path described below.

Mod Builder > Advanced economy edits toggles, interval, commodity rows, system profiles and routes. Station, system and commodity pickers use normal mod dependencies. Stock rules can use a system reference instead of a station reference to apply to each NPC station in the system. An explicit station rule overrides that mod's system default for the same commodity, irrespective of JSON order. The root file is
included in multiplayer mod checks and export. Later active enabled configurations
override a duplicate station/item row; their inventory tick interval also wins.
Disabled files contribute nothing. Emergency fuel at the three special stations is
excluded. No configuration is automatically installed or activated.

## Optional trade routes and wartime demand

Enable `regionalTrade` to process directed `tradeRoutes` (default false). Both
endpoints must have a managed stock rule for the commodity. Each route links
distinct NPC stations with a reachable path through the jumpgate graph. The source exports surplus above target, capped by capacity
and the destination's shortfall, including reserved incoming cargo.

Example route (replace references with actual station and commodity IDs):
```json
{ "source": 1, "destination": 2, "item": 101, "capacity": 25, "travelTicks": 2, "warLossPercent": 20 }
```

A shipment has a finite quantity, is debited at departure, and arrives after
the specified number of economy ticks. One shipment per route is allowed in
transit. An overfilled destination holds cargo pending room. In-flight cargo
is saved alongside balances. Disabling/removing a route freezes its in-flight
cargo until the same route returns. With unvisited simulation off, both
stations must have generated shops before the route operates.

Enable `warPressure` for category-specific extra demand via each commodity
row's `warDemandPerTick` (default 0). The existing NPC faction campaign
classifies frontlines; normal systems have pressure 0, frontline stations default to 50
and stations in active battle systems default to 100. Configure both with frontlinePressurePercent and battlePressurePercent (0–100). Extra consumption scales with pressure.
Enable `tradeDisruption` as well for deterministic losses on shipments
according to `warLossPercent` and the higher endpoint's pressure.
Physical freight is optional (see below); no coordinate-proximity trade routes or offline catch-up.

Enable automaticRoutes to discover suppliers for shortages, using shortest reachable paths with deterministic ties, automaticRouteCapacity, maxAutomaticHops, ticksPerHop and automaticRouteWarLossPercent. Explicit routes also discover multi-hop paths. A route without a path pauses in-flight cargo; path reopening resumes it. Enable playerGateRouting separately for directional operational public gates without access restrictions. Gate topology and war classification are refreshed each tick; the highest route pressure determines departure losses. By default this is abstract transport; physical freight can materialize these shipments in occupied orbits.


## Dynamic pricing and freight

Enable `dynamicPricing` together with `saveInventory` on a persistent profile server.
Only explicitly managed commodity rows use the server-priced transaction path. NPC shops compete within their star system rather than having identical forced prices. A local scarcity/surplus quote is calculated from each orbit's own inventory and target, then compared to the cheapest available configured NPC competitor. The station subsidizes its price toward the competitor when possible; the shared system supply quote is the lower bound of that subsidy. A cheaper orbit is not forced to raise its price. The subsidy covers up to 85% of the price gap by default, scaled by neighbouring surplus relative to the local shortage. No neighbouring stock means no subsidy. This models competitive pricing capacity, not an NPC cash account or an actual cash subsidy.
For a commodity, the system reference sums managed stock and targets and weights import distance by stock. Other goods, weapons, equipment and dealer hulls use the local and system aggregate commodity supply. An orbit without managed data for an item uses the system reference for that item. Systems without managed rows use balanced supply and zero import hops (war still applies). Configured unvisited orbits contribute saved or initial balances to prices even when unvisited simulation is disabled.
The host uses a deterministic system-specific base price and system-wide war pressure; both single-player and multiplayer apply the same competitive pricing and marginal stock boundaries. Trades refresh the quotes for occupied NPC shops in the affected system. Faction taxes and other explicit station policies can still affect final charges. Player-set marketplace listings, free story gifts and Kaamo storage are not repriced. Ordinary goods and hulls retain their existing purchase/stock protocols. A configurable
buy/sell spread and marginal per-unit pricing prevent profiting from an immediate bulk
buy-and-resell solely by moving along the stock curve. Each batch quotes the sum of all
unit prices rather than selling or buying the whole batch at the first unit's price. Both the quote and the actual credit/cargo
transfer are checked on the server; changed quotes are rejected and refreshed. The existing
station transaction journal contains the economy snapshot, player balances and faction VAT
targets so interrupted transactions can be replayed without a second debit. Existing player
profile upload validation still applies; this is not a complete rewrite of profile security.

Settings (all feature switches default false): `dynamicPricing`, `transportCosts`,
`scarcityMarkupPercent` (100), `surplusDiscountPercent` (30), `warMarkupPercent` (50),
`transportCostPerHopPercent` (5), `sellSpreadPercent` (10). Prices are bounded between
10% and 2000% of the underlying list price and int range before faction adjustments.
The hangar shows buy/sell quotes, both local and system stock/target, war pressure and weighted import hops; the item catalogue shows the current station's actual inventory.

## Rapid inter-orbit trade

Configured NPC markets within a system exchange surplus commodities automatically, independently of the regional trade and physical freight switches. Default interval: 15 seconds. Each destination can receive up to 25% of its target per pulse, subject to supplier surplus, the destination's remaining shortfall, and reserved incoming freight. The most undersupplied destinations are serviced first. Transfers preserve inventory, resale provenance and stock-weighted import distance; they do not generate ships, physical freight manifests or raid events, and require no gate. Existing in-flight same-system shipments may finish, but new same-system freight routes are bypassed while local orbit trading is enabled. Inter-system freight is unchanged. Unvisited simulation rules and NPC marketplace exclusions still apply.

JSON settings: `competitiveSubsidyPercent` (85, 0–100), `localOrbitTrade` (true), `localTradeIntervalSeconds` (15, 5–300), `localTradeCapacityPercent` (25, 1–100). Updated clients and server are required because the price quote payload includes local and competitor data.

## Player marketplace procurement

Enable `playerMarketTrade` alongside dynamic pricing and saveInventory. Set
`playerMarketBudgetPerTick` (default 0 credits) and `playerMarketUnitsPerTick` (100).
A finance-authorized player-station manager must also opt their station in under
Marketplace settings or /station npc-market <id> on|off.

After NPC shipments and production/consumption, NPC stations with shortages can buy
commodity escrow listings from opted-in player stations in the same system. With regionalTrade and automaticRoutes enabled, procurement can also reach markets over the directed public gate graph, within maxAutomaticHops. Imported stock records the route distance. Marketplace procurement is an immediate abstract delivery, not a delayed NPC shipment. Purchases are
bounded by deficit after reserving incoming NPC shipments, per-tick global credit and unit budgets, and the destination's quoted
price including marketplace taxes. Escrow, seller/faction proceeds, station taxes and NPC
stock are journalled together. This is an abstract NPC credit source, not a transfer from
a player treasury. No private storage, factory stock, ship listings or construction escrow
is modified. NPC buyers are anonymous; enabling this specific market channel authorizes
them independently of player-specific access rules. Player-to-player listings remain priced
by their owners. NPC construction supply is separately opt-in; player-built gates are already usable for NPC-to-NPC shipments.

## Verification

Edit-mode tests cover stock bounds, zero balances, routing, demand, shipment losses and
price calculations. Unity compilation, test execution, dedicated-server restart recovery,
client profile handover and multiplayer price race tests are required before enabling the
system on production servers. Offline simulation intentionally pauses.

## NPC construction supply

Enable `npcConstructionSupply` with dynamic pricing and saved inventory, and set `npcConstructionUnitsPerTick` (default 100). NPC stations supply only managed commodity surplus above target, after ordinary trade routes. Funded construction and module buy orders are consent to supply; the bid must cover the marginal source price including route distance. Supply is local unless regional automatic routing is active. The posted bid is consumed from existing escrow as an NPC credit sink. No player seller is credited. The same journal records stock, delivered materials, build funding and any refunds. Deliveries are abstract and immediate. No independent jumpgate construction contribution is supplied.

All regional economy phases share one topology and shortest-path cache per tick. Hangar commodity details show stock relative to target, including the numerical shortage or surplus.

## Restricted player-built gates

Enable `restrictedGateRouting` alongside `regionalTrade` and `playerGateRouting` to let authorized gate managers explicitly allow anonymous abstract NPC commerce through restricted gates. The security tab and `/station jumpgate-npc <orbit> on|off` manage this consent. No player access rule is altered. Consent is tied to the current owner; reclaimed gates clear it. Scrapped, unbuilt, destroyed, EMP-disabled or unlinked gates remain unavailable. Unrestricted public routing continues to work independently.

Profile settlement rejects malformed duplicate/integrated cargo rows on advanced-pricing client uploads, uses saturating worth calculations, and replays absolute cargo targets without duplicating rows. Economy journal snapshots are validated before any account is changed. EditMode regression coverage is provided; actual process-kill and restart tests remain required. The general client-authoritative gameplay income model remains unchanged.

## Release verification checklist

Use disposable persistent server profiles and keep copies of the economy and station registry files. Run EditMode AdvancedEconomyTests before multiplayer testing. In a two-client session, race purchases of the last units, attempt stale quotes, test a funded construction order with a partial fill, cancel the remainder, and compare source stock, escrow and delivered quantities. Disconnect during a pending trade and reconnect; the server's persisted balances must prevail. Interrupt a disposable server after durable journal creation, after profile settlement, after writing the economy snapshot and before journal cleanup, then restart each time; compare final cargo, credits, faction VAT, construction escrow and stock against the same uninterrupted control trade. Test public, restricted/consented, owner-transferred, and EMP-disabled gate paths. Run a long session with the intended number of systems and managed rows and profile the economy tick, including journal disk writes. None of these process-kill or load tests is implied by the EditMode regression coverage.

## Physical freight (persistent multiplayer)

Enable physical freight in the Advanced Economy settings of the Mod Builder, or add these fields to the existing advanced economy configuration:

```json
{
  "persistentInventory": true,
  "saveInventory": true,
  "regionalTrade": true,
  "automaticRoutes": true,
  "physicalFreight": true,
  "automaticRouteCapacity": 2500,
  "rhinoCapacity": 2500,
  "cormorantCapacity": 400,
  "freightPerOrbit": 4,
  "freightSalvagePercent": 25,
  "tickIntervalSeconds": 900,
  "freightDispatchSeconds": 60,
  "freightTravelMinSeconds": 30,
  "freightTravelMaxSeconds": 90,
  "freightUnloadMinSeconds": 15,
  "freightUnloadMaxSeconds": 30,
  "freightWreckLifetimeSeconds": 300,
  "rhinoFreightSpeedPercent": 75,
  "cormorantFreightSpeedPercent": 125
}
```

Physical freight requires a persistent server profile and saved regional inventory. Existing installations retain abstract transport unless opted in. Default Terran traffic mixes native cargo freighters, Rhino (51) and Cormorant (36). Other races default to their native freight model, using the mod race's configured look where relevant. Override the optional `rhinoShip` and `cormorantShip` fields for the default Terran pool, or configure explicit per-race fleets below. NPC freight capacities are independent of purchasable ship stats. A shipment carries a single commodity, with its quantity constrained by supplier surplus, destination deficit, route capacity and the selected hull capacity. Set route capacity and stock targets sufficiently high for bulk loads to occur.

The persistent ledger reserves cargo from suppliers, records freight identity, hull fraction, current orbit, cargo remaining and progress, and credits only surviving deliveries. In occupied orbits a bounded number of freighters materialize via the existing NPC network runner, moving between station and gate/arrival lanes. Materialized legs advance on actual waypoint arrival and EMP recovery; unmaterialized legs advance on their own randomized travel countdown, including systems with no players. Some generic ambient freighters are replaced rather than adding traffic indefinitely. The flight is hybrid: exact gate traversal, docking and spatial position continuity are not simulated across every orbit.

EMP-disabled freight can be tractor-stolen. Destroying a freighter cancels its delivery and creates a recoverable wreck with the configured fraction of remaining cargo. Wrecks expire after the configured lifetime (five minutes by default). Claims are limited by the ledger's cargo, the claimant's available hold capacity and tractor reach, and journalled with persistent profile changes. NPC combat remains orbit-runner simulated under the existing multiplayer model. Player-market procurement and construction orders remain abstract; escorts and physical player-market deliveries are not implemented by this option.

### Race-specific economy fleets

Use Mod Builder → Advanced Economy → Economy traffic fleets by race, or add `freightFleets` rows to `advanced-economy.json`:

```json
{
  "nativeFreighterCapacity": 2500,
  "nativeFreighterSpeedPercent": 100,
  "freightFleets": [
    {"race":"terran","ship":"native","capacity":2500,"weight":3,"speedPercent":100},
    {"race":"terran","ship":"51","capacity":2500,"weight":1,"speedPercent":75},
    {"race":"terran","ship":"36","capacity":400,"weight":2,"speedPercent":125},
    {"race":"vossk","ship":"native","capacity":3500,"weight":1,"speedPercent":90},
    {"race":"nivelian","ship":"native","capacity":2500,"weight":1,"speedPercent":100},
    {"race":"midorian","ship":"native","capacity":3000,"weight":1,"speedPercent":95}
  ]
}
```

Each configured race's rows replace its default pool. Race references accept base race names/numeric IDs or stable mod race keys; ship references accept a content reference or `native` for the original racial cargo ship (Vossk index 13; index 15 uses the corresponding racial cargo assembly for other races). Races without distinct native cargo models borrow the existing game look. Capacity is 1–100000 tonnes, speed is 10–500 percent of normal freighter speed, and relative weight is 1–1000. The server chooses among hulls that can fit the requested cargo using relative weights; if none can, it selects among the largest available hulls and caps the dispatch to that capacity. Smaller loads may use larger hulls. Increase the route capacity too if larger shipments are desired.

The originating station's NPC faction controls the fleet; its race, chosen hull reference and speed remain with the shipment across system changes and restarts. Existing shipments without fleet fields select a hull without re-debiting or discarding their cargo. Removing a selected race or hull mod freezes that physical shipment rather than silently reassigning it. This config covers NPC racial factions, not player-owned factions.

### Independent freight timing

All intervals are configurable in Mod Builder. Station production, consumption, wartime demand and NPC market/construction procurement remain on `tickIntervalSeconds` (900 seconds by default). Freight dispatch checks run every `freightDispatchSeconds` (60 seconds). Each unmaterialized leg chooses an inclusive random delay between `freightTravelMinSeconds` and `freightTravelMaxSeconds` (30–90 seconds). A materialized leg instead advances when its ship reaches the waypoint, provided EMP is not active; speed percentages control the actual flight. At the destination, unloading counts down between `freightUnloadMinSeconds` and `freightUnloadMaxSeconds` (15–30 seconds) once an approach is complete; if no ship materializes it uses the abstract countdown directly. A full destination keeps the remaining cargo in transit until storage becomes available. Cargo salvage expires after `freightWreckLifetimeSeconds` (300 seconds).

Freight timing options accept 1–86400 seconds, with each maximum clamped to at least its corresponding minimum. Station flow keeps its original 60–86400 second range. Travel/unloading progress is persisted as remaining active server seconds, not a wall-clock deadline; offline time does not advance shipments. Legacy snapshots migrate on the next freight pulse without re-debiting stock. The older `travelTicks` and `ticksPerHop` still govern non-physical regional trade, not the independent physical-freight clock.

Suggested multiplayer validation: compare source/destination inventory before and after delivery, theft, destruction and simultaneous salvage attempts; restart during a shipment; transfer orbit ownership; verify both hulls, EMP delays, scaled station/gate approaches and ambient replacement limits.


## Pirate raids on physical freight

Physical freight uses the active pirate-sighting board: roaming pirate bosses threaten only their current orbit; outposts threaten every orbit in their system. The board's pirate-events option must be enabled. Ordinary decorative pirate traffic is not a persistent presence signal. On entering an eligible orbit, or when a sighting moves there during transit, the server rolls one raid attempt per shipment per orbit visit. Three tagged raiders materialize alongside the shipment in its occupied orbit. A newly occupied raid gets up to 20 seconds of cumulative observation time before departure; leaving the orbit immediately removes the hold. Materialized raiders deal normal weapon damage, including hull/shield damage and EMP. A surviving physical freighter reaching its endpoint escapes without a second simulated theft/destruction roll; a destroyed freighter follows the normal immediate freight-loss and salvage path. Unmaterialized shipments still roll the configured simulated outcome when departing an orbit or unloading. If players leave before the physical raid resolves, the abstract path resumes with the recorded hull and raider casualties.

Optional keys in the same root `advanced-economy.json` (last active physical-freight configuration wins):

| Key | Default | Meaning |
| --- | ---: | --- |
| `freightPirateRaids` | true | Enable raids when physical freight is active. |
| `freightPirateAttemptPercent` | 80 | Attempt probability, 0–100. |
| `freightPirateTheftPercent` | 40 | Unopposed theft probability, 0–100. Theft removes 40–100% of current cargo, minimum one unit. |
| `freightPirateDestructionPercent` | 30 | Unopposed destruction probability, clamped to the remaining percentage after theft. |
| `freightPirateKillRemainingPercent` | 25 | Percentage of successful-attack probability retained after each player-confirmed raider kill, 0–100. All three raiders dead guarantee failure, regardless of killer. |

For abstract raids, remaining odds are attack failure; each player-confirmed kill multiplies both successful outcomes by the configured factor. Raid identity, defeated slots, player kills and observation progress survive ledger reloads. NPC kills remove their slot without giving a player-intervention bonus. The server rejects duplicate death reports and only accepts a kill from a pilot in the shipment's orbit using the existing proxy authority checks. An absent player does not freeze an encounter. An offscreen destroyed shipment disappears without a physical salvage crate; direct physical ship destruction retains the ordinary salvage rule. For each departure resolution, and actual physical destruction/tractor theft, COMMERCE news publishes after the corresponding economic save/commit. Disconnected routes, EMP-disabled freight and full destination inventories report a delay after 120 active freight pulses, and a recovery when the delay clears. News is not a separate durable transaction outbox; a crash after the economic save but before GalNet publication can lose a report.

Verify a shipment with no reported pirates, a boss sighting in a different orbit of the same system, a roaming boss moving into the freight orbit, a system-wide outpost, actual raider gun damage and destruction in an occupied orbit, survival without a duplicate loss roll, a pirate-controlled sighting with no observers, an observing player who leaves without a kill, one/two/three player kills, a duplicate kill packet, multiple players, authority handover, restart with a raid pending, same-system shipment, partial theft and destination-full delays. Check that no cargo is created, a departed raid does not respawn, and both clients receive the same COMMERCE news. Matching server and client builds are required (freight manifest gains two fields). The new odds and snapshot EditMode tests do not substitute for those multiplayer tests.

### Freight distress and rescue rewards

Active pirate raids broadcast a named orbit, destination, cargo commodity and amount, destination-market shortage with/without the cargo, and the rescue reward. Pilots in flight in the incident system receive a radio popup with a randomly generated portrait matching the freight race (including a mod race's configured appearance). No distress call appears in server chat. Docked pilots see the dated distress report on every station's local news ticker in that system; the report is published once per raid even when no pilots are present, and follows ordinary news expiry. Each raid's radio call is sent once per connected client, with at least 15 seconds between distress calls for that client. New arrivals are eligible while the raid remains active. The shortage estimate is based on current destination stock and its target, not a prediction of other incoming freight or the exact future price.

Additional physical freight configuration keys: `freightDistressCalls` (true), `freightRescueReward` (20000 credits, 0 disables), `freightRescueRewardMode` (split). Modes: `split` shares a fixed pool equally among distinct credited player accounts, `flat` gives the full amount to every contributor, `single` gives the whole pool to the highest kill count, `weighted` shares proportionally to kills. Ties and indivisible credits use account ID ordering. At least one confirmed raid pirate kill and a failed pirate attack (physical survival or no simulated cargo loss) are required. The reward is paid once per rescued raid, not once per kill, including offline contributors. Actual destroyed or robbed shipments do not receive a reward for a successful pirate attack. Credit payment and removal of the pending reward are journalled together; pending payments survive restart. This uses the same absolute profile target settlement as station trades and requires persistent multiplayer profiles. Test remote credit display, offline payment, reconnect and interrupted journal recovery in addition to the EditMode allocation and validation tests.

A player who actually steals cargo from that shipment during its active raid is excluded from the rescue payout, even if that player kills pirates as well. The exclusion is persisted and committed with the theft transaction; other genuine defenders remain eligible.

### Custom freight distress messages

Set `freightDistressMessages` to an array of default variants and `freightDistressFactionMessages` to an object keyed by NPC race reference (e.g. `terran`, `vossk`, or `mod_id:race_id`), each containing an array of variants. Example:

```json
{
  "freightDistressMessages": ["Mayday near {orbit}! {impact}{rewardText}"],
  "freightDistressFactionMessages": {
    "vossk": ["Warriors! Protect our {amount} t of {commodity} near {orbit}! {impact}{rewardText}"]
  }
}
```

Available fields: `{faction}`, `{orbit}`, `{system}`, `{origin}`, `{destination}`, `{commodity}`, `{amount}`, `{shortageWithout}`, `{shortageWith}`, `{impact}`, `{reward}`, `{rewardMode}`, `{rewardText}`. The two shortage values are zero when no destination rule exists; use impact for the explanatory fallback. Reward text includes a leading space and is empty when rewards are disabled. The persisted fleet race selects the override (origin race for legacy freight); the raid tag selects a stable variant. Missing overrides fall back to defaults, then the original message. Each list permits 1–32 nonblank templates of up to 512 characters; unknown or malformed fields and duplicate/unknown races are rejected by the shared configuration validator. Later active physical-freight configurations replace explicitly supplied defaults and per-race lists. Dialogue does not alter actual reward or raid mechanics.

#### Transmission titles

Optional `freightDistressTitle` sets the global title; `freightDistressFactionTitles` maps NPC race references to individual titles. For example:

```json
{
  "freightDistressTitle": "Emergency transmission",
  "freightDistressFactionTitles": {
    "vossk": "Vossk fleet command",
    "terran": "Terran emergency channel"
  }
}
```

Titles are literal plain text, single-line, 1–64 characters after trimming. They apply to both the radio speaker and chat notice heading, preserving capitalization. The owning freight race takes precedence over the global title; without either setting the original channel-specific labels remain unchanged. Later physical-freight configurations override only explicitly supplied titles. This changes the distress RPC signature; multiplayer hosts and clients must use matching builds.

### Local shipment broadcasts

Distress radio popups and station news reports remain confined to the incident system. Delay and resumed-travel news reaches the incident and destination market systems; raid outcomes reach the incident system and also the destination if cargo was lost. Systems merely along the route and the already-debited origin receive no extra notice. If both affected locations share a system, publish only once. Freight reports use a separate history of up to 15 entries per system (subject to ordinary expiry), and system changes refresh the ticker with local history and sector news. Old global freight reports are removed on load because their recorded station was the destination rather than the incident. Other news categories retain existing scope.


## A-Life: persistent freight registrations

Physical freight now assigns each pilot/ship a persistent registration, separate from the
per-shipment event tag. The registration is displayed on the freighter's lock plate and
stored with its active assignment, including the number of completed trips. On complete
successful delivery, the pilot docks at the destination and becomes available for a
subsequent shipment from that station after a 30-second turnaround. The configured fleet
selection still determines the required race and hull; a matching idle registration is
reused before creating a new one. A new assignment starts with a repaired hull and a new
job tag. No cargo, stock, raid or reward state carries over to the next job.

Idle registrations are stored in the existing economy snapshot and station transaction
journal, using stable station, race and hull keys. Old snapshots without registrations are
migrated as active ships are resolved. Duplicate active/idle identities are rejected before
journal application. Destroyed ships are never returned to the pool. Completely stolen or
abstractly lost cargo terminates that assignment without parking the pilot. The idle roster
is capped at 4096 entries; if full, a completed registration retires instead of adding an
unbounded record. This is a freight-specific A-Life foundation, not a general NPC population
simulator or an empty repositioning system. All of this is gated by existing physical freight
and persistence settings; it does not alter vanilla traffic or scripted NPCs.


### Persistent ambient patrols and mining assignments

Opt in with `"persistentNpcLife": true` in `advanced-economy.json` alongside physical freight, regional trade and saved persistent inventory. `lifePatrolsPerOrbit` (default 2, 0–8 before the system population multiplier, maximum 16), `lifeReplacementSeconds` (default 300, 60–86400), and `lifeMining` (default true) control the assignments. Patrol registrations, hull damage and casualty cooldowns are server-owned and saved in the existing journal. Replacements are commissioned only after the cooldown and while the orbit is empty. Ordinary local patrols are replaced up to the roster quota after a manifest arrives; named, wanted and scripted traffic is retained. Miners are assigned to real asteroid fields with configured production of local ores. Destroying the miner pauses managed production of those ores until replacement. This models mining delivery at economy ticks rather than physically depleting asteroid cargo; it does not generate extra stock. The roster is capped at 8192 records. Matching client and server builds are required. Military fleet reinforcement is unchanged.


### Persistent pirate crews

`lifePirateCrewsPerBase` (default 2, 0–8) enables finite crews at pirate bases when persistent NPC life and freight raids are enabled. A crew's stable registration, three individual pilots, ship models, hull damage, casualties, location and home are journaled. Crews move one gate-connected leg at a time toward eligible actual shipments in systems with pirate activity. A crew can attack only one shipment at a time. Existing freight raid combat, loss, rescue and salvage systems handle the assignment. Surviving pirates return to base for repairs and replacement of lost crew members; a completely destroyed crew receives a new group identity after the replacement cooldown. Travelling and refitting between raids are abstract; crew members materialize during real freight raids. Setting the crew count to 0 retains the legacy raid generator. Military reinforcement behavior is not changed.


### Dynamic escort contracts and mission hooks

`lifeEscortReward` (default 5000 credits, 0 disables), `lifeEscortSeconds` (default 20), and `lifeEscortRangeKm` (default 3) configure automatic, per-leg escort contracts for actual physical freight. Eligible nearby pilots receive an offer over radio. Remain within range for the configured consecutive server pulses and until a safe completed leg; rewards are split among qualified escorts and journaled exactly once per leg through the existing freight reward settlement. Pirates, hostile pilots, and pilots who steal that shipment's cargo are disqualified. Leaving range resets the observation streak; unfinished observation streaks are not saved. Existing rescue payments remain independent. Dynamic intercept/salvage gameplay uses the actual shipment and raid state rather than a duplicate spawned target. This initial contract is accepted by proximity, not a separate lounge mission entry.

Host/local Lua listeners may use `aLifeFreightDispatched(tag, source, destination, amount)`, `aLifeFreightDeparted(tag, orbit, nextOrbit)`, `aLifeFreightDelivered(tag, source, destination)`, `aLifeFreightDestroyed(tag, orbit, amount)`, `aLifeFreightRaidStarted(tag, orbit, raidTag)`, `aLifeFreightRaidResolved(tag, orbit, outcome, lostAmount)`, `aLifeFreightEscorted(tag, orbit, participantCount)`, and `aLifeActorDestroyed(tag, orbit, role, race)` (role 1 patrol, 2 miner). These are live lifecycle notifications, not an additional durable reward API; scripts must not pay the native contract a second time.


### Mining cargo lifecycle (A-Life refinement)

Managed local ore output now passes through a persisted extraction → loaded haul → unloading → return cycle. At an economy tick an idle miner fills a manifest from the configured local ore production quantities and actual stock room; the corresponding legacy production rows do not generate that ore directly. A loaded miner must reach the station before the ledger deposits its cargo, and a full shop retains the remaining cargo aboard. An empty orbit progresses on `lifeMiningTravelSeconds` (default 60, 10–600); an occupied orbit uses the runner's actual miner pose and pauses if its proxy is missing or EMP-disabled. Returning ships become available for their next extraction tick only after reaching the field. Destroying the miner loses its undelivered ore and starts its normal replacement cooldown. Asteroid depletion, mining-beam visuals and miner salvage are not simulated by this initial implementation. The Mod Builder Advanced economy > A-Life page exposes all life configuration controls. Additional live mission hooks: `aLifeMiningHaulStarted(tag, station, amount)` and `aLifeMiningDelivered(tag, station, amount)`.
