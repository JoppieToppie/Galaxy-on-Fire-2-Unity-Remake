# Historical investigation log

This is a preserved chronological record of hypotheses, failed controls, intermediate validations and pending work as it stood during the investigation. Statements of current status below are historical. For the final disposition and current validation, read [the main stability audit](2026-12-06-main-stability.md).

---

# Main stability audit — 6 December 2026

Status: the complete S5 suites are green on source `607881e9e69d83db8fcfe160cb917d2c8bef5caeeff5d6a1a5cd654075ac99bb`. EditMode passed all 5,616 cases with zero skips (78.278 s). PlayMode passed 558 cases with zero failures or inconclusive results and eleven explicitly reviewed optional ignores, 569 total (2,983.614 s). All 135 native orbit cases, IDs 0–134 exactly, executed and passed. Original raw XML/source stamps and the separate derived verdict identify this exact source. The fresh Linux player build, representative rendering, actual recording, Kaamo selection and private two-player launch/redock checks have passed. Completed-frame HUD/title screens, selected orbit/hangar/map captures and three decoded recording frames were visually inspected. The complete120-frame video decode found no black segment. Idle measurements are running; the147-load native rendering/lifetime tour and final cleanup remain pending.

## Earlier complete validation (historical baseline)

Before the Netcode serialization candidate, the complete EditMode run passed 5,616/5,616 with zero skips (77.426 s). The complete PlayMode run executed 569 cases:
558 passed, zero failed or inconclusive, and 11 optional fixtures were ignored (2,986.168 s). All 135 native orbit
cases, IDs 0–134 exactly, executed and passed. Both reports match production source hash
`00c42b5f5a94de3b2236869e4d4ab1c75628e3b262dcb990a3cd268059cbfe96`.

The runner's raw aggregate result is `Skipped:Ignored`. The original strict aggregate-word gate stopped the player
queue. After individually reviewing the 11 reasons, the gate now verifies the exact complete case counts, every
case outcome, the exact optional case/reason map, all 135 native orbits, matching raw report stamps and the current
source hash. Seven deliberately invalid reports were rejected. Raw XML and source stamps were not retagged;
`complete-suite-verdicts.json` records their SHA-256 identities and the separate verdict. Optional fixtures comprise
three external mod checks, seven recording-export runs without output folders, and the first-start path for a project
without built-in original content. Actual standalone recording is checked separately in the queued player run.

The latest affected runtime pass is 13/13, zero skips (58.087 s), including a deterministic revived-jumper handover,
co-op, paused FPS with actual document reload, right-stick scrolling and sandbox autosave reload. Earlier failed
complete reports are retained. No release-player FPS, device HDR verification or entire manual campaign completion
is claimed from these Editor results.

Additional confirmed fixes documented in the investigation log: native Hull legacy-lighting normalization under
URP 17.7's default PI exposure; missing-mod blueprint/crew remapping; 64-bit refund arithmetic; cache-header/payload
preflight; staged mod-export recovery and atomic writer replacements; completed-world map material ownership;
Siege wave labels/phase thresholds; co-op event-mission credit; looped crew-turret audio; mod Vossk story race resolution;
combat/hacking encounter readiness; and alive-state preservation for revived jumpers during handover.

## Baseline and preservation

Reviewed origin/main `cd6bc7af2f259512cb0c3783ea5db3b20e3ca333`, which includes upstream/main
`7f99dad68ae772ee99217f874235edace5fb0948`. Both remote main refs were rechecked on 6 December at 16:20 UTC.
The release comparison is latest `2026.12.02` (`7f99dad68`), previous `2026.11.20` (`c944b375a`), and two releases
prior, `2026.11.15` (`3611fb741`). The range changes 5,726 files; no deleted runtime C# files were found.

Work is isolated on `codex/main-stability-cleanup` in
`/home/duislingr/.codex/worktrees/main-stability-cleanup/Galaxy-on-Fire-2-Unity-Remake`.
The original `chorus-layers` checkout has about 1,500 pre-existing changes and has not been reset or restored.
Main and origin/main have not been changed or pushed. No upstream issue was commented on or closed.

All 45 open non-PR upstream issues and their 98 comments were read; recent closed reports were also inventoried. The API snapshot had
175 non-PR issues total. Read-only snapshots are `/tmp/gof2-issues.json`, `/tmp/gof2-releases.json` and `/tmp/gof2-open-issue-comments.json`.
Sources: [upstream issues](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues) and
[releases](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/releases).

## What changed across the releases

The fixes include both recent regressions and older stability defects. File splits were followed back to the old
Settings.cs rather than treating an absent partial file as an absent feature.

| Classification | Evidence and action |
|---|---|
| Live skies: introduced after the baseline | `1930b3db2` added the option on 15 November after the baseline tag. The 20 November Settings.cs already has the staged-value getter defect and enables the costly shader on Android's higher presets. Both are repaired here. |
| Crew: introduced after the previous release | `f73c8d036`, 29 November, adds permanent crew. Its cached-bar generation needs the migration marker and one eligible recruitment roll implemented here. |
| Autosave history: introduced after the previous release | `71856952d`, 1 December, adds history. Same-millisecond collisions, backwards-clock ordering and calendar-dependent names are repaired here. |
| Older defects, also repaired | The baseline already has the delete-before-move save/profile/mod export paths, original-save mask mismatch, pixel-based map centring, skipped invalid shuttles, capture teardown gap, delayed retired NetworkManager and unowned GPU objects. These are not labelled new release regressions. |
| Deliberate changes, preserved | Saved-game rules and the new-game flow, free Kaamo interface tools, amount-before-Mount layout, RandomEvents replacing PirateEvents, scoped experience presets and Unity 7's lack of UWP support retain their documented behavior. |

The read-only presence matrix is `release-defect-presence.json` in the evidence folder; history checks also confirm
that the completed-supernova map sun was added on 19 October (`ebfc7cecf`) and room highlight copies on 11 October
(`4ba8321ad`). Pattern presence is a source-history check, not proof that a bug manifests on every platform.
Both remote main refs were rechecked during the run and remain unchanged. Newly updated #390 and #407 are pull
requests, not new issue reports; #390's emission flags and room variants are already present in this fork.

## Confirmed behavior fixes

| Area | Failure and correction |
|---|---|
| Android skies, #404 | All Android graphics presets now choose baked mod skies. The reported Adreno 740 live shader took about 677 ms/frame. The explicit Live mod skies override remains available; an existing explicit user choice is preserved. Desktop presets are unchanged. |
| Graphics Apply | The first staged Live mod skies change was ignored while its PlayerPrefs key did not yet exist. The getter now sees the staged value. |
| Crew, #403 / #389 | Cached bars from older saves or from before enabling Crew never received a recruitment roll. Eligible bars now receive one roll, with both winning and losing results persisted. Existing offers and other visitors are preserved. |
| Autosave history | Same-millisecond saves could overwrite history, and a backwards wall clock broke ordering. Filenames now increase monotonically at their actual millisecond precision. Writing uses the same invariant Gregorian format as parsing, including on Thai-calendar locales. |
| Save slot replacement | A completed same-directory temporary file replaces the slot with one overwrite move; there is no preceding deletion window. This does not claim fsync-level durability against power loss. |
| Original-format saves | Native progress masks differ from remake masks at story steps 116 and 125. Import/export now use a reversible permutation, retaining unknown flags. The existing private StoryRecord signature is preserved for patch/reflection compatibility. |
| Shuttle docking | Dead, despawned or destroyed shuttles release their reserved port; valid completed shuttles keep it. |
| VR panels | Destroyed panel settings release the entry's full-screen render texture, material and quad. Release also destroys quads and clears crop references. |
| Hangar/bar materials | Private pad-depth, matte and Midorian-display material copies belong to their room. Rebuilding the room or unloading it destroys those GPU objects without waiting for UnloadUnusedAssets. |
| Photo/Movie teardown | Capture cancellation and iterator disposal restore UI/FPS state exactly once and prevent GPU readback after exit. Texture cleanup runs on errors. Free-look restart tolerates a scene-destroyed camera. |
| HUD teardown | Global UI/input/localization callbacks are removed before scene-owned tools are released, preventing stale HUD callbacks after an interrupted cleanup. |
| Map camera, #325 | Old-code tests reproduced centring overshoot, a sun behind the near plane and another beyond the far plane. The camera now frames visible depth bounds and eases actual map-space offsets. Three depth cases pass, including slow frames, overview and system zoom. |
| Rapid multiplayer rehost | A retiring paused NetworkManager could remain the singleton and own new spawns while not listening. A newly created manager now explicitly becomes the singleton; the controlled paused-rehost check passes. |
| Space dust | Generated mesh/material copies now belong to their field and are released on rebuild/destruction. Lifetime tests pass without an asset sweep. |
| Chinese text, #242 / #251 | Five reported NPC Mod Builder labels now use Chinese translations through their existing keys; line 2794 retains Maxwell's middle initial. Text IDs are unchanged and both JSON files parse. |
| Facility styles | Three unsupported USS :last-child selectors caused runtime warnings. Symmetric child margins retain spacing using supported selectors. |
| Default volume asset | Unity AssetDatabase repair removed four missing-script objects; serialization also discarded five already-null package-test leftovers. The final asset has nine fewer unused subassets. All 24 referenced volume components and their complete serialized blocks are byte-for-byte unchanged, including the default exposure. |

