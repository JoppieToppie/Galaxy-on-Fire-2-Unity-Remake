# Shop

Notes moved from `CLAUDE.md` (its index lists every notes file). Code comments citing `CLAUDE.md "<section>"` mean the section or bullet of that name here.

## Shop

Research: `Reference/research/shop.md` (+ `item_icons.json`, reference price code `Reference/tools/shop/prices.py`).
Rules are plain C# in `Shop` (prices, stock, dealer ships) and `Hangar` (one opening of the window: trading, mounting,
ship trade); the UI is `HangarWindow` (tabs Ship / Shop in `UI/Station`, styles `HangarWindow.uss`) driven by
`StationMenu`. Player state is in `Session` (credits, `Equipment` = mounted stacks with secondary ammo as the amount,
`Cargo`, the last 3 stations' stock).

- **Economy** (`Session.Economy`, the new game's second step after the difficulty, saved from v10; older saves = Android):
  **Android** = the remake's data files (the Android OBB's items.bin / ships.bin) or **Default** = the macOS / Windows /
  iPhone tables (KiritoJPK's `GOF2_2.0.16_Default_Economy.apk` differs from the Android one only by
  `assets/data/bin/items.bin` / `ships.bin`, kept in `Reference/binaries/default_economy/`;
  `Reference/tools/shop/build_default_economy.py` writes `Resources/GoF2Data/economy_default.json`: the complete values of
  the 188 items and 55 ships that differ). `Database.Load` applies the overlay when the session's economy is Default
  (`Database.Economy` says which): item prices, tech levels, occurrences, every attribute (and the stats), blueprint recipes;
  ship prices, stats and slots. Android vs Default: commodities ×2-25 (Energy Cells 1400-1540 / 560-700), tractor beams ~×18,
  signatures 500 000 / 7500 (Android: only at 107, attr 61), shields / armor / repair bots ~×2.5, blueprint recipes several
  times the ingredients (Khador Drive 200 / 10 Pyresium), starter weapons / scanner / drill cheaper, ships ×0.5-0.8; a few
  stats (mining lasers' attrs 32 / 33, PE Proton 17 / 49-51), tech levels and Night Owl's 3 / 2 secondary slots.
  Multiplayer sessions use Android by default (the shared stock), but a co-op campaign plays the host's economy (2026-11-05, a
  Discord player's question: `NetSession.Economy`, the hosted save's or the new game's pick; NetState's spawn data
  carries it to every guest before its tables load, see docs/notes/multiplayer-coop.md "Economy"). Free roam, persistent
  worlds and dedicated servers default to Android because their balance (the Betty + 10 000 start, `Database.CronusSessionPrice`,
  faction VAT and tolls, rewards) is tuned on the Android prices and a persistent world's profiles all grew under them;
  remake (2026-12-01, players' request): the server setting `economy` (`-economy default`, `/set economy`, the host's
  Session settings window; `NetGame.FreeRoamEconomy`, read at hosting, `StartHost` reloads the tables) picks Default
  for free roam; a co-op campaign keeps its save's. The save slots show difficulty and economy.
- **Prices** are deterministic per station: min + distance factor * (max - min) +- 2 %. The original draws the +- 2 %
  from `java.util.Random(station)` reseeded per list (cargo, mounted, stock), so an item's price depended on its list
  place and a unit bought from the stock could sell for more from the hold (a multiplayer report: Garuda at Thynome
  bought 724, sold 746, repeatedly); remake, in a multiplayer session only: `java.util.Random(station * 10007 + item)`
  per item (`Shop.PriceList`, `NetSession.Active`); single player keeps the original's, verified identical to
  `prices.py` (its docking's prices pinned, `Hangar.PinPrices`). Selling pays the buying price (a faction member at its
  own station sells at the 10 % cut too, `Hangar.Sell`); anything sold joins the station's stock. Loma (system 25)
  always charges the maximum in the Android 2.0.16 build; the iOS 1.1.19 build charges `(int)(maxPrice x 1.05)`
  (`Status::calcCargoPrices`, the Android disassembly has no multiply), which the remake applies with the Default
  economy (`Session.Economy`), the Android economy keeping the maximum. Remake: an item's price is fixed for the docking (`Hangar.PinPrices`, cleared by
  `Hangar.NewDocking` in `StationLevel`): an item's price depends on its place in the lists, so a trade moving it
  between the stock and the hold could shift it by up to ±2 %, and in multiplayer, where the window is priced again
  after every trade, buying and selling at once made money with every click.
- **Stock** (`Generator::getItemBuyList`) and **dealer ships** (`getShipBuyList`) are rolled with `UnityEngine.Random`
  when the station isn't among the last 3 (`Status::departStation`: arriving in its orbit, `Shop.ArriveInOrbit` from
  `SpaceLevel`, or docking; a revisit doesn't reorder the stack; the remake pushed only on docking until 2026-10-16, so
  Katashán's empty dealer, `getShipBuyList`'s 1 in 6, stayed until 3 other dockings; not in multiplayer sessions;
  the iOS 1.1.19 build rolls 2..5 ships, never none, and rolls a duplicate again: the Default economy does the same, as
  it takes that build's stock factor (step + 10) / 45, its 40 % AB-1 Retractor in every shop during steps 17..24 and its
  exhaust anchors for the VoidX / H'Soc / Specter / Scimitar, `weapons_hd_default.json` over `weapons_hd.json` in
  `Database.ApplyDefaultEconomy`, built by `Reference/tools/shop/build_default_mounts.py` from the IPA's `weapons_hd.bin`);
  re-docking after > 30 s nibbles 0-2 units off each row.
