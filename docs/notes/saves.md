# Saves and new game

Notes moved from `CLAUDE.md` (its index lists every notes file). Code comments citing `CLAUDE.md "<section>"` mean the section or bullet of that name here.

## UI and platforms

- **Difficulty** (`Session.Difficulty`, options+0x2c; the new game's difficulty panel): Easy 0 / Normal 0.5 / Hard 1 /
  Extreme 1.5, the PC / Mac Full HD version's four (texts 518-520, 25); the phone menu offers only Normal and Extreme, but its
  code still handles all four. `Session.DifficultyFactor` = the original's `x + x·(difficulty − 0.5)` (×0.5 / 1 / 1.5 / 2):
  NPC hulls and gun damage (`NpcTables`), raider counts, pirate-base guards `int((d − 0.5)·5 + 5)` (2 / 5 / 7 / 10), the
  Wanted, the Kaamo / pirate outposts, the hull-270 missions, the freelance enemy counts; "difficulty < 1" (a secure system's
  1-2 raiders: Easy / Normal) and "> 0.7" (Escort / Intercept freighters ×1.4: Hard / Extreme); the cloak cooldown 5000 /
  7000 / 9000 / 12000 ms; Loma's toll 2 / 5 / 10 / 20 %. `Session.IsExtreme` (`Status::hardCoreMode`, == 1.5) keeps the
  Extreme-only rules (economy, stock, mining, standing, energy cells, hit cube 650, medals, fines, self-damage). The save
  slot rows show the difficulty selected when starting the save.
- **Save games** (`SaveGame`, the original's RecordHandler slots; v12 records the mods, see "Mods"): one JSON file per
  slot in `Application.persistentDataPath/Saves` (remake format, `SaveData`, versioned); slot 0 = auto-save on docking
  (`ModStation::autosave`), 1..11 manual. Only saved while docked, so loading opens the Station scene. The main menu's
  Resume loads the newest slot, Load lists the slots with the original's preview fields; game over reloads slot 0.
  Manual saves: the station's system menu (Menu 172 via the Menu button, Esc on the main view or the controller's Menu:
  Save game 30 with the slot list, slot 0 refused with 487, overwrite asks 49, then 50; Back to Main Menu 522 / 523).
- **Auto-save history** (remake, 2026-12-01, Discord: saves lost to crashes while writing): before slot 0 is written over,
  its file is copied to `Saves/Autosaves/autosave_<time>.json`, the newest `SaveGame.AutoSaveHistoryCount` (5) kept
  (`KeepAutoSaveHistory`, `AutoSaveHistory`, `PreviewFile`, `LoadFile`); not for a Hardcore save. The main menu's Load list
  shows them under the slots as "Older auto-save · <time>" rows (`MainMenu.AddAutoSaveHistory`; not in the co-op picker);
  loading one plays on and the next docking writes slot 0. Local only: the save folder sync and save export leave them
  out. `SaveGameTests.TheLastAutoSavesAreKeptAndLoad`.
  Filenames use invariant Gregorian time and strictly increasing milliseconds even if the clock goes backwards; rapid
  writes never overwrite one another. A completed same-directory temporary file replaces the slot with one overwrite
  move, rather than deleting the previous slot before renaming. This does not provide fsync-level power-loss durability.
- **The co-op campaign's host** (2026-11-01, `SaveGame.HostSaves`; docs/notes/multiplayer-coop.md "Persistence"): the one
  session game that saves into the slots. The host continues a slot or starts a new game; while the session runs it
  auto-saves on docking, the station's Save game is there, and leaving docked saves slot 0, each save under the slot's own
  difficulty and economy (the session plays Normal on the game's economy). Every other session game is never saved.
- **Original game saves** (remake; the format `OriginalSave` + `OriginalRecord`, the mapping `OriginalSaveConvert`, the
  files `OriginalSaveTransfer`, all GoF2.Game; `OriginalSaveTests`, `OriginalSaveTransferTests`): the Android original's
  `gof2_save_game_N` (+ the unsigned `gof2_save_game_preview_N`) in
  `Android/data/net.fishlabs.gof2hdallandroid2012/files`, `RecordHandler::recordStoreWrite` 0xdf760 / `recordStoreRead`:
  raw little-endian fields (int 4, bool 1, long 8, float 4, strings an int length + UTF-16LE), the later versions'
  fields after the int 0x6e6a78, blueprints' invested amounts without a count (the product's recipe length, Android and
  Default economy differ: `OriginalSave.IngredientCounts`), and a SHA-256 signature over the data, `addHash`'s 25-byte
  salt and the key `g_android_origami_super_club` (the community build: "9506fe987e36474d"; Fishlabs' store build: the
  device's android_id, so those saves are tied to a phone; `recordStoreRead` refuses a wrong one, `OriginalSave.Read`
  doesn't check, `Write` signs). Checked against the decompile and the community tool gof2edit's layout (AGPL, not
  copied). A PC Full HD save (VGTimes' "all medals" save, 2016; same file names in `%APPDATA%\Galaxy On Fire 2 Full HD`)
  is the same stream unsigned with its own tables (109 stations, 196 items, 36 medals, 17 blueprints, Default economy,
  no 0x6e6a78 fields): both its slots and previews read and wrote back byte for byte (not in the repository: a third
  party's file). 965 real Android saves (XylonDrag's GitHub mission / fast-start saves for the community builds, RE-FHD
  and OG, steps up to 162; not in the repository, no licence) all read to their last byte (964 Android economy, 1
  Default); the 773 signed with the community key wrote back byte for byte, the other 192 (`gof2_save_game_-1` / `_1-1`,
  no previews, presumably the store build's device-ID signature) differ only in the signature; all 773 previews byte for
  byte. **Import / export** (the Load panel's second row, "Import original save" / "Export for original game", hidden
  without a file picker, `ModImport.Available`; `MainMenu.PickOriginalImport` / `AskOriginalExport`): import picks one
  `gof2_save_game_N` (`ModImport.Pick`), `OriginalSaveConvert.Read` tries signed / unsigned x Android / Default recipes
  and takes the reading that ends on the last byte and looks sane (`Plausible`), `ToSave` maps it (the campaign from the
  index: 84+ Supernova, 45+ Valkyrie; the station the stack's current one; the story mission rebuilt from the step with
  the save's counters; the freelance mission, blueprints, Wanted board, Kaamo storage, medals' counters, Status+0xc8..
  stats, known prices; the bar visitors re-rolled; the save's economy), checked by `SaveGame.TryParse` like an imported
  save, then a question with the station / step / credits and which game wrote it, written into the first empty manual
  slot (1-11; none = "delete a save first"). Export (`OriginalSaveTransfer.Export`) writes every slot as
  `gof2_save_game_N` + `gof2_save_game_preview_N` (same slot numbers) into `Transfer/Original saves <date>` signed with
  the community key (`ToRecord`: Android item / station tables, equipment past the stock slot counts (the cloak bay,
  stacked upgrades) to the hold, one of each Kaamo mod, the 27 story agents, mod items left out, a note for each): they
  load in the community builds, not in Fishlabs' store build (device-ID signature). Checked: all 967 real saves (773
  community, 192 store-build, 2 PC) convert and pass TryParse; three imported (a Valkyrie loaner at 56, Supernova 128,
  the PC save) loaded docked in Play mode without errors; an export of four slots read back signed with every field
  matching. Not yet: an exported save loaded in the original game on a phone.
- **Original-save progress masks** (2026-12-06 stability audit): story steps 116 and 125 use different native and remake
  station bits. `OriginalSaveConvert.StoryProgress` permutes them in both directions and preserves unknown flags.
  Already converted JSON saves have no unambiguous provenance; re-import the original file instead of guessing their
  masks. Tests cover every station and combined/unknown bits; original-device export verification is still outstanding.
- **Deleting saves**: in the main menu's Load Game list, right-click a slot, choose Delete and hold Delete in
  the confirmation for 3 seconds. Cancel or an early release stops the deletion. The station's save picker still
  uses the hold gesture on its slot rows. `SaveGame.Delete` moves the file to `Saves/Deleted` (newest 20 kept).
- **Save export / import** (remake, `SaveTransfer`, main menu only: the Export saves / Import saves buttons under the
  Load game list, `MainMenu`; the list is rebuilt after an import; without a file dialog a note under them names the
  Transfer folder): Export writes every slot's file unchanged into one `.gof2saves` JSON (format tag, format version,
  game version, the slots). Import replaces every slot: the file is read and checked whole first (`SaveTransfer.Check`:
  format, at most 12 unique slots 0-11, each save through `SaveGame.TryParse`: version 1..current, campaign, economy,
  finite times, difficulty 0-2, story index 0-162, and every station / ship / item / system index it names, cargo,
  equipment, Kaamo storage, the parked ship, shop memory and bar visitors, blueprints, production, the Wanted board,
  against the game's tables), then a warning that it overwrites ALL saves (the auto-save too); only Yes writes, after
  checking again: the new slots to `.import` files, the old ones moved to `Saves/BeforeImport` (put back if writing
  fails), then the new ones into place. Windows and the Editor pick the file with the system dialog (`FileDialog`:
  comdlg32 / EditorUtility); Linux uses a Transfer folder (`~/Documents/GoF2 Remake`) and imports the newest
  `.gof2saves` there. Android (2026-11-12, a player: Android/data is out of the phone's file managers' reach): the
  system's document picker both ways (`MainMenu.SavesPicker`, `ModImportActivity`): Import opens a picked file
  (`ModImport.Pick`), Export writes into the app's `files/Transfer` as before and then offers ACTION_CREATE_DOCUMENT
  (`ModImport.SaveAs`, `ModImportActivity.startSave`) to copy it where the player chooses; cancelled, the copy stays
  in Transfer. Not yet run on a phone. "Export for original game" still writes into Transfer (a folder of files).
- **A finished game imports** (#117): `SaveGame.TryParse` accepts -10 as the invaded system / station (`Story.OnDepart`
  writes it once the game is won: nothing attacked any more); every finished game's auto-save was refused.
- **Save folder** (remake, a player's request: Android's Transfer folder in Android/data is out of other apps' reach;
  `SaveFolder` + `SaveFolderPicker` (GoF2.Game), the "save folder" part of `MainMenu`; Options > Gameplay "Save
  folder: ...", a Button row with `OptionDef.menuOnly` (not in the pause / station menus), default none = unchanged): the
  slots and `ship_presets.json` are mirrored into a folder the player picks, for file managers and sync tools (Syncthing).
  A mirror, not a move: the game always reads and writes its own Saves (`GamePaths.Data`, so the tests' sandbox and the
  caches are untouched) and `SaveFolder.Sync` keeps the folder in step after every save / delete / hardcore death / import
  (`AfterLocalChange` in `SaveGame`, `SaveTransfer`, `OriginalSaveTransfer`, `ShipPresets`, which reads its file again on
  `SaveFolder.Revision`), on main-menu entry and before the main menu's and the station's save lists. Rules per file against
  the hash both sides had at the last sync (`save_folder_sync.json` beside Saves, with the files' sizes / times so unchanged
  ones aren't read): one side changed it = that side wins, one side deleted it = deleted on the other (a local copy to
  Saves/Deleted as `_removed`), both changed or no common past = the newer `savedAtUtc` (other files the file time) wins and
  the loser goes to Saves/Deleted as `_conflict` (newest 20 kept); a pulled slot's file time is its `savedAtUtc` (Resume's
  newest slot). Choosing a folder (`Inspect` / `Choose`): an empty one asks Copy them / Start empty (this device's set
  aside in Saves/BeforeFolder/<time>), one with saves Keep the newer / Only the folder's; "This device only" (`UseDefault`)
  keeps everything. An unreachable folder (unplugged, deleted, grant revoked: `LastProblem`) never blocks a save: a notice
  once per run, the row's description, and the next sync catches up; a missing folder is never created (a drive's mount
  point). Android: Storage Access Framework (`Plugins/Android/SaveFolderActivity.java`, ACTION_OPEN_DOCUMENT_TREE +
  `takePersistableUriPermission`, its static list / read / write / delete over the ContentResolver as UTF-8 text; registered
  by the Editor's `AndroidModImportActivity`), no manifest permission; MANAGE_EXTERNAL_STORAGE (All files access) was
  rejected: Play-restricted, a settings trip, and plain paths can't read other apps' files without it. iOS: the document
  picker in folder mode (`Plugins/iOS/SaveFolderPicker.mm`), the folder kept as a security-scoped bookmark (target
  `ios-bookmark:<base64>`), opened again for each sync and then plain file calls. UWP: FolderPicker, the folder in the
  FutureAccessList under a token of its own per pick (`uwp-folder:<token>`), its files through Windows.Storage (waited on
  from Unity's app thread). Desktop: a plain folder (Editor OpenFolderPanel, Windows SHBrowseForFolderW on an STA worker
  thread, Linux zenity / kdialog, macOS NSOpenPanel in folder mode, `FileDialog.OpenFolder`, in place of osascript). Not mirrored: Mods, the Transfer folder, mod_registry.json (`ModSaves.Fix` renumbers by key). Tests
  `SaveFolderTests` (a sandbox folder as the other device; `SaveFolder.TestTarget` / `StoreOverride`, never the player's
  choice while `GamePaths.Override` is set). Verified in the Editor (Windows); not yet run on Android, iOS, UWP, Linux or
  macOS.
- **Hardcore** is selected below difficulty, alongside Tutorials. Both default off. The save records the
  Hardcore flag and run ID. Hardcore allows only the docking auto-save, and death deletes that run's saves
  unless a respawn rule applies. Medals are selected in Game Options and default on. A save without medals
  shows “No medals” after the economy, separated by a comma.
- **Campaign rules**: each new save records its Kaamo upgrade limit and VIP rule, plus the game's rules by name
  (`SaveData.gameRules`, "capitalShips,crew": `Data.RuleSet`, `SavedGameRules`' names; since 2026-12-01, the user's
  "dont use a number, use tags"; `savedGameRules` 1). A save from before kept them as a bit mask in `savedGameRules`
  (one plus the mask), read by `SavedGameRules.FromLegacyMask` (its frozen bit table, never extended; test
  `RuleSetTests`). Never rename a rule's name: saves know it by that. An older save
  without that mask imports the former local preferences when loaded and records them on its next save.
  Old slots without Kaamo rule fields also import the former stacking limit and VIP purchase availability.
  The retired Always on setting becomes Buy at the club. Purchased cards and fitted upgrades remain saved.
  Settings presets and resets leave these save values intact.
- **Edit save settings**: right-click an occupied local slot in Load Game to change difficulty, Blueprint
  Autocomplete, Cloak Bay, the four Remake Options, the Kaamo upgrade limit and VIP availability. Apply
  updates that slot and keeps its previous contents in a sibling `.rules.bak` file. Cancel leaves the slot
  untouched. The Kaamo limit caps active levels while retaining all purchases. A purchased VIP card
  works again when its availability is re-enabled. When lost equipment slots leave a ship over capacity,
  docking moves the excess mounted equipment into cargo.
- **New Game+** (remake, GitHub #4, `NewGamePlus`): with a finished game in the slots (main game past 44, Valkyrie past
  83, Supernova at 162; the newest one) the campaign panel shows a "New Game+" toggle (off each time it opens). Turned
  on, the new game (after the campaign's first step) gets the old credits added, the unlocked blueprints and the medals
  (the better grade of each), the Kaamo Club owned with the old storage plus the old ship (its mods), its equipment and
  cargo (not the story's unsaleable items) parked in it; story, map, standings and the starting ship are new.

- **Proposed playthrough rules** (#311): complete experience policies are still global preferences, not saved rule
  snapshots. The current tables, new-game draft proposal and migration/host/import requirements are documented in
  [options.md](options.md#settings-cleanup-and-final-experience-policy). No save schema is changed by this review.