Previously converted remake JSON saves do not contain unambiguous original-format provenance. Their progress masks
cannot safely be guessed and reinterpreted. Re-importing an original save applies the corrected conversion.

## Verified campaign corrections

Compared the implementation with the checked-in native reference, especially `Reference/decompiled/native/game/LevelScript.c`
(105 around 7370–7865, 125 around 6933–7166, 154 around 3970+, and 157 around 5379+).

- 105: implosion at 9 seconds and white-out at 10 seconds count from the shot start, rather than from the bomb's
  later launch. The bomb moves through the fade. The Specter shot holds/hides the player and cloaks instantly.
  Revived waves start at 10k/15k/20k offsets, with absolute altitude. A separate lateral shift remains unverified.
- 125: ambush x/z signs are independent; x starts at 2000. Control handover clears autopilot/locks and faces the
  ambusher. Completing the hacking game leaves manual undocking available instead of forcing it immediately.
- 154: camera pauses start when the preceding radio line finishes.
- 157: the finale's explosion and radio pause have independent clocks; even a short unvoiced translation cannot
  advance past the shot before its big blast.

Progress-mask evidence: native `ModStation.c:4052`, `Status.c:4318`, and `MGame.c:389`; native station 94 is bit 4 at
116, while remake uses bit 3. At 125 the nine stations map to native bits 4,2,3,9,5,7,8,1,6 rather than remake 0..8.

## Coding and performance assessment

Applied installed Unity CLI, Unity C# scripting, performance-optimization, analyzing-dotnet-performance, save-systems,
game-ui-ux, Unity Input System, Unity build-pipeline, game-engine-resources and camera-systems guidance. C# refactoring guidance was
read; these are behavior fixes, without broad renames, assembly moves, dependency upgrades or blanket sealing.
Unity 7000.0.0a23 / URP 17.7 APIs were checked against the installed engine/package rather than assuming the skills'
Unity 6 examples apply unchanged. Runtime methods are mod-patchable, so unnecessary signature changes were avoided.

The static scan covered 985 runtime C# files (`/tmp/gof2-performance-scan.json`). Counts such as 874 LINQ-chain lines,
493 Substring uses or 586 unsealed classes are leads, not measured frame-rate bottlenecks. Only six direct frame-body
allocation/scene-scan candidates were identified; they are guarded completion, cleanup or periodic work. No speculative
FrozenDictionary, pooling or SIMD conversion was made. Confirmed GPU-object ownership leaks were fixed instead.