- **Cargo:** every unit is 1 t, mounted items weigh nothing; buying never checks space, launching is refused while overloaded.
- **Unknown item numbers** (a Windows crash report, 2026-10-12: `ItemInfo.Category` on a null item from `HangarWindow.AddRow`
  after every trade; where the number came from is not known yet): `Shop.AddToCargo` refuses an item `Database.Shared` lacks
  (a warning with the caller's stack), `Hangar.ShopItems` leaves one already in the hold or stock out of the list (a warning
  once per number), `ItemInfo.Category(null)` is "", and `SaveGame.Load` drops such items from the save (after
  `ModSaves.Fix`, `DropUnknownItems`: hold, equipment, shop memory and its bar offers, the Kaamo Club, the parked ship,
  blueprints, the production queue; a warning each). A second report (Android, 2026-10-10) had it at docking.
- **Blueprint states** (`Blueprints.Fit`, from `State` and the readers): the per-ingredient list is made as long as the
  product's current recipe; one saved under another recipe (Default economy, a mod, an empty one for a then-unknown
  product) was shorter and the Blueprints tab read past its end (an Android crash report, 2026-10-11).
- **Cloud Diagnostics**: `Bootstrap.Init` switches exception capture off in the Editor
  (`CrashReportHandler.enableCaptureExceptions`): contributors' clones reported their Editors' errors.
- **ScrollTo** from a scheduled callback checks `contentContainer.Contains` first (`CheatsCatalog`'s icon grid,
  `HangarWindow.ScrollToSelected`): the list can be rebuilt before it runs, and ScrollView.ScrollTo throws then.
