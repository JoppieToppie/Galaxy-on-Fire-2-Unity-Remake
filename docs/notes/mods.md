# Mods

Notes moved from `CLAUDE.md` (its index lists every notes file). Code comments citing `CLAUDE.md "<section>"` mean the section or bullet of that name here.

## Mods (remake-only)

Player-made content as data (no code: the game is IL2CPP), in `Scripts/Runtime/Modding` (`GoF2Remake.Modding`); the modders'
guide is `Modding/README.md` (keep it in step, and the AI version `Modding/ai/gof2-modding/SKILL.md` with it: an Agent
Skill / paste-in guide for Claude and ChatGPT, with `reference.md` from **GoF2 > Build > Modding AI Reference** and the
how-to `Modding/ai/README.md`), the examples `Modding/Examples/plasma_arsenal` (items), `frontier_systems`
(systems / stations); cruise drives (navigation.md "Cruise drive"; a mod's `encounters.json`,
`ModEncounters`, adds to the cruise encounter table). Items, ships, systems and stations, quests and bar missions (event graphs), voice-over, music.

- **Unreadable mod files** (Android crash reports, 2026-10: "A local file header is corrupt" / "Corrupted data ReadInternal"
  on single GLBs of the GoF3 Ships zip): `ZipSource` reads one entry at a time under its gate, `Dispose` takes the gate too
  (a Mod Browser rescan, `ModManager.Scan`, released the archives while the background loaders still read them), checks
  the length and the CRC-32 (`Crc32`, slicing-by-8, ~2.4 GB/s on the desktop: the inflater doesn't, and a damaged entry
  inflated without an error into wrong bytes) and tries once more on the archive opened afresh; then a `ModFileException`
  ("X is damaged in Y.zip: download or import the mod again"). The loaders (`ModShips`, `ModStations`, `ModWeapons`,
  `ModCharacters`, `ModMaterials.Texture`, `ModJson.Read` as a ModJsonException, `ModInfo`, `EventRunner`) make it the mod's
  warning and never `Debug.LogException` a file error (`ModFileException.IsFileError`): the cloud diagnostics count every
  logged exception as an unhandled one; a load the mods changed under says nothing (a newer one runs). `ModInfo.NetHash`
  (every installed mod's, on or off, in each multiplayer connection's data) hashes an unreadable file as "damaged" with a
  warning, like `Hash` (`ModNetHashTests`): thrown, it would stop every host and join; the main menu's multiplayer start
  catches anything thrown (`MainMenu.TryStart`, `NetGame.AbortStart`: the session closed, the reason in the panel's status
  line, Extra `mpStartError`) instead of staying on its fade or "Connecting..." (a Discord report, cause not confirmed).
- **A mod** = a folder or a `.zip` (files at its root or in one top folder, `ZipSource`) with `mod.json`
  (`ModManifest`: id (a-z 0-9 _ -, the lasting name), name / description (a string or per language), version, author,
  website, preview image (default preview.png), dependencies). Mod JSON is read with Newtonsoft's JToken (`ModJson`: comments
  allowed, errors with file and line), not JsonUtility. Folders (`ModManager.Folders`): `persistentDataPath/Mods` everywhere,
  `<exe dir>/Mods` on desktop players, `<project>/Mods` in the Editor (git-ignored).
- **On / off** (`ModManager`): PlayerPrefs `mods_enabled` (the ids in load order); new mods start off; `Active` = enabled,
  unbroken, dependencies on, dependencies first; `Revision` bumps on every change. A broken mod.json or content file makes the
  mod unusable (`ModInfo.Errors`), unknown fields are warnings. `ModInfo.Hash` = SHA-256 of every path + file (first 12 hex).
- **Items** (`ModContent`, items.json): `{ "id", "base": n | "mod:id", fields }` adds an item (a copy of the base: type,
  category and *look* kept, `ItemData.modded` / `modKey` / `Look`), `{ "override": n | "mod:id", fields }` changes one;
  fields: name, description, techLevel, occurrence, `stock`, prices (`price` n or [min, max]), price systems, `vosskOnly` (attr 60),
  `alwaysSoldAt` (attr 61; a mod item's always stocks it there, also at the stations whose original filter allows one
  kind only, Var Destro 105 weapons, Quineros 107 equipment, Valkyrie 101, Sao Perula 106: `Shop.GenerateItemsOriginal`
  modAlways), `stats` by name (`ItemStats`: readable names + items.json's statList keys, kept in step with the
  attribute), raw `attributes`, `defaultEconomy` (the same, for the Default Economy). **`stock`** (remake, attributes 125 /
  126, a number or [least, most], 1..`Shop.MaxStock` 9999, clamped with a warning): how many units a shop holds of it
  (`Shop.ModStock` in `Shop.GenerateItemsOriginal`, in place of getItemBuyList's amount by item type: goods and secondaries
  rnd(15) + 5, a good x the distance to its cheapest system up to x20 (x2 Extreme), weapons / turrets / equipment a fifth
  of it, so 1-3); `occurrence` still decides whether it is stocked at all, an `override` sets a game item's too, and such a row
  is left out of `EnterStation`'s computerTradeGoods nibble, so an exact amount stays exact. Texts inline or `text/<lang>.json`
  (`items.<id>.name`). `Database.Load` merges after the economy overlay (`ModContent.Apply`, only for the GoF2Data folder).
  A mod item's 0 occurrence means never (the add-on items' random roll in `Shop.GenerateItems` skips them).
- **Tech levels above 10** (a modder's report 2026-10-17, the community's "Tech Level 11 Add-On"): the original's items and
  stations both end at 10 (`Shop.TopTech`), and getItemBuyList stocks an item only where techI <= techS, so a tech level 11
  item was never sold. A mod item may now have 0..`Shop.MaxItemTech` (20; past it clamped with a warning, `ModContent`);
  `Shop.StationStocks` = techI <= techS or a station of tech level 10, which stocks every item above it by its occurrence
  alone (the 16 TL10 stations; Var Destro / Sao Perula / Quineros keep their kind filters); the original items never reach
  the new branch. A ships.json `dealer.minTechLevel` above 10 likewise = the TL10 stations (`ModUnlocks.AddDealerShips`).
  Loot: a tier-5 pirate outpost's two pieces of equipment are each 1 in `TrafficPlan.TopTechOdds` (3) one of
  `Shop.AboveTopTech` (mod weapons / equipment above 10, priced, occurrence > 0, no blueprint product, `available`, a mod
  campaign's filter; picked by occurrence, `Shop.PickByOccurrence`) while it isn't empty (`TrafficPlan.OutpostGear`; no extra
  random draws without such items); the enhanced capital ships' TL5+ gear pool takes them as before; `NpcTables.RollLoot`
  keeps the original's no gear from tech level 8. On the way, `available` is now honoured by the capital ships' gear and
  shop (`CapitalShips.RollLoot` / `ArmoryItem`), the lounge item sellers and the Purchase missions (`AgentGenerator`); a
  mod repair bot / gamma shield takes its base's repair rates / loop sound by its
  look (`PlayerHealth`, was by index: a repair bot based on 75 repaired at Mk II's rate). The
  Mod Builder's Items page takes 1-20 (`mbItemTechLevel`). Freelance difficulty stays capped at 10. Tests
  `ModTechLevelTests`. Verified in Play mode with a local test mod (`Mods/tech11_test`: a TL11 armour and a TL11 tractor).
- **Ships** (ships.json; the format of PR #34's custom_ships.json, `CustomShipData` in Database.cs): `{ "id", "model": glb,
  stats, slots, race, hangarHeight, mounts (slotType 0-4 (4: manoeuvring jets with a `direction`, `LateralThrusters`),
  `upsideDown` turrets, `builtIn` turrets: `PlayerTurret` puts an empty pivot / gun stand-in at the point instead of the
  item's `turretMounted` model (the item's gun, stats, aim, auto fire, turret view; shots from the point + 120 units,
  the view 60 units above it), `BuildStatic` (hangar, other players) shows nothing there; a plasma collector keeps only
  its stream, `sn_plasma_stream_anim_add` moved from a copy of the item's model onto the stand-in gun, so it pours from
  the point and turns with the aim; the ES2 kit's turret sockets), icon, modelLength / modelYaw,
  engineGlowRadius, materials, throttleGlow / extraGlows, lounge }` adds a ship (numbered after the original 64,
  `ModRegistry.Kind.Ship`, assembly "ship_NNN_mod", pack "mod"); `{ "override", armor, cargo, price, priceDefault, slots,
  handling, mounts }` changes one (`mounts` replaces its hardpoints, with or without a new model). Both take `npcTurrets`
  (remake, generic turrets: turret items, numbers or "mod:id", the NPC ships of that type carry on its turret mounts in space
  and parked in the hangar; `ModContent.ApplyNpcTurrets` -> `Database.NpcTurrets`; not a turret / more than the mounts: a
  warning). `ModContent.ApplyShips` merges them into Ships / Assemblies / WeaponMounts; `CustomShips` (the PR's
  API, now over the mods) serves race, hangar height and the lounge sellers; `GameNames.Ship` the texts (`ships.<id>.name`).
  A ship whose mod is off is a placeholder (never sold); `ModSaves.FixShips` puts a save flying one into a Phantom (refunded,
  its equipment in the hold) and drops stored / dealer / seller rows. An `override` of an original ship with `"model"`
  replaces its model (`ModContent.ModelOverrides`: built by `ModShips` like a new ship, assembly "ship_NNN_mod" added by
  `ApplyShips`, which `Database.ShipAssembly` returns before the original's; the original's mounts unless the entry has
  its own; not a CustomShips ship: no sellers, the stats stay). Verified in Play mode: the Groza (22) with its Galaxy on
  Fire 3: Manticore model (`Mods/groza`, converted from the .aem / .aei pack; git-ignored) in the hangar and in flight.
- **A modder's requests, 2026-10-16** (tests `ModEquipmentLookTests`, `ModBlueprintsTests`, `EventGraphCompilerTests`):
  a mod's booster sounds like its base (`PlayerEngine.BoostSound` by `ItemData.Look`: it was silent, the boost sound picked by
  item number) and a mod's tractor beam draws its base's beam (`CombatAssets.Tractor(look)`). **Multi-grab tractor beams**
  (`CombatRadar`, items.json stats `tractorTargets` 122 (1..8) / `tractorRange` 123 (units, default 30000)): N - 1 extra beams
  (or all N with no lock running) take the nearest crates within reach by themselves (`UpdateExtraBeams`, a `Pull` each with
  its own beam object; not steals; a mission crate only while the hold has room), no salvage lock, so the ship lock stays free
  (`Publish` counts only the lock's beam); they let go in the turret view, on death and in jumps; `Crate.pulled` keeps the
  manual lock off them and drives multiplayer's claims (`NetCrate.TrackPull`). Hackable wrecks for events and quests:
  `/spawn [players] wreck [race] [named <name>] [at x y z]` (`NetAdmin.Order.Wreck` 31, `DebugSpawner.SpawnWreck`,
  `TrafficPlan.HackableWreck`, `SpawnSpec.eventWreck`: hacked once, `Traffic.OnHackWon` sets its docking type 0), the quest
  step `wreck`, the graph's Spawn node with Ship "wreck" (the picker's "Hackable wreck"); hacking any wreck fires `on hacked`
  (above, Events). In a session the wreck exists only in the games it was sent to. Verified in Play mode (a test mod with a
  4-beam tractor based on 69 and a booster based on 73, at Dis): four blue beams at once on four crates, six crates in, the
  one past the range left; the booster's sound index 2 (73's); a quest's `wreck` spawned "Hulk", its `on hacked` paid and
  showed "Hacked Hulk" after the hack (`HackWon` invoked; the hacking game itself not played). Not tested in multiplayer.
- **A modder's requests, 2026-11-02** (Modding/README.md "Conditions", "Loaner ships", "Multi-grab tractor beams"):
  **Conditions** `medals(gold | silver | bronze | any)` (counts over `Session.Medals`), `medals(allgold | allsupernova)`
  (`Achievements.VoidXUnlocked` / `SupernovaUnlocked`: the medals, or in a game without medals the story's gates, see
  docs/notes/bar-and-freelance.md "A game without medals") and `bought(ship)` (`EventRunner.GameState`; ship by
  `NetAdmin.FindShip`): `Session.ShipsBought`, refs "12" / "mod:id" (`Session.ShipRef`, so no renumbering fix-up), saved
  (`SaveData.shipsBought`), added by `Hangar.SwitchTo` for every caller but a stored Kaamo hull (dealer, lounge seller,
  Keep, a blueprint's ship); ships bought before 2026-11-02 don't count. **Thynome with every gold medal**: the VoidX first
  in the dealer's usual roll (`Shop.GenerateShips`, `Story.OnDocked` inserts it) where `getShipBuyList` gives it alone, so
  Thynome's other ships and the mods' `dealer` ships stay. **Bar missions** (single player, `EventMissions.Startable` in
  `Offers` and `AcceptLocal`): "mission starts" (the Start node's Starts when, `never` = no bar) and "mission once"
  (`MissionInfo.once`; the Start node's Only once, a .gof2mission's `"once": true`; `GraphQuestState.once` carries the name
  through a chain, `CompleteMission` adds it to `GraphQuestsDone`, so `quest(name)` reads 2); a session's bars ignore both.
  **Event loaners**: `/lend [players] <ship> [keep] | back` (`NetAdmin.Lend`, `Order.Lend` 37; only `PlayerHull` ships
  with `playerShip`, no `traffic.capital`), the quest step `lend`: `Story.LendForEvent` parks the own ship as the story's
  loaners (`ParkedShip.lentBy` = the graph, `lentKeep`), a fresh hull or with keep the player's items; the run notes it
  (`EventRunner.NoteLoaner`, `eventLoaner`) and `End` sends `Lend -1` (single player also when the loaner is the graph's
  but the run restarted from a checkpoint); `Story.CheckEventLoaner` on load gives it back without the run under way;
  `HangarUnlocked` false in free play too for an event's loaner. In flight `SpaceLevel.SwapPlayerShip` (the pools keep
  their share), docked `StationLevel.ReplacePlayerShip`. **Tractor beams**: items.json `tractorColor` (attr 136 = 0x1000000
  | rgb, `ModContent.TractorColorValue`) tints every beam (`ModWeapons.Tint`: the grey texture copy and `_Color`, as a fx
  part's `color`); stats `tractorNoLock` 137: no crate candidates in `CombatRadar.Update`, the extra-beam picking runs with
  one beam too; a steal still locks the EMP'd ship at attr 24 (the modder's 1-hour lock time had stopped steals). Tests
  `EventExpressionTests`, `EventBarMissionOfferTests`, `EventLoanerTests`, `HangarShipTests`, `ModEquipmentLookTests`,
  `ShopStockTests`, `StoryRulesTests`; Play mode `ModderRequestsFlightTests` (an npcships.json capital on the battleship's
  hull with three hardpoints: three turret parts, one destroyed alone, the rest gone with the hull, its escorts; a loaner
  swapped in flight and back; the beam's materials tinted). Not tested in multiplayer.
- **Ship classes and docking:** `ExternalDockingRules` uses `ShipClassRules.IsLargeShipClass`: frigates, freighters,
  cruisers and carriers dock externally, with authored ship hardpoints and station attachments; other or unclassified
  ships use the hangar, regardless of hull size. The legacy `dockingRole` field does not override eligibility.
  `AsteroidVolumeCollision` applies volume-based asteroid collision to classified large NPC ships.
- **Duplicate secondary mounts:** `multipleSecondaryMounts` is opt-in through the active mod manifest. Matching
  mounted secondaries share an ammunition pool; restocking distributes only the rounds actually purchased or supplied,
  including when individual stacks are saturated. Mounts remain individually configurable in the hangar.
- **Built-in equipment and a steady engine glow** (remake, a modder's requests, 2026-10-16): ships.json `integrated` (new
  ships and overrides; `ModContent.ApplyIntegrated`): `khadorDrive` true / false (`Database.IntegratedDrives`, defaults
  37 / 38 / 40, `Ship::hasJumpDriveIntegrated`; read by `GalaxyMap.HasIntegratedDrive` through `Database.Shared`) and
  `cloak` true (95's stats) / a cloak item (category 21) / false (`Database.IntegratedCloaks`, defaults 44 / 49 -> 95,
  `Ship::hasCloakIntegrated`; `PlayerCloak.HasCloak` / `Attach`, `Hangar.HasCloakBay`); an override can take an original's
  away; NPCs' cloaking is unchanged (Specters and ship 49). Any item (2026-10-18, the user's request): `integrated.items`
  [n | "mod:id" | { item, amount }] (the Mod Builder's Ship page "Built into the ship", 2026-11-29: `ProjectShip.Integrated`,
  a value equal to the default left out) (`Database.IntegratedItems` / `BuiltInItems`; a secondary's amount its starting ammo,
  default 10; a commodity refused with a warning): `Hangar.SyncBuiltIn` (at docking before `FitToSlots`, `SpaceLevel`'s
  spawn and `SwapPlayerShip`, `SwitchTo`, `Story.TakeShip`, `StationLevel.ReplacePlayerShip`, the Mod Builder's loadout)
  puts the flown ship's first in `Session.Equipment` as `ItemStack.builtIn` stacks (saved with the flag), so every reader of
  the mounted items has them; they take no slot (`Hangar.TakesSlot`, `MountedOfType`, `FitToSlots`, the Customize stats),
  can't be demounted or swapped, and never go to the hold, the Kaamo Club, another ship, a preset, a profile's worth or an
  original-game export; another ship's go at the next sync, a missing one comes back (an emergency system used up: back at
  the next docking; a kept secondary keeps its ammo, the shops' missiles join it). Like the Specter's cloak bay, a fitted
  one-per-ship equipment item (`Hangar.Replaceable`: type 3, `Shop.CanInstallMultiple` false) of a built-in one's kind
  takes its place without a slot (`InBuiltInPlace`) and the built-in one steps aside until it is demounted (SyncBuiltIn
  leaves it out); built-in weapons and turrets add to the slots. The hangar's Ship tab lists them under "Built into the
  ship" (BUILT IN badge; a fitted one there "Replaces the built-in X"). The glow: a material's `engineIdle` (with `engine`, 0..1, its
  share at throttle 0, `EngineMaterialGlow.Target`; 1 = lit whenever the engines run, dark parked) and a throttle glow's
  `off` (`ThrottleGlow.off`: its level parked in a hangar with the engine part hidden, default -1 = idle; idle = full with
  off 0 = steady): before, a mod ship's glow either followed the throttle or stayed lit on the pad. Tests in
  `ModContentTests`. Not yet looked at in Play mode.
- **From PR #34, now general** (for any ship with the data): several turret mounts (`PlayerTurret.AttachAll`, one item per
  mount in equipment order, `upsideDown` / `turretUp` mounts; `FreeLookCamera` visits Turret 1, 2...; the HUD's auto-fire and turret-view
  hints for each kind; `Hangar` takes a second turret into a second slot), `ThrottleGlow`, lounge ship sellers
  (`AgentGenerator.AddCustomShipSellers`, `AgentOffer.SellShip`, `LoungeChat` / `LoungePanel` ConfirmShip: "Okay." buys, with
  the Kaamo Club owned 327 Sell / Keep; `Hangar.BuyShipFor` / `KeepAndBuyShipFor`), `Shop.RaceOfShip`, `StationTables.ShipY`.
  The turret view's crosshair follows the gun (`FlightHud.UpdateCrosshair`; collectors 0x1f5d `GoF2Hud/plasma_crosshair`,
  `.crosshair--plasma`); before, it stayed on the nose for every manual turret.
- **PR #34's ships as mods** (not in the repository: third-party models): `Mods/starwars_ships` (Jedi Starfighter,
  Millennium Falcon), `startrek_ships` (Enterprise-E, Enterprise-D), `halo_ships` (Space Banshee); GLBs exported with
  `ModModelExporter` (Project window, **GoF2 > Export Model As GLB (Mods)**; its own Editor assembly `GoF2.ModExport.Editor`,
  glTFast.Export isn't auto-referenced; the plain-materials mode for ships whose ships.json materials replace them all),
  the PR's textures (above 2048 px shrunk to 2048, the PR's import size), icons, previews, CREDITS.txt / mod.json credits
  (the Falcon's and the Banshee's sources aren't stated in the PR).
- **The look** (`ModContent.ItemLook`, `ItemData.Look`, `Gun.lookIndex`): the original item a mod item is based on supplies
  the icon (`ItemInfo.ItemIcon`), the weapon fx (`WeaponFx.Load`), the text sprite, the turret models, trails, loop-release
  rules and the index-keyed behaviour (beams 9-11 / 228, cluster pools, sentry looks). Code keyed on an item's number for a
  *behaviour* should use `Look`; story / rule checks keep the real index.
- **Names** (`GameNames`): every item / ship name and description goes through it (the original's text blocks 1274 / 1041 /
  913 / 977 + index sit back to back: item 233's name would be the first medal's); never `Localization.Get(1274 + i)`.
- **Mod tags** (remake, TorchOP's request 2026-10-23: tell SH / HD / Alliances / GoF3 content apart; the user: one tag
  per mod, for everything, not just ships): mod.json `"tag"` (`ModContent.TagOf`, a string or per language) on all a mod
  adds, never on what it only overrides: `GameNames.ShipTag` / `ItemTag` (a ship blueprint's item: its ship's) /
  `SystemTag` / `StationTag` (`ModWorld`) / `WantedTag` (a mod's Most Wanted criminal, 2026-11-02). `ItemInfo.WithTag` adds it as rich text (`<alpha=#80><size=80%>`, the tag in
  `<noparse>`; `TaggedShipName`, `TaggedItemName`): the hangar / shop / cargo / Kaamo / pending rows, the hangar details,
  the carrier shop, the item window, the status screen, the star map's system and planet names, its system panel and
  planet lore title, the docked station's title and system line (after `ToUpperInvariant`), the Most Wanted board's rows
  and details and the pause menu's Most Wanted page (`TaggedWantedName`; not the radio or the HUD). Everywhere else (toasts,
  dialogs, selectors, chat, saves) keeps the plain name. Mod Builder: Mod details' "Tag". Tests `ModTagTests`.