The native interop review applied dotnet-pinvoke guidance. Controller motion delegates HID packet handling to
JoyShockLibrary rather than parsing Bluetooth packets in C#. Its declared API was compared with the
[v3.0 native header](https://raw.githubusercontent.com/JibbSmart/JoyShockLibrary/v3.0/JoyShockLibrary/JoyShockLibrary.h):
integer device IDs, float sensor returns and explicitly one-byte C++ booleans match. The installed plugin is enabled
for Windows x64. That source review does not validate Bluetooth sensor behavior on the reporter's DualSense, and no
speculative packet-offset or native-library replacement was made.

## Test fixtures and added coverage

- Deterministic crew winning/losing rolls, old-save marker persistence, and enabling Crew later.
- Staged graphics and Android baked-sky presets, while preserving manual live-sky override.
- Save history collisions, backwards clock, invariant calendar and 20 original-format progress-mask cases.
- Invalid shuttle port release; destroyed VR panel and idempotent Release cleanup.
- Real Touchscreen dialogue Next/Close/Skip/confirmation input; persistent FPS through MainMenu/Station, pause and
  eight positions; six actual mission-56 turret shots/context actions across lead and collision options.
- Fourteen campaign timing/control regressions, room material lifetime across rebuild/unload, Movie take restart,
  scene-destroyed camera teardown followed by a menu language reload, and GPU-free capture cancellation/disposal.
- New-game fixtures now use the current difficulty/save-rule UI and assert save choices do not mutate global prefs.
- PlayMode sandboxes reset mod scan/parse/texture generations and restore mods_enabled. Tests cannot inherit personal
  mod imports into later NativeEntities worlds. PlayerCopy checks copy only their small inputs into a sandbox and
  never delete the player's shared GPU cache. Windows-only WinConsole is accounted for on Linux.
- Recording helpers explicitly render their cameras and use a normal frame in batch. Direct WaitForEndOfFrame fails
  batch UnityTests; nested yields silently stalled. Interactive recordings retain end-of-frame waiting.

## Validation evidence

Evidence directory:
`/run/media/duislingr/7ffcb807-e332-4b18-a937-f605d1a0e713/BDSP/gof2-cleanup-checks/`.

| Report | Result |
|---|---|
| regression-red.xml | Original-code regression check: 8 failures / 10, demonstrating the initial defects. |
| runtime-ui.xml | 8/8 passed: touch dialogue, FPS and real turret shots/context actions. |
| campaign-regressions.xml | Initial 10/10 campaign regressions passed. |
| scene-cleanup.xml | Expanded 21/21 passed in 47 s: 14 campaign cases, Movie/new-game/material cleanup. |
| edit-before-signature-compat.xml | Earlier full EditMode: 5,512/5,512, no skips, 118.25 s. |
| edit-final.xml | Fresh full EditMode after preserving StoryRecord signature: 5,512/5,512, no skips, 85.89 s. |
| play-final.xml | Complete run: 416 total, 378 passed, 27 failed, 11 skipped, 2,108.45 s. Follow-up fixes and reruns are in progress. |
| runtime-followup.xml | 32/32 passed, zero skips, 185.07 s: co-op/rehosting, all cruise flight cases, Kaamo input, hangar rows, FPS, map, custom drive, lighting, dust and recording containers. |
| travel-missions-followup.xml | 10/11 passed, 386.33 s: all nine planetary-travel cases and the 15 sampled bar openings passed; one own-drive fixture still bypassed the saved-rule-aware helper. |
| travel-repair.xml | 4/4 passed, 15.19 s: corrected own-drive setup and all three map depth cases after removing the obsolete average-depth field. The original failed travel XML is preserved. |
| catalog-missions-01..06.xml and catalog-missions-073-131.xml | All 131 distinct bar openings passed, checked against names in NUnit output and one frozen source hash. |
| catalog-encounters-001-025.xml / 026-050.xml | All 50 encounter openings passed in their declared Station/Space scenes; 303.87 s and 381.49 s. |
| edit-complete.xml / play-complete.xml | Fresh complete suites are queued after catalog validation; no new full PlayMode green verdict yet. |
| player-check/report.txt | Linux development-player build/render/frame-time check is gated after complete suites. |

Earlier exploratory runs were not hidden: `edit-audit.xml` had seven failures that led to fixes/fixture corrections;
`focused-green.xml` exposed the timestamp precision collision. An early PlayMode attempt exposed the Movie/HUD cleanup
cascade. Another was stopped when nested recording end-of-frame waits stalled; its logs are preserved as
`play-recording-hang*`. Neither stopped run has a passing XML verdict. The first fully headless launch crashed in GDK;
Xvfb lacked Vulkan DRI3. Host X display with GDK_BACKEND=x11 and Vulkan works.

Static asset validation last checked 28,837 files: zero errors; 60 warnings concern generated project/props files.
Final checking and removal of unrelated Unity import rewrites remain pending after the last Editor operation.

## Memory/GPU coordination

The other active BDSP chat is `01a24bc1-45ba-7062-ac17-0775c390288e`. User-authorized coordination uses
`/tmp/codex-unity-heavy.lock` to serialize heavy Editor/player work. Only this audit's own processes are stopped when
retrying. Current runs use MemoryHigh=7G, MemoryMax=8G, MemorySwapMax=0, CPUQuota=200%, nice 10 and two Unity job workers. The soft threshold was raised from 6G after measured reclaim stalls despite over 30 GiB host RAM available; the hard ceiling stayed 8G. Library was
copied using Btrfs reflinks, not shared writable cache files. Viewport is 960x540; standalone checks cap at 60 FPS.

The first large run peaked at 6.018 GiB for the Unity scope and 5.622 GiB whole-machine VRAM; minimum available RAM
was 29.309 GiB. These include Editor/test overhead and do not establish Android gameplay budgets or release FPS.
The standalone check uses isolated GOF2_DATA and XDG_CONFIG_HOME, CoreCLR/Vulkan development settings, then restores
production build settings. It is not an IL2CPP, Android, iOS or Windows shipping-build verification.

## Release-to-main surface review

Runtime changes since 2026.11.15: App 238 files (+20,948/-2,354 lines), Core 42 (+3,940/-26), Game 112
(+10,637/-2,579), Modding 75 (+5,197/-1,188), Net 127 (+7,605/-1,145), Space 253 (+17,224/-2,232).
No deleted runtime source files were found in the initial range inventory. Settings-name comparison is an inventory,
not proof that every option works: e.g. SpreadSecondaries is consumed through MultipleSecondaryMounts, and inverted
orbit properties through OrbitTurn. Preserve these aliases rather than misclassifying them as unused.

Recent closed reports were also inventoried: #387 puzzle buttons, #384 pirate loot, #377 passive timing, #367/#327
turret collision, #366 refinery freeze, #365 updater, #329 beam collection, #321 mod attribute compatibility, #315
Kaamo search, #314 turret HUD, #308 missions, #305 hangar actions, #303 sorting. Their corresponding existing test
areas are included in the full suites; a closed issue alone is not treated as verification.

### Option catalog comparison

Literal catalog constructors contain 133 IDs at the baseline and 195 on main; 73 additions and 11 absent from those
constructors. These are not eleven removed features: `capitalShips`, `cloakBay`, `derelictWrecks`, `difficulty`,
`kaamoMaxLevel`, `kaamoStacking`, `kaamoVip`, `khadorSlipstream` and `tutorialHints` moved to new-game/save/session
rules (`MainMenuNewGame`, `MainMenuSaves`, `MainMenuSessionSettings`, owner request #311); experience selection is
now `gameplayExperience`; `pirateEvents` became `randomEvents`. The new-game rules still expose the content toggles,
and old preference keys are read during rule migration. Inventory: `/tmp/gof2-option-catalog-comparison.json`.


## Upstream open-issue triage ledger

All 45 open non-PR issues were read from the API snapshot. Passing a local test does not close an Android/VR/Windows
report. No upstream issue was closed or commented on. Feature proposals remain outside this regression round.

| Issue | Assessment / next evidence |
|---|---|
| [#406](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/406) jumpFx only swaps the warp texture and the jump sound — every other documented field is inert | Consumers exist in SystemJump, GalaxyMap and wormhole arrival. Synthetic mod runtime tests pass for mesh/keyframes, hold clocks, cost/failure and standard-drive precedence; the reporter's exact converted mod and Windows backend remain unverified. |
| [#405](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/405) Graphics Bugs/Glitches | Actual Linux/AMD rendered hull comparison passes: 4,366 brighter pixels, RGB delta 127.223 with fixed camera/flash/simulation. Brightness change is documented; RTX 50 neural backend needs unavailable hardware. |
| [#404](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/404) Android: "Live mod skies" drops to ~1 FPS on Adreno 740 (Retroid Pocket 6), GPU-bound at 99% | Confirmed GPU-heavy Android preset; baked-sky defaults fixed while preserving manual override. |
| [#403](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/403) Major issues on Android: dialogue traps the player, hangar performance collapses, Show FPS is broken, and crew pilots never appear on my save | Crew migration fixed. Real touch and FPS scene tests pass; Android device/idle profiling remains. |
| [#402](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/402) [Proposal] Mission chains + DLC content pack gating the new systems | New feature / UX / distribution proposal, not a demonstrated removed or broken baseline feature. |
| [#401](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/401) [Mod Proposal / Builder UX] Turret drones as a secondary weapon — author-supplied GLB with click-placed muzzle hardpoints (rewrite of #401) | New feature / UX / distribution proposal, not a demonstrated removed or broken baseline feature. |
| [#400](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/400) [Proposal] Spider mining drones: deployable autonomous miners | New feature / UX / distribution proposal, not a demonstrated removed or broken baseline feature. |
| [#399](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/399) [Mod Proposal] Boarding: EMP a ship, solve the hacking board in flight, tow the hull home and sell it | New feature / UX / distribution proposal, not a demonstrated removed or broken baseline feature. |
| [#398](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/398) [Proposal] Ship Capture: EMP-disable → hacking minigame → tow & sell stolen ships | New feature / UX / distribution proposal, not a demonstrated removed or broken baseline feature. |
| [#397](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/397) Duplicate program opening | Single-instance policy request. Multiple clients are supported for documented local multiplayer testing; no release regression demonstrated, so that ability is preserved. |
| [#396](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/396) Questions and Suggestions | New feature / UX / distribution proposal, not a demonstrated removed or broken baseline feature. |
| [#395](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/395) Problem with the turrets | No reproduction: actual mission-56 turret/context controls pass in six lead/collision combinations. |
| [#394](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/394) Fix beam object error | Repairing damaged friendly freighters is intentional RepairBeam behavior; report lacks a distinct failing case. |
| [#393](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/393) The flame shape is wrong | Art fidelity issue; no confirmed code regression or supplied replacement square-nozzle asset. |
| [#392](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/392) A translation calculation error | Inherited original tables say 3598, 3624 and 35 years in several languages. This is a real narrative inconsistency, not a translation-only regression; changing voiced lore needs an authoritative date/recording decision. It is recorded, not silently rewritten. |
| [#389](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/389) Recruit NPC to team | Permanent crew implemented upstream; cached-save recruit availability repaired here. |
| [#386](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/386) Feature Suggestion: toggleable muzzle flash lights | Muzzle-light option implemented upstream; #405 tracks runtime appearance. |
| [#385](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/385) About the magenta issue when loading models | Requires failing iOS mod/texture fixture; Linux checks cannot validate that device backend. |
| [#382](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/382) what happened with multiplayer servers? | External server availability; no local code correction can restore another operator's server. |
| [#372](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/372) Suggestion: .7z release | New feature / UX / distribution proposal, not a demonstrated removed or broken baseline feature. |
| [#371](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/371) Game keeps crushing | Android settings crash lacks stack/device repro. Baked live-sky defaults and asset validation address confirmed paths. |
| [#369](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/369) Status bar during the game  | Immersive-system-bar handling exists, but the reporter still sees the bar on 3 December after updating. MIUI runtime behavior remains unresolved; Linux checks cannot establish a device fix. |
| [#368](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/368) "EVERSPACE 2 camera in free flight" toggle is inverted. | Positive/free-flight-only wiring confirmed in source and maintainer comment; preserve. |
| [#351](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/351) Mod Editor feature suggestion: | New feature / UX / distribution proposal, not a demonstrated removed or broken baseline feature. |
| [#334](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/334) Suggestion: Image Sharpening | Sharpening implemented upstream (NIS/RCAS/upscaler settings); preserve. |
| [#325](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/325) Suggestion: Mod Campaign Khador Drive System Restriction | Drive restrictions are implemented for jumps; the maintainer documents that direct interstellar entry into a blocked system is not covered. The reported camera-depth problem was reproduced and fixed; all three near/behind/far cases now pass, including slow-frame centring and overview framing. |
| [#323](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/323) Existing Unreasonable Design Points in the Game | New feature / UX / distribution proposal, not a demonstrated removed or broken baseline feature. |
| [#251](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/251) bug | Maintainer confirms Sell/Keep cancellation and empty-secondary docking cleanup fixed before the comparison baseline, then emergency shield shader/Mido text fixed. Source retains those fixes. Chinese line2794 initial repaired here; German line2782 recording and original-nozzle art remain asset-specific follow-ups. |
| [#250](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/250) Concept for Game DLC | New feature / UX / distribution proposal, not a demonstrated removed or broken baseline feature. |
| [#248](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/248) Flickering when opening the map | Reporter narrowed remaining Mali flicker to saves after Void gates appear, even after sun-texture/NaN guards. Current map tests do not prove that hardware-specific transient fixed; needs that saved-state/backend replay. |
| [#242](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/242) Mod Editor bug | Maintainer explains ship_NNN textures intentionally create vanilla skins. Current gizmo drags defer rebuilding until release and use a 600 ms reload debounce; status errors expire after 8 unscaled seconds. Five reported Chinese NPC UI strings repaired. Other model/nozzle cases need exact assets. |
| [#221](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/221) Cant install apk | Android installer/device compatibility; needs installer error details; cannot reproduce on Linux. |
| [#220](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/220) Suggestion: further classification of ships | New feature / UX / distribution proposal, not a demonstrated removed or broken baseline feature. |
| [#214](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/214) Yet another bug | Ore-to-cores interaction already implemented, including campaigns elsewhere; autopilot intentionally ignores collision. Missing manual-flight collision still needs build/collision-setting/platform reproduction. |
| [#208](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/208) Weapons FX custom sound effect not working on android. | Android custom-audio backend needs failing file/device fixture; preserve supported formats. |
| [#205](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/205) VR Gamebugs | VR panel GPU leak fixed. Other VR control/headset reports require headset runtime validation. |
| [#194](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/194) steamdeck | Steam Deck game-mode input needs device/compositor reproduction; virtual controller tests included. |
| [#184](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/184) Suggestion: Touchscreen mode for PC | Desktop touchscreen path covered by real injected Touchscreen test; no new feature removal. |
| [#182](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/182) Suggestion: NPC armament | NPC secondary/weapon rules already expanded upstream; current combat tests included. |
| [#172](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/172) Feature Request: Galaxy Map Guide for Weapon Blueprints, Equipment and Hidden Systems | New feature / UX / distribution proposal, not a demonstrated removed or broken baseline feature. |
| [#134](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/134) mod builder BUG | Requires exact GLB fixture; current importer and player-content tests included. |
| [#89](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/89) Bugs | Destroyed outpost texture swap fixed before baseline. Maintainer matched beam animation to native values and identified target-lock/bloom differences; a same-target/backend comparison remains needed. |
| [#41](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/41) Feature request | Android standalone VR is a feature request; no existing feature restored. |
| [#36](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/36) DualSense gyroscope | DualSense gyro needs hardware/device event reproduction. |
| [#20](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues/20) Xbox UWP issues. | UWP absent intentionally in latest release because Unity 7 alpha has no UWP build support; preserve explanation. |


## Broader validation in progress

The complete first PlayMode run exposed 27 failures. Its original XML and failures remain available; later passing
checks do not rewrite that record. Follow-up fixes distinguish actual runtime failures from changed design and fixture drift:

- Saved-game rules must be enabled after FreePlayAt resets the game. The shared fitting helper now does that, and the
  own-drive test also uses it. Free Kaamo storage tools instead depend on the independent cosmetic option
  KaamoSpecialUiFeatures; its input fixtures explicitly enable and restore that option.
- a970b0507 intentionally moved quantity before Mount on 24 November. The six row tests and shop notes follow it.
- The daily mission pool now selects bar-mission graphs, excluding encounters that need their declared scene.
- The co-op save fixture settles medals before saving, separating persistence from Normal-mode medal-toast payments.
- Sandbox teardown now follows shutdown and the menu reset before another single-player game. Production's session-ended
  guard is preserved: skipping that reset caused the following orbit to redirect back to the menu.
- The lone paused-FPS positioning failure did not recur in the focused rerun. All cruise flight cases now pass.

The old-code map reproduction had three expected failures. The depth/framing/centring fix and SpaceDust ownership
are applied and pass. A synthetic custom-drive mod exercises actual SystemJump mesh/keyframe behavior, costs,
failure/handling and standard-drive precedence. Muzzle lighting is checked against actual rendered hull pixels.

Batch Unity never dispatches WaitForEndOfFrame. Recording fixtures now feed the real Frame(session) readback/encoder
path; independent ffprobe inspection finds 149–151 frames over about 2.5 seconds, with H.264 video and AAC audio.
However, decoded batch screen pixels are black. These checks validate recording containers/readback, not the normal
player's display capture. A temporary development-player probe will record through ordinary end-of-frame capture;
its video image must be decoded and inspected before that behavior is considered verified.

All 131 bar openings and 50 scene-appropriate encounter openings passed in bounded batches. The current runner
now checks fresh complete EditMode/PlayMode suites. A CoreCLR/Vulkan Linux development build and real-player checks
are gated on those results. Each phase stops on any unexpected failure. The broader full suite includes 157 mission-select story openings as well as targeted
objective/timing tests; opening a scene is not completing every mission branch.

A secondary option-binding scan found seven apparent primitive-property leads. They resolve to nested scope state,
OrbitTurn, MultipleSecondaryMounts, BrightnessExposure, the faction session-rule mask, or a read-only preset display;
none is evidence of an inert option.

## Newest-release cubemap investigation

The user reported that cubemaps may have broken again in the newest release, with the platform unknown. This was
investigated separately from ordinary Editor checks. The fork has no published latest release; upstream's newest is
2026.12.02. The public Android APKs for that version and 2026.11.20 were downloaded for static inspection only;
neither APK was installed or executed. Both SHA-256 digests match GitHub's published asset digests.

| Check | Observed result |
|---|---|
| Newest APK | 72 Cubemap objects, readable metadata without errors; six faces and full mip chains. |
| All 25 reflections | Complete compressed face/mip payloads are byte-for-byte identical to 2026.11.20. Width, format, mip count, color-space and mip-limit metadata also match. All six decoded faces match exactly. |
| All 44 sky cubes | Six faces decode successfully; none of the 264 sampled faces is wholly black. Six star cubes remain 2048 pixels and byte-identical. The 38 nebula cubes change from 2048 to 1024 faces under the documented mobile memory cap. Matching 128-pixel mips differ by 0.135/255 on average. |
| Typed resource bindings | All 69 sky/reflection resource paths resolve to the expected named Cubemap; similarly named TextAssets do not replace the typed texture entries. |
| Runtime fallback/cache tests | Four texture-quality cases round-trip all generated/cached GPU faces and mips. A separate truncated-cache case reproduced a retained partial GPU cubemap (zero before, one after). The cleanup fix now passes all five checks, including distinct content on all six faces and every mip. |

These observations rule out missing or changed Android reflection payloads in that package comparison. They do not
establish rendering behavior on every backend, or resolve an unknown Windows/iOS/device-specific symptom.
The source contact sheet and release comparisons are in `cubemaps/` and `releases/cubemap-comparison/` under the evidence folder.

The installed reverse-engineer-anything / Unity artifact-analysis guidance was applied. REA inventories the APK
without executing it; full evidence is retained in releases/rea-open.json and rea-inspection.json, and the session
was closed. A private pinned UnityPy 1.25.4 environment decodes Unity texture data without changing project dependencies.
Its default UnityFS reader does not support this release's format-9 table: the first size/bounds guard rejected the
incorrect interpretation before decompression. The disk-streaming adapter validates all 11,584 explicit block offsets,
16-byte alignment, directory ranges and decompressed lengths; metadata then identifies Unity 7000.0.0a23 / SerializedFile 29.
The older release uses individual GUID-named assets instead; only the 69 relevant assets and their streams were extracted.
Analysis scopes use 1–2 GB RAM / one CPU and no GPU.

The first GPU test used direct compressed-cubemap AsyncGPUReadback, which this backend cannot convert. Its four
fixture failures are preserved in cubemap-cache-baseline.xml. A small test-only sampling shader corrects that fixture;
cubemap-cache-red.xml then has four passing face/mip cases and the single real cache-lifetime failure.

## Follow-ups reproduced and repaired after catalog validation

Additional source changes were applied after the catalog runs completed:

- Seven durable overwrite sites in six files: profile backups, save-folder writes/pulls, speedrun PBs, save exports,
  builder project files and optimized assets. A complete same-directory temporary file is moved with overwrite;
  empty-slot-only original-save imports retain their refusal to overwrite. Actual configured standalone, Android
  and iOS API profiles are full .NET, and the current platform reference assemblies accept the overwrite overload.
- Mod export: finish compression before deleting the installed folder/archive, clean failed staging, and find a unique
  destination even when the first ID-suffixed name belongs to another mod. Both locked-source cases reproduced
  installed-copy loss; the occupied fallback reproduced an unrelated archive being overwritten. All four repair
  cases now pass. This does not promise transaction rollback after old-mod deletion or power-loss durability.
- ModManager now honors an explicit data root for exports as well as scanning. The first export test run exposed the
  previous editor-only destination mismatch. Four identified synthetic test archives were removed only from this
  isolated worktree; their manifests, paths and hashes are recorded in owned-export-test-artifact-cleanup.json.
  The initial four-failure fixture run is preserved separately from the corrected three-failure runtime reproduction.
- Completed-supernova map: destroy its instance-owned contained-sun material when closing the map. The actual
  lifetime check failed on the old code, then all four map tests passed after repair. Map centring uses existing
  sun coordinates, avoiding a captured search predicate on every animation frame.

The Unity profile-write reproduction observed 187 missing-path reads over 512 replacements before repair (an earlier
sample saw 173). The focused durable-write/export suite now passes all 157 tests. The independent source-extracted
.NET 10 experiment also observed 259 missing-path reads over 2,048 old replacements versus zero with the overwrite
move; it is supporting filesystem evidence, separate from Unity test results.

The full PlayMode rerun now includes all 135 base-game station orbits, beyond the existing 34-system sample. Its
fresh result and the subsequent standalone checks are still pending; the previous complete PlayMode failure is
retained and must not be presented as a passing complete run.

Final cleanup will restore only the isolated checkout's enumerated import rewrites, including Linux's removal of
Windows DLSS 4 priorities, URP material migrations and generated importer metadata. Those changes are not part of the
stability patch. No Android device was connected when checked through ADB; the audit's short-lived ADB server was stopped.

## Discord bug-report review and follow-ups

The user supplied the Kaamo Club remake bug-report forum and signed in through the browser. Fifty-two unique
threads were read, including older follow-up replies; the user then stopped further expansion and asked to work
from those reports. Unopened previews are not counted as reviewed. No Discord messages, replies or reactions were
sent. A minimal URL/status ledger, without raw account/sidebar data, is retained as
`discord/reviewed-report-ledger.json` in the evidence folder.

- [Siege wave counter](https://discord.com/channels/226528541368385536/1557056643248693359/threads/1578373709851529356):
  reproduced both incorrect ordinal labels and incorrect stage thresholds. The real event interpreter counts 1..5,
  while siege content assumed 0..4. The repaired content displays 1..5 in all fourteen languages, runs scouts in waves
  1–2, stronger fighters in 3–4, the flagship only in 5, and repairs between every earlier wave. The interpreter's
  semantics are preserved. Old code: one pass/two expected failures; repair plus mission/localization checks: 234/234 pass.
- The newly added NPC-builder Chinese strings initially violated the translation tables' shared-key contract.
  All thirteen extra-language tables now contain the same five NPC labels; key parity and localization checks pass.
- Full EditMode first rerun: 5,519 of 5,522 passed, zero skips. The other two failures were 180-second timeouts in
  cold GPU-cache/HD-sky asset tests during severe memory reclaim under the initial 8 GiB limit. Both passed in an
  isolated run in 2.11 seconds with the 10 GiB Editor ceiling. The next complete run must verify the whole suite
  with adequate memory. No complete passing PlayMode result is yet claimed.
- [New job/story convoy and other reports](https://discord.com/channels/226528541368385536/1557056643248693359/threads/1577926064598949898):
  newer event jobs increment personal mission totals but omit the crew story counter that co-op step 13 uses.
  A host-not-participating, two-guest regression reproduced one completed job counting as zero. The guarded repair
  counts at the server completion boundary once per mission, including repeated jobs, and excludes failures/discards.
  Co-op, mission, bomb-arming and emergency regressions pass: 233/233, zero skips (1.87 s).
- [Crew turret audio](https://discord.com/channels/226528541368385536/1557056643248693359/threads/1578378599575068722):
  NPC-mounted turrets ignore the authored `shotLoops` flag and start a full clip per projectile. Tests for three
  turret types reproduced the missing owned loop. The repair respects the authored loop flag and uses the existing
  bounded shot-voice pool for non-loop clips. All three real-firing tests pass (5.61 s), including hold-fire, death/hide
  and source destruction. The fixture explicitly initializes wingman identity and waits for the normal first target pick.
- [T04 Android rendering](https://discord.com/channels/226528541368385536/1557056643248693359/threads/1577902352038367323):
  the supplied 16.19 MB archive contains JSON, GLB and PNG assets, without scripts. Its identity and inventory are
  retained. Both screenshots were inspected: the Windows hull has visible blue/grey detail; Android is much darker
  while the hangar stays lit. The fixture has not been installed or executed; no Android hardware result is claimed.
- [Newest cubemap screenshots](https://discord.com/channels/226528541368385536/1557056643248693359/threads/1578022444407459871)
  show strongly overbright/tinted stations, rocks and hulls. This is now a concrete runtime-rendering lead beyond the
  already checked packaged texture payloads. A later comment also reports cloak reflections. Platform/API/settings
  are not stated. The corrupt-cache GPU leak repair does not establish that this visual symptom is fixed.
- The initial cloak and four unlit-FX exposure candidates were **withdrawn after calibration**. Their early tests
  proved a chosen scaling equation, which was the wrong contract for legacy authored colours. Standard URP Unlit
  leaves its RGB unchanged by this compensation. The five production shaders have been restored to their main
  versions. Historical red/green reports remain evidence of the investigation, not proof of a shipped visual fix.
- Actual GPU calibration found the native hull's legacy reflection returns 0.6283185 for a uniform 0.2 cube at the
  migrated default, instead of the previous 0.2. Emission, fog and GoF3 emission have the same extra PI multiplier;
  native gamma lighting also receives the new BRDF's divided diffuse before its nonlinear conversion. Standard
  URP Lit and Unlit controls behave as their installed sources specify. The expanded 25-case comparison reproduced
  fourteen failures with eleven passing controls. A repair normalizes only legacy/manual terms, recovers legacy
  diffuse before the gamma calculation, and preserves standard physical lighting. All79 related rendering checks pass, zero skips(1.349s), including standardLit/Unlit controls.

The complete run after those shaders passed 5,561/5,562 EditMode checks. The sole failure was the emergency-system
fixture inheriting God Mode from the deliberately stopped PlayMode process: the untouched hull stayed at 200 because
God Mode rejects damage. The earlier full 5,542-case pass establishes the disabled flag before that interruption; only
that preference was restored, preserving every other preference byte. The fixture now explicitly disables and restores
God Mode. Complete-suite runners snapshot and restore all project PlayerPrefs around each Editor invocation, including
failed or stopped runs. The failing evidence remains separate; the next full run must pass rather than masking it.

The fresh complete EditMode rerun passes **5,562/5,562**, zero skips (129.03 s), on the then-current rendering candidates
and isolated emergency fixture. Its source stamp is retained. Complete PlayMode and actual-player checks remain pending.

Reported older fixes are cross-checked against source/tests, not closed solely on a forum reply. Examples already
covered by the full first rerun include the same-frame emergency protection regression (1/1), optional bomb-arming
behavior (8/8), existing co-op story rules (40/40), mod hull lighting contracts (15/15), and NPC turret construction
(4/4). The immediate PC nuke/EMP detonation thread corresponds to the documented original proximity fuse and the
existing opt-in arming-distance behavior; preserve that choice rather than forcing a gameplay change. A separate
single-click UI/input reproduction is not established. The alleged 200-secondary cap and the general unstable
builder report were withdrawn by their reporters. Uniform raider ship types and the combined Khador/Slipstream
functions were explicitly identified as intentional, including the user's own comment about the combined drive.

Remaining leads include actual player-hit collisions against wanted targets, cloak/exposure rendering, mission-marker
Slipstream routing, wormhole wingman survival, specific kit engine previews, platform startup/shortcut behavior and
hardware/mod combinations. Original hangar geometry omitted unseen areas; free-camera views expose those limits.
No blanket claim is made that every report is resolved.

## Remaining limits and follow-up

Automated story coverage starts every mission-select step and runs its scene; that is not a player completing all
objectives from beginning to end. Native reference comparison and targeted scene tests add deeper coverage at the
confirmed failure points. No claim is made that every possible option combination or third-party mod was exercised.

Hardware-dependent reports still need their Android/Adreno, iOS, Steam Deck, DualSense, VR or Windows/RTX fixtures.
#403's long-idle hangar behavior needs bounded resource sampling; the Linux/AMD muzzle-light check does not validate the reporter's other graphics backend.
External multiplayer server availability (#382) cannot be repaired by a local code change. No concrete failing #406
jumpFx mod was supplied: baseline/current source already consumes its documented fields, and standard/integrated
Khador drives intentionally bypass custom drive FX (docs/notes/mods.md).

Unproven leads were not turned into speculative fixes: 105's native lateral axis/magnitude, turret yaw at its pitch
limit, 139's cosmetic redock, 142's exact native missile ID, and 110's lounge/hangar choice. Co-op 157 late-arrival FX
need elapsed script-state timing to reproduce accurately; a bare event number is insufficient. A possible heist
arrival/death ordering issue needs an actual reproduction because zero hull can be normal in a hangar snapshot.

Before delivery: complete PlayMode and gated standalone checks; inspect rendering/resource evidence; remove the
temporary Editor builder and development-player probe with their metas; restore only unrelated import-generated tracked changes in this isolated
worktree; rerun static asset/diff checks; record final results and Git state here. The original dirty checkout must
remain untouched.



## Additional user-linked campaign report

The user subsequently supplied [Story step 139 rejects mod Vossk ships](https://discord.com/channels/226528541368385536/1578357562435182717), adding one explicitly requested suggestions thread to the 52 bug threads. The OP and its one reply were read. Eight isolated mod tests reproduced three defects: a race-1 mod hull with Vossk Signature was refused with 3215; debug step requirements replaced that qualifying hull with ship 42; New Game+ stored its race as 0. The repair uses the existing `Shop.RaceOfShip` at those three sites, preserving the signature requirement, Vol Noor exception and unknown-ship fallback. All eight new tests pass. Related validation: 321 passed, no failures, one conditional stock-time test skipped because the short Editor startup had not reached 30 seconds. Fresh complete validation is still required.

The price lookup already supports mod races. NPC fighter selection already passes through mod traffic/campaign hooks. Remaining direct original-table accesses in original-save export are guarded by its explicitly native-only format; they are preserved.

## Remake discussion review

The user's later request to review the open discussion channel is additional scope. The search window begins after 14 November, covering the two-release baseline. Discord reports 3,024 matching messages across 121 pages. The first fifteen chronological pages, 375 unique entries from 5–6 December, were read, followed by all search hits for bug, crash, broken, FPS, freezing, save, nonfunctional-feature, issue and problem mentions. Across those searches, 537 unique entries were read, plus surrounding conversations. This is not a complete read of all 3,024 entries. A linked, paraphrased findings ledger is retained in `discord/remake-discussion-findings.json`; whole transcripts and account/sidebar data are not copied. Selected images were inspected: prices, a save temporary file, overbright sky, Honor 6c settings and asteroid rims, and a dark HDR screenshot. The Kaamo scrolling clip was played through its 7.299-second endpoint with sampled frames inspected. The24.7783-second map clip was later replayed to its verified endpoint; sampled frames establish step32 and a30FPS cap, but not the exact input failure.

New leads include incidental dialogues during combat/hacking, crew engagement range and boosters, a duplicate-owned-hull storage constraint, hire/strip/dismiss economics, the map after the first wormhole return, and explanation of saved rules/replay saves/facility unlocks. Feature requests such as large crew fleets and missile retargeting are kept distinct from regressions. The pricing screenshot consistently matches the Default economy's Nuyang II, Cormorant (with 1% racial discount), and Dark Angel; it does not show a mixed table. The selected saved-game economy has not been established. The lower BUY amount is the documented trade-in difference.

The encounter scheduler's missing occupied-player check is reproduced: both a live hostile and docking/hacking leave `FreeForEncounter` true. The repair defers local incidental encounters during existing input/travel/mining/docking holds and active hostiles. It reuses LocalPilot's cached scene references and does not depend on the scanner's delayed/UI-only hostile count. Ordinary mission/encounter execution and multiplayer dispatch are unchanged. Focused validation passed 3/3 with no skips, including quiet-flight encounter-opening controls. The full run later exposed random raiders in the quiet-orbit fixture; the fixture now deactivates incidental hostiles through the real NPC lifecycle before the controlled test.


## Additional save defects found through discussion follow-up

The mod ship blueprint reload report led to a reproduced omission: `ModContent.ItemKey` and `ActiveItemKeys` excluded
hidden ship blueprint items (`deedAt`). Save cleanup removed their unlock and production state despite the mod remaining
active. Three new tests failed before the repair; all 66 selected blueprint/mod-save checks passed afterward. The key
lookup and save-key enumeration now include these items. Both invested materials and an already produced waiting ship
survive reload. Progress already absent from an overwritten save cannot be recovered by this correction.

Variant review found crew hulls, equipment and cargo omitted from mod-ID remapping/refunds. Four new cases reproduced
unchanged foreign IDs and missing refunds. The repair remaps crew content across devices and refunds disabled-mod
content. A missing crew hull becomes a bare Phantom, with surviving mounted gear in that pilot's hold; identity, skills
and paid time remain, while the missing hull's upgrades are cleared. The second cleanup refunds nothing again. All 76
selected crew/blueprint/mod-save checks passed afterward.

Complete EditMode validation after these changes: **5,577 passed, zero failed, zero skipped (75.512 seconds)**. Fresh
PlayMode is running on the same source fingerprint. The interrupted earlier PlayMode logs are preserved; they have no
completed NUnit result and are not counted as passes.

The Kaamo clip shows the Store inventory and action row following selection. That layout is documented intentional
behavior. A bounded standalone selection/allocation/frame-time sample is prepared for the actual player build; no
performance repair is claimed from a video without an FPS counter. The HDR screenshot is dark including its HUD, which
an SDR browser view alone cannot diagnose as an on-device HDR failure.

Four released asteroid specular maps were compared read-only: all shrink from 2048 to 1024 using ASTC 6x6, with their
nonconstant alpha masks retained (mean-alpha changes below 0.04/255). Their compressed payloads differ after resizing;
they are not byte-identical. This narrows the white-rim report but does not establish or repair its device-specific cause.

The actual multiplayer probe is prepared to run both players in one temporary unprivileged network namespace with only
loopback enabled. A preflight verified this isolation without changing the host network. No multiplayer success is
claimed before the player build and connection/launch/redock reports pass.


## Code organization and resource ownership review

Repairs retain the existing Core/Game/Space/Net/App assembly boundaries, plain save DTOs and stable serialized names.
The targeted patterns are explicit ownership and release of native textures/materials/meshes; bounded/reused sound
voices; cached scene references in eligibility checks; host-owned, once-per-completion co-op credit; stable mod keys
rather than native table indexing; and same-directory completed-file replacement. Behavior fixes are separated from
fixture corrections and intentional feature changes. No broad rename or framework modernization is included.

Further rendering verification is queued: the installed URP17.7 skybox pass explicitly sets `PRE_EXPOSE_SKY` for camera
rendering and disables it for raw environment captures. The custom sky has no corresponding variant yet. A fourteen-case
GPU fixture is drafted outside the project to compare the sky, backdrop and sky layers, including unexposed reflection
capture controls. This remains a source lead until the GPU fixture is run. Other effects must be classified by radiance,
scene-copy, attenuation and offscreen-preview use before changing their exposure math.


### Rendering calibration follow-up: do not treat exposure-response tests as appearance proof

The queued sky patch was cancelled **before any sky fixture or shader/pass change was copied into the project**. The
installed URP17.7 migration normalizes its BRDF by `1/PI` and sets fixed exposure to `-log2(PI)`. The project's default
profile now contains -1.6514962 EV; the previous release stored 0. Custom hull reflection/rim and gamma-light terms need
comparison with their previous-release equations under this migrated default. A raw reflection term subsequently scaled
by PI can explain excessive brightness despite unchanged cubemap data.

The installed standard URP Unlit path also leaves unlit RGB unchanged by pre-exposure (only its fog colour is scaled).
This means absence of a multiplier alone does not establish an unlit defect. Earlier component GPU checks establish the
chosen exposure-response equation, not preservation of the previous game's appearance. Reassess the four unlit world-FX
changes and the cloak's LDR working-space conversion against real URP Unlit and legacy reference controls before a final
rendering verdict. No whole-rendering repair is claimed. The active full PlayMode suite remains on its existing source.

The Render Graph review read the installed skill and API reference, `BackdropPass.cs`, `IRenderGraphBuilder.cs`,
`RenderGraphBuilders.cs`, URP's `ExposurePass.cs`, `DrawSkyboxPass.cs`, `DrawObjectsPass.cs`, and `ScriptableRenderer.cs`.
Matching online 7000.0 manual /17.7 xref pages were inaccessible through the browsing tool. A future backdrop exposure
read must declare the specific globally published texture with the installed public `UseGlobalTexture` API; the texture
is published either as white default or as the computed exposure. No broad global-texture retention or extra input copy
is needed. This dependency is required only if the shader repair actually begins reading the texture.

Additional discussion performance searches: read all eight lag and five memory results, plus a zero-result stutter search. These can overlap the537 unique entries and are not added to that unique count. The Nov27 MoonSharp coroutine-allocation fix is already present in main (ModScripts.RecycleCoroutine with a bounded spare pool). Nov16 reflection-memory and Nov21 docking/turn/boost lag remain historical Android leads without a device reproduction.

### Complete PlayMode follow-ups and calibrated rendering

The latest full run completed730 cases:716 passed,3 failed and11 skipped(3602.523s). Reports and source stamps are
preserved with `before-three-followups` names. Two failures assumed security3 meant zero raiders; the game correctly
allows a10% random spawn. Cruise/encounter fixtures now deliberately deactivate incidental hostiles, retaining real
navigation and controlled combat checks. The FPS-position check caught a zero-height panel during asynchronous layout;
a standalone diagnostic passed with correct1280x960 bounds. The test now waits up to2 seconds for settled geometry.
No persistent FPS production defect or full-suite pass is claimed from that isolated result. All affected test classes
are being rerun before fresh complete suites.

Affected-class follow-ups passed15/15(105.554s), zero skips. Additional station-map checks passed7/7(15.704s): actual menu action before/during/after invasion, real wormhole marker, repeated open/close at bounded slow frames, and existing map depth/material coverage. This did not reproduce the reporter’s exact device/input failure. A fresh full run starts after the final rendering and fixture changes.

### Investigation state and artifact register

Scope remains the local main cleanup, upstream issue/release comparison and user-linked Discord reports/discussion.
Discord access uses the user’s pre-existing signed-in browser session; no credentials were extracted or copied, and
no Discord posts or reactions were sent. Public release artifacts were inspected statically. Planned multiplayer
validation runs in a new user/network namespace exposing only its own loopback interface. Presence and voice are
disabled in isolated audit-player preferences; the real project preferences are restored after every Editor run.

Pending cleanup is confined to the isolated checkout: temporary StabilityPlayerBuild and StabilityRecorderProbe
scripts/metas, generated InitTestScene files, and the enumerated1,871 unrelated tracked import rewrites. The original
chorus-layers checkout remains excluded from writes. /tmp runners and ignored Build outputs are local validation
artifacts, not release content. Evidence remains in the separate gof2-cleanup-checks folder on BDSP until selected
reports/tooling are copied to ignored Build/StabilityEvidence. No commits, main ref updates or pushes yet.

Negative and withdrawn results are retained: unchanged packaged reflection payloads do not establish renderer
correctness; unlit pre-exposure candidates were withdrawn after standard-Unlit calibration; map/wanted-projectile
checks did not reproduce the device-specific complaints; crew boosters are documented as excluded. Current full
EditMode passes5,606/5,606. Full PlayMode is source-frozen and in progress. A newly identified numeric refund-overflow
path is recorded for a focused regression after this run; its prepared tests and patch remain outside Assets.

### Latest complete result and remaining follow-ups

The calibrated full PlayMode run completed733 cases:719 passed,3 failed,11 skipped(3539.198s). Preserved reports use
`calibrated-before-final-followups`. Cruise and encounter readiness now pass. Failures are handover visibility for a
Terran traffic ship, persistent use of an FPS label across layout changes, and right-stick scrolling17.524 rather than
20 units in ten frames. No complete passing PlayMode result or build gate is claimed. The other Unity chat acquired
the shared lock for its Linux build; our targeted queue waits without another Editor.

A controlled FPS document reload is being tested before changing production: native UI reload replaces the Label,
so holding the old visual element may explain the full-suite-only failure. Handover fixtures now isolate random
combat/jumper departures while retaining controlled deaths; controller input durations now use real time because
production scroll speed is in units/second. These changes still require focused and complete validation.

The new orbit enumeration incorrectly included164 mod placeholder IDs discovered before sandbox setup, in addition
to all135 native orbits. The fixture now filters native station/system counts. The old full run is not evidence of
299 real mod orbits. Seven small refund/cache-format regression cases have been installed; production arithmetic
and cache-header guards remain unmodified pending their red results. Oversized-header checks are deliberately not
installed until validation precedes native allocation.

The focused refund/cache red run confirmed all seven cases. The real save/load case kept only100 credits instead of4,500,000,100. Refund multiplication/accumulation now uses64-bit saturating arithmetic while preserving the public int return ABI; recorded mean prices widen before addition. The cache reader validates writer-supported formats, dimensions, mip counts and all six exact payload lengths before native allocation. The first green attempt caught an incorrect hardware-limit API name; it was corrected to SystemInfo.maxCubemapSize against installed7000.0a23 CoreModule documentation before rerunning. No successful compilation or green report is claimed from that aborted attempt.

The controlled FPS reload red showed oldAttached=False and liveAttached=True, confirming the test retained a detached label. The test now reacquires the live label in its geometry predicate and deliberately exercises document replacement. Production FpsCounter is unchanged. Additional earlier-discussion review identified SELL ALL CARGO placement confusion and a report that a high FOV clips the Rhino; these remain feedback/source-review leads, not confirmed repairs. Discord search also explicitly hides some results from blocked users; no account preferences were changed to reveal them.

Focused refund/cache validation passed65/65, zero skips(1.307618s). The runtime follow-up passed12/13: corrected FPS live-label/layout and time-based scroll fixtures pass, but handover still failed. Tracing identified a revived jumper whose original SpawnSpec.startsDead remained true. TrafficPlan intentionally authors jumpers dead and Traffic.UpdateOrbit revives them; NetProxy.AdoptSpec was replaying that initial-only flag when rebuilding a currently flying proxy. A deterministic authored-dead→Revive jumper reproduced the disappearance(1/1 expected red,22.745s). AdoptSpec now clears startsDead only for Flying status in its cloned spec; the original plan and wire layout remain intact. The same path is used for mission promotion. Focused green and a fresh complete suite are required. Temporary NetProxy/NpcShip diagnostic logs were removed.

Earlier chronological discussion pages1–9 added215 distinct visible entries within that pass, with overlap against the earlier537 not yet deduplicated. Search explicitly hid10 blocked-user results on page3. New direct maintainer evidence confirms FXAA/post-processing removal was intentional because of flickering artifacts and performance problems(Dec3 message1577961796030046280). No restoration is attempted. Bulk-sale placement, high-FOV Rhino visibility, custom-name/status presentation and discovery of saved-rule options remain feedback leads; no unproven product fixes are claimed.

The post-handover full EditMode run passed5,616/5,616 with no skips(77.426s); PlayMode is now source-frozen and running. A further13 older report-ledger statuses were cross-checked. Several current fixes have source and regression evidence, but exact hardware/network replays remain distinguished. Two earlier generic labels were corrected: Android pilot-name keyboard freeze has no maintainer fix in its thread, and the Nov15 Slipstream/supernova-effect thread has no reply. Neither is described as fixed.

### Complete current-source verdict

The fresh PlayMode report completed with 558 passed, zero failures and 11 reviewed optional ignores out of569; all135
native orbit cases passed. Its raw `Skipped:Ignored` aggregate is preserved. The revised audit-only gate checks exact
case counts, names/reasons of the11 optional ignores, all per-case outcomes, no failures/inconclusive results, native
coverage and source stamps. It rejects unexpected skips, incorrect reasons, incomplete counts, failed children,
failed aggregates, inconclusive reports and missing native coverage. No production test or raw report was changed
to manufacture a passing verdict. Player validation started only after this adjudication.

## Player-only Netcode serialization follow-up

The first real CoreCLR/Vulkan player exposed a startup error: NetcodeConfig read48 bytes but expected292; its script payload contained244 bytes while the runtime requested248. This was visible in the development console over the map even though the native PlayerAssetsCheck would eventually reportOK: its built-in checks cover scene/shader failures, not all startup errors. External audit runners now reject serialization and fatal runtime exception messages independently; three deliberately bad logs endingOK were rejected.

The Netcode7.1 Editor/player metadata has matching fields, attributes and access flags. A private reflink diagnostic changing only the internal importance multiplier's NonSerialized flag did not repair the error; the original DLL/source stayed unchanged. Unity7 [component serialization rules](https://docs.unity.com/en-us/engine/7000.0/manual/programming-environment/code-reload-serialization/script-serialization/rules) serialize every instance field of an ECS component even when nested in a ScriptableObject and regardless of access/NonSerialized. This explains why excluding the field is not a valid remedy.

Unity AssetDatabase.ForceReserializeAssets added m_ImportanceScalingMultiplier1000 and explicit GhostPrefabLoadingTimeout0 to NetcodeConfig.asset. All existing YAML values and all observed before/after Editor property paths/types/numeric values were unchanged. The rebuilt player nevertheless retained the292-byte payload and the same error, so asset-only reserialization is not claimed as a fix. The already downloaded2026.12.02 Android APK also contains a292-byte NetcodeConfig; that static observation is not an Android runtime reproduction.

The current candidate explicitly marks the existing internal ushort m_ImportanceScalingMultiplier with SerializeField so the player build writer includes it. No field name, type, runtime initialization or wire layout changes. It awaits a clean rebuilt-player probe, then new complete suites whose fingerprint additionally includes GhostSendSystem.cs and NetcodeConfig.asset. The older complete XML/stamps will be preserved without retagging. First-build evidence is in player-before-netcode-migration; the failed asset-only attempt is in player-after-asset-reserialization. No package fix is accepted solely on a successful BuildReport.

The explicit SerializeField candidate rebuilt NetcodeConfig to296 bytes. A short real-player menu/station run exited0, completed its report and had no serialization error; player-layout-source-probe-result.json records the result. Package code and the asset are now included in expanded fingerprint336c7995b9a24a0192b20c71ba49230137e036ebbc4fab8bbe8ecad88d84cac0. Complete suites are rerunning against that fingerprint. Earlier full reports remain unchanged in full-suites-before-netcode-serialization. The candidate build is not yet accepted as fully validated.


## Remake discussion release-window review — 7 December

Read all 103 search-result pages for `in:remake_discussion after:2026-11-14 before:2026-12-05`,
covering the November 15 baseline through December 4, plus the separately reviewed December 5–6 interval and its
overlapping chronological backfill. The earlier search reported 2,567 results. Ten blocked results remained hidden;
account preferences were not changed. Counts from overlapping targeted searches are not added to that total.
Only selected attachments were inspected, so this is complete text coverage of that release window, not all-media
coverage or an all-time channel audit. No Discord message, reaction or reply was sent.

Relevant reports and current disposition:

| Discussion lead | Evidence / disposition |
|---|---|
| [Valkyrie test turret not firing](https://discord.com/channels/226528541368385536/1557053784461541406/1575717169638019163) | Reported November 26; disabling lead targeting worked for the reporter, and a contributor acknowledged the regression. Current real firing tests cover lead/collision combinations and mission-56 turret interaction. This does not claim the exact reporter save was replayed. |
| [Builder models fail after reopening](https://discord.com/channels/226528541368385536/1557053784461541406/1574075197483655320) | Upstream PR #378 merged November 28 (`f9d112433`), including `5a204db2e` and `d0bd77e47`, guards project revisions, async loading and stale kit completions. Those guards remain in current `ModShips.cs`. Seven optimizer tests pass in the new complete EditMode run. No exact original mod file was supplied. |
| [Repeated formation lookups](https://discord.com/channels/226528541368385536/1557053784461541406/1574071657109258331) | Current `NpcShipDogfight.FormationSlot` retains a leader/index and rechecks every 1,000 ms; it does not scan every fighter every frame. This remaining periodic work has not been proven a current frame-time bottleneck. |
| [Language setting unavailable on Android](https://discord.com/channels/226528541368385536/1557053784461541406/1573718382396710933) | Text language remains selectable via main-menu language buttons and the in-game Language choice. Language removal is not present in current source. Android selector/device behavior remains unverified. |
| [Camera-cutout option ineffective](https://discord.com/channels/226528541368385536/1557053784461541406/1573594504798404662) | Current source supports clear/mirrored/full-screen safe areas (`1e86c0dbe`); all five ScreenCutout tests pass. No physical phone safe-area proof is claimed. |
| [Changed mod scripts and Refresh](https://discord.com/channels/226528541368385536/1557053784461541406/1572036308480692308) | Refresh scans and rebuilds; changed scripts remain blocked until the mod is turned off/on and approved. The UI explains this. Auto-approving changed scripts is not a bug fix. All 25 ModScript tests pass. |
| [Converted original save lacks Kaamo vendors](https://discord.com/channels/226528541368385536/1557053784461541406/1571528297429602385) | Original station stocks intentionally import without agents so the next docking regenerates the bar. Original-format/read-write and transfer suites pass (12 and 26 cases), and 40 Kaamo cases pass; the specific save was unavailable, so its exact vendor complaint remains unproven. |
| [Drive mounting / Slipstream unlock](https://discord.com/channels/226528541368385536/1557053784461541406/1572456314653904957) | Preserve documented device-kind behavior: Slipstream II also performs normal Khador jumps. Five mod-drive tests pass; do not restore a second drive requirement from an uncertain user reply. |
| [Original HUD buttons too small](https://discord.com/channels/226528541368385536/1557053784461541406/1571523670663364720) | Existing upstream HUD sizing/scoping retained; real built-player HUD screenshots are queued. No actual Android touch-size validation yet. |
| [Older mobile reflection cost](https://discord.com/channels/226528541368385536/1557053784461541406/1571896208581206029) | Historical November 16 request to reduce reflection dimensions. Latest APK already uses the inspected 128-pixel reflection faces; those payloads match the prior release. Do not restore larger cubes from the old discussion. |

Other feedback includes direct mouse aiming, automatic framing for large mod ships, integrated-module tooling, bulk cargo
sale placement, multiplayer/faction economy, racing, point defense, voice work and more campaign content. These are
feature/mod requests, with some already implemented upstream, rather than evidence of removed functionality. Historical
Android installer reports lack package-manager logs; claims about vendors, corruption or security software are not
established diagnoses. The November 28 multiplayer outage was explained as a service-plan limit and subsequently
reported restored; it does not prove a current client regression.


## Full Netcode validation follow-up — resource and numerical checks

The first S1 full PlayMode run (`336c7995...`) completed with 553 passed, five failed and eleven optional ignores
(3,472.701 seconds). All raw reports, source stamps, logs and resource samples were copied to
`full-suites-netcode-first-validation` and `play-netcode-before-pressure-and-fixture-review`. Its preceding complete
EditMode run passed all 5,616 cases in 77.068 seconds. Neither result was retagged.

Failures were the ambush facing assertion (0.019782 degrees against 0.01), cruise activation's five-second wait,
step48's four-times station-scale NPC check, and 180-second timeouts at story157 and the faction-bounty session.
During final teardown the Editor spent92.2% of measured CPU time in the kernel, with about29.7GiB host RAM available,
2.6million memory.high events and no memory.max/OOM events. Raising only that scope from7/8GiB to9/10GiB let it
write its failed report17.9seconds later. No test timeout was increased.

A first focused filter accidentally excluded the two parameterized cases; its three-case XML is retained as such.
The corrected exact filter ran all five:5/5passed, zero skips,49.884seconds, with9/10GiB from startup. This is focused
evidence, not a replacement for a complete pass. No production geometry, cruise or world-event change was made from
those transient outcomes.

A single-precision parallel-vector control produced the exact same0.019782340-degree angle while the normalized
direction error was zero (`facing-precision-control.json`). The ambush test now compares squared chord length against
`(2sin(0.01degrees/2))^2`, keeping its angular tolerance while avoiding acos precision loss near zero. That fixture-only
change defines S2 (`2a1f8c6990fbcd0aab91899aad21950d250736753557757db445f6b3bac44eb3`). New complete EditMode and
PlayMode checks are queued with12/14GiB and9/10GiB Editor budgets respectively. Actual players retain7/8GiB limits;
build-only work retains20/22GiB. All use the shared lock, CPU200%, nice10, two workers, no swap and the existing host
RAM/total-VRAM watchdog. The S2 pipeline requires a fresh successful build and all downstream player checks; no S1
build stamp is relabelled as S2.

The source fingerprint covers runtime/test C# and assembly definitions, selected JSON/event/UI/shader inputs,
GhostSendSystem.cs and NetcodeConfig.asset. Player stamps additionally verify DefaultVolumeProfile.asset and the
executable SHA. This is an audit-input gate, not a claim of a hermetic, byte-reproducible build.


## 7 December: scaled-station assertion diagnosis

The S2 complete PlayMode run finished with 557 passes, one failure and eleven optional ignores. Its single failure was `StationScaleFlightTests.StoryStepAtFourTimes(25)` (Void station, NPC Raider 9/8). The earlier facing, cruise and two timeout cases passed. Raw reports and original source stamps are preserved under `full-suites-s2-before-station-sample-review`; none were retagged.

A temporary diagnostic loaded steps 25 and 48 at both 1x and 4x for twenty seeds, observing all eligible ships immediately after loading and after four seconds: 640 observations. None had a mapped spawn inside the station when its original spawn was outside. The old assertion nevertheless failed after four seconds for a living flying escort at step 48 at **both 1x and 4x**. `NpcShip.Avoid` turns and advances a ship instead of immediately pushing it out of collision volumes. This proves the old after-flight assertion does not isolate the spawn-map invariant. The exact unseeded step-25 trajectory was not reproduced; no new production station-scale defect is claimed.

The fixture now pauses simulation before loading, checks actual NPC Setup transforms, restores the prior time scale, runs the same four-second flight smoke and checks the player again. Authored original overlaps retain their existing exemption. No ship is excluded by death/visibility and no collision tolerance is widened. The temporary diagnostic script and metadata were archived and removed before freezing S3. Evidence: `scale-overlap-diagnostic.tsv`, `station-scale-diagnostic-verdict.json` and `scale-overlap-diagnostic-v2.xml`.


The first pause-fixture attempt was rejected: Navigation owns and reapplies `Time.timeScale`, so 43 fixtures correctly failed the explicit zero-time-scale guard. Its complete raw output and source are preserved in `spawn-pause-first-attempt`. The corrected fixture uses `SceneManager.sceneLoaded` to set the existing `Navigation.PauseMenuOpen` control after Awake and before Update, unregisters the callback in a finally block and restores the previous pause/time state. Production Navigation is unchanged.


## 7 December: save-editor map state before first map visit

S3 completed in3,003.047s with557 passes, one failure and eleven optional ignores. Its only failure was `SaveEditorPlayTests.WarningThenRowsEditTheGameAndTheNextSaveKeepsThem`, at the assertion of loaded system visibility. The production editor guarded its getter/setter against a null `Session.SystemVisible` but never initialized it, so a toggle silently did nothing when Debug was opened before a star-map visit. Its older EditMode test explicitly initialized the map first, masking the defect. Both initial and edited visibility could therefore depend on unrelated prior UI/game actions. S3 raw evidence is preserved in `full-suites-s3-before-save-editor-review`.

The existing SaveEditor EditMode case now starts with a null visibility cache and tests a genuinely hidden system, including saving both reveal and hide changes. The existing PlayMode case also forces the valid pre-map state and asserts the edit immediately before saving. A variant check found `Cheats.RevealAllSystems` similarly returned early on a null map. Both deterministic EditMode tests failed before the runtime fix (`save-map-initialization-red.xml`,2/2 expected failures in0.475s).

The save editor now initializes the map through `GalaxyMap.Visibility(db)` before building its map rows; Reveal all initializes through the same API before writing the persistent base visibility. Neither writes into the temporary Effective visibility copy, so event/mod visibility overlays retain their rules. Existing public signatures and test counts remain unchanged. Save editor was introduced on2December (`674e7dfd6`), while the Reveal-all null no-op also exists in the15November baseline. Focused102EditMode and53PlayMode checks precede another complete run; the actual-player stages remain gated behind it.


## 7 December: interstellar entry-pose sampling

S4 finished with 557 passes, one failure and eleven optional ignores in 3,003.021 seconds. Every prior station-scale, save-editor and other failure case passed. The remaining failure, `InterstellarFlightTests.TheDriveFliesOutOfTheVoid`, expected an initial radius of 240,000 ±10 units but observed 240,022.765625. Raw S4 reports, logs, resource samples and original source stamps are preserved under `full-suites-s4-before-interstellar-arrival-review`.

Production `SpaceLevel` positions the ship through `InterstellarSpace.StartPose`, then deliberately carries speed into the new scene. The coroutine could resume after a flight update. A controlled diagnostic sampled the actual scene-loaded position before Update, then deliberately let flight continue for 0.25 seconds: entry radius 240,000.08 units, observed radius 245,056.86 units, and 252.83855 Unity metres travelled. The old radius assertion failed as expected; this isolates sampling time rather than a placement defect.

The fixture now records the actual new scene's position and system origin in `SceneManager.sceneLoaded`, unregisters its callback in a finally block, and retains the original ±10-unit assertion. Subsequent autopilot flight and system-arrival checks are unchanged. The diagnostic delay and environment output were removed before freezing S5. Evidence: `void-entry-sampling-red.xml`, `void-entry-sampling.tsv`, `void-entry-sampling-proof.json`, and the archived diagnostic source. The complete interstellar class (13 cases) precedes fresh complete suites. No production drive behavior was changed.


## S5 complete-suite result

The corrected interstellar class passed all thirteen cases with zero skips (100.291 s). The subsequent complete EditMode run passed 5,616/5,616 with zero skips (78.277523339 s). Complete PlayMode passed 558, failed zero and ignored exactly the eleven reviewed optional fixtures (569 total, 2,983.614271771 s). All native orbit IDs 0–134 executed and passed. `complete-suite-verdicts.json` records the raw XML hashes and separate current-source verdict; historical raw reports/stamps were not changed. The exact current fingerprint is `607881e9e69d83db8fcfe160cb917d2c8bef5caeeff5d6a1a5cd654075ac99bb`.

The fresh build is gated behind those complete results. Its stamp also records the two repaired asset hashes, executable hash and exact temporary player-instrumentation hashes, checked before and after compilation. Final cleanup will archive those helpers and verify their hashes against the built player before removing them. The log checker now additionally rejects generic unhandled exception headings; seven further negative controls ending in OK were rejected while the real clean startup probe was accepted (`expanded-log-gate-proof.json`).
