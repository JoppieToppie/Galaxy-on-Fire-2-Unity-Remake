# Main stability audit — 6–7 December 2026

**Upstream port:** This branch applies the cleanup directly to upstream main 7f99dad68 and excludes earlier unrelated fork feature changes. Fresh full upstream checks passed: 5,604 EditMode and 558 PlayMode tests, with eleven reviewed optional ignores and all 135 native orbit cases passed. See [PR #408 port validation](2026-12-07-upstream-port-validation.md). The implementation-round results below retain their original fork source fingerprint.

The release comparison, upstream report review, complete automated suites and bounded desktop-player review are complete. The validated source fingerprint is `607881e9e69d83db8fcfe160cb917d2c8bef5caeeff5d6a1a5cd654075ac99bb`.

All planned source comparisons, report triage, complete automated suites and bounded Linux player checks finished successfully. Temporary instrumentation and generated import changes were removed with the audited source fingerprint preserved. Device-specific reports remain open where the necessary hardware, save or configuration was unavailable. The validated implementation is commit 73b9f7bd5; publication to the origin fork was requested on 7 December. See the [full fix report](2026-12-07-main-stability-fix-report.md) for the source/test index, compatibility details and remaining limits.

## Scope and preservation

The baseline is origin/main `cd6bc7af2f259512cb0c3783ea5db3b20e3ca333`, including upstream/main `7f99dad68ae772ee99217f874235edace5fb0948`. The compared releases are `2026.12.02` (`7f99dad68`), `2026.11.20` (`c944b375a`) and two releases prior, `2026.11.15` (`3611fb741`). The range changes 5,726 files; no runtime C# file deletions were found. Remote refs and issue updates were refreshed during the review; the snapshot is recorded in the evidence.

Work was isolated on `codex/main-stability-cleanup`. The original `chorus-layers` checkout and its roughly 1,500 pre-existing changes were preserved. No upstream issues were closed or commented on, and no Discord posts were sent.

All 45 open non-PR upstream issues and their 98 comments were read; the full inventory contained 175 non-PR issues. The reviewed Discord scope comprises 53 forum threads, all 103 visible search-result pages for 15 November–4 December, and the separately reviewed 5–6 December interval with overlapping backfill and targeted searches. The earlier search reported 2,567 results; ten blocked results remained hidden. Overlapping counts are not added into a purported global unique total. Only selected attachments were inspected. This is release-window text coverage, not an all-time channel or all-media claim.

Sources: [upstream issues](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/issues), [releases](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/releases), [remake discussion](https://discord.com/channels/226528541368385536/1557053784461541406). Message-level links and dispositions are in the curated Discord ledgers.

## Repairs

| Area | Result |
|---|---|
| Live mod skies | The first staged change now applies without an existing preference key. Android presets choose baked skies; an explicit Live mod skies choice remains available. This addresses the reported costly live shader without enlarging mobile textures. |
| Player serialization | Explicit serialization of Netcode's internal importance multiplier, with the matching reserialized configuration asset, fixes the reproduced Linux player layout error. Existing field types, runtime initialization and network messages are unchanged. |
| Native Hull lighting | Legacy manual reflection, rim, fog, gamma-lighting and emission terms use URP 17.7's PI-normalized units. Standard renderer controls were calibrated; the global exposure and the five investigated unlit/effect shaders retain their original behavior. |
| Cubemap cache | Supported formats, dimensions, mip counts and exact block/payload lengths are validated before native allocation. All six faces are preflighted; partial uploads and temporary textures are released on failure. |
| GPU object ownership | Room pad/matte/display materials, VR panel textures/materials/quads, space-dust meshes/materials and the completed-world map sun material have explicit owners and release paths. Room replacement is covered as well as scene teardown. |
| Photo/Movie lifecycle | Cancellation and iterator disposal restore UI/FPS state once, release textures on errors and prevent capture after exit. Capture latches reset; free-look restoration tolerates a scene-destroyed camera. Global HUD callbacks unsubscribe before tool teardown. |
| Save replacement | Same-directory temporary files replace active saves, profiles, transfer bundles, speedrun records, builder undo and optimizer outputs without a preceding deletion. This does not claim power-loss/fsync durability. |
| Autosave history | Same-millisecond and backwards-clock saves retain distinct, monotonically ordered history names. Writing and parsing use the same invariant Gregorian calendar. |
| Original save conversion | Reversible bit permutations at story steps 116 and 125 preserve native progress and unknown flags. The existing private two-argument StoryRecord signature remains available. |
| Save-editor map state | System toggles and Reveal all initialize the lazy map state before editing it. Reveal/hide changes persist before the first map visit; event/mod visibility overlays retain their rules. Both missing-initialization cases were reproduced before the fix. |
| Mod export | Compression completes before the installed copy is removed; temporary files are discarded on failure and names avoid file/directory collisions. Export honors the sandbox data root. This is staged recovery, not a fully atomic multi-file transaction. |
| Mod blueprints and crew | Ship blueprint keys/investment survive remapping and reload. Crew hulls, equipment and cargo are remapped or refunded when mods disappear, preserving pilot identity/pay and surviving equipment. Refund arithmetic uses 64-bit values and saturation while retaining the public int-returning API. |
| Cached recruitment | Eligible old/cached lounges receive one normal 25% roll, with both winning and losing rolls persisted. Existing visitors/offers remain; repeated loading cannot farm that roll. |
| Shuttle pads | Dead, missing and despawned shuttles release reserved pads. Valid completed shuttles retain their intended reservation. |
| Encounter readiness | Incidental local encounters defer during combat, hacking, mining, input holds, cutscenes, launch, docking and travel. Safety is independent of the scanner's UI counter. Multiplayer authority behavior is retained. |
| Multiplayer lifecycle | A new manager owns its singleton during rapid paused rehosting. A flying handover copy does not reapply the spawn plan's initial-dead flag. Co-op event completion credits the crew once, including when the host did not participate. |
| Turret audio | Authored looped turret clips use one owned source with hold/invalid/timeout/teardown stops. Non-looping shots use bounded voices. Existing own-hull recovery and friendly-fire behavior were checked. |
| Campaign | Supernova 105 bomb timing/motion, Specter cloak and wave placement; 125 independent offsets, control handover/facing and manual undock; 154 radio-relative pauses; and 157 independent explosion/radio clocks match the reviewed native sequence. |
| Siege | The fourteen localized graphs display waves 1–5 and repair phases 1–4 using the actual wave value. |
| Mod ship race | Story 139 requirements, debug mission setup and NG+ storage resolve modded hull races through the common lookup. |
| Map camera | Near/far bounds include visible depth, overview framing respects those bounds, and centring eases map-space offsets instead of applying an unstable pixel gain. |
| UI/localization | Facility margins use supported USS properties. Five NPC-builder labels use their existing translated keys; Chinese Maxwell text retains the middle initial. Supplementary locale key parity is preserved. |

Some repaired defects predate the release window: save replacement gaps, original-save masks, map centring/depth and several ownership defects already existed at the baseline. Newer areas include Live skies after the baseline, permanent crew after 20 November, autosave history after 20 November and the 2 December save editor. Source presence and a reproduced symptom are distinguished in the evidence.

## Discussion feedback and open reproduction leads

| Discussion report | Assessment |
|---|---|
| [Encounters lock controls during combat/hacking](https://discord.com/channels/226528541368385536/1557053784461541406/1579179367177916648) | Reproduced and repaired; incidental dialogue now waits for safe player state. |
| [Mod blueprint progress disappears after reload](https://discord.com/channels/226528541368385536/1557053784461541406/1578000801580716045) | Reproduced and repaired; hidden blueprint keys now survive remapping. Already-deleted save contents cannot be reconstructed. |
| [Newest-release cubemaps](https://discord.com/channels/226528541368385536/1557053784461541406/1578023299609399317) | A native Hull lighting mismatch was reproduced and repaired. Exact mobile/device symptoms remain unverified. |
| [Map after wormhole/invasion](https://discord.com/channels/226528541368385536/1557053784461541406/1579102043518271588) | Actual station actions and bounded slow-frame checks passed; the reporter's device/input failure was not reproduced. |
| [Dialogue controls, idle hangar and FPS display](https://discord.com/channels/226528541368385536/1557053784461541406/1578125687322321010) | Recruitment repaired; current dialogue/FPS checks and desktop idle observations passed. Phone input/performance still needs device evidence. |
| [Kaamo controller scrolling](https://discord.com/channels/226528541368385536/1557053784461541406/1577925968297984000) | Bounded actual-player selection measurements passed on this desktop. They do not resolve the phone slowdown. |
| [Android economy prices](https://discord.com/channels/226528541368385536/1557053784461541406/1579174603056488570) | The screenshot consistently matches Default economy, including the faction discount; selected-save economy was not verified. Buy/trade-in differences are not proof of mixed tables. |
| [Low-end mobile white outlines](https://discord.com/channels/226528541368385536/1557053784461541406/1578745083749081168) and [HDR darkness](https://discord.com/channels/226528541368385536/1557053784461541406/1577920768832970762) | Screenshots inspected; exact device/API/display cause unresolved. An SDR browser view cannot establish HDR display luminance. |
| [Difficulty discoverability](https://discord.com/channels/226528541368385536/1557053784461541406/1579175550075797546) and [change explanations](https://discord.com/channels/226528541368385536/1557053784461541406/1578780568751964191) | Useful UX feedback around new-game rules, facilities and crew. Midgame rule restrictions are deliberate. |
| [Crew engagement distance](https://discord.com/channels/226528541368385536/1557053784461541406/1578857940343984330), [crew arbitrage](https://discord.com/channels/226528541368385536/1557053784461541406/1578774204176797828) and [duplicate hull swaps](https://discord.com/channels/226528541368385536/1557053784461541406/1578849880200318997) | Balance/feature requests retained for design review. The existing hull-storage guard prevents losing ships/upgrades. |

The normalized ledgers retain other reported issues, source-history checks, reporter-resolved settings, intentional behavior and remaining evidence needs. No Discord messages were posted.

## Features intentionally retained

Saved-game rules and the new-game flow, free Kaamo interface tools, amount-before-Mount layout, RandomEvents renaming and Unity 7's UWP absence retain their documented contracts. FXAA/post-processing controls were explicitly disabled/hidden by the maintainer; this round does not restore them. The Khador/Slipstream replacement behavior, crew booster exclusion, separate crew cargo, one-owned-hull storage constraint and fired-at missile target contract are preserved. The escape-pod IOU is an explicit zero-payout random story outcome; local sentry repair is absent in both the two-releases-prior and current candidate rules. Balance/UX requests such as crew arbitrage, mining rewards, engagement range and bulk-sale placement were recorded separately from regressions.

## Validation

| Check | Result |
|---|---|
| Complete EditMode | 5,616 passed, zero failed/skipped; 78.277523339 s. |
| Complete PlayMode | 558 passed, zero failed/inconclusive; eleven reviewed optional ignores, 569 total; 2,983.614271771 s. |
| Native Editor orbit coverage | Exactly IDs 0–134 executed and passed. |
| Focused save/map repair | Two expected failures before the fix; 102 related EditMode and 53 UI/flight checks passed afterward. |
| Interstellar flight | All thirteen cases passed with the corrected entry-pose sampling. |

Raw aggregate `Skipped:Ignored` is accepted only with the exact eleven reviewed case/reason pairs, complete counts, every other case passed, exact native orbit coverage and matching source stamps. The ignores comprise three missing external-mod fixtures, seven recording-export fixtures without configured output folders and the first-start path for a project without bundled content. Actual standalone recording is checked separately. Historical failed reports and stamps were preserved; they were not retagged or combined into a new complete pass. Derived verdicts record the exact raw XML hashes.

Fixture corrections preserve behavior and tolerances: the facing check uses an equivalent chord bound instead of numerically unstable acos; scaled-station spawn positions are inspected before native steering; and the interstellar entry pose is captured at scene load before carried flight. The controlled entry was 240,000.08 units, within ±10, then 245,056.86 after 0.25 s of flight. Runtime drive behavior and the tolerance are unchanged. UI fixtures reacquire live documents, hold scrolling for real elapsed time, isolate mods/preferences and restore session state.

The fresh Linux development build succeeded with zero build errors. Representative menu, orbit 0/27/101 and hangar 78 checks reported zero missing materials or lost shaders. At a 960×540 viewport with a 60 FPS cap, their medians were 60 FPS and 1% lows were 59–60 FPS. Completed-frame title/HUD captures, native galaxy/system maps and selected scene renders were visually inspected. The native helper's offscreen scene captures are 1600×900; performance samples and actual-screen map/HUD captures use 960×540. The first title capture catches the logo fade. Earlier doubled offscreen panel logos and a blank audit still were rejected; the temporary probe was corrected and the player rebuilt. No gameplay fix was inferred from those diagnostic artifacts.

The actual recording is 4.000 s / 120 frames at 30 FPS, H.264 960×536 from a 960×540 viewport (encoder alignment). Its three decoded review frames show scene motion and HUD; full-video black detection found zero segments. Audio mean/max were −15.2/−3.4 dB. Both completed-frame HUD style captures are nonblank and inspected.

Kaamo's three 10 s phases exercised 233 native stock types through the public selection path. Each phase measured 600 frames at a 60 FPS cap: median 16.666–16.667 ms, p99 16.795–16.853 ms. The 120 selection calls cost 23.208 ms CPU total; that phase allocated 3,074,064 bytes. All three screenshots show changing selection/details.

The private two-player run connected both peers, entered flight and redocked, with both reports OK and independent runtime-log gates passed. The run used local-mode preferences and the ordinary start-choice API inside isolated user/network/mount namespaces, with only loopback available.

The three-minute menu/hangar observations each held a 60 FPS median and 60 FPS 1% low. The menu sampled 10,800 frames with a 17.4 ms worst frame; the hangar sampled 10,795 frames with a 109.4 ms worst frame. The hitch is retained in the evidence; this does not establish hitch-free play.

The final rendering/lifetime tour executed exactly 135 native orbits (IDs 0–134) plus twelve warmed repeat transitions, then returned to hangar 78. Its resource observation lasted 1,238.48 s. All 147 one-second orbit samples measured a 30 FPS median under the 30 FPS cap; the lowest reported 1% low was 23 FPS and the largest sampled frame was 42.7 ms. These short samples do not characterize scene-loading hitches. All five final review sheets and full-size orbit 0/27/78/101/115/134 captures were inspected; their final hashes are recorded. This is free-play rendering/lifetime coverage with God Mode confined to isolated preferences, not natural campaign completion.

## Resource coordination and performance limits

All heavy Unity work used the shared lock with the other Unity chat. Scope limits were EditMode 12/14 GiB, PlayMode 9/10 GiB, build 20/22 GiB and standalone players 7/8 GiB (soft/hard), with swap disabled, two CPU cores and lowered scheduling priority. Private paired players share their bounded scope. The guard stops only this audit's scopes if host available RAM falls below 8 GiB or aggregate VRAM exceeds 18 GiB.

No resource guard fired. Across the final test/build/player stages, sampled host available RAM stayed at or above 24.182 GiB and aggregate host resident VRAM peaked at 10.338 GiB. These are host figures, distinct from this game's allocations.

The native tour's scope peaked at 1.428 GiB including its compositor and file cache. Unity's sampled RSS peaked at 952.08 MiB and its own resident VRAM at 982.82 MiB; sampled process swap was zero. The settled hangar window showed a +0.57 MiB anonymous-memory quartile change and effectively flat own VRAM (−4 KiB). The raw 95 s warmed-repeat window had +4.26 MiB RSS and +4.03 MiB VRAM quartile changes, with loading peaks; phase hints include transitions and can retain the last orbit label during the terminal station load. These bounded observations do not establish a long-duration leak-free result.

The final full PlayMode scope peaked at 7.524 GiB; the build scope peaked at 20.002 GiB, below its 22 GiB hard cap. The shared lock prevented overlapping heavy Unity jobs.

Measurements are from capped Linux development players at the recorded viewport on this shared machine. They establish bounded workflow/rendering/lifetime observations; they do not establish uncapped performance headroom or phone thermal behavior. Process-attributed GPU samples are distinguished from aggregate host VRAM. Five-second samples can miss short peaks. Editor UI fixtures change resolution, so Editor figures are not uniform runtime measurements.

## Cubemap evidence and remaining device leads

The latest and previous official APK digests were verified. All 25 native reflection cubes (150 faces) and their metadata match; six sky-star cubes also match. The 38 nebula cubes' 2048-to-1024 mobile resolution reduction was intentional. Matching lower-mip comparisons stayed nonblack with very small pixel differences; resource bindings and asteroid specular masks were checked. These findings separate payload corruption from the reproduced native Hull lighting mismatch. No speculative mobile CopyTexture/RGBA fallback was added.

Physical Android/iOS/Windows, HDR-display and VR verification remains outside these Linux results. The exact mobile cubemap/HDR reports, first-wormhole/invasion map input failure, unresponsive phone dialogue controls, phone hangar/Kaamo lag, large-hull/high-FOV camera cases and some installer/updater reports lack the necessary device/log/save/mod reproduction. Existing source fixes, reporter-resolved settings and intentional behavior are identified in the ledgers; those cases are not labelled repaired merely because desktop checks pass. The iOS-fork mining/input report is kept distinct from current main.

A source-only lead remains around two photo captures sharing a second-resolution output name; no actual rapid-shutter collision was reproduced, and explicit named-output overwrite behavior was not changed.

The content review includes earlier catalog/mission-start evidence as recorded with its own source hashes. Automated starts, graph checks, scene tours and bounded gameplay scenarios do not mean every campaign objective was naturally completed by a human.

## Integrity and reproducibility

The installed Unity asset checker inspected 28,889 files and reported zero errors. Its sixty warnings comprise 57 generated project/props files without metadata and three existing runtime/helper/package type-name warnings; the three source files are byte-identical to the baseline. The diff whitespace check passed. All thirteen supplementary locales have the same 5,158 keys, and changed JSON/event files parse.

Exactly 1,874 enumerated generated import/settings changes were restored. Six temporary test scenes with metadata and both temporary C# helpers with metadata were archived and removed (sixteen files). The audited source fingerprint, both repaired asset hashes and fourteen built-player artifact hashes remained unchanged. The five investigated effect shaders are byte-identical to the baseline; only the native Hull include carries the lighting repair.

The recorded fingerprint covers the defined audited script/test, data, localization, UI, shader and Netcode inputs. The player stamp additionally binds the repaired assets, native launcher and exact temporary instrumentation. A separate fourteen-file snapshot hashes the managed game/Netcode assemblies and serialized player assets after the first player checks; these hashes are checked again before cleanup. The native launcher hash alone does not identify changed managed code. Private preferences, whole Discord transcripts, APKs, decompressed archives and binaries are excluded from the curated evidence copy. Its manifest hashes selected raw reports, normalized ledgers, images and validation tooling under `Build/StabilityEvidence/2026-12-06`.

The installed Unity CLI, C# scripting, game-performance/.NET-performance, save-system, UI/input/camera, shader, build-pipeline and engine-resource skills guided the work. The .NET metadata/MSBuild and Unity assembly-analysis skills were used for the player serialization investigation. APIs and rendering behavior were checked against this project's Unity 7000.0.0a23/URP 17.7 rather than assuming the skills' default engine version.

For detailed chronology, failed controls, issue-by-issue triage and message links, see the preserved [investigation log](2026-12-06-main-stability-investigation-log.md) and curated evidence manifest.