- **Numbers** (`ModRegistry`, `persistentDataPath/mod_registry.json`, outside the Mods folder): single player gives each "mod:id" key the next free
  number after the original table (233+) for good; a key whose mod is off gets a placeholder (`ModContent.IsMissingItem`:
  commodity 22, no price, never stocked) so the table stays 0..N-1 and saves keep their numbers. Sessions number afresh in the
  session's order (the same on every game) and never touch the registry.
- **Saves** (v12, `ModSaves`): `mods` (id, name, version) and `modKeys` (kind, key, number, price). `MissingMods` → the main
  menu's and the station's load dialogs warn; `Fix` (before `SaveGame.Apply`) moves keys to their current numbers (a save
  from another device; `ModRegistry.Adopt` takes the save's number when free) and removes a missing mod's items (equipment,
  cargo, Kaamo storage, the parked ship refunded at the saved price; shop rows, bar sellers, records, blueprints, a Purchase
  mission dropped). Imports accept a modded number the save names (`ModSaves.Names`).
  Hidden ship blueprint items carry their stable `mod:blueprint:id` key too: unlocks, invested materials and waiting ships
  survive a reload. Crew hulls, mounted equipment and cargo follow the same remapping/refund rules. If a crew hull's mod
  is disabled, its price is refunded, the pilot keeps their identity, skills and pay, and receives a bare Phantom; surviving
  mounted gear moves into that pilot's hold and upgrades belonging to the missing hull are cleared.
  Refund multiplication and totals use 64-bit credits with saturation at the credit limit; the legacy public `Fix`
  return value remains an int capped at its maximum. Recorded mean prices widen before addition, so expensive mod
  items cannot overflow into a negative saved price. An older already-invalid negative price remains a zero refund.
- **Mod campaigns** (`ModCampaigns`, a mod's `campaign.json`: name, description, image, imageHover, showTitle, startStation,
  startShip, credits, equipment, cargo, standing, raceStanding (mods' races, mods-world.md "Mod races"), quest, galaxy
  mod | all, items mod | all, ships mod | all, trafficShips per race): a card after the three campaign cards, picked the same way (`MainMenu.RefreshModCampaigns` / `ModCard` /
  `PickModCampaign`: the art cropped to the card, the hover art fading in while selected, a name plate unless showTitle is
  false; four cards shrink to fit the row (`.card-row--4`), five or more go small and the row scrolls sideways
  (`.card-row--many`, `card-scroll`, `DragScroll` horizontal too)) → difficulty →
  economy → `BeginGame` → `ModCampaigns.Start`: Session.ResetNewGame's state, then `Session.ModCampaign` (save v14
  `modCampaign`), `FreePlay` (no GoF2 story, index 20), the start station / ship / credits / equipment / cargo / standing, the
  quest as a pending `GraphQuestState` (`EventRunner.RestorePending`: started once the station is up; the record takes the
  graph's title). `ModCampaigns.Current` while its mod is on. "galaxy": "mod" = the campaign mod and its dependencies'
  systems only (`ModWorld.SystemOwner`): `GalaxyMap.Visibility` forces the rest hidden on every call (the map draws no sun
  for them, so no route or jump reaches them), `AgentGenerator.GenerateStationIndex` picks `ModCampaigns.RandomStation`
  instead of R(135), the news ticker skips them; "items" / "ships": "mod" filter `Shop.GenerateItems` / `GenerateShips` (the
  originals renamed *Original) and the bar's item sellers; `NpcTables.RandomFighter` → `ModCampaigns.TrafficShip`. Verified
  in Play mode with a local test campaign (Mods/test_campaign: Kepler, the Jedi Starfighter, the plasma weapons): the entry,
  the start (station, ship, credits, equipment), only Kepler visible, mod-only dealers, Jedi / Banshee traffic, missions
  inside Kepler, the quest running, save / load keeping it.
  **For whole game modes as mods** (#313, AntonTolochko's Scavenger mode, withdrawn from #285 to be a mod): `BeginGame`
  sets `Session.ModCampaign` before `Database.Load`, and `Database.Shared` loads again when the campaign changes, so a
  script's `database` handler can keep its changes to its campaign; `"economy": "original" | "default"` fixes the
  economy (`PickDifficulty` skips the panel, Back from the game options goes to the difficulty); `"medals": [n | key]`
  are the only medals awarded and shown (`ModCampaigns.MedalAllowed`: `Achievements.Check` / `Elite` / `Earned`,
  `ModMedals.Check` / `Shown`, the Status grid keeps a hidden one's number with no button; `[]` none). What shops offer and
  NPC ships carry: a script patches the methods (`game.patch`, "Patches" under Mod scripts; two hooks made for it,
  `ModHooks.ItemOffered` / `CargoRolled`, were dropped the same day for that). The save slots stay shared by every campaign (#313's answer, 2026-11-20:
  the replaced auto-save is kept in Saves/Deleted, #240), and #285's v19 saves aren't read.
- **Mod DLCs** (remake, 2026-11-01, the user's request: mods that go on after the last DLC; `ModDlcs`, a mod's `dlc.json`:
  name, description, image, imageHover, showTitle, quest (required), index, intro, introSpeaker, startStation, startShip,
  credits, equipment, cargo; the guide's "DLCs"): one play order for the DLCs that are on (`ModDlcs.All`): the player's
  (PlayerPrefs `dlc_order`, set by the Mods browser's DLC row "DLC N of M: plays after X" with Play earlier / later,
  `ModDlcs.Move`, the whole order saved), then each one's `index`, then load order. Cards with the three campaigns, right
  after Supernova and before the mods' campaigns, in that order ("DLC N · a mod: X", `MainMenu.PickDlc`) → difficulty →
  economy → `ModDlcs.Start`: `Story.StartCampaign(Supernova)` and every `Advance` to 162 (each step's own effects), docked
  at Maissa (93) or its startStation, its ship / credits / gear if given, the DLCs before it counted as played (their
  quests in `GraphQuestsDone`), its quest pending (`GraphQuestState.RestorePending`). In a finished game
  (`ModDlcs.StoryFinished`: step 162, not free play, no mod campaign), `StorySpace.CheckAddonEntry` -> `CheckDlcEntry`
  every 10 s in free flight (no level mission, freelance orbit, mining or autopilot; not in a session): `ModDlcs.Next` = the
  first DLC not played, none while one runs; its intro (`OpenText`, the speaker's one page), then `GameHooks.StartQuest`.
  A DLC is played once its quest is done (a failed one is offered again). Tests: `ModDlcsTests`.
- **New-game options** (`ModGameOptions`, a mod's `gameoptions.json`: id, name, description, image, imageHover, showTitle,
  default): campaign-style cards in the Game options panel (`MainMenu.RefreshModOptions`: the panel goes wide, the toggles in
  a left column, the cards in a right one that scrolls sideways with "N options · scroll for more" past two, Start game under
  both; `NavigateGameOptions`: left / right through the cards, right from the column to the last card visited, left out of
  the first card back to the toggle it came from, up / down in the column; the containers are made again after a UI reload),
  ON / OFF badge, the art dimmed while off; the choice is remembered (PlayerPrefs `newgame_modopt_<mod:id>`) and becomes the
  game's at `BeginGame` (`ApplyChoices`, `Session.ModGameOptions`, save v16 `modGameOptions`); a multiplayer session plays
  with each option's default. Verified in Play mode with 8 options from two mods (with and without images, a missing image
  warned), the arrow-key navigation and the scrolling, and 3 mod campaigns (6 cards).
- **Flight styles** (`ModFlight`; the guide's "Flight styles"): mods choose per content whether they touch the original
  flight, free flight or both. (2026-11-11: `"chorus"` names a third style, Chorus flight, `FlightStyles.Chorus`; it is a
  free-flight style, `FlightStyles.IsFree`, so free flight's bonuses, `flightScope` 2 and `freeBoostFactor` apply to it;
  events read `chorusflight`; the Set Flight Model node's ChorusFlight and `/flightstyle chorus` set it.) Items: attributes 110-121 (`ItemStats`): `flightScope` (110: 0 both, 1 original, 2 free) keeps
  the item's booster / Steering Nozzle attributes 25-28 to one style; % bonuses `topSpeed` / `turnRate` / `strafeSpeed` (both,
  111-113), `original*` (114-116), `free*` + `freeAcceleration` (117-120) and `freeBoostFactor` (121, x100, instead of the
  booster's); `fullStopDamage` / `lowSpeedResistance` (138 / 139, both styles, 2026-11-02: EVERSPACE 2's ship passives from
  `BP_Ship_Player`'s `TickItemEffects`: the primaries' damage x (1 + %) while the velocity is nearly zero
  (`FlightModel.AtFullStop` / `WeaponDamageFactor`, `WeaponSystem.FlightDamageFactor`), the hits on the ship x (1 - %) once
  it has flown at or below 30 m/s (3000 cm/s) for 1 s (ES2's 1 s timer; `FlightModel.DamageTakenFactor` ->
  `Target.damageFactor` on the player's ship, set by `ShipController` each frame); both styles, so the original's throttle
  at 0 counts as a full stop).
  Mounts (2026-11-02): `slotType` 6 contrail point and 7 headlight fixture (EVERSPACE 2's `SKT_Contrail` / `SKT_HeadLight`
  sockets, the ES2 importer writes them; `Modding.Es2Contrails` / `Es2Headlights`, see free-flight.md); `es2Engine.contrails`.
  Ships (new or override): `flightStyle` and `flight` { topSpeed, turnRate, strafeSpeed, acceleration, boostFactor,
  fullStopDamage, lowSpeedResistance, original {},
  free {} } (`ShipData.flightStyle` / `flightBoth` / `flightOriginal` / `flightFree`, non-serialized, set by
  `ModFlight.ApplyShip`). `Database.BuildFlightStats` fills `FlightStats.original` / `free` (`FlightTuning`: the style's
  booster, agility and summed `FlightBonus`; the ship's first, so an item's freeBoostFactor wins); `FlightModel.Configure`
  makes a `StyleState` per style and `FreeFlight` picks one (`Handling`, the booster, `TopSpeed`, the turn / strafe / ease
  factors; totals never below -90 %); the original scales its speed and boost by the top speed bonus, its target rate, ramp and
  decay by the turn bonus, its strafe by the strafe bonus (it has no acceleration). The style: `FlightStyles.Current` = the
  first of `EventFlight` (`/flightstyle [players] <free | original | player>`, NetAdmin.Order.Flight 30, the graphs' Set Flight
  Model node, undone at the event's end, re-applied when a quest resumes), the ship's, the mod campaign's, an on new-game
  option's (`"flightStyle"` in campaign.json / gameoptions.json), else `Settings.FlightStyle`; `ShipController.FreeFlightActive`,
  the HUD hints and the key layout (`GameControls.ApplyStyle`, polled by the flight and the bindings page) follow it, and the
  Options page names who sets it (`OptionsCatalog.FlightStyleForcedNote`). Expression `freeflight`. Verified on `FlightModel`
  in the Editor (the bonuses per style, a free-only booster, freeBoostFactor, a ship's JSON, the validation, a ship-forced
  style); not yet played with a real mod.
- **Flight rules** (2026-11-12, players' requests for full control of the movement; `Flight.FlightRules`, the guide's
  "Flight rules"): every number `FlightModel` and the dodge (`Maneuver`) move the player's ship by is a named field
  (~70: base speed, turn ramp / decay, tilt, boost formula, strafe, dodge, level-out, free flight's turning, acceleration,
  braking, dampeners, boost, auto-roll, the speed passives' thresholds), its default the original's constant (the consts
  stay in FlightModel as the defaults, `internal`), `[Range]` the clamp, `[Tooltip]` the builder's note. A mod's
  `flight.json` (`ModFlight.ParseFile` -> `ModContent.Parsed.flightRules`) for every ship, ships.json `"flight": { "rules" }`
  (`ShipData.flightRules`) for one; `ModFlight.RulesFor` (in `Database.BuildFlightStats`, `FlightStats.rules`): the defaults,
  every active mod's flight.json in order, the ship's; `FlightRules.Default` itself when none (no copy).
  `FlightModel.Configure` takes them (`Rules`); `ShipController` hands the dodge's four to `Maneuver` each dodge frame.
  Unknown names warn, values out of range clamp with a warning, a non-number is an error. Only the player's ship (and
  multiplayer players'): NPCs fly by `NpcShip`'s AI; the engine effects still compare speeds with `FlightModel.BaseSpeed`.
  `ModFlightRulesTests`.
- **Conditions** (`Events.EventRunner.Condition(expression, out error)`: the event graphs' expression language outside an
  event, a throwaway run like the quests' "Starts when"; new words `option(mod:id)`, `won(main | valkyrie | supernova)`
  (or the multiplayer finished world), `systemsvisited` (distinct systems of `Session.VisitedStations`), `standing(race)`
  (2026-10-28: a game race's or a mod race's standing, `Standing.RawToward`; the always-hostile sides -100), 2026-11-03
  `produced(item)` (`BlueprintState.timesProduced`), `unlocked(item)` (`Blueprints.IsUnlocked`)): items.json / ships.json "available" (new entries and overrides;
  `ModUnlocks.ItemAvailable` in `Shop.GenerateItems` and `NpcTables.RollLoot`, `ShipAvailable` in `Shop.GenerateShips`
  and the lounge ship sellers), blueprints' "available" (also the story seller of a game blueprint a mod takes over:
  `AgentGenerator.StorySellerAvailable`, e.g. Gunant's drill); an unreadable one is false with a warning on its mod. ships.json "dealer" { chance %, systemRace, minTechLevel }
  (`CustomShipData.dealer`, `ModUnlocks.AddDealerShips` at the end of `Shop.GenerateShipsOriginal`'s ordinary path: not the
  special yards).
- **Mod ships in traffic** (`ModTraffic`, Options > Gameplay "Mod ships in traffic", `Settings.ModShipTraffic`: Off / 10 /
  25 % (default) / 50 %, each player's own, not a session rule): `NpcTables.RandomFighter` / `StrongFighter` (every NPC
  fighter roll: locals, raiders, pirates, jumpers, escorts, guards, battle wings) take one of the mods' ships of the race
  (`ModTraffic.Pick`) at that chance; candidates: the mods that are on, `race` (or ships.json `traffic.races`; minor races
  count as pirates, no Specters), `ModUnlocks.ShipAvailable`, the model built (`ModShips.Built`) and at most 150 m long (its
  meshes along the nose, cached per `ModManager.Revision`), weighted by `traffic.weight` (`CustomTraffic`, 0 = never); a
  strong fighter one of the dearer half; a mod campaign's `trafficShips` for the race skip it (`ModCampaigns.HasTrafficShips`).
  The hull and gun come from `NpcTables` as before (only the look changes); freighters / capital ships / story ships keep
  theirs. Verified in Play mode (gof3_ships, 50 %): 37 of its 38 hulls qualify (the 159 m Bl'Arek doesn't), Dis's Terran
  fighters 4 of 5 GoF3 hulls with their GoF3 exhausts, the freighters untouched. Candidates are cached per race for 5 s
  (a scan cost ~2 ms a roll). A kit ship's NPCs fly random builds (`Traffic.Create` -> `ModTraffic.Assembly` ->
  `RandomBuild` -> `ModShipKits.VariantAssembly`, the variant in `NpcShip.ModelPath` for the proxies; `traffic.randomBuild`,
  default true): per slot a part the type may fit, a tier, a kit preset's colours (75 %) else a palette colour per slot, a
  skin 30 %; only from what is loaded (`ModShips.PartLoaded` / `BuildLoaded`: the tier steps down, then the skin goes, else
  the default build), so it assembles at once; `ModTraffic.Warm` (each `StationLevel.Awake`) starts 3 (phones 1) random
  full builds' parts loading through `ModShips.Warm` (`LoadOnDemand` quiet: no KitPartsLoaded / ModelsChanged of its own,
  unless a player build waited on the same files, `notifyPending`) until a kit has 150 (phones 40) part files loaded. A
  proxy whose build isn't loaded in that game shows the default build. The ES2 importer gives every ES2 ship
  `"traffic": { "races": [0, 1, 2, 3, 8, 9] }` (every race but the Specters). Verified in Play mode (es2_ships + gof3_ships,
  50 %): all six races roll ES2 ships (Void / pirates only those), 12 random Sentinel builds all different, four warm-ups
  taking its slot parts from ~7 to 15, a random-build Sentinel (Tormentor wings, body C) patrolling Dis, 2400 rolls in 57 ms.
  Boss hulls (2026-10-24, `CustomTraffic.boss`, ships.json `"traffic": { "boss": true }`): never an ordinary fighter
  (`Scan` keeps them to their own cache key); the pirate boss (`TrafficPlan.AddPirateEventShips`) flies one at the same
  chance (`ModTraffic.PickBoss` over `BossShips`), up to 400 m (`MaxBossLength`); its hull, gun and escorts stay the
  boss's, `npcTurrets` arm its turret mounts. The GoF3 Ships mod's five GoF3 bosses use it.
- **Mod capital ships and freighters** (remake, 2026-10-24, the user's request for GoF3's capital ships;
  `ModCapitalShips`, ships.json `"traffic": { "capital": "battleship" | "freighter" }`, `CustomTraffic.capital`): never
  fighters (`ModTraffic` skips them). A battleship parks in the orbit's capital ship special (`TrafficPlan`: Terran /
  Vossk systems in place of the game's battleship / Vossk battleship at the "Mod ships in traffic" chance,
  `PickCapital(race, true)`; Nivelian / Midorian systems, which have none, in 30 % of the orbits with freighters;
  `AddModCapital`: the Terran battleship's box, 4-8 km out, `ClearOfStation`); a freighter replaces one of the orbit's
  freighters at that chance (`PickFreighter`); nothing is drawn while the mods have none for the race (`Has`), so the
  game's own traffic rolls stay as they were. Both fly NpcShip's freighter path (`SpawnSpec.freighter`, `modCapital`; a
  battleship `stationary`, the Terran battleship's hull `Hull(1, 14)`, its name on the lock plate) with the mod ship's
  own model (`Traffic.Create`), its `npcTurrets` armed even parked (`NpcShip`: `!parked || modCapital`); collision boxes
  measured on the built model (`CollisionVolume.ShipVolumes` hook in `ForFreighter`, filled by `SpaceHooksInstaller`:
  `ModCapitalShips.HullVolumes`, the hull meshes cut into 8 slices along the longest axis, each slice's cross-section,
  `Measure`), so `NetProxy`'s freighter boxes match; no wreck (no `WreckPrefab`, `leavesWreck` false, empty volumes once
  dead), the explosion its `explosionScale` (`FreighterExplosionScale`, else 8 / 6). `ModShipBuilder` culls a mod ship
  at max(4 km, 25 x its size). Not for the capital ship enhancements (escorts, resupply, fleet battles). Tests
  `ModCapitalShipsTests`. Verified in Play mode: the GoF3 Nemesis (4.4 km) spawned at Dis with 8 boxes and 8 turrets. A
  ship's own `engineFx` takes each mount's `outline` like an exhaust style (`EngineFx.CreateShaped`,
  `ModExhausts.OutlineOf`: the cards reach the nozzle's shape, the trails along its long side, centred on it); the GoF3
  capitals get GoF3's large engine on their nozzles, shaped to them (see Mobile stations).
- **Capital ship subsystems** (remake, 2026-10-24, the user's request: EVERSPACE 2's warships and its Dreadnought
  encounter; `World.CapitalSubsystems`, ships.json `"subsystems"` parsed by `ModContent.ApplySubsystems` into
  `Database.ShipSubsystems`, `Data.CapitalSubsystem`): Traffic.Create attaches it to a `modCapital` spec with
  subsystems; its first Update spawns each part through `Traffic.SpawnShip` (capitalPart / capitalHost = the ship, its
  event tag, so a mission's `alive(name)` counts them) placed like a turret on a mount
  (`transform.TransformPoint(WeaponSystem.MountToLocal)`, `TurretTurn`) and parented to the hull: "turret"
  (turret_002_static with `turretItem`), "object" (a `fixedObject`: "gof2:<assembly>", a ship's assembly by ship
  reference, else `v_station_battlestation_shield`) or "hangar" (an object, or `"model": "none"`: a launch point on the
  hull, `Part.localPos`). Rules each frame: `shields` parts standing -> the hull's `Target.damageFactor` =
  `shieldedDamage` (Target.Damage multiplies every hit; a player's hit then "Its shields hold", rate-limited) and the
  renderers whose material name contains `shieldMaterial` shown; `stage` parts invulnerable while a lower stage stands;
  a `weakspot` part's `Target.forwardTo` / `forwardFactor` pass its hits on to the hull, its death takes `bonus` of the
  hull's maximum (through the shields); hangars launch `ships` (escorts looping round the hull,
  `CapitalShips.LoopAround`) while it is hostile and the player within 7.5 km. Hostile pirate (8) / Void (9) capitals
  (`ModCapitalShips.PickHostile` / `SpawnHostile`): with a pirate or Void raid at a third of the traffic chance, 3 km
  beyond the raiders' point, and in the Void's orbit. `/spawn` of a mod capital (`DebugSpawner.SpawnShip`) uses
  `ModCapitalShips.Spawn` (parked, subsystems) 1-2 hull lengths ahead. `hullFactor` scales a mod capital's hull;
  `engineStyle: "es2"` runs `Es2EngineVfx` without flame materials (no glow discs), `es2Engine` { glow, trails }
  (`CustomEs2Engine`, default on) switches its NPC glow / trails (and the player's veils) off as a blueprint's
  SpawnEngineGlow / SpawnEngineTrails do (EngineVFXEnabled false = both; the ES2 importer writes it: every ES2 warship
  and freighter but the Ancient Swarmer has them off, so their engines are their nozzles' glow); a parked mod
  battleship's engines idle at `ModCapitalShips.ParkedDrive` 0.6 (`EngineDrive.Idle` from its "ship_NNN_mod" model, also
  on the multiplayer copies; `EngineFlame`'s velocity thrust takes it as its floor): driven by their speed, a parked
  one's showed nothing; CustomShipMaterial `tiling` scales URP Lit's `_BaseMap` (EVERSPACE 2's plating Tiling). Tests in
  `ModCapitalShipsTests`. The ES2 Ships mod's importer (`tools/warships.py`, `weapons.py`, `encounter.py`, `es2mat.py`)
  builds ES2's ten warships and seven freighters from their blueprints (turrets, missile launchers, drone / hangar
  spawners, the frigate's weak spots), ES2's weapons as items on GoF2's DPS ladder with their own colours, sounds and
  models, the capital turrets on ES2's turret meshes (split by bone, textures embedded), and the Dreadnought (its stage
  pieces as one hull) with its encounter (the raids, below): fields / shield generator (stage 1, shields) with the
  torpedo launchers, sniper and lightning turrets (stage 2), explosive weak points (stage 3), flak / missile batteries
  and five hangars throughout.
  **Retreat** (the user's request, as in ES2: BP_Encounter_Dreadnought_Base's OnHealthDepleted -> StartEnemyJumpOut,
  BP_Dreadnought's SpawnJumpEffect; ships.json `"retreat": true`, `CustomShipData.retreat`, attached by Traffic.Create
  to a `modCapital`): `World.CapitalRetreat` takes `Target.SaveFromDeath`: at an empty hull it keeps 1, invulnerable,
  holds its fire, `CapitalSubsystems.Halt` (parts silent and unharmable, no launches, the hangars' fighters `JumpOut`),
  "{0} is jumping away!" (Extra `capitalRetreats`) and sound 33; after 4 s `SystemJump.SpawnKhadorFx` a ship length
  ahead of its centre, turned with its model's bow (as the player's jump), scaled by its length over 70 m
  (`ModTraffic.HullLength`; by its widest extent the Dreadnought's flash filled the screen white from 2.5 km), sound 32,
  the ship pushed forward into it (x1.1 a 30 fps frame), gone at 1700 ms (`LeaveWithHost` + `NpcShip.Vanish`,
  `killedByNpc`: no wreck, crate or kill). The other players only see its copy go (no fx there yet). **Mod gameplay
  settings** (gameoptions.json `"setting": true`, `ModGameOptions.Def.setting`): no new-game card (`Cards()`), an
  Options > Gameplay toggle (`OptionsCatalog`, id "mod:<key>", only while the mod is on, `GameplaySettings()`) in
  PlayerPrefs `modsetting_<key>` (`Setting` / `SetSetting`; reset by Default settings, `ResetSettings`), which
  `option(...)` reads (`IsOn`). The importer's encounter is now the **Dreadnought raids** (the user's request; its
  setting `es2_ships:dreadnought_raids`, on by default): at rank 5+, a 1 in 300 chance each second, a random station:
  Brent Snocom calls (a dialog), the station is the objective's target (map and HUD), a checkpoint keeps it, the quest
  waits until the player is in that orbit, then two ES2 freighters (the convoy, friendly, held 4-5 km short of it by a
  `shipaction hold`: in its turrets' reach one died within a minute) and the Dreadnought spawn (a guard: no Dreadnought
  30 s on = the run stops, nothing won); driven off it pays 150 000 and 10 legendary swarm missiles; it comes again 90
  minutes of play later. Brent's lines follow his own in the story ("Keith, this is Brent!", "Dammit", "I transferred
  ... to your account"). Played in the Editor: the call, the map marker, the spawns, the convoy holding, the retreat,
  the reward and the cooldown. Fixed on the way: `NetGame.Db` (the event commands' look-ups) was loaded once, in single
  player before the mods were on, so every mission / event command naming mod content (spawns, rewards) failed; it
  reloads when `ModManager.Revision` changes. Conversation pages and radio lines are cut at `NetChat.MaxPageLength` 600
  (were the chat's 160: a call broke off mid-word), a conversation at `MaxConversation` 4000. A queued conversation
  waits for the star map to close (`EventScreen`, `SpaceHooks.StarMapOpen`); showing it over the map
  (`DialogueView.HostIn`, 2026-10-24) was taken out again on 2026-10-25 at the user's request. ES2's Mobile Homebase is
  no warship but a mobile station like the GoF3 mod's Manticore (`warships.build_homebase`: stations.json, route "any",
  30 minutes an orbit, two hours a system), docked into its own hangar and casino (`homebase_hangar.py`: ES2's carrier
  level POI_HomebaseCarrier_001 assembled into one interiors.json room x2.8, its six landing pads the pad and parked
  slots, a side force field's opening the flights' gate, the casino behind the hall as the bar; the structure colours as
  ES2's shader computes them, saturate(2 x C x vertex-colour tint), read from its compiled shader). Fixed on the way: a
  station's stations.json `materials`, and an interiors.json room's, ignored their `material` filter
  (`ModStations.Build` / `ModInteriors.Build` passed no glTF material name to `ModShipBuilder.MaterialFor`), so such a
  station showed its model's own white materials.
- **Death throes, blocking fields, part shields** (remake, 2026-11-11, Chorus's warships): ships.json `"deathThroes"`
  (`CustomDeathThroes`: NpcShipDamage.OnDied's freighter / mod capital branch sets `dyingMs` to its seconds, warns
  "capitalCritical", schedules `throesBlastMs` hull blasts (ModDeathFx dying, else `Explosion.Spawn` at a quarter of the
  freighter scale); `ThroesBlast` at the final explosion: every `Target.All` within the radius takes damage x (maxHull +
  maxShield) x (1 - d / r) as an NPC hit, the camera shakes within 2 r). `"shieldBlocks"`: `CapitalSubsystems.Build`
  adds the shield field renderers' meshes to the hull (`HullCollision.AddShape`); `HullCollision.Shown` drops them once
  the fields hide. A subsystem's `"shield"` (`CapitalSubsystem.shield`): the part's `Hitpoints.maxShield` = hull x it
  (NPC shields don't recharge). Tests in `ModCapitalShipsTests`.
- **Hurt only through its parts** (remake, 2026-11-11, Chorus's warships: BP_NPC_Warship_Base's DamageReceiverComponent
  DefaultDamageMultiplier 0, their health from their weakpoints): ships.json `"hullDamage"` (`CustomShipData.hullDamage`,
  default 1) is `Target.directFactor`, set with the shields (`CapitalSubsystems.ApplyShields`): a direct hit x it before
  `damageFactor`; a weak spot's passed-on hit and its death bonus go through `Target.PassOn` (`Target.PassingOn` while
  dealt), which skips it (the shields' `damageFactor` still applies). `OnHostDamaged` no longer warns on a passed-on hit,
  and with `hullDamage` 0 answers a bare hit "Its armour holds: shoot its weak points!" (Extra `capitalWeakPoints`).
  A subsystem's `"turretForward"` (`CapitalSubsystem.forward`, game axes) turns a part that isn't a turret fully with its
  up (`CapitalSubsystems.PartTurn`: LookRotation in the ship's Unity frame, x mirrored), for Chorus's devices on their
  sockets. Tests `ModCapitalShipsTests` (AHullHurtOnlyThroughItsWeakSpots, the parse test).
- **NPC ships** (remake, 2026-11-02, the user's request: "just like flyable ships", ships nobody flies, new or replaced, with
  loot, escorts and their strength, hardpoints, spawn rate and places, a capital ship's docking and shop; `npcships.json`,
  Modding/README.md "NPC ships"): `Modding.ModNpcShips` (Game layer; parsed in `ModContent.Parse` into `Parsed.npcShips`,
  resolved per `ModManager.Revision` by `All()`, ModEncounters' pattern) holds the game's five types (`GameKeys`:
  battleship, carrier, vossk_battleship, freighter, pirate_boss), every field unset, then the mods' overrides and own types
  (`NpcShipType`, key "mod:id", `index` = its place in All()). The game's code reads only what a mod set, so without mods
  (or with untouched fields) every random draw is the game's: `ModNpcShips.Chance(key, 30)` in `TrafficPlan.Build` (the
  battleship / carrier / Vossk battleship 30 %), the freighters' `spawn.count` only when set, `Changed(key)` null when no
  mod changed it. Spawning is `TrafficPlanNpcShips.cs` (a TrafficPlan partial: it uses ClearOfStation, RaiderSpawn):
  `AddNpcType` (a host by `NpcHost`: a mod hull through `ModCapitalShips.Spawn`, a game freighter / battleship hull, a boss
  as the pirate boss; a game capital hull by `AddCapitalHull`, split out of `AddCapitalShipAt`, its turrets enhanced like
  `CapitalShips.Enhance`'s), `ApplyNpcType` (name, side, hull / hullFactor, gunFactor on its turrets, speed, explosion,
  hardpoints drop the hull's turret specs, `scale` (2026-11-03: `host.scale` x it, the game hull's turret specs moved out
  from its centre and scaled; `SpawnSpec.HullScale` (from `npcType`) scales its `CollisionVolume.Scaled` boxes and hit
  radius in `NpcShip.Setup`, `CapitalSubsystems`' points / sizes / radii, `ObjectDocking.NearestPoints`' and
  `CapitalShip`'s pads, the escort loop, `CapitalRetreat`'s length and the spawn point's clearance), escorts, loot, dock,
  `SpawnSpec.CapitalMod` 4 + `capitalEnhanced` when `NeedsCapitalShip`), `AddNpcEscorts` (a capital ship's `NpcLoop` round it, scaled to a mod hull; a freighter's
  `SpawnSpec.escortLeader` / `escortOffset` = an `NpcOrder` Follow with fight, given in `Traffic.Create`; the game's
  escorts of the host removed), `RollNpcLoot` (rolled at plan time into lootItem + extraLoot; `keep` = the game's roll
  too; a capital ship's own crate is `CapitalShip.Attach`'s, skipped or merged), `AddModNpcShips` (new types by `spawn`,
  after the freighters, not in the quiet orbits: 100-104, 108, 10, Loma, the loot orbits, an Informer orbit, the
  supernova system before 0x9e; `replaceGame` drops the game's capital ship) and `NpcSpawnHolds`. Game overrides:
  `AddCapitalShipAt` (a `ship` replaces the hull, its pads dropped unless its own), the freighter loop in `Build`, the
  pirate boss in `AddPirateEventShips` (a reported boss keeps its name). Hardpoints are ships.json "subsystems"
  (`ModContent.ReadSubsystems`, split out of ApplySubsystems; "position" for "position_engine", kind "turret" by default,
  a turret without an item the game's Terran one): `Traffic.Create` attaches `CapitalSubsystems` with
  `spec.npcType.hardpoints` before a mod hull's own (`GameHardpoints(look)` converts the game's turret tables for the
  builder: the battleship's offsets are its frame, the carrier's / Vossk's objects (-x, y, -z)). Docking pads: custom
  `SpacePoints` sets from `NpcPadBase` 100000 + the type's index (`ModNpcShips.Pads`: an approach point, default 2000
  units above, and the dock point per pad), read by ObjectDocking and `CapitalShips.PadSet`. `CapitalShips`: `Killable`
  (`NpcShipType.Killable`: every mod type, a game one given a hull or ship), `HasDeck` (`launches`; a game deck on a
  replaced hull none), `LaunchShip` / `PerWave` / `LaunchTotal` / `LaunchGapMs`, `DockRefusal` (the type's standing,
  raceShip, signature), `Store(race, dock)` (cells, ammo, `gear`, `sells` first, `Markup`, `Repairs`, `RepairPrice`),
  `UnitPrice(db, item, store)`. `CapitalShip`: missiles only while `NpcShipType.Missiles`, launches from pads else the
  hull's top. A freighter's `speed` (`NpcShip` freighter path, `UpdateOrder`'s own). `ProxySpec` bit 25 carries the
  type's key (a handed-over ship keeps its rules). Debug page (Spawn): "Mod NPC ship" + "Spawn mod NPC ship"
  (`DebugSpawner.SpawnNpcType`). The ships.json `traffic.capital` ships stay as they were. Tests `ModNpcShipsTests`; Play
  mode `ModderRequestsFlightTests` (2026-11-02: a capital type's hardpoints as separate turret parts, its escorts); its
  docking, shop and launches not yet seen in Play mode; not tested in multiplayer (docking at one runs only in the
  authority's game, as the carrier's).
- **Turrets don't fire through their own ship** (remake, 2026-10-24, the user's request, for every turret):
  `TurretCore.Host` (the ship it sits on: NpcShip's turret objects their capital host (`Spec.capitalHost`) or the ship
  they ride on, `NpcMountedTurrets` / `PlayerTurret` their ship) and `TurretCore.Fire` checks, once the gun is ready, a
  ray from the gun's pivot along the barrel against that ship's hull (`HullCollision.RayHits`: its own mesh colliders,
  past the turret's own meshes; built in every collision mode but Original), else its collision volumes
  (`Obstacle.RayInto`: entering another volume, or heading inward through the face of the one it starts in); blocked =
  no shot, `TurretCore.Blocked`, and the owner drops that target like an unreachable one (`TurretTargeting.LimitHit`).
  Review of #168: `Blocked` is worked out when asked (once a frame, again after `StepToward`), the owners asking it only
  once aligned; it used to be set only by a ready `Fire`, which `PlayerTurret` / `NpcMountedTurrets` stopped calling once
  it was set, so an auto turret blocked once never fired again. `RayHits` asks the hull's own colliders
  (`Collider.Raycast`), not the shared 64-hit buffer that other hulls could fill. Test `TurretOwnHullTests`.
  Shots pass their own side's hulls, so a turret on a capital ship's far side hit the player straight through it.
  Checked in Play mode: 141 shots of a hostile Dreadnought's turrets with the player under it, none through the hull.
  Test `ModCapitalShipsTests.ATurretDoesntFireIntoItsOwnHullsVolumes`.
- **Mobile stations** (remake, 2026-10-24, the user's request: GoF3's Manticore as a moving station with its own hangar;
  stations.json `"mobile": true | { "route", "stayMinutes", "systemMinutes", "exclude", "speed", "race", "engines",
  "engineColor", "engineFx" }`, `ModWorld.MobileSpec` / `IsMobile` / `Mobiles`; `MobileStations` (Game layer, plain C#);
  `World.MobileStation`): a new station with no planet (not added to its system's `stations`, so not on the map, not in
  the 7, never a random target). Its own orbit layout (`OrbitLayout.Build` with its index: docked at it, the look of
  one without a model) draws a planet for every station of the host system, 7 in a full mod system, where the sun can
  leave 6 of the original's slots (7..17, three or more from the sun): the original's draw-until-free loop never ended
  there, the main thread spinning under the scene's black fade with the music playing (found 2026-11-13 from a
  Discord report of a black screen with mods on Android, not confirmed as its cause). `OrbitLayout.PlanetSlot` draws
  only while such a slot is left, else takes the free slot furthest from the sun (7..17 first, then the whole ring);
  the layouts that ended before draw the same numbers (`ItsOrbitInAFullSystemStillGetsItsPlanets`).
  Its route (any systems' stations, default every station of its own system; `"any"`:
  every system, the user's request for the Manticore: `systemMinutes` in one, its orbits there in turn, then another,
  every system once per round in an order drawn from the station and the round (`RoamSystemAt`, never the same twice in
  a row), never `MobileStations.RoamSkip`'s story / Kaamo orbits; `exclude` systems) is walked by the UTC clock
  (`MobileStations.Clock`, `ClockOverride` for tests; the same for every player, it moves on while the game is closed):
  stay n = seconds / stay, the (n + station) % count-th stop; in that orbit a straight course crossed sideways
  (`CourseAt`: a JavaRandom of station and n, the middle 6-8 km out within 50 deg of the station's front, heading square
  to it, so the hull never sweeps the station). `SpaceLevel` spawns those in its orbit (`MobileStation.SpawnAll`, not in
  an arena or the prologue): the model (its ModStations template, else looksLike), an `Obstacle` turning with it
  (`rotates`; `ModCapitalShips.Measure` in its own frame), `HullCollision`, moving at its speed in game time; Navigation
  gets a Station target with its transform (`AddMobileStation`, `Target.techLevel` for its marker, `GoingToMobile`;
  `GoingToStation` now only the orbit's own); `CanDock` / `Dock` / the autopilot dock at the one in range (bounding
  radius + 6000 units, after the player left it once: `MobileStation.LeftRange`; `DockAt`: `Session.StationIndex` = the
  mobile station, the Station scene with its own hangar / bar). A level loaded with a mobile station's index (a launch
  from it, a teleport) is its current host orbit (`SpaceLevel.Awake`, `launchFromMobile`) and the player comes out
  beside it (`LaunchPose`: its right, along its course). Each `Database.Load` gives it the system of the orbit it is in
  (`ModWorld.Apply`: `StationData.system` = the host's, so the docked header, prices and star map follow it; a scene
  keeps the one it loaded), while its race stays `MobileSpec.race` ("race", else its interior's, else its home system's;
  `OrbitLayout.Build`); its title is its name alone (`StationMenu`, `MobileStation.Label`). The star map marks it
  (`StarMap.MobileMark`: amber, after the system's name and under its orbit's planet with the minutes until it leaves
  the system, `MobileStations.LeavesSystemIn`); its `engines` (exhaust mounts from its centre) get a mod ship's glow
  (`ModShipBuilder.BuildEngineGlow`), or with `"engineFx"` (ships.json's, `CustomEngineFx`) Galaxy on Fire 3's engine
  effect instead (`EngineFx.CreateShaped`, each engine by its `fxScale` and its `outline`, run at
  `MobileStation.CruiseDrive` 0.8 through an `EnginePreview`: its 0.15 u/ms measured as idle; the textures preloaded
  with the station's, `ModStations.TexturesOf`). The GoF3 Ships mod gives it and the nine capital ships GoF3's capital
  engine (`vfx/engines/large`, the importer's `capitals.large_engine_fx`: the glowing nozzle body as the cone, its taper
  drawn into the cards' picture, the hot core as one straight trail, the flat flare as the glow's streak (1.6 x GoF3's
  quad and brighter: our texture fades toward its ends), in the race's colours) on their engine helpers at the helpers'
  scale, each shaped to its nozzle (the importer's `nozzle_outline`: slices across the nozzle, rays from the axis to its
  walls, the aftmost closed slice's convex hull, of three readings the one nearest GoF3's own size; the mount's
  `outline`); before, plain discs twice the nozzle's size floated off the nozzles (the user's report), and the Hades'
  hull sat 86 GoF3 units above its own engine helpers (the importer's scene reader took each node's parent from the
  record before: fixed in `ae4_scene`). Tests `ModCapitalShipsTests`. Verified in Play mode (the GoF3 Ships mod's
  Manticore, 6.3 km, Magnetar): found in Dis's orbit cruising nose first, docked into its hangar, launched back beside
  it.
- **EVERSPACE 2 docking** (remake, 2026-10-25, the user's request: ES2's stations and the Mobile Homebase dock as ES2
  does; `World.Es2Dock`, interiors.json hangar `"dock": "es2"`, `ModInteriors.Es2DockOf`): the hangar room is the
  station's own model (same GLB, the room's `scale` = the station's), so its markers map into the orbit through the
  station's `hull` (`W(m) = hull.TransformPoint(m / scale)`). From BP_DockableStation's decompiled blueprint and its
  timeline curves (`Es2DockCurves`, UE cubic keys): the dock's marker is the station landmark (`DockPoint`, the Interact
  box's centre); Dock works inside that box (`InZone`, TriggerBoxExtent 7000 x 7000 x 3000 cm, 35 m up) instead of
  GoF2's range; docking cuts to the dock's CineCamera (spring arm 35 m, pitch -15 yaw 160, 23 deg up a 16:9 screen)
  looking straight at the ship + its look offset while ShipDocking (5 s) moves it TLerp(start, DockingTransform,
  TransformAlpha) (landed at 4 s; the ship's bounds centre on it), banking wobble BankingAlpha x 30 x
  InitialDistanceFactor, the SteadyCam sway (1 deg at 5.19 / 5.88 / 6.95 rad/s x factor x GlobalAlpha); take-off (3 s):
  climb TakeOffHeight turning to the take-off point (Align), then out to TakeOffTransform (Launch, accelerating),
  banking x 10, the camera eased toward the ship, at 1 s the boost and a 3 s ease-in-out (exp 4) view blend to the chase
  camera (Es2Dock restores the chase camera's own pose each Update so its state stays its own); `dockSound` /
  `undockSound` (the mod's ES2 S_SC_Docking / Undocking). **Docked inside the orbit** (the user's choice: no separate
  space): when the ship lands, `SpaceLevel.DockInOrbit` loads the Station scene additively; the orbit lives on (traffic,
  sky), the ship held on the pad (`Es2Dock.Docked`, a mobile station carries it), its model hidden, the HUD hidden
  (`FlightHud`), flight input halted (`SpaceHooks.DockedInOrbit` in `Navigation.InputHalted`), looping sounds paused,
  invulnerable, the ship state stored (`PlayerHealth.StoreToSession`). StationLevel's orbit mode (`DockedInOrbit`): no
  room, its camera / volumes / key light off, the space camera driven instead, `hangarRoot` parented under the station's
  hull (scale 1 / room scale) so every hangar place is room metres (`SpawnShip` local); Launch =
  `SpaceLevel.UndockFromOrbit` (unload, `SwapPlayerShip` + `ReloadFromSession` for what the station changed, the
  take-off; a story launch still reloads). The Station scene loaded on its own for such a station (a save, a story move)
  redirects to Space with `Session.Es2StartDocked` (docked on the pad, then additive); `Session.Es2NoRedirect` when no
  dock could be found. Mobile stations: a dock each (`mobileDocks`, their landmark the dock point), `ActiveEs2` the one
  in use. stations.json `"bar": "none"` (`ModWorld.NoBar`): no Space Lounge (`Story.LoungeUnlocked`, the button hidden):
  ES2's stations, the Homebase, GoF3's Manticore. A roaming mobile station's `"systems"`: only those (the Homebase:
  ES2's sectors). Tests `Es2DockTests`. Verified in Play mode: docking and take-off at Union Bridge and at the Mobile
  Homebase (into its hall, out through its open end), the station menu over the live orbit, Launch without a reload, the
  sounds. While docked so the Station scene is loaded beside the Space scene, whose root "EventSystem" is switched off
  (`SpaceLevel.DockInOrbit`, back on in `UndockFromOrbit`; GoF2.Space can't name UGUI's type): two flooded the console
  with "There are 2 event systems in the scene". **Lights and landing dust** (BP_DockableStation's SpotLight_Top / _Fill
  and P_Vehicle_LandingDust, from its component defaults and the dust's Cascade emitter): from the docking's start until
  the take-off ends, a white spot 30 ES2 m above the pad pointing down and a cyan (77D2FF) one on a pivot turned with
  the camera (5 m ahead, 20 m right, 5 m below the pad, aimed back at it), cones 45 deg, reach 50 m; UE's legacy falloff
  (1 - (d / R)^2)^2 isn't URP's inverse square, so each frame their URP intensity is set to give the ship UE's falloff
  at its distance (`Es2Dock.Intensity`, x `LightScale` 0.005 per unitless UE unit: 100 top, 30 fill; matched by eye at
  Union Bridge). The dust from the docking's start to 4 s: a trace 50 m down the ship's banked up (the hull colliders,
  else the dock's plane), Amount 1 - distance / 50 m; 200 x Amount a second, 0.5-1 s, on a 5 m circle in the dock's
  plane flying out at 3-4 x it a second + the ship's lean across the plane x -50 m/s, rising 10 m/s^2, 5-10 m sprites of
  a random frame of T_Smoke_001_M's 6 x 6 flipbook blended to the next (its green = opacity), grey 0.2 lit without
  direction, alpha 0 -> 0.1 -> 0 x Amount; drawn by `GoF2/ModEs2Trail` kind 11 (Landing dust); interiors.json `"dust"`
  names the flipbook (the ES2 importer writes `textures/es2_landing_dust.png`). Seen at Okrot: a faint haze over the
  pad, as ES2's own values give. Not done: multiplayer (other players' view of a docked ship, NetHangar).
  **Animations off** (2026-12-01, Discord "An option to turn off the EVERSPACE 2 docking animation": a carrier docked from
  its bridge): interiors.json `dockAnimation` false = `BeginDocking` does `HoldDocked` + the landing at once (a save's
  path); `takeOffAnimation` false = the ship at `takeoff` facing `takeoff_ahead`, `End()` + `chase.Snap()` the same frame
  (no undock sound, no boost); `cameraFollowsShip` false = `LookAt` is `camera_target` itself. All default true. The
  player-wide "Skip docking animations" option they also asked for is not done (only ES2 docks would honour it).
  **Engine effects after ES2 launch** (2026-10-28): the hangar and lounge visual roots carry
  `Visuals.StationModelContext`. `EngineDrive.IsStationModel` checks a model's ancestors; EngineFlame, Es2EngineVfx,
  LateralThrusters, EngineFx and ThrottleGlow use it in OnEnable. Looking for any loaded StationLevel classified the
  replacement flight model as a hangar ship while the additive Station scene was unloading, capping its drive and hiding
  boost effects. Hangar models keep their context when carried under the orbit's station hull; other orbit ships retain
  flight effects. Tests `EngineStationContextTests` cover flight inputs, hangar previews and all five effect components.
- **Base content** (`ModManager.BaseContent`, `BaseContentSource`, `Resources/GoF2Base`, 2026-11-01): what the remake adds to the
  game itself, so far the Khador Slipstream, its blueprint and Khador at Thynome, the Ka'ruuk (2026-11-29, below), the two
  Masquerade cargo spoofers (2026-12-01, shop.md "Cargo spoofer") and 17 long
  bar missions (`events/*.gof2mission`, multiplayer-progression.md "Squad missions"; a text file is kept as `.bytes`). Why not rows in `items.json`: the original
  tables are numbered 0..232 back to back with the text blocks (`GameNames`: 233 reads a medal's name), the mods' numbers start
  at 233 in every player's `mod_registry.json` and saves, so no number after the table is free, and there is no room to reserve
  a block (`db.Items` stays 0..N-1, so a block far up means thousands of placeholders, and moving the mods up means rewriting
  every registry and save). So base content takes the mods' route: a mod's layout read through `BaseContentSource` (its `All`
  lists the files; images are `name.png.bytes`), first in `ModManager.Active`, numbered by `ModRegistry` under "gof2:<id>", saved
  by key like a mod's. A base item's number differs per player: code names it by key (`ModContent.ItemIndexOf`). It is no mod
  to the player: `UserMods` is `Active` without it for the browser, a save's `mods`, a session's list and `ActiveSignature`; a mod
  can't take the id. `item.modded` stays true on it: that flag means "not in the original tables", which is what the original
  save export and the Mod Builder's base list need. A session numbers its mods first (`EnsureMapping`), so they keep the
  numbers persistent hosts saw before. `BaseContentTests`; texts per language inline in `items.json` (2026-11-29: both items, all 14). A
  manifest that can't be read yet (Resources not ready in a fresh Editor) leaves it out instead of throwing out of
  `Active`: `BaseContent` is null, `Active` isn't kept, and the read that finds it bumps `Revision` (review, 2026-11-01).
- **Hardpoint item lists** (2026-11-29, players' request 2026-11-13 "Third type of hardpoint"): a mount's `accepts`
  (`WeaponMount.accepts`, text; `ModContent.ReadMount` / ParseShips turn numbers into text for JsonUtility; checked in
  `CheckMounts`): `Hangar.SlotAccepts` maps a slot to its mount as `MountOrder` does; `CanMount` (a free slot that takes
  it, or the swap's), `Mount` (that slot), `Swap`, `MoveToSlot` / `NextSlot` / `PrevSlot` (`CanMoveTo`), and `FitToMounts`
  after `SwitchTo` and `FitToSlots` (docking). `NoMountTakes` gives the hangar's toast. A multiplayer profile's sign-in
  moves a weapon its hardpoint refuses to the hold (`NetProfilesSignIn.ClampClasses`, after the classes). **NPC weapons on any hull** (players' request
  2026-10-21): an override's `traffic.primaries` / `secondaries` (`ModContentMerging.ApplyNpcWeapons`,
  `ShipData.npcPrimaries` / `npcSecondaries`, read first by `NpcShip.SetOwnPrimary` / `SetOwnSecondary`).
- **Ship limits and big ships** (2026-11-29, players' requests): ships.json `canMine` / `canHack` / `canDockObjects`
  (`ShipData.noMining` / `noHacking` / `noObjectDocking`, `ExternalDockingRules.ApplyLimits`; `Mining.MineRefusal`'s
  default, `ObjectDocking.Dock`), `turretHitpoints`, `camera.minOrbitDistance` (`FreeLookCamera.SetMinOrbitDistance`),
  `camera.crosshairDistance` (`ModShipView.CrosshairMeters`: the HUD, the lock box, mining and navigation's aim point),
  `collisionBoxes` (`ModCapitalShips.HullVolumes` before measuring). Skins for the game's own ships were already there
  (`"override": N, "skins"`, the Customize panel).
- **The Ka'ruuk stasis cradle** (base content `gof2:karuuk`, players' request 2026-10-28, the user's 2026-11-29: "lore
  accurate", "behind a setting like the slipstream"): a Vossk cargo stabilizer (Vossk for "cradle", in the Vossk gear's
  naming: H'Belam "father", K'yuul "drilling"), the volatile goods' build-up -60 % (`volatileDamping` 60). A seatless cabin
  like the mods' missile defense (base 91, `cabinSize` 0: no passengers), its own one-per-ship kind (`Shop.StabilizerKind`
  1050, `IsStabilizer`; category "Cargo stabilizer", Extra `catStabilizer`, its stat row `statVolatileDamping`), TL 7,
  occurrence 25, `vosskOnly` (Red Plasma "can only be found deep in Vossk territory"), 44 500-48 950 cr. Name and
  description per language in `items.json` (Ka'ruuk everywhere, كاروك / カルーク; each table's own Red Plasma). Its
  per-game rule `SavedGameRules.StasisCradle` (in `RemakeContent`; New Game's Remake Options and the save's rules,
  `stasisCradle` / `stasisCradleHelp`; `Settings.StasisCradle`): off, `Shop.CradleOff` keeps it from every shop, loot and
  agent (`ModUnlocks.ItemAvailable`) and a mounted one does nothing (`VolatileCargo.DampingOf`). Its icon
  (`icons/karuuk.png`, listed in `BaseContentSource.All`): the ZMI Optistore's clamp (item_063) with its lime strips
  turned red and Red Plasma's orb (item_204) set glowing into the block, made by
  `Reference/tools/icons/make_karuuk_icon.py`. Tests `BaseContentTests`.
- **Station facilities** (2026-11-30, `Facilities`, docs/notes/shop.md "Station facilities"): stations.json `"facility"`
  (original stations through `"override"` too; `ModWorld.FacilityOf`): `"none"` never one, `"credits"`, or an item
  reference with a price ("mod:id", the mod's own id, a number; unknown or priceless: the game's own pick); scripts get
  `facilityBuilt(facility)` / `facilityCollected(facility, units)` / `facilityRepaired(facility, cost)` /
  `facilityDemolished(facility, refund)` / `facilitySlotBought(slots)` / `valkyrieStageStarted(stage)` (shop.md "Valkyrie").
  Test `FacilitiesModTests`.
- **Mod Most Wanted** (`ModWanted`, a mod's `wanted.json`, applied in `ModContent.Apply` after `ModWorld`; 2026-11-02, the
  user's request): each entry is a `WantedData` appended after the game's 25 with `key` "mod_id:id" (`IsMod`), its index
  numbered afresh each load, so `WantedBoard.State` keeps its state by key (`Session.ModWanted`, saved as `modWanted`) and
  its kills count apart (`Session.ModBounties`, `modBounties`; `requiredBounties` reads those). `WantedBoard.ModListed`:
  in its `systems`' stations, else its board race's, while `available` holds, in free play too, where the game's criminals
  (`OriginalsOn`) stay off. `route` replaces `PathBounds`; trips pick among visible usable systems, the mods' included
  (`RandomModStation`). Spawn as the game's (`TrafficPlan.AddWanted`: a mod race kept, `secondary` its own),
  `character` for the board's face (`MissionsWindow.ShowWantedDetails`) and the radio (`TrafficSpecials.WantedLine`);
  `StationMenuDockingChecks.CheckWanted` runs its trips in free play but the Quineros hints stay campaign-only. The
  original save export stops at the first mod entry. "escorts" (ships the wingmen take in turn, `TrafficPlan.AddWanted`),
  "taunt" (said in its name after the uncover line, `Traffic.CriminalSays`), "music" (a mod track for the wanted
  category 4, `UpdateMusic`; an unknown track warns). `ModWantedTests`. "damageTaken" (2026-11-04, the GoF3 roadmap's
  bosses: GoF3's StrengthAndWeaknessSystem::modifyDamage adds damage x (weakness - strength)): `Data.DamageTaken`, percent
  by item, then items.json category, then kind; `NpcShip.Setup` sets `Target.PlayerWeaponFactor`, which `Target.Damage`
  applies to a hit not by an NPC from `lastPlayerWeapon` (every player hit sets it first; `PlayerTurret` now too). A
  remote player's hit arrives as an NPC's on the authority, so only its own player's weapons see it.
  "turrets" (2026-11-05, the GoF3 bosses' Backfire / Tank Turrets): turret items (category 8 / 35) for its ship's turret
  mounts, `WantedData.turrets` -> `SpawnSpec.turretItems` (`TrafficPlan.AddWanted`; null = the type's `npcTurrets`, [] =
  none; more than the mounts warns), fired by `NpcMountedTurrets` at the item's own damage (no x4 like its gun).
  "skin" (2026-11-11, the GoF3 bosses' gang paint): a kit skin id of its ship, `WantedData.skin` -> `SpawnSpec.skin`
  (`TrafficPlan.AddWanted`) -> `Traffic.AssemblyOf` -> `ModTraffic.Assembly(ship, skin)`: `SkinBuild` = the default build
  with that skin (its colours, livery, decal; `Normalize`d), flown once `ModShips.BuildLoaded`, else warmed and the plain
  assembly this time; `ModTraffic.Warm` warms every wanted skin build too (`WarmSkins`, within `WarmBuilds`). An unknown
  skin or one the type doesn't allow flies the plain build. `ModWantedTests.ASkinIsTheKitSkinItsShipWears`.
- **Mod wingmen** (remake, 2026-11-05; the crew's hooks 2026-11-29: wingmen.json `crewChance`, the radio kinds death / static / level / mourn, the scripts' crew events: docs/notes/bar-and-freelance.md "Crew"; the GoF3 roadmap's G5 after GoF3's wingmen, the user's choice: GoF2's progression
  systems plus what it lacks; Modding/README.md "Wingmen"): ships.json "wingmanDevice" (`CustomShipData.wingmanDevice`,
  checked in `ModWingmen.Apply`) gives a hired wingman flying that hull GoF3's device (`Flight.WingmanDevice`, Core: Hull
  Repair, Ammo Supply, Charged Shots with DeviceConfigurationWingman*'s numbers); `NpcShip.UpdateWingmanCrew` runs it
  (the player's hitpoints mended hull first, then armor; `Traffic.RestockPlayer` / `PlayerSecondaryAmmo` from SpaceLevel's
  `WeaponSystem`; Charged Shots in `GunHit`) and says "{0}: Hull Repair" etc. on the HUD (`wingmanRepair` / `wingmanAmmo` /
  `wingmanCharged`, Extra texts in English only). A mod's wingmen.json (`ModWingmen`, after `ModWanted` in `ModContent.
  Apply`, into `db.WingmanCrews`, `Data.WingmanCrew`): "chance" of a wingmen offer (`AgentGenerator.CreateAgent`, each
  crew rolled in turn) whose pilots fly its "ships" (default its ships with a device; the agent's race's when it has any),
  `Agent.wingmanShips` -> `Wingmen.Hire` -> `Session.WingmanShips` (saved `wingmanShips`; a dead wingman's leaves with its
  name; `Traffic.SpawnWingmen` takes one only while it exists); "radio" lines (kill 50 %, lost, help under a third,
  thanks for the player's kill of what was after it, warn: `Traffic.TakeEnemyOnTail`, a hostile after the player within
  1.5 km behind, scanned once a second, then 30 s quiet; playerDown under a fifth) through `Traffic.WingmanSay` (one every
  12 s, never over other chatter; slot 0 with the agent's face). Tests `WingmanDeviceTests`, `ModWingmenTests`,
  `WingmenTests.AModCrewsShipsGoWithItsPilots`. Untested in Play mode.
- **Mod medals** (`ModMedals`, a mod's `medals.json`; TypedKibbles960's request on Discord 2026-10-23: mods' medals with
  their own conditions, tiers like platinum, medals that unlock the fireworks / VoidX / Specter; Modding/README.md
  "Medals"): built lazily per `ModManager.Revision` like `ModUnlocks` (tiers of every mod first, then the medals). Tiers:
  the game's bronze 1 / silver 2 / gold 3 / supernova 4 (`elite` an alias; the elite plate) plus mods' `tiers` (`rank`,
  default above the highest; `color`, `reward`, `plate`: a game plate or a PNG, default the silver plate tinted). A medal:
  `counter` (`GameHooks.Number` = `EventRunner.Number`, the conditions' language as a value) against numbers per tier, or
  conditions per tier; the best met counts and is kept (`Session.ModMedals` key -> tier id, saved `modMedals`, kept for a
  mod that is off, New Game+ `Carry`). Numbered after the 45 (`Achievements.Count + k`): `Achievements.Check` appends
  `ModMedals.Check`, `Achievements.Name`; the Status window's grid (a hidden / unavailable one keeps its number with a
  null button), `ModMedalPlate`, `MedalColor`; the toast pays `Reward` (none on Extreme), shows the tier and
  `TakeNotes` (the unlocks). `unlocks` from a tier on: `blueprint` (learnt; also re-learnt on every check for an earned
  medal), `item` (into the hold once at the improvement, the rest paid at its average price), `ship` (`AddShips`, first
  in `Shop.GenerateShips` before the `available` / campaign filters, and into this visit's stock in
  `StationMenu.CheckMedals`). Conditions: `medal(key | 0-44[, tier])` (`Reached`), `medals(tier | supernova | off)`,
  gold / silver / bronze / any counting the mods' too, `killswith(item)` / `killed(ship)` (`Session.KillTally`
  "with:<ItemRef>" / "ship:<ShipRef>", counted in `TrafficToll.CountKill`, saved `killTally`), `stat(name)`. The game's
  own gates (Champion, all gold, all Supernova) stay the 45's; none in multiplayer / without medals. No Mod Builder kind
  yet. Tests `ModMedalsTests`.
- **Crates** (remake, 2026-11-02, the user's request for GoF3's loot containers; `ModCrates`, test `ModCratesTests`): ships.json
  `crate` (a glTF file) / `crateSize` (game units) on `CustomShipData`. Each file loads once at mod load (`ModLoading`,
  hidden DontDestroyOnLoad templates); `Crate.Model` draws a container (look 0) with it when it is loaded, fitted to the
  race container's largest mesh extent (the game's ~393 units, bsphere 341) unless the key has a size, else the race's
  container. `NpcShipDamage` (death and steal crates) passes `ModCrates.KeyOf(Spec.ship)`; `Crate.model` keeps the key
  ("mod id|path"), which `NetCrate` sends as its data's sixth field so the other players draw the same model (an old
  client reads five fields: the race's). Not mod-specific: rocks, junk and mission containers keep the game's.
- **Jump drives** (`ModJumpFx` (Game), `World.ModJumpEffect`, `SystemJump`; items.json `"jumpFx"`, Modding/README.md
  "Jump drives"; KiritoJPK's Hyper Drive mod): an item based on the Khador Drive (85) without `cruiseSpeed` is a jump drive
  (`GalaxyMap.IsKhadorDrive`, the quick menu entry under its own name); the Khador Drive itself (or a built-in one) aboard
  jumps instead (`ModJumpFx.ActiveDrive`). Its `jumpFx`: a 3D effect from keyframed mesh data (Blender frame, game units;
  the ship flies into it and vanishes at its meeting point at `meetMs`, the camera drifting on for `endHoldMs`), its
  sound, a start delay, a charge voice, `cellsFactor` / `freeJumps` (`GalaxyMap.EnergyCells` / `FreeJumps`), `noVoid`;
  `arrivalFx`: the prologue's 2D hyper_drive fx brings the ship into the next orbit in the drive's texture
  (`SpaceLevel.BeginDriveArrival`: hidden and held 2.5 s, the arrival camera's clock waits for the fx). Failures
  (`failChance` per gate jump of the route, x2 Extreme, at most `failMax`; `failNoRoute`): the prologue's hyperdrive
  failure (sounds 157 / 158 / 161, a growing camera rumble, the ship at `failHandling`, `ShipController.impairment`) for
  `failMs` (`failVoice` at `failVoiceChance`, `failVoiceMs` in: the Hyper Drive mod's RADIO_0_15, 10 %; `failLine` /
  `failSpeaker`: in the radio box, `Traffic.Say`, queued 2 s early as the box shows 2 s after), then the jump
  with `failTexture` to a random visible station, out anywhere within `failRadiusKm` of it clear of
  the obstacles and asteroids (`SpaceLevel.DriveFailPoint`). While the effect hides the ship it is phased and untargetable
  (`SpaceLevel.SetSceneHidden`; the gate's and the Khador Drive's scenes unchanged). One jump drive aboard: category 18 is
  one per ship (a Khador Drive and a mod one swap), and a mod one doesn't go on a ship with the drive built in
  (`Hangar.CanMount`, "driveBuiltIn"; `FitToSlots` moves one there to the hold). The star map's drive-or-gates question
  names the mod drive, and so does the volatile goods refusal (612 names the Khador Drive: `ModJumpFx.VolatileRefusal`,
  "driveVolatile"). Not tested in multiplayer.
- **Mod blueprints** (`ModBlueprints`, a mod's `blueprints.json`, parsed with the rest in `ModContent.Parse`): a "ship" or
  "item" product, ingredients, requiresShip (a skin: built only while flying that ship, which it rebuilds, the Kaamo upgrades
  kept), autocomplete (true / false / a price: `Blueprints.AutoCompletePrice` / `CanAutocomplete`, the hangar hides the row),
  available, unlocked (known once available, `UnlockAvailable` at `Shop.EnterStation`), and three sources while available and
  not known (`Offerable`): "lounge" (`AgentGenerator.AddModBlueprintSellers`, a local visitor with offer SellBlueprint, the
  openers 874 / 875 in `LoungeChat.StoryLine`; "stations" pins it to those bars like the game's own sellers, chance 100,
  `LoungeAllowedAt`; "seller" there puts a named character in instead of a local visitor: a story speaker's face, race and
  own lines for the offer, the sale and after it, `ModBlueprints.Seller`, `AgentGenerator.PlaceModSeller`, `LoungeChat.SellerOf`;
  `AddNamedSellers` adds them to a bar whose visitors were kept, a station among the last 3), "derelict" (`TrafficPlan.Build`: one hackable freighter wreck per visit at
  most, `TrafficPlan.HackableWreck` + `SpawnSpec.modBlueprint`; `Traffic.OnHackWon` teaches it at once (a data crate until 2026-11-13, supernova.md "Derelict freighters"); "stations" limits it
  to those orbits, `RollDerelict(station)` / `DerelictAllowedAt`, the chance then defaulting to 100, a list of unknown ones =
  nowhere; "position" [x, y, z] game units in the orbit, else out in front) and "drops" per race or per ship type (`{
  "ship", "chance" }`, `Def.shipDrops`, rolled first: a boss hull's own blueprint) (`NpcShip.OnDied`, a kill by the
  player: `RollDrop`, a data crate). A blueprint is obtained once (2026-10-24, the user's rule): a seller standing in a
  bar since before it was learnt has 858 (`LoungeChat.Start`), a derelict hacked after says "Blueprint already known" and no data crate
  is made while one with it floats (`Crate.HoldsAny`, `NpcShip.OnDied`); production stays
  repeatable. A data crate is a `Crate` (look 3, the junk container) holding the product item;
  `CombatRadar.Capture` learns a mod blueprint's product instead of loading it ("Blueprint found: X"). An item product gets the
  recipe on its `ItemData.blueprint`; a ship product is a hidden "blueprint item" ("<mod>:blueprint:<id>", numbered like a mod
  item in `ModContent.EnsureMapping`, made in `Apply` (`Deed`), its price the ship's after `ApplyShips`; `ModContent.ItemText`
  / `ItemInfo.ItemIcon` / `ItemInfo.Category` show it as the ship, "Ship blueprint"), so the Blueprints tab, the saves and the
  crates need nothing new. A finished ship never enters the hold: `Blueprints.Produce` leaves it pending at the production
  station, `Hangar.DeliverBuiltShips` (the hangar's Finish there, `StationMenu.CheckPendingProducts` on docking) swaps it in
  like a purchase: the old hull traded in at its price into the dealer list, or parked in the Kaamo Club when owned and free of
  that type; `level.ReplacePlayerShip`. The details show the ship's stats (`HangarWindow.ShowBlueprintDetails`), "Let me see
  it" the ship (`LoungePanel.ShowGoods`). Verified in Play mode with a test mod: the tab and details, autocomplete and the
  delivery (trade-in credited, gear moved), the skin's refusal and rebuild, the lounge seller's offer, a derelict hacked into a
  data crate, a pirate kill's drop, the capture unlocking it.
- **Dependencies** (`ModManifest.dependencies`, "id" or "id>=version" → `dependencyVersions`, `VersionAtLeast`): `Active`
  drops a mod whose dependency is missing, broken, off or too old (`InactiveReason` says which); `SetEnabled` on turns the
  dependencies on (recursively), off turns the mods that need it off (`NeededBy`); the browser lists each dependency's state
  and "Needed by". Another mod's content by key "mod:id": items.json / ships.json `base` / `override`, systems / stations
  refs, and the event graphs' names (`NetAdmin.FindShip` / `FindItem` / `FindHull`, `NetTeleport.ParseStation`).
- **Quests and bar missions** (event graphs in a mod's `events/*.gof2event`, found by `EventRunner.Load` / `List` after the
  Events folders, the later mod in the load order winning; then the built-ins): see "Event graph quests" in Multiplayer.
- **Mod scripts** (remake, 2026-11-14, the user's request: "scripting ... so people don't have to use the script graph, but
  can also edit anything of the game"; `ModScripts` + `ModScriptsApi` + `ModScriptsSandbox` (`ScriptAccess`) +
  `ModScriptDriver`, GoF2.Game): a mod's Lua files in `scripts/` (`*.lua`), run by **MoonSharp** 3.0.0-beta.1
  (`Assets/Plugins/MoonSharp`, the NuGet package's netstandard2.0 DLL, the user's pick over 2.0.0; Lua 5.2 in C#: IL2CPP
  can't load C# compiled at runtime, an interpreter runs on every platform; `UserData.DefaultAccessMode` Reflection, no
  generated code). The user's choices: Lua, "game only" access, scripts run in every player's game in multiplayer.
  **Files**: every `.lua` directly in `scripts/` runs when the mod starts (`main.lua` first, the rest by name, each
  through `require` so one a script required earlier isn't run twice); subfolders are modules (`require("lib.util")`,
  `"othermod:lib.util"` an active, allowed dependency's; the script loader `Vm` reads the mod's `ModSource` only).
  **States**: one Lua state per mod (`Vm`), following `ModManager.Active` (`Sync`, on a `Revision` change: from
  `ModScriptDriver.Update` and before every `Raise`): the same script files (id # `ScriptHash` @ location) go on and are
  rebound to the rescan's new `ModInfo` (its "Script: ..." warnings carried over), anything else stops all states
  (`stop` raised, `game.saved` captured, hooks undone last first) and starts them afresh. They run from the main menu on.
  **Approval**: scripts reach every game class, so they run only once the player said yes to those files: PlayerPrefs
  `mods_scripts_ok` = "id#scripthash;..." (`IsApproved` / `SetApproved`; changed script files ask again; the mod's other
  content loads meanwhile). `ModBrowser.Toggle` asks when turning on a mod with unallowed scripts (its own or a
  dependency's that comes on with it, `TurnsOn`; Extra `modsScriptsAsk`), the row says "Scripts", the details warn
  (`modsScriptsNote`) or say they wait (`modsScriptsBlocked`). No question for the Mod Builder's project, the base content
  and a dedicated server (`AutoApprove`, set by `NetMods.BeginHost`).
  **Sandbox** (`ScriptAccess`, best effort, not a proof): Lua side MoonSharp's soft sandbox + `require` / `load` (no io,
  debug, os but the clock; `LimitedPlatformAccessor`); C# side a registration policy: a type becomes userdata only if it
  is one of the game's runtime assemblies' public types (GoF2.Core / Game / Space / Net / App) or of Unity's scene
  namespaces (`UnityNamespaces`), minus the doors out (`UnityDenied`: Application, PlayerPrefs, GUIUtility, asset
  bundles, WWW, webcam ...; `GameDenied`: GamePaths, FileDialog, ModSource, ModImport, the patcher, UpdateCheck, WebAdmin,
  ModBuilderMcp*, NetProfiles*, ModScripts itself ...; `EveryDeniedGameClassStillExists` keeps the list honest), plus
  lists / dictionaries / sets of those; a game class's public methods with a text parameter named like a path, file,
  folder, url or address are removed from its descriptor (`Trim`, `PathWords`). System.Type never converts, so no
  reflection. ~125 game source files touch files or the network, so a determined script may still find a public method
  that lets a path through: hence the approval and the warning.
  **API** (the global `game`, `ModScriptsApi`; `ModScripts.ApiHelp` is the short reference the builder shows): `on` /
  `off` / `after` / `every` / `emit`, `saved` (a table per mod in the save: `Session.ScriptData`, SaveData `scriptData`,
  JSON through MoonSharp's JsonTableConverter; captured in `SaveGame.Capture`, restored after `Load` / `ApplyProfile`
  (raising `gameLoaded`), emptied by `ResetNewGame`), `log` / `print`, `message` (`GameHooks.Notice`: the flight HUD's
  line, else a station toast; queued and shown from the next frame, retried 3 s, because `station` is raised while the
  station menu is still being built: its toast label was null), `command` (`GameHooks.RunCommand` ->
  `NetCommands.RunOnServer`: single player or the server), `multiplayer()` (`NetSession.Hosting`), `scene()`, `type` /
  `import` (short names when unique, the game's class winning over Unity's), `describe` / `classes` (what a class offers,
  from `ScriptAccess.Describe`), `find` / `findOne` / `component(s)` / `addComponent`, `table` / `get` / `set` (C#
  collections stay userdata; arrays arrive as tables), `hook` (a public delegate field / property replaced by a delegate
  built with an expression tree, the Lua function getting the original first; a failing hook falls back to the
  original; off the main thread the original runs) and `listen` (events, or Delegate.Combine). Globals: Session,
  Database, Settings, Localization, Vector2/3, Quaternion, Color, Mathf, Time, GameObject, Debug, Resources.
  **Events** (`ModScripts.Raise`, a no-op without running states): `update(dt)` and timers (`ModScriptDriver`, game
  time), `scene(name)`, `space(level)` (`SpaceLevel`, after `SpaceHooks.LevelBuilt`), `station(level)`
  (`StationLevelInteriors`), `database(db)` (the end of `Database.Load`'s mod step), `shipDestroyed(ship, byPlayer)`
  (`Traffic.OnShipDied`), `playerDestroyed` (`PlayerHealth.StartDeath`), `gameLoaded`, `saving`, `stop`.
  **Errors**: every call from the game runs as a coroutine with `AutoYieldCounter` = `CallBudget` (10 M instructions):
  one that is force-suspended is dropped ("ran for too long"); an error is the mod's warning ("Script: file:(line,col):
  ..."), a console line (`ModScripts.Lines`) and a LogWarning, never a logged exception; a handler failing 5 times in a
  row is removed. A Lua coroutine a script makes itself has no budget.
  **Cost** (2026-11-28, Discord: a mod's 12 idle `update` handlers gave 33-74 ms stalls): a new MoonSharp coroutine
  allocates two 131072-entry stacks (~2.1 MB, 0.22 ms), so every handler / timer / patch call was GC garbage; `Vm.Call`
  now reuses a finished one (`RecycleCoroutine`, up to 2 kept per state): 0.015 ms and ~840 B a call
  (`HandlersReuseTheirCoroutinesInsteadOfAllocatingNewStacks`). Patches still box their arguments (`ModScriptsPatch`).
  **Multiplayer** (`NetMods`): a session's script mods run in every game. `BeginHost` leaves out the host's mods whose
  scripts the host hasn't allowed; a joining game with a session mod's scripts not allowed is stopped in
  `NetState.OnNetworkSpawn` before `ApplyFromServer` (`ScriptRefusal` -> `NetGame.RefuseJoin` the next frame: the
  reason in the panel's status line); the server browser tags such games "Scripts" and names the mods to allow
  (`ScriptMods` / `UnallowedScripts`, from this game's own copies of the session's mods); the Host card's row reads
  "Mods (N on, with scripts)".
  **Docs**: Modding/README.md "Scripts", SKILL.md "Scripts (Lua)", the generated `scripting.md`
  (`ModdingScriptingReference`: the API, the hook classes with their summaries from the source, the main classes'
  members, every class name), the example `Modding/Examples/pirate_bounty`. `Assets/link.xml` keeps the interpreter and
  the game's assemblies whole should the stripping level be raised.
  Verified: `ModScriptTests` (24: files and order, require, events, timers, the sandbox, an endless loop, failing
  handlers, approval, saved, the database event, hook / listen, collections, emit, the project's files, the example,
  describe, syntax errors, the session rules), and in Play mode in the Editor: the browser's question and the mod
  running after Yes, the builder's Scripts tab (below). Not yet: an IL2CPP build (reflection access and the expression
  trees under AOT), a script mod in a real session, `space` / `shipDestroyed` / `playerDestroyed` in flight.
  The player-facing texts are translated; the builder's Scripts tab is English only (`mbScript*`).
  **Made complete** (the same day, "make the scripting as complete as possible": what the first version couldn't do;
  `ModScriptsMore`, `ModScriptsReflection`, `LuaBehaviour`). *Sequences*: `game.wait(s)` / `game.waitUntil(fn)` are
  callbacks returning a MoonSharp yield request; every call from the game is a coroutine already (the budget), so one
  that ends Suspended is kept as a `Routine` (`Vm.Adopt`) and resumed by `Tick` when its time is up or its condition
  holds; `game.run(fn)` starts one, `game.off` ends it; a hook, a command and a condition are called with `mayWait`
  false (their caller needs the answer now: "game.wait can't be used here"). *Classes as globals*: the globals table has
  an `__index` that looks an unset name up with `ScriptAccess.Find` and keeps it (`Standing.Pirate` without import).
  *Any member*: `game.field` / `setField` / `call` find a member public or not up the class chain (`AnyMember`,
  `Chain`), `game.generic` makes a generic method with named type arguments; the same rules as the bridge (allowed
  classes, `Usable` types, no path-taking method); `game.describe(x, true)` lists the private members. *Delegates*:
  `RegisterDelegateTypes` scans the game's classes once for every delegate type in a field, property or parameter and
  gives MoonSharp a function -> delegate conversion for each (so `GameHooks.Notice = function(text) ... end` and callback
  arguments work); `MakeDelegate` now takes out / ref parameters (the Lua function returns the result, then the out
  values; `CoerceAt`, `Multi` for the passed-through original), so all hook delegates can be hooked. *The mod's files*:
  `game.files` / `readText` / `readJson` / `texture` (`ImageImport.Decode`, cached, destroyed on stop) / `sound`
  (`ModAudio.Load`), through the mod's `ModSource` only. *Keys*: `game.item` / `ship` / `system` / `station`
  (`ModContent.TryResolve*`, a bare id = this mod's). *Components*: `game.behaviour(go, table)` adds a `LuaBehaviour`
  forwarding Unity's messages to the table's functions (removed on stop, or after 5 failures in a row). *Interface*:
  `game.uiEvent(element, "ClickEvent", fn)` = `RegisterCallback<T>` by reflection. *Commands*: `game.addCommand(name,
  fn(args, who))`, run by `NetCommands.TryRun` for an unknown `/name` (this game), by `RunOnServer` for a name that is
  no command of the game's (an event graph's Command node, `game.command`), listed by `/help`. *Messages*:
  `game.send(name, ...)` packs numbers / texts / booleans (one a line, `Pack` / `Unpack`, 900 characters) ->
  `GameHooks.ScriptSend` -> `NetState.ScriptMessageRpc` (the chat's rate limit, lengths checked) ->
  `ScriptMessageEveryoneRpc` -> `ModScripts.Receive` -> the `net:<name>` handlers of `game.onMessage(name, fn(sender,
  ...))`; single player: straight back. *Settings*: `game.config`, JSON in PlayerPrefs `mod_script_config_<id>`,
  written on stop / `game.saveConfig()`. *The scene*: `game.space()` / `station()` / `player()`, `game.myId()`. *More
  events*: `lateUpdate`, `trade` (`Hangar.Shared`), `missionAccepted` / `missionSucceeded` / `missionFailed`
  (`Freelance`), `storyStep` (`Story.Advance`), `chat` (`NetChat.Added`). Still not possible, by nature: defining C# classes, anything before the main
  menu (rewriting a method: Patches, below). Verified: `ModScriptMoreTests` (13; 37 with `ModScriptTests`). Not yet: the message RPCs in a real session,
  `game.sound`, a `LuaBehaviour`'s physics messages, the new game events in play.
  **Patches** (2026-11-20, the user: "so lua can do anything and we don't have to write hooks for anything anymore";
  `Core/PatchRuntime.cs`, `Editor/CodeGen/PatchWeaver.cs`, `Modding/ModScriptsPatch.cs`, the guide's "Patching the game's
  methods"): `game.patch(target, "Method", fn [, "ParamTypes"])` replaces any method of the game's classes. IL2CPP can't
  rewrite a method at run time (Harmony's way), so the build does the preparing: `PatchWeaver` is an ILPostProcessor
  (assembly `Unity.GoF2.Patching.CodeGen`: Unity hands the ILPostProcessing API only to assemblies named
  `Unity.*.CodeGen`; Unity.Pipeline's CodeReload weaver was the model) run on GoF2.Core / Game / Space / Net / App after
  every compile, the Editor's too. Each method gets `[PatchSite(id)]` and a prologue `if (PatchTable.Table != null) { h =
  PatchTable.Table[id]; if (h != null && !PatchRuntime.Skip(h)) return (T)h(this, args) }` (arguments boxed into an
  object[], ref / out values copied back; `PatchTable` is made per assembly: the array, the `Count` and `Skipped`
  constants). **No static constructor** (2026-11-30): `Table` stays null until `PatchRuntime` installs the assembly's
  first patch (`SiteOf` allocates `Count` slots), because a `.cctor` (or any initialiser) made IL2CPP put a class-init
  check, a null check and a bounds-checked load in front of every call of every game method, mods or not; a static
  constructor must never come back (`TheTableNeedsNoClassInit`). 13,573 methods woven on 2026-11-20
  (Core 583, Game 3477, Space 4340, Net 1905, App 3268; the DLLs +15 %), left out: constructors (4160), compiler-made
  code (lambdas, iterator / async state machines, local functions: 8670), auto-property accessors (1429), RPCs (160)
  and Netcode's generated `__` members (its ILPP runs first), struct instance methods (36), generics (26), ref-struct /
  pointer signatures (11), `[AggressiveInlining]` (the way to keep a hot method out), Burst and native callbacks.
  **Its own code**: `Skip` is true once for the handler being passed by (a thread-static), so the runtime calls the
  method again by reflection (`MethodInfo.Invoke`, the inner exception rethrown unwrapped); an overridable method gets a
  private `__patchBase_<Name>` that calls it non-virtually (reflection would run the object's override instead).
  Patches on one method stack, the newest first (`PatchRuntime.Add`, `PatchBody(original, self, args)`; Dispose takes
  one out; `RemoveAll` at SubsystemRegistration). **The Lua side** (`Vm.Patch`): `original` first, `self` for an
  instance method, then the arguments; the result, then the ref / out values (as game.hook); the nearest class up the
  chain declaring the name, a 4th argument of parameter types for overloads; `ScriptAccess.PatchTarget` refuses classes
  scripts can't use and a method that takes or returns a path-like text (`HandlesPath`: it could send the game's files
  elsewhere); a value of a type scripts can't hold is nil in Lua and passes through; off the main thread / stopped /
  game.off: the method as it was; a Lua error: the method's own behaviour without running it twice, 5 in a row take
  the patch out. The classes are named `Patch*` so the sandbox's prefix rule denies them to scripts. Cost with no
  patch at all: a static load and a branch per call (edit-mode suite 94 -> 100 s before that was cut from the array
  element load); once any patch is in, that assembly's methods also load their slot. Tests `ModScriptPatchTests` (17).
  Checked in a Windows IL2CPP development build (2026-11-20; run headless as `-server -allowmods -noprofiles` with
  `$GOF2_DATA` naming a scratch data folder holding the Scavenger example and a self-test script mod, results read
  from the log): static, instance and private methods, out values, two stacked patches, removal, the method's own
  exception going on to its caller, and the example's recipes, shop stock (664 stacks), cargo (167 kinds) and
  autocomplete rule, 16 of 16. Not yet: a frame-time measurement in flight, a patch in a real session, the mode
  played by hand.
  **The example** `Modding/Examples/scavenger` (2026-11-20, the proof that a game mode needs no code of its own in the
  game: AntonTolochko's Scavenger mode of #285 as campaign.json + medals.json + 12 patches, tests
  `ScavengerExampleTests`): `ModCampaigns.Start` (the finished world, `Session.UseCompletedWorld`, set again on
  `gameLoaded`: a save doesn't keep `CompletedWorld`), the `database` event (every recipe but the Chromo Plasma's
  cleared, the Fireworks' 42 rows), `ModBlueprints.AutocompleteOverride` / `Available`, `Shop.GenerateItems` (fresh
  stock only, so sold loot can be bought back), `AgentGenerator.CreateAgent` / `StorySellerAvailable` /
  `AddStoryBlueprintSellers`, `CapitalShips.ResupplyOffers` / `RollLoot`, `NpcTables.RollLoot`, `NpcShip.AddOwnLoot`
  (a fixed crate's items rerolled through the private `loot`), `ModMedals.Available`. **Four small ones** from
  players' requests (2026-11-20, tests `PatchExampleModsTests`, play mode `TurretStatusExampleTests`): `mixed_wings`
  (#307: `TrafficPlan.AddRaiders`, each raider its own `NpcTables.RandomFighter`), `heavy_ammo` (#323: `Shop.CargoLoad`
  + half a ton a mounted round), `khador_interference` (#325: `GalaxyMap.HasJumpDrive` false in the systems of its
  data file), `turret_status` (#314: a Label on `FlightHud.root`, updated by `game.every`). Writing them found three
  gaps in the bridge, closed the same day: MoonSharp refused any class hiding a base member with `new` ("Multiple
  members named experimental": TextElement over VisualElement, so Label, Button and every text control;
  `ScriptAccess.RegisterHidingTypes` describes such classes itself at `Install`, the most derived member winning, on a
  `StandardUserDataDescriptor` made with `HideMembers` so it fills nothing); a Lua function wasn't a `Predicate` /
  `Comparison` / `Action` of a game class (`list:Find(fn)`; `RegisterDelegateTypes` adds the three for every game
  class, not structs: IL2CPP); an element's `style` is Unity's internal `InlineStyleAccess`, which scripts can't hold:
  `game.style(element, table)` (`ScriptAccess.SetStyle`: IStyle's properties by name, numbers / "50%" / keywords /
  colours / enum names / a Texture2D). Also learnt: scripts can't call `Database.Load` (one overload takes a path, so
  the name is trimmed: `Database.Shared`), and a short class name Unity uses twice (`Button`, `Target`) needs its
  full name. **The examples** (2026-11-21, the user: "make sure the example mods show most of the capabilities of the
  modding system, each mod focuses on a different part"): 21 in `Modding/Examples`, the guide's "Examples" table maps
  each to its chapter. New that day: courier_ships, warlord_fleet, hired_guns, tinkerers_bench, kepler_guild,
  heavy_flight (written by subagents from the loaders' field lists, then checked), lost_shipment (with the event graphs'
  new Lua step), epilogue, sound_pack (its WAVs generated: a lock chime, a 16 s pad that loops); frontier_systems and
  plasma_arsenal got a comment on every field. `ExampleModsTests` loads each with its dependencies and fails on any
  warning or script error and on an example no test names; `ContentExampleModsTests` checks what each JSON example
  says it shows. Found on the way (not changed): a wanted.json `ship` takes no name (only a number or `mod:id`), a
  `route` of `[1, 1]` never activates (the second station is always in another system), a race's `description` is
  read but shown nowhere, the star map's system panel shows no emblem for a mod race without `icon`, ships.json's
  `skinned` / `overcharge` are documented but warned as unknown, the guide's two `mounts` rows disagree on x. Left out
  against the prototype:
  its own save slots and menu tab (campaigns share the slots, #313's answer), localized texts.
- **Mod browser** (`ModBrowser`, the main menu's Extras > Mods and `modsPanel`; styles `.mods-*` in MainMenu.uss; its Online
  tab: "Mod catalog" below): the Installed tab's list in
  load order (thumbnail, name, version · author, On / Off / Error / Can't load), a click or keyboard / controller focus
  selecting a row (the mouse's hover focus doesn't: passing over the rows on the way to Turn on changed the mod it acted
  on), the selected mod's preview, name, meta,
  description and credits (mod.json `credits`), where it is installed, errors and warnings, Turn on / off (also the
  controller's X from anywhere in the panel, `ToggleSelected`, its glyph on the button with a controller,
  `.mods-pad-x`), Earlier / Later, Open mods folder (the selected
  mod's folder, else `ModManager.MainFolder`: the user folder, the project's Mods in the Editor; desktop only, phones show
  the path), Refresh, Rebuild cache (`MainMenu.RebuildModCache`: `ModTextureCache.ClearAll` deletes `ModCache` (textures,
  hangar shadows) and the zip mods' unpacked files, then a rescan loads every mod again behind the fade with the loading screen).
  Mods change only in the menu: the tables are rebuilt when a game starts or loads. **Import mod** / **Delete** (`ModImport`;
  players couldn't reach the Android Mods folder): the system's file picker copies the picked file into
  temporaryCachePath/ModImport (Android: `ModImportActivity`, `Assets/Plugins/Android/ModImportActivity.java`, a see-through
  activity around ACTION_OPEN_DOCUMENT that copies on a worker thread and is polled through its static fields, registered
  in the unityLibrary manifest by the Editor's `AndroidModImportActivity`; Windows: `FileDialog.Open(title, filter, exts)`;
  Linux: zenity, else kdialog, on a worker thread; macOS: AppKit's NSOpenPanel, modal like Windows (`FileDialog.Mac`,
  objc_msgSend; osascript's choose file on a worker thread lost the pick: the Mod Builder's .glb picked, then nothing,
  2026-11-02); UWP: `FileOpenPicker` on the UI thread;
  the Editor: its open panel; iOS: the document picker, `Plugins/iOS/FileImportPicker.mm`, which moves the system's
  "asCopy" copy out of tmp/<bundle id>-Inbox (copied, it stayed there as a second copy); `ModImport.Available`),
  `Inspect` reads it as a zip mod (mod.json, a valid id),
  `Install` moves it into `ModManager.MainFolder` as `<id>.zip` (a mod with that id: replaced in its own folder
  after the menu's Yes / No, keeping on / off and its load order); Delete asks (naming the mods that need it), turns it off,
  releases its zip and deletes the file or folder. The browser takes the menu's `ShowDialog` / `ShowNotice`. Verified in the
  Editor (a non-zip refused, a zip with a top folder installed, replaced by a newer zip and kept on, deleted through the
  dialog) and compiled for Android / Windows / Linux / UWP; on iOS (the iPhone 18 Pro simulator, 2026-10-17) the private
  es2_ships zip (120 MB, 60 .ogg sounds) picked from On My iPhone, installed, turned on and loaded (the sounds without a
  warning: runtime Ogg Vorbis works on iOS; the textures cached as ETC2, the simulator offers no DXT) and its Sentinel
  flown; the browser names the folder as the Files app shows it on iOS (`ModBrowser.Shown`: "Files › On My iPhone › GoF2
  Remake › Mods", not the sandbox path); not yet run on an Android phone, Linux, macOS or UWP.
- **Mod browser layout** (2026-11-19, a player's screenshot: the description got two lines): the detail's picture sits
  beside the name and meta lines (`.mods-detail-head`, 320x180 at most half the width, never shrunk: the info wraps;
  TV and handheld (a 1280x720 window too) 256x144, phone 160x90), so the description takes the rest of the column; the note sits under the list
  and Back shares the footer row with the buttons (`.mods-back`); the panel 88% high with 28 / 36 px padding. The tabs
  read Installed / Explore Mods (`modsOnlineTab`; "Online" said where, not what).
- **Mod catalog** (2026-11-19, Discord "Mod browser browsing": players wanted to browse and download mods in the game with
  pictures and descriptions; ModDB has no API, MediaFire and free Nexus accounts give no direct links, so the catalog is
  our own on GitHub): the repository **github.com/JoppieToppie/gof2r-mods** (local clone `D:\Projects\gof2r-mods`, its
  README the authors' guide). A mod is one file, `submissions/<id>.json`: `owner` (GitHub login) and either `download`
  (a direct https link to the zip; an update is a pull request changing it) or `github` ("user/repo", optional `asset`:
  the newest release's `<id>.zip` / only .zip, polled hourly, so an author's new release is an update with no pull
  request). Workflows (`tools/catalog.py`, its tests `tools/test_catalog.py`): **Check submission** (pull requests: only
  `submissions/*.json` unless a maintainer, `CATALOG_MAINTAINERS`; a submission changed only by its owner; a followed repo
  must be the owner's; the zip downloaded and checked as `ZipSource` reads it: mod.json at the root or in one top folder,
  a valid id = the file name, no `..` / absolute paths, no executables (.exe .dll .sh .js .py ...), at most 1 GB / 4 GB
  unpacked / 20000 files; the same version with other files or a lower version refused), **Publish** (merge, hourly,
  manual with "force": the zip released here as tag `<id>-v<version>` with `<id>.zip`, `<id>-preview.jpg` 1280x720 and
  `<id>-thumb.jpg` 320x180 cropped 16:9 like the browser, a card with the name when there's no preview; `catalog.json`
  written; a followed repo's refused release kept under `rejected` so the hourly run doesn't fail on it again), **Stats**
  (every 3 h: per mod the summed download counts of its release assets, `<id>.zip` = downloads, `<id>-preview.jpg` =
  views). The four example mods were published from the `sources` pre-release. The game (`ModCatalog`, GoF2.Game):
  catalog.json from raw.githubusercontent.com (once per run, the Mods panel's Open; Refresh adds a `?t=` past its 5-minute
  cache), no GitHub API (no rate limit); entries without a valid id / version / SHA-256 / size or with a download outside
  `ReleasePrefix` (this repo's releases) dropped, images from elsewhere too; `format` above 1 refused ("update the game").
  Images: at most 4 at once, kept for the run (a preview fetched once per run and mod = one view). Downloads: one at a
  time into temporaryCachePath/ModDownload (`DownloadHandlerFile`, no timeout, Cancel aborts), then size + SHA-256 on a
  worker thread, then the browser's `ModImport.Inspect` (id must be the catalog's) and `Install` (new = off; an update
  keeps on / off and the load order). The browser (`ModBrowserOnline`, the panel's Installed / Explore Mods tabs beside the
  title, `.mods-tabs`): search (name, author, id, description), sort (most downloaded, newest, most viewed, name), rows
  with thumbnail, name, version · author, views · downloads (`.mods-row-stats`), a badge (Installed / On / Update in
  amber `.mods-badge--update` / the download's %); the details: preview, version · by author · id · website, views · downloads · size ·
  updated, installed state, needs (installed / installed with it / not installed), the script warning; Install /
  Update to vX (missing dependencies the catalog has: asked, then installed first, `ModCatalog.Needed`), Turn on / off,
  Cancel; the progress line `.mods-progress`; the controller's X installs. The Installed tab: "Update: vX" in the row and
  an Update to vX button (`ModCatalog.UpdateFor`). Verified in Play mode (2026-11-19): the catalog's four mods listed with
  thumbnails and previews, Pirate Bounty installed from it (Mods/pirate_bounty.zip, off, the row "Installed" and Turn on);
  `ModCatalogTests` (7); the Stats run counted those views and the download (GitHub's counts lag a few minutes, and
  each new asset started at 1 before anyone fetched it). Not yet: an update of a real newer version, Cancel, the
  dependency question, a followed repository's release, a phone.
- **Mods folder (Android)** (2026-11-12, a player's request: Android/data is out of the file managers' reach): the browser's
  footer "Mods folder" picks a folder through `SaveFolderPicker` (the SAF tree picker, a persistable grant; one in use asks
  to stop using it instead), kept as `ModManager.PickedFolder` (PlayerPrefs `mods_folder`). Mods can't load from a tree
  (no plain paths), so its `Mods/` subfolder (made when missing) is copied one way into `persistentDataPath/ModsFolderCopy`
  on every `Scan` (`SaveFolderActivity.mirror`: only files whose size / time changed, what the folder lost deleted), one
  of `ModManager.Folders`; those mods' Delete is off (they'd come back) and their place shows as `<folder>/<file>`. Its
  `ModProjects/` is synced both ways with the Mod Builder's projects (`SyncPickedProjects`, `SaveFolderActivity.sync`,
  on the project list's Open and Close): against the last sync's size / time per file (`mod_projects_sync.tsv`, for that
  tree only), changed on one side = copied, both or no past = the newer wins (the loser overwritten), gone on one side and
  unchanged on the other = deleted there. Completed transfers are recorded before empty folders are removed.
  A failure appears in the notes and may leave earlier transfers in place. If an interrupted upload cannot be
  identified or its source is missing, sync skips that file and continues with the others. Check the named file
  and move any incomplete copy out of the picked folder before retrying. Copies run on the main thread (the first copy of a big mod stalls the menu). The grant is let go on
  "stop" unless it is the save folder's tree too (the save folder's own "This device only" lets a shared grant go).
  Compiled for Android (javac against android.jar, the player scripts); not yet run on a phone.
- **Multiplayer** (`NetMods`): the Host card's "Mods (N on)" Off / Allowed (`mp_allow_mods`, off by default; a dedicated
  server's `-allowmods` / `ALLOWMODS=1` = every usable mod in its Mods folders). Every session starts without mods
  (`PrepareSession` → `BeginClient`); the host's `BeginHost` sets `ModManager.BeginSession` and `NetMods.SessionList`
  ("id@version#hash;..."), NetState carries it (`sessionMods`, FixedString4096) and a joining game turns exactly those on
  (`ApplyFromServer`) before `EnterWorld`. The connection data's 4th line lists the joiner's installed mods ("id#hash;...");
  `NetMods.Refusal` turns away a game lacking one (same files, on or off doesn't matter) with their names. "Same files" is
  `ModInfo.NetHash` (`NetSignature` in the session list): every file but those mod.json's `multiplayerIgnore` lists
  (`ModManifest.MultiplayerIgnores`: "folder/" or `*` patterns; never root `.json` files or `events/`), and mod.json only as its
  id / version / dependencies / that list, so a phone build with decimated models and halved textures plays with the PC build
  (the es2_ships importer writes `parts/`, `maps/`, `icons/`, `preview.png`); `ModInfo.Hash` (every file) stays the saves' signature. Lobby keys `mods` /
  `modnames`: the browser tags such games "Modded", shows the mods and "needs mods: ..." when this game lacks some (not
  joinable). `NetGame.OnMainMenu` → `NetMods.End` (single player's mods back); `NetGame.ResetDb` on every change.
- Verified in Play mode (ships): the three PR mods load without warnings; every ship on the turntable and the Falcon in flight
  (engine band, two turrets with the auto one under the hull, the turret crosshair); four lounge sellers at Var Hastra, the
  Falcon bought ("Okay.", trade-in); a Windows development build joining an Editor host with mods allowed: the session's
  four mods turned on, the five models built in the IL2CPP build, the host's Falcon parked in the client's hangar and seen in
  flight; the item window's 3D view. Not yet: a client refused for missing mods in a build (the check itself is verified).
- Verified in Play mode: the browser (folder, zip, broken mod with its line, toggling), the example's items in Var Hastra's shop
  with their texts / stats / icon, bought, mounted and fired with the N'saan's fx, a save with the mod turned off (the warning,
  removal, refund, placeholder), hosting with mods allowed (the session list, NetState, the join check both ways) and off (the
  original tables), the Host card row. Not yet: the server browser's Modded tag against a real listed game, a client build.


## Curated mod packs

The community catalog can publish an optional `packs` array alongside the existing `mods` array in format 1. Explore Mods has Mods and Mod Packs views. A pack carries its author, description, supported game versions, ordered member list, load-order guidance, and evidence from testing the full configuration. Each member opens its normal mod detail page.

Install Pack summarizes missing mods and updates before confirmation. It uses the existing verified download and mod installer, resolves dependencies first, and skips members that are current or newer. Game and member version bounds are checked before installation. Successful members remain installed if another member fails. Independent remaining members can finish, and a retry plans only the work still missing. A failed dependency prevents its dependents from installing. Individual enable choices and existing load order are retained. Newly installed members follow the normal disabled-by-default and script-permission flow.

Authors submit `packs/<id>.json` to the companion catalog repository. The owner must also own every published member mod. The catalog checker validates ownership, references, version ranges, unique membership, and the required rationale and test evidence. Maintainers review mechanics, balance, progression, override conflicts, and narrative continuity before merging. Material membership and compatibility changes require renewed review. Older game clients continue to read the individual mods catalog.