- **Sell all / Buy all by holding the arrow** (remake, players' suggestion; Store all / Take all in the Kaamo Club's
  storage; `HeldTrade`, `HangarWindow.TradeAll`): a held ‹ SELL / BUY › (pointer, A / D, the arrows, the D-pad) trades
  unit by unit, faster and faster (an ease-in, t^2, never slower than one per 120 ms after 200 ms; the original's repeat
  was 200 ms, then 30 ms, 5 units after 4 s), the whole stack counted at the press gone after two seconds: what the hold
  has of it, or the station's stock up to the available cargo space. If the hold is already full at the press,
  BUY counts the whole stock (see Sell all cargo). With "Mounted ammunition reserves cargo space" enabled,
  a full hold blocks even the first purchase, so holding BUY for two seconds buys nothing.
  Purchases still stop when credits run out (no "not enough credits"
  after some units); from the second unit (a click, one unit, shows none) a bar fills the arrow with the share of that
  stack traded (`.trade-arrow-fill`; not the time held: a small stack or one the hold's room cuts short is done sooner);
  every unit plays the buy / sell button sound (0x65 / 0x64; the original's held repeats were silent,
  `HangarWindow::update`, only a tap sounded, `OnTouchEnd`), its pitch rising from 1 to at most 1.5 as the stack goes,
  on voices of its own (`HeldTrade.Tick`, at most one per 30 ms). Until 2026-10-21 these were separate Sell all / Buy
  all buttons under the arrows (Shift + left / right, LT / RT, held a second); the user asked for one button (the
  buttons were squashed: a Button with child elements stops measuring its own text). In a session the whole hold,
  singles and all, is one stock message sent on release (`Hangar.BeginBatch` from the press, `EndBatch` in
  `ReleaseArrow`; the user's request: not one per unit; `NetState.StockItemRpc` takes up to 10 000 units, grants what
  the host's row has and refuses the rest in one `ItemRefusedRpc` with the count, the faction tax on the granted units).
  The carrier shop's BUY the same (its Buy all button and Shift + right / X went).
- **List after a trade** (remake, `HangarWindow.Rebuild`; after a mount, demount or swap too, #45: they reset the
  selection to the top): the same row stays selected; when it is gone (missiles of a mounted
  type bought out: they go onto the mounted stack, not the hold) the row that took its place (or the one before it at the
  end, `NearestSelectable`), so the list keeps its place; it used to jump back to the top.
- **Lists wrap round** (remake, players' request; `HangarWindow.MoveSelection`, `CarrierShopWindow.Move`): up on the
  first row selects the last and down on the last the first (every tab, the blueprint ingredients, the carrier's shop),
  scrolled to it, so the commodities are one press up from the shop's top; only a fresh press wraps, a held key's repeat
  stops at the end. The mouse wheel / touch scrolling don't wrap; the station's focus-navigated lists (lounge visitors,
  Missions, save slots) don't either.
- **Sell all cargo** (remake, players' request, the "Sell All" thread 2026-10-22: a big hold of many goods took a held
  arrow per stack; 2026-11-29): under a commodity's shop row SELL ALL CARGO (STORE ALL CARGO at the owned club), G, LT
  (`HangarWindow.SellAllCargo`, `Hangar.SellAllCommodities`): every commodity in the hold at once, one shared-stock
  message per item; Energy Cells and the story's unsaleable goods stay. Not a rule: the original sold the same, a unit
  at a time. The held BUY on a full hold goes through the whole stock (the original's overfilling at a station; before,
  it stopped at the hold's room and every further unit took a click). Tests `HangarTradeTests`.
- **Typed amount** (remake, players' request 2026-10-13, "a slider for buying / selling"): a click on the trade box's
  hold amount types the tonnes to have (`HookAmountEntry`, a TextField with the phone keyboard; the game's keys rest
  while it has the focus, `NetChat.SetTyping`); Enter trades up or down to it in one batch (`TradeTo`), Esc or leaving
  the field cancels. Mouse / touch only: the controller has the held arrows.
- **Typed amount on a controller** (2026-11-29): the right stick press on a shop row (where it doesn't open the Kaamo
  search) opens `PadKeyboard` on the hidden amount field; Done trades to it (`PadAmountEntry`).
- **Last seen for sale** (remake, players' request 2026-10-19; ships too since 2026-11-29: "ship:" + `ShipRef`,
  `Session.ShipSeenAt`, the dealer's list; the user: only stations visited): each docking's shop
  records its stock items' station (`Hangar.RecordStockSeen`, `Session.StockSeen` by `ItemRef`, saved as `stockSeen`;
  not the Kaamo storage, not a station outside `VisitedStations`: a lounge trade's or the debug shops'); an item's
  details name it when this shop has none (Extra `itemLastSeen`). Items only, not the ship dealers.
- **Mounting:** first free slot of the item's type; on docking the equipment is fitted to the ship's slots (remake,
  `Hangar.FitToSlots`, from `StationLevel`: a mod lowering a ship's slots or a debug hull swap could leave more mounted
  than it has; the rest goes to the hold in slot order like a bought ship's, story items keep their place); secondaries
  move with their ammo; one-per-ship categories (shield, armor, booster, scanner...) swap (287); bought missiles of a
  mounted type join the mounted stack. Remaining missiles are written back to `Equipment` when docking. Remake: the Ship
  tab tints mounted rows with a cyan edge and badges the hold's candidates IN CARGO under an amber "Available in cargo"
  header; a a passenger cabin can't be demounted while the other cabins couldn't seat the passengers aboard (323,
  `HangarWindow::selectItem` 0x178e20); a double click / double tap or Shift + primary click mounts or demounts
  (the Mount / Demount button's action; a controller's confirm button does the same).
- **Row actions** (a player's feedback 2026-11-03: the Mount / Demount buttons sat "way off to the right of the slots"):
  Reorder arrows use mirrored vector strokes in equal centered boxes, rather than rotated text glyphs whose font
  bearings can offset Up and Down in opposite directions. This applies to both interface styles.
  the original turns a tapped slot into its own little list (`HangarList::fillBuyList` 0x14348c: 277 Selected, the row,
  278 Actions with 279 Sell this item and 282 Demount as style-7 button rows drawn at the rows' place by
  `HangarWindow::render`, then 284 Available in cargo). The remake keeps its list and puts the selected row's actions
  (Mount / Demount and MOVE, a blueprint's Edit, the VIP Card's Buy) in a row right under it (`HangarWindow.rowActions`,
  `PlaceRowActions` after every `ShowDetails`; `.row-actions`, `.detail-action--row`; the Original style's `og_action`
  bars at the list's width); they sat under the item's description in the details panel until 2026-11-05. A ship's
  Buy / Use / Sell stay under its turning view. Since 2026-11-09 (the user's sketch) a mounted item's and a hold item's
  sit inside the row at its right end (`.row-actions--inline`). Mounted equipment now stacks Up / Down arrows
  on the left of a full-height Demount button (`.row-actions--equipment`, #305). The agreed Demount proportions are
  shared by Mount and Edit: `--row-action-width` is one eighth of the row, and the reorder area is one quarter,
  split equally between arrows and Demount after its gap. These are proportions, not physical pixel widths; UI
  scaling and the available row width determine their rendered size. Slots without arrows reserve only one button.
  `FitRowActionMinimum` measures the longest localized Mount / Demount / Edit label in the active font, adding
  its borders and 0.7 font-size units of breathing room. This shared minimum prevents broken words on narrow
  viewports; the two-column area needs twice that minimum plus its gap. It is a text-derived floor, not a fixed
  physical-pixel button width.
  Cargo has a full-height Mount with
  the amount in a separate column before it (a970b0507, 24 November) (the row's own amount hidden, `.list-row--actions`).
  A blueprint's full-height Edit reserves its width
  in the row flow (`.row-actions--blueprint`), so it cannot overlap the name or progress bar. Both UI styles keep
  even vertical insets. Shift + primary click uses the same Mount / Demount action and validation as the existing
  buttons and double click: built-in items, occupied slots, passengers and swaps retain their rules. Secondary
  clicks and embedded action / arrow / information buttons cannot also trigger the row shortcut. Buttons in a row
  keep their press from the row (`KeepInButton`: the slot drag). `HangarRowActionTests` checks both UI styles.
- **Slot positions** (players' feedback 2026-11: the gear "snapped" to the next free slot, the original's didn't):
  `Ship+0x6c` is one place per slot, null when empty. `Ship::removeEquipment` 0x1a3e4c empties the slot and leaves
  the others where they are; `Ship::addEquipment` 0x1a4088 fills the type's first empty one; `Level::createPlayer` puts
  each gun on the mount of its slot (`Gun::setOffset(mounts[Ship::getSlotPos])`). The remake's list kept no gaps until
  then, so a demount moved every later gun one mount along. Now `ItemStack.slot` (1-based, 0 = none yet: the first free
  one, so old saves keep their order) holds it: `Hangar.SlotPositions` reads it, `PinSlots` writes it before every
  mount / demount / swap and in `SyncBuiltIn` (levels start, docking), so an item used up in flight leaves its slot
  empty too. `Hangar.MountOrder` (built-ins first, then the slots, -1 for a gap) is what `WeaponSystem.Setup` (guns in
  slot order, the secondaries' selection order too) and `ModHardpoints.WeaponItems` (null for a gap: kit weapon models,
  pylon nodes, the parking height) read; `NetPlayer.PackWeapons` sends a gap as -1 (an older peer skips it: its weapons
  side by side). The Ship tab lists each slot in place (`Hangar.SlotsOfType`, Empty slot rows between). A swap (287)
  puts the new item in the old one's slot. `FitToSlots` drops what sits in the last slots and moves an item past a
  smaller hull's slots into an empty one below; a new hull (`SwitchTo`) takes the gear in its slots' order, packed. Turrets
  keep the original's single turret position. Remake: MOVE (`shopMoveSlot`, the second action button in cyan, X / the
  controller's X, `Hangar.NextSlot` / `MoveToSlot`) takes a mounted item to the next slot of its type (the last to the
  first), changing places with the item there; with the mouse or a pen a mounted row dragged onto another slot row of its
  type does the same (`HangarWindow.HookSlotDrag`; touch keeps the list's scrolling). Tests `HangarSlotTests`. Not tested
  in multiplayer.
- **Shop icons** (`Resources/GoF2Icons`, players' report 2026-11: less sharp than the original's): the same 178 x 86
  cells the original's HD build draws, but imported at normal quality (DXT5), whose 4x4 blocks smeared the striped
  frames and fine lines. `ImportPostprocessor.ShopIcon` imports the folder as BC7 (ASTC 4x4 on Android), the same size in
  memory, no mipmaps. The lists still draw them at 0.8-2x (148 x 72 rows at 1080p, larger with the screen).
- **Hangar opened with A / Enter** (#104, `StationMenu.hangarConfirmHeld`): the window ignores Enter / A until the press that
  opened it is released; the Hangar button took the press, and in the same frame the window bought its first row.
- **Ships:** price -1 % in systems of the ship's race; trade-in at full price; remake (players' report), in a
  multiplayer session only: a bought hull (dealer, lounge seller, Kaamo Keep, a blueprint's ship) starts bare, the
  saleable mounted items go to the hold (`Hangar.SwitchTo` dismount; the story's unsaleable items stay mounted; single
  player, like the original, moves them onto the new hull); equipment that doesn't fit goes to cargo; the hangar's
  turntable swaps the model. Remake (#60 / #62): without the Kaamo Club the 304 question adds what happens to the old
  ship ("Your X is traded in for N, so you pay / get back M", `shopTradeInNote` / `shopTradeInRefund`); the details
  panel's ship stats of a dealer or stored hull carry the original's comparison arrows against the ship flown
  (`ItemInfo.ShipStatsCompared`, the Kaamo upgrades counted on both sides; the original shows them only in its item
  window); a Shop tab row of an item the hold has gets the Ship tab's cargo look (amber edge, IN CARGO).
- **64-bit credits** (remake, the user's request 2026-11-03): `Session.Credits` / `HighestCredits` and the save's `credits` /
  `highestCredits` are longs, up to `Session.MaxCredits` = long.MaxValue (9 223 372 036 854 775 807; the original's an
  int, the cheats capped at 999 999 999). Overflow: `Session.Credits` is a property whose setter keeps long.MaxValue when
  a sum wraps (positive credits set to below long.MinValue / 2), so any `Credits += x` saturates; `Session.AddCredits` /
  `SaturatingAdd` clamp explicitly (cheats, admin gifts, trades, profile moves). `GameNames.Credits(long)` formats the
  whole range. Prices and rewards stay ints; an original-format export clamps to int.MaxValue (`OriginalSaveConvert`);
  medal 25 reads the highest credits clamped to an int; an admin's `/credits` gives at most 999 999 999 a command.
  2026-11-19 (a Discord report from a pre-11.15 build: one credit past 2 147 483 647 reset the wallet): the amounts
  that were still ints move 64-bit too: the Kaamo Club's stacked upgrade price (`LoungeChat.ModPrice` doubles on past
  2 147 483 647, where every level cost the same), the squad trades' credits (`NetTrade.Offer.credits`, packed as two
  ints, low then high), the faction bank's `/faction deposit` / `withdraw` (`ChargeRpc` / `GrantRpc` longs), and
  `Hangar.ChangeCredits` no longer drops a change over 1 000 000 000 as absurd (Status::changeCredits' guard let a
  mod ship priced over that be bought for nothing). Tests `CheatsTests`, `NetTradeTests`.
- **New game:** 0 credits, like the original (sell starting gear to get money). `Session.CampaignMission` is a free-play
  20 (past the tutorial locks) until there is a campaign. Var Hastra always stocks a drill and energy cells then
  (remake-only, see "Mining" and "Star map and system travel").
- Blueprints tab: see "Bar and freelance". Ship mods (Kaamo mechanics): +40 hull, +30 t cargo, +1 equipment slot,
  handling +0.2, kept with the hull (`Session.ShipMods`). Remake (players' suggestion): a hull's mods show as lines
  under its description, "Kaamo Club armor upgrade applied (+40)" etc. (`ItemInfo.FillModLines`: the hangar's own /
  dealer / stored ship, the carrier's repair page, the item window), and the hangar's stat rows include them with "(+)"
  (`ItemInfo.ShipStats(..., mods)`). **Kaamo Club Upgrades** is selected in Game Options and stored in the save.
  Level 1 is the original default: one upgrade of each type per ship. Levels 2–5 permit stacking, and Off
  disables bonuses and upgrade dealers as well as VIP. Multiplayer uses its server rule and upgrade limit
  (`-kaamomaxlevel N` / `/set kaamomaxlevel`). A level is how many times the upgrade appears in `Session.ShipMods` (`Session.ModLevel`; every
  effect is per level: hull, cargo, slots, `BuildFlightStats`' handling upgrades), the price x2 per level fitted
  (`LoungeChat.ModPrice`, capped at the 64-bit top; a ship without a price, the Cronus (37, Khador's gift at step 77), is
  valued at 2 500 000 between its sister ships the Typhon and the Nemesis, `UnpricedShipValue`; in multiplayer the
  Cronus itself costs 1 150 000, `Database.CronusSessionPrice`: its upgrades cost 0 at every level; the offer adds
  "(Upgrade level N.)"), the lines show the total and "level N"
  (`LoungeChat.ModForSale`), levels already fitted stay. The list format is unchanged, so saves, traded-in / stored
  hulls and presets carry the levels. A traded-in hull keeps them in the dealer row that takes it
  (`StationStock.shipMods`, by ship index; `HangarWindow::OnTouchEnd` 0x176d94 adds the old ship's mods to that row and
  gives the bought row's mods to the new ship), so selling a modded ship and buying it back returns its mods; the row
  shows (+) and lists them. Rows replaced outside a trade (story steps, the multiplayer host's shared list) drop their
  mods (`PruneShipMods`).
- Kaamo Club storage (Store tab, stored hulls, 327 Sell / Keep): see "Kaamo Club".
- The Supernova wrecks' hidden blueprints (hacking): see "Supernova add-on".
- **Dealer extras** (`Shop.GenerateShips`, `getShipBuyList` 0xa0eb8): none in the supernova system (no stock either);
  Kothar after Valkyrie exactly 37 / 38 / 40; Quineros (107) every pirate ship plus 45-48 for the terminated Most Wanted
  6 / 12 / 18 / 24; Thynome (10) the VoidX alone with every gold medal (re-rolled on docking; remake, a modder's request
  2026-11-02: the VoidX first beside the dealer's usual roll, see docs/notes/mods.md); a roll of 0 ships gives
  none; after Valkyrie the Vossk dealers 1/2 each 39 / 41 and every Vossk fighter roll 60 / 25 / 15 % 9 / 41 / 39
  (`NpcTables.RandomFighter`, traffic too); Katashán (120) after 158: 44 (Extreme or all Supernova medals) and 49.
  Docking fix-ups (`Story.OnDocked`): 50 Void Crystals at Thynome after the game is won for a player without a Khador
  Drive, 10 energy cells at 10 / 100 / 101 for a nearly empty hold; stock extras 190 (139, system 25), 209 at 126.
- **Item details** (`ItemInfoWindow`, `ListItemWindow`): the selected row's "i" (or I / controller Y; remake: with a
  controller the "i" shows the yellow Y instead, `.row-info-pad`, and an INFO hint in the hangar's hint row) and the
  lounge's "Let me see it" (776, no price) open a full-screen window: 390 Info, 643, the name box, the stat rows (ships
  with 0x512 / 0x513 / 0x514 comparison arrows against the current ship, mods "(+)"), the 3D player-variant ship on
  layer 30 into a RenderTexture over the floor glow 0x50b (remake: framed by its bounds along the original's camera
  direction), drag / A D / stick turning (120 px = 1 rad, from 260 px, ×0.9 fling), 280 Description with the text; sound
  97 on opening; Back 170 / Esc / B. Remake (#82): the hangar's details panel shows the same turning ship under the name
  for ship rows and mod ship blueprints (`ShipPreview`, shared with this window, each on a stage of its own; the shop
  icon hidden meanwhile, `.detail-preview`), spinning slowly (0.3 rad/s) unless dragged; a click / tap on it opens this
  window. Phones (PR #107): the preview's
  texture is the box's own size on screen times the render scale, MSAA 2x, no mipmaps (the desktop's screen-tall 2x
  supersampled one cost frame rate), the ship-only view keeps the desktop's 1300 x 800 box, and the hangar list's
  scrollbar has a 56 px touch area around the slim track (`.list-bar-track`), its handle at least 60 px.
- **Weapon mod factors** (attrs 39 / 40) read "-10 %" for a negative one (#105: "+-10 %", `ItemInfo` Signed).
- **Weapon mod damage per second** (remake, PR #284): a weapon mod's details add the original's "Damage per second"
  label (text 188) with the combined change, (1 + attr 40 / 100) / (1 - attr 39 / 100) - 1: attr 39 shortens the
  reload (`Level::createPlayer`, `Shop.FirePower`), it does not multiply the shots per second. Nirai Overdrive
  (-10 / 20) reads "+12.5 %". The guns' integer rounding is left out; no reload left (attr 39 >= 100) shows a dash.
- **Loading time** (a player's report 2026-11-03): the millisecond rows that used the original's 149 "Loading speed"
  (attr 11 a gun's reload; 26 / 36 / 37 / 43 a booster's, cloak's or time extender's recharge; 19 without a capacity) read
  `statLoadingTime` "Loading time" (`ItemInfo.LoadingTime`); most languages' 149 says speed too.

- **Item details numbers** (2026-11-15, from the disassembly: the decompile drops these multiplies): `ItemInfo` shows
  shield regeneration and hull/armor repair rates rounded to two decimal places. Shield rate is capacity x 1000 /
  full recharge milliseconds; repair rates are 1000 / hull interval and 2000 / armor interval. Only formatting changes.
  attr 14 x 0.5 (missiles', mines' and flak's magnitude), attrs 51 / 53 x 0.1 (collectors', repair and transfusion
  beams' reach), each cut to an int; a gun's range ending in exactly 50 goes up to the next hundred (Ridil Blaster 1250
  reads 1300); the DPS row and the Status window's fire power (StatusWindow::draw 0x1840e2) use the original's decimals,
  `ItemInfo.OriginalDecimals`: the whole part, ".", the first two digits of (int)(fraction x 100), not zero-padded
  (33.333 "33.33", 12.05 "12.5"). Left as it was: a ship's handling, which the original shows (int)(handling / 100f x
  100), one lower for five ships (Teneta 105). Tests `ItemDetailsOriginalTests`; the tool used: a capstone disassembly of
  `Reference/binaries/libgof2hdaa.so` (Thumb-2, Ghidra address = file address + 0x10000).

- **Shop order** (remake, PR #282 from AntonTolochko, Options > Gameplay "Sort the shop by category",
  `Settings.ShopByCategory`, off by default; not in the Game experience presets, like the other list conveniences): the
  original's `Item::mixItems` lists the hold and the stock by item index, so the add-ons' items (indices after the base
  game's: the Particle Shield 225) come after everything else. On, `Hangar.ShopItems` orders by category, then tech
  level, then index; the stock and the hold keep their own order, and the VIP Card's sort still applies on top. Tests
  `HangarTradeTests` (`ShopListIsByItemIndexAsTheOriginal`, `DlcShieldStaysWithShieldsInShopAndStorage`).

- **Display subtypes** (#303): the category option and its off-by-default behavior remain unchanged. When enabled,
  order by category, subtype, tech level and item ID. Ordinary lasers precede a contiguous M6 hitscan-beam group;
  manual turrets precede automatic ones. `ItemData.IsBeamLook` is shared with `Gun.IsBeamLook`, so mod-derived beam
  looks follow the same rule as firing. Turrets use attr 16 == 1. The Kaamo Type sort uses these subgroups too;
  explicit Name/Price sorts retain their own meaning. Stock, cargo, prices and item definitions are not reordered.
- **Cargo spoofer** (`CargoSpoof`, base content `gof2:cargo_spoofer` Masquerade Mk I / `gof2:cargo_spoofer_mk2` Mk II; a
  Discord suggestion 2026-12-01, "Cargo protection"): a seatless cabin like the Ka'ruuk (base 91, `cabinSize` 0) with
  `cargoSpoof` (attr 149), the chance in percent a customs scan of the hold is fooled: 85 / 95 (never certain), TL 4 / 8,
  occurrence 20 / 10, 18 000 / 96 000 cr. Its own one-per-ship kind (`Shop.SpooferKind` 1051, the Mk II replaces the Mk I;
  category "Cargo spoofer", Extra `catSpoofer`, stat row `statCargoSpoof`). Sold only at stations of Dangerous systems
  (`CargoSpoof.SoldAt`, `Shop.GenerateItems`; loot and lounge sellers anywhere). What it fools: the events' `spoofed` word
  (event-graphs.md "Random encounters": Random Inspection keeps the Drugs, The Smuggler's Run's papers always pass) and
  other players' cargo scanners (npcs-and-combat.md "Scanner cargo readout"). No docking inspection: the original has no
  rule against cargo (mining.md), and the user's call (2026-12-01) was not to add one. Its per-game rule (the user, the
  same day: "the game must stay playable as vanilla") `SavedGameRules.CargoSpoofer` ("cargoSpoofer") (in `RemakeContent`; New Game's
  Remake Options and the save's rules, `cargoSpoofer` / `cargoSpooferHelp`; `Settings.CargoSpoofer`): off, `CargoSpoof.Off`
  keeps both from every shop, loot and agent (`ModUnlocks.ItemAvailable`) and a mounted one does nothing
  (`CargoSpoof.ChanceOf` 0: `spoofed` never fools, others read the real first entry). In a session each pilot's own
  game's rule: it only changes what that pilot's hold shows (no session rule). No icon of its own yet (the Small
  Cabin's). Tests `CargoSpoofTests`.
- **Station facilities** (`Facilities`, `FacilityScreen` + Facility.uss, `StationMenuFacility`; remake-only, 2026-11-30, a player's suggestion on Discord,
  "investments to the station's local facilities"; reworked into slots the same day, the user's design): the station menu's
  FACILITIES button (under Crew; FACILITY until the user asked for the plural; once the map is open; hidden where the station can't have one) opens the Facility screen.
  - The rule: `SavedGameRules.Facilities` (`Settings.FacilitiesRule`, `Facilities.Enabled`), one of the remake extras
    (New game page, All rules, the save's campaign settings); off = the original game, no button anywhere, what was built
    stays saved and waits. In a session the session rule "facilities" (on by default, `-nofacilities`, SERVER.md).
  - Slots, like the crew's: none free, each a building licence the stations' owners sell (`SlotPrices` 150 000 / 300 000 /
    600 000 / 1.2 M / 2.4 M / 4.8 M, `Session.FacilitySlots`, saved as `facilitySlots`), at most 6, one facility each, at any
    station of tech level 1+ that isn't mobile. Demolish frees the slot and pays 25 % of what its tiers cost back
    (`Facility.invested`); what it stored is lost (asked first).
  - Products: `JavaRandom(station)` picks the station's kind (goods 30 %, consumables 25 %, gear 15 %, blueprint parts 20 %,
    credits 10 %), then up to three items of it (`Choices`, a seeded partial shuffle; credits alone), the player picks one
    when building. Items the shops stock (occurrence > 0, a price) up to one tech level above the station's (so a tech
    level 1 station has goods worth enough): goods = commodities / ores / cores, parts = the goods in the original's
    blueprint recipes, consumables = secondaries, all three worth at least 50$ and enough that tier 1 makes at most
    `MaxUnitsPerHour` 80 units an hour; gear = weapons / turrets / equipment down to 3 tech levels below, cheap enough for a
    piece every 4 h. A kind with nothing falls back to goods. Never booze, waste, Buskat (the Kaamo Club's price), plasma,
    anything a blueprint makes, the Collectible Figure, documents, secure containers, alien remains, Toad Mutagen, Chromo
    Plasma. Mods: stations.json `"facility"` (`"none"`, `"credits"` or an item reference: `ModWorld.FacilityOf`, any
    station, tech level 0 counting as 1), see mods.md.
  - Output: worth 2 800 x (4 + tech level) credits an hour of playing time (`Session.PlaySeconds`) at tier 1 (the 4 flattens
    the tech levels: with slots at any station a plain x tech level sent everything to tech level 10; tech level 1 makes
    14 000, tech level 10 39 200), x1.8 / x2.5 at tiers 2 / 3, in units of the product (gear x0.5, credits x0.6: no hauling
    or selling); storage 4 h of output, then it stops; credits are collected into the account, never the hold. Price 10 h
    of tier 1's output, upgrades x1.5 / x2.5: each tier pays back slower (10 h, ~19 h, ~36 h). Construction goods from the
    hold, (2 + TL / 2) x tier tons each: Hydraulics / Mechanical Supplies (TL4+) and Electronics / Nanotech (TL7+). Building
    takes 45 / 60 / 90 minutes of play, making nothing.
  - Wear and breakdowns (the user: "it gets wear over time, the more wear it has, the higher chance it breaks, so you need
    to fix it up from time to time or fix it when broken"; no shutdown, "you build it yourself"; better with each tier):
    wear grows with the hours of play since it was built, upgraded or repaired; the moment it breaks is a Rayleigh draw
    (risk rising in step with the hours, `LifeHours` 10 / 15 / 20 per tier) rolled then and kept (`Facility.breaksAt`,
    seeded by station, tier and time: a reloaded save repaired at the same moment gets the same life); broken it makes
    nothing until fixed. Repair (at its station): a working one `MaintenanceHours` 2 h of its output's worth at full wear
    (in step with its wear), a broken one `BreakdownHours` 3 h. Wear reads 100 % at twice the life; the screen shows the
    chance it breaks in the next 4 h.
  - Nothing enters the hold by itself: the screen shows what is stored, Collect moves what fits, the rest stays. Saved in
    `SaveData.facilities` / `facilitySlots`.
  - The Facility screen (the user: "more of a feature" than a popup; no camera move, the user's call, although all six
    hangars were checked and have machinery in the camera's view): two panels in the middle (the credits / cargo plates stay
    at the right; the side menu, Launch and the ticker give way, root class `facility-open`). Left, the slots like the Crew
    screen's list: each facility (icon, "Titanium Facility", station, tier, HERE, how full or Building / Broken, a bar),
    the free slots ("Build here: <station>" when this one can have one), the locked ones, UNLOCK SLOT with its price, BACK.
    Right, the selected one: the title with the product's hold icon, kind, station and tier, three tier markers (amber
    built, cyan building); Storage (a bar, stored / capacity, output, "Full in"); Condition (a wear bar, wear, the chance
    it breaks in the next 4 h, or "Broken down"); Construction (a bar and the time left; the next tier waits); Upgrade to
    tier N (output and storage now -> next, the cost, each construction good have / need in red when short, the
    construction time); COLLECT with what fits, REPAIR / FIX with its cost, UPGRADE (greyed with `Facilities.Refusal`
    above), DEMOLISH. One at another station shows its state and "Dock at <station> to collect, repair, upgrade or
    demolish". A free slot here shows the station's products as cards to pick (icon, name, output an hour) and BUILD.
    The live refresh (0.25 s, `StationMenu.Update` -> `Tick`) moves only the bars and the selected one's numbers, so the
    keyboard / controller focus stays.
  - Multiplayer (the user's request): each player's own facilities and slots, kept in their game like their credits and
    hold, so a dedicated server's profile carries them. Not run by the server: the economy is the client's in multiplayer
    (docs/notes/multiplayer-server.md "Player profiles"), so facilities follow its model: `SaveGame.TryParse`, which checks
    every upload, refuses a slot count outside 0-6, more facilities than slots, an unknown or doubled station, an unknown
    item, a tier outside 1-3 or broken numbers; `Facilities.Stored` caps the output at the storage whatever the file says;
    the profiles' worth limit and money log cover what is collected.
  - Balance sim (2026-11-30, the user's request; Editor evals over every station in both tables and a Monte Carlo of the
    lives): 129 stations, 65-68 products, tier 1 0.26-80 units an hour, at most 800 t of storage at tier 3. Kept share of
    the output after repairs and breakdowns, visited and repaired every 2 / 4 / 8 / 12 / 24 h: tier 1 87 / 82 / 31 / 15 / 4 %,
    tier 2 92 / 90 / 39 / 21 / 6 %, tier 3 94 / 93 / 42 / 25 / 8 % (the storage alone caps 8 h at 50 %): a facility the
    player doesn't visit is nearly worthless, so owning more than they can tend costs. Building up at tech level 10, tier 3,
    every 4 h: 1 facility 2.1 M for 91 000 an hour net (23 h), 3 6.9 M for 273 000 (25 h), 6 21.2 M for 546 000 (39 h), the
    sixth alone 74 h. An earlier pass found a TL10 station's ~60$ good making ~970 t an hour (hence the 80-unit band) and a
    500 000$ gun one piece in 6 h (hence the gear cap).
  - Mod scripts: events `facilityBuilt(facility)` (tier 1 built, 2 / 3 upgraded), `facilityCollected(facility, units)`,
    `facilityRepaired(facility, cost)`, `facilityDemolished(facility, refund)`, `facilitySlotBought(slots)`; `Facilities`
    and `Session.Facilities` are public (and every method patchable) for the rest.
  - Tests: `FacilitiesTests` (the rule, every station's choices and bands, slots, the pick, payback, storage and Collect,
    breakdowns and repairs, tiers, demolishing, credits, multiplayer stations, the JSON), `FacilitiesModTests`,
    `SaveParseTests.StationFacilitiesAreCheckedLikeTheRest`, play mode `MultiplayerSessionTests.HostedFacilityWorks`.
  - Getting there (the user, for the wear and breakdowns): SET COURSE on a facility elsewhere (and on the Valkyrie row away
    from the yard) opens the travel map on its station like the Missions window's (`StarMap.Open` Mission mode, a
    confirmed station launches with it programmed); the star map lists the player's facilities under their station's
    name (red broken, amber full, else green) and marks their system with a diamond, red when one there needs a visit
    (`StarMapOverlay.FacilityMark`). The station menu's button reads FACILITIES (the user asked for the plural).
  - Not done: one shared facility per station in multiplayer (claimable like the factions').
- **Valkyrie** (`Valkyrie`, the Facilities screen's Valkyrie row; remake-only, 2026-11-30, a player's suggestion on Discord,
  "rebuild Valkyrie ... second home but it is used for facilities", made "like a second Kaamo Club" with its own storage,
  the VIP Card and two facility spots at the user's request): the player rebuilds the battlestation at Herjaza (101).
  - When: part of the Station facilities rule; a GoF2 campaign once the Supernova campaign is finished (`Story.LastIndex`,
    the user's call: by then the Valkyrie is lost for good; orbit 101 is empty from 0x54, `OrbitLayout.IsEmptyOrbit`);
    single player only (the orbit is everyone's in a session), not free play (the battlestation stands there at index
    20) nor a mod's campaign.
  - The work, at Kothar's yard (`Valkyrie.Yard` 100, the deep science station next door; Herjaza has no other dockable
    station): three stages, Hull frame (Titanium, Mechanical Supplies, Hydraulics, 40 t each, 5 M, 60 min), Systems
    (Electronics, Nanotech, Energy Cells, 50 t, 10 M, 90 min), Dock and hangar (Optics, Plastics, Microchips, 60 t, 15 M,
    120 min): 30 M in all, the Kaamo Club's price. Goods delivered from the hold over any number of trips (Deliver takes
    only what the stage still needs), then Start the work pays and starts the timer (playing time). Saved:
    `valkyrieStage` (stages started), `valkyrieReadyAt`, `valkyrieDelivered` (checked by `SaveGame.TryParse`).
  - Rebuilt: orbit 101 has its station again (the battlestation, arms unfolded), dockable, the battlestation hangar.
    Like the owned club (`KaamoClub.HasStorage`: keeping old hulls, delivering bought ships, a dismissed pilot's ship;
    `KaamoClub.StorageAt`: the Store tab, the stored hulls parked on the hangar's five pads) with a storage of its own
    (`Session.ValkyrieItems` / `ValkyrieShips`, saved `valkyrieItems` / `valkyrieShips`, checked and mod-mapped like the
    club's). `KaamoClub.Home` picks the storage in use: the home docked at, else the one last docked at
    (`Session.LastHome`, saved `lastHome`, set on docking), else the club, else the Valkyrie; `KaamoClub.Items` /
    `Ships` are its lists (`Session.KaamoItems` / `KaamoShips` stay the club's own: medal 37 counts the club's). Texts
    name it: the `...Valkyrie` keys (`shipDeliveryChoiceValkyrie`, `shipDeliveredValkyrie`, `crewLeftStoredValkyrie`,
    `bpShipStoredValkyrie`, `loungeShipAtValkyrie`, `crewDismissValkyrie`, `crewHaulStoredValkyrie`) when
    `KaamoClub.HomeIsValkyrie`. The storage tools work there (`KaamoClub.VipFeatures` takes `HasStorage`). The map's
    orange house on Herjaza. Not the club's mechanics, dealer or VIP Card.
  - Its own VIP Card (the user: "a facility discount at the Valkyrie, should be its own item and nothing to do with
    kaamo"): the first row of its Store tab while not bought (`Valkyrie.VipForSale`, `HangarWindowKaamoVip.ValkyrieCard`),
    1 M, `VipDiscountPercent` 20 % off building, upgrading and repairing the Valkyrie's own facilities (crews sent from
    there to them too; `Valkyrie.WithVip` in `Facilities.Price` / `RepairCost`); none of the Kaamo rules (upgrade limit,
    VIP mode) apply. Saved `valkyrieVip`.
  - Two home facilities (`Valkyrie.HomeBays`; `Facility.bay` 0 / 1, every other station one spot, `Facilities.Bays` /
    `FreeBay`, the rules take the bay with the station, the screen keys rows by station and bay, the breakdown roll adds
    the bay): no slot (`Facilities.SlotsUsed` skips them), the station counts as tech level 10 (the top output rate) and
    offers the most valuable product of every kind plus credits (`HomeChoices`; the user: "should be good as well"),
    `HomeLife` x2 as long (slower wear and breakdowns, `Facilities.LifeOf`). From any other station SEND A CREW
    repairs a facility for `CrewCost` x2 the price (`Facilities.Repair(db, station, remote, bay)`); collecting still
    means flying there.
  - Mod scripts: `valkyrieStageStarted(stage)`. Tests `ValkyrieTests`, `SaveParseTests.StationFacilitiesAreCheckedLikeTheRest`.
  - Corny (a player's suggestion on Discord, 2026-11-30, "putting corny in the Valkyrie space lounge"): its lounge is
    Herjaza's Terran bar (`StationTables.BarRace`, no room of its own: the user said to build one only if there was none).
    `Valkyrie.SeatCorny` (from `Shop.EnterStation`, so a kept bar gets him too) seats Cornelius Tenner (speaker 56, name
    1653, `Agent.corny`) as a Terran visitor, in the last generic small talker's place in a full bar of 5. Known on sight
    (plate "Void speaker", `cornyRole`), his story portrait (`Portrait.ShowSpeaker`, a mod's replacement too), no Terran
    voice; each chat a new `Valkyrie.VoidLine` (2-4 words of 3-6 capitals, like step 81's) in the alien font
    (`LoungeChat.Alien` -> `AlienText.Set` / `TextReveal`), a single Okay. Verified in Play mode at 101.
