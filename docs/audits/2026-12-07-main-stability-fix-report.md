# Full fix report — main stability cleanup

**Upstream port:** This branch applies the cleanup directly to upstream main 7f99dad68 and excludes earlier unrelated fork feature changes. Fresh full upstream checks passed: 5,604 EditMode and 558 PlayMode tests, with eleven reviewed optional ignores and all 135 native orbit cases passed. See [PR #408 port validation](2026-12-07-upstream-port-validation.md). The implementation-round results below retain their original fork source fingerprint.

Implementation: [73b9f7bd5](https://github.com/DuIslingr/Galaxy-on-Fire-2-Unity-Remake/commit/73b9f7bd5b5897c4b88e879a2acc4210d26bf7fd)

Reviewed base: cd6bc7af2f259512cb0c3783ea5db3b20e3ca333

Engine: Unity 7000.0.0a23, URP 17.7, CoreCLR

Validated source fingerprint: 607881e9e69d83db8fcfe160cb917d2c8bef5caeeff5d6a1a5cd654075ac99bb

This document records the implemented fixes, how they were checked, compatibility constraints and unresolved reports. The implementation changes 149 source, asset, test and audit paths: 4,167 insertions and 407 deletions. The publication follow-up changes documentation only.

The release comparison covers 2026.12.02, 2026.11.20 and 2026.11.15. It reviewed 5,726 changed files, all 45 open non-PR upstream issues and 98 comments, 53 Discord forum threads, and the release-window remake discussion. Discussion coverage includes all 103 visible search pages for 15 November–4 December and the separately reviewed 5–6 December interval. Ten blocked search results were hidden; only selected attachments were inspected.

The work includes recent regressions and older defects. Live skies appeared after the November baseline; permanent crew followed 20 November; autosave history followed 20 November; the save editor arrived on 2 December. Save replacement gaps, original-save masks, several resource-ownership defects and map-camera problems already existed earlier. No runtime C# file deletions were found in the compared release range.

For the complete evidence narrative and message links, see the [validation audit](2026-12-06-main-stability.md). The [historical investigation log](2026-12-06-main-stability-investigation-log.md) preserves intermediate failures and discarded hypotheses.

## Full fix register

Entries below group implementation changes. Source links lead to the final files; named tests are regression coverage, supplemented by the complete suites and actual-player checks described later.

### Rendering and resource ownership

#### F01 — Live mod skies and staged settings

**Before:** A first staged Live mod skies choice could be ignored when no saved preference existed. Android presets could select the costly live shader.

**Fixed:** Read staged values immediately. Android presets select the baked sky while preserving an explicit live-sky override and existing mobile texture limits.

**Source:** [SettingsGraphics.cs](../../Assets/Scripts/Runtime/Game/SettingsGraphics.cs).

**Checked by:** [SettingsTests.cs](../../Assets/Scripts/Tests/EditMode/Interface/SettingsTests.cs).

#### F02 — Native Hull lighting after the URP migration

**Before:** Legacy manual reflection, rim, fog and emission used lighting units from before the URP 17.7 PI normalization, producing a reproduced brightness mismatch.

**Fixed:** Normalize only legacy manual terms by INV_PI and recover diffuse units before nonlinear gamma lighting. Keep global exposure and the five investigated unlit/effect shaders at baseline behavior.

**Source:** [HullForwardPass.hlsl](../../Assets/Shaders/HullForwardPass.hlsl).

**Checked by:** [LegacyLightingCalibrationTests.cs](../../Assets/Scripts/Tests/EditMode/Flight/LegacyLightingCalibrationTests.cs), [MuzzleLightingTests.cs](../../Assets/Scripts/Tests/PlayMode/MuzzleLightingTests.cs), [CloakExposureTests.cs](../../Assets/Scripts/Tests/EditMode/Flight/CloakExposureTests.cs), [WorldFxExposureTests.cs](../../Assets/Scripts/Tests/EditMode/Flight/WorldFxExposureTests.cs).

#### F03 — Cubemap cache header and payload validation

**Before:** Malformed dimensions, formats, mip counts or short face data could reach native texture allocation/upload.

**Fixed:** Validate supported writer formats, GPU dimension limits, legal mip counts and exact full block/payload lengths for all six faces before allocating the cubemap.

**Source:** [OriginalSkies.cs](../../Assets/Scripts/Runtime/Space/Content/OriginalSkies.cs).

**Checked by:** [SkyCubemapCacheTests.cs](../../Assets/Scripts/Tests/EditMode/Data/SkyCubemapCacheTests.cs).

#### F04 — Cubemap failure cleanup and quality limits

**Before:** A failed cache upload could leave partially constructed GPU objects; face/mip behavior needed coverage under texture-quality limits.

**Fixed:** Destroy partial native textures on failure and preserve the full cached face/mip content across quality limits.

**Source:** [OriginalSkies.cs](../../Assets/Scripts/Runtime/Space/Content/OriginalSkies.cs).

**Checked by:** [SkyCubemapCacheTests.cs](../../Assets/Scripts/Tests/EditMode/Data/SkyCubemapCacheTests.cs).

#### F05 — Station room material ownership

**Before:** Cloned pad, matte and display materials could outlive their room, including replacements within the same scene.

**Fixed:** Register private materials with a room-owned component and destroy them when that room is destroyed. Cover room replacement as well as complete scene teardown.

**Source:** [StationRoomMaterials.cs](../../Assets/Scripts/Runtime/Space/World/StationRoomMaterials.cs), [StationLevel.cs](../../Assets/Scripts/Runtime/Space/World/StationLevel.cs), [StationLevelInteriors.cs](../../Assets/Scripts/Runtime/Space/World/StationLevelInteriors.cs), [StationLevelDepthOfField.cs](../../Assets/Scripts/Runtime/Space/World/StationLevelDepthOfField.cs).

**Checked by:** [StationMaterialLifetimeTests.cs](../../Assets/Scripts/Tests/PlayMode/StationMaterialLifetimeTests.cs).

#### F06 — Space-dust meshes and materials

**Before:** Rebuilding or destroying a dust field could retain its private mesh/material allocations.

**Fixed:** Give the field explicit cleanup for its own GPU objects, including rebuilds, while retaining shared assets.

**Source:** [SpaceDust.cs](../../Assets/Scripts/Runtime/Space/World/SpaceDust.cs).

**Checked by:** [SpaceDustLifetimeTests.cs](../../Assets/Scripts/Tests/PlayMode/SpaceDustLifetimeTests.cs).

#### F07 — VR panel resources

**Before:** Panel render textures, materials, meshes/quads and cropped screenshot resources needed reliable release paths.

**Fixed:** Release owned panel resources and temporary capture/crop objects during replacement and teardown.

**Source:** [VrPanels.cs](../../Assets/Scripts/Runtime/App/Vr/VrPanels.cs).

**Checked by:** [VrPanelsTests.cs](../../Assets/Scripts/Tests/EditMode/Interface/VrPanelsTests.cs).

#### F08 — Completed-world map sun material

**Before:** The material copied for the contained-supernova sun could survive map teardown.

**Fixed:** Destroy the map-owned contained-sun copy alongside its other private materials.

**Source:** [StarMap.cs](../../Assets/Scripts/Runtime/App/UI/StarMap.cs).

**Checked by:** [StarMapDepthTests.cs](../../Assets/Scripts/Tests/PlayMode/StarMapDepthTests.cs).

#### F09 — Default Volume orphan objects

**Before:** The profile contained unreferenced serialized objects, including four missing-script objects.

**Fixed:** Remove nine orphan blocks: four missing-script objects and five already-null test leftovers. Preserve the profile and all 24 referenced component blocks byte-for-byte.

**Source:** [DefaultVolumeProfile.asset](../../Assets/Settings/DefaultVolumeProfile.asset).

**Evidence:** Asset/GUID scan, preserved-component hash comparison and fresh player startup; see the validation audit.

### Capture and lifecycle safety

#### F10 — Photo capture cancellation

**Before:** A suspended capture could continue after exit or restore stale overlay/FPS state when its iterator was disposed.

**Fixed:** Use a capture generation and an idempotent restoration action. Cancel on exit; check validity after suspension points and restore state in finally.

**Source:** [PhotoTools.cs](../../Assets/Scripts/Runtime/App/UI/PhotoTools.cs).

**Checked by:** [PhotoCaptureLifetimeTests.cs](../../Assets/Scripts/Tests/EditMode/Interface/PhotoCaptureLifetimeTests.cs), [MovieModeFlightTests.cs](../../Assets/Scripts/Tests/PlayMode/MovieModeFlightTests.cs).

#### F11 — Capture textures, latches and free camera

**Before:** Exceptions during crop/capture or a scene-destroyed camera could retain textures or leave the capture state latched.

**Fixed:** Release original/cropped textures on errors, reset Photo/Movie capture latches and tolerate camera destruction during free-look restoration.

**Source:** [PhotoTools.cs](../../Assets/Scripts/Runtime/App/UI/PhotoTools.cs), [PhotoMode.cs](../../Assets/Scripts/Runtime/App/UI/PhotoMode.cs), [MovieMode.cs](../../Assets/Scripts/Runtime/App/UI/MovieMode.cs).

**Checked by:** [PhotoCaptureLifetimeTests.cs](../../Assets/Scripts/Tests/EditMode/Interface/PhotoCaptureLifetimeTests.cs), [MovieModeFlightTests.cs](../../Assets/Scripts/Tests/PlayMode/MovieModeFlightTests.cs), [ScreenRecorderTests.cs](../../Assets/Scripts/Tests/PlayMode/ScreenRecorderTests.cs).

#### F12 — HUD global callback teardown

**Before:** A tool teardown failure could prevent global callback unsubscription, retaining the HUD and allowing callbacks into stale scene objects.

**Fixed:** Unregister UI reload, input, localization, lock and dampener callbacks before releasing scene-owned tools.

**Source:** [FlightHud.cs](../../Assets/Scripts/Runtime/App/UI/FlightHud.cs).

**Checked by:** [MovieModeFlightTests.cs](../../Assets/Scripts/Tests/PlayMode/MovieModeFlightTests.cs), [StabilityOverlayTests.cs](../../Assets/Scripts/Tests/PlayMode/StabilityOverlayTests.cs).

### Save reliability and compatibility

#### F13 — Active save replacement

**Before:** Deleting the active slot before moving its temporary replacement left a gap where the slot did not exist.

**Fixed:** Write the sibling temporary file and replace the destination with the overwrite move operation on the same filesystem.

**Source:** [SaveGame.cs](../../Assets/Scripts/Runtime/Game/SaveGame.cs).

**Checked by:** [SaveGameTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/SaveGameTests.cs).

#### F14 — Other local file replacements

**Before:** The same delete-before-move gap existed in several profile, transfer, synchronization and builder writers.

**Fixed:** Use overwrite replacement for save-folder writes/pulls, save transfer, speedrun records, network profiles, builder undo and optimizer output.

**Source:** [SaveFolder.cs](../../Assets/Scripts/Runtime/Game/SaveFolder.cs), [SaveTransfer.cs](../../Assets/Scripts/Runtime/Game/SaveTransfer.cs), [Speedrun.cs](../../Assets/Scripts/Runtime/Game/Speedrun.cs), [NetProfiles.cs](../../Assets/Scripts/Runtime/Net/Multiplayer/NetProfiles.cs), [ModProjectUndo.cs](../../Assets/Scripts/Runtime/Modding/Builder/ModProjectUndo.cs), [ModOptimizer.cs](../../Assets/Scripts/Runtime/Modding/Builder/ModOptimizer.cs).

**Checked by:** [AtomicProfileWriteTests.cs](../../Assets/Scripts/Tests/EditMode/Multiplayer/AtomicProfileWriteTests.cs), [SaveGameTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/SaveGameTests.cs), [ModExportRecoveryTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/ModExportRecoveryTests.cs).

#### F15 — Autosave history collisions and calendar

**Before:** Saves in the same millisecond or after a clock reversal could overwrite history; culture-dependent dates could disagree with parsing.

**Fixed:** Keep millisecond filenames monotonically increasing, copy without overwrite and format/parse with the invariant Gregorian calendar.

**Source:** [SaveGame.cs](../../Assets/Scripts/Runtime/Game/SaveGame.cs).

**Checked by:** [SaveGameTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/SaveGameTests.cs).

#### F16 — Original-save story step 116

**Before:** Native and remake progress used different positions for two bar-completion bits.

**Fixed:** Apply the reversible bit-3/bit-4 permutation on import and export while retaining unknown bits.

**Source:** [OriginalSaveConvert.cs](../../Assets/Scripts/Runtime/Game/OriginalSaveConvert.cs).

**Checked by:** [OriginalSaveTransferTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/OriginalSaveTransferTests.cs).

#### F17 — Original-save story step 125

**Before:** Freighter/decoy progress bits had different numbering and ordering in native and remake saves.

**Fixed:** Apply the reversible ten-bit permutation in both directions, preserve high/unknown flags and retain the existing private two-argument StoryRecord signature.

**Source:** [OriginalSaveConvert.cs](../../Assets/Scripts/Runtime/Game/OriginalSaveConvert.cs).

**Checked by:** [OriginalSaveTransferTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/OriginalSaveTransferTests.cs).

#### F18 — Map edits before the first map visit

**Before:** Save-editor system toggles and Reveal all could operate on uninitialized lazy visibility state and fail to persist the requested change.

**Fixed:** Initialize base visibility before editing. Preserve event/mod visibility overlays and verify both reveal and hide through save/load.

**Source:** [CheatsCatalogSave.cs](../../Assets/Scripts/Runtime/App/UI/CheatsCatalogSave.cs), [Cheats.cs](../../Assets/Scripts/Runtime/Game/Cheats.cs).

**Checked by:** [SaveEditorTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/SaveEditorTests.cs), [CheatsTests.cs](../../Assets/Scripts/Tests/EditMode/Economy/CheatsTests.cs), [SaveEditorPlayTests.cs](../../Assets/Scripts/Tests/PlayMode/SaveEditorPlayTests.cs).

### Mods and content migration

#### F19 — Hidden ship-blueprint keys

**Before:** Hidden deed/blueprint items were absent from active item-key recording, so reload/remapping could discard active-mod blueprint progress or queued products.

**Fixed:** Include deed keys in ItemKey and ActiveItemKeys so the save can resolve the same active blueprint after reload.

**Source:** [ModContentNumbering.cs](../../Assets/Scripts/Runtime/Modding/ModContentNumbering.cs).

**Checked by:** [ModBlueprintsTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/ModBlueprintsTests.cs).

#### F20 — Crew equipment, cargo and hull remapping

**Before:** Crew-owned mod items and hulls were not covered fully when mods were removed or item/ship indices changed.

**Fixed:** Remap surviving crew possessions. Refund missing content, move surviving equipment to cargo when a hull disappears and preserve pilot identity/pay.

**Source:** [ModSaves.cs](../../Assets/Scripts/Runtime/Modding/ModSaves.cs).

**Checked by:** [ModSavesTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/ModSavesTests.cs).

#### F21 — Refund overflow

**Before:** Item price averaging and missing-mod refund multiplication/accumulation could overflow 32-bit arithmetic.

**Fixed:** Widen before averaging/multiplication, accumulate and credit with 64-bit saturation, and retain the public int return with a capped compatibility value.

**Source:** [ModSaves.cs](../../Assets/Scripts/Runtime/Modding/ModSaves.cs).

**Checked by:** [ModSavesTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/ModSavesTests.cs).

#### F22 — Failed export recovery

**Before:** Builder export removed the installed mod before source compression completed.

**Fixed:** Finish compression into a unique temporary file before removing the installed copy; discard temporary data on failure. This improves staged recovery without claiming a fully atomic multi-file transaction.

**Source:** [ModProjectImportExport.cs](../../Assets/Scripts/Runtime/Modding/Builder/ModProjectImportExport.cs).

**Checked by:** [ModExportRecoveryTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/ModExportRecoveryTests.cs).

#### F23 — Export name collisions

**Before:** The first fallback archive name could collide with another file or directory.

**Fixed:** Search successive names and check archive-path and extensionless-directory collisions before the final move.

**Source:** [ModProjectImportExport.cs](../../Assets/Scripts/Runtime/Modding/Builder/ModProjectImportExport.cs).

**Checked by:** [ModExportRecoveryTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/ModExportRecoveryTests.cs).

#### F24 — Explicit sandbox data roots

**Before:** An explicit game-data override could still export to the normal Editor mod folder.

**Fixed:** Use the override-associated user mod folder for exports as well as reads.

**Source:** [ModManager.cs](../../Assets/Scripts/Runtime/Modding/ModManager.cs).

**Checked by:** [ModExportRecoveryTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/ModExportRecoveryTests.cs), [ModScriptTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/ModScriptTests.cs).

#### F25 — Modded Vossk hull race lookup

**Before:** Native-array-only race checks could misclassify modded hulls in story 139, debug mission setup or New Game Plus storage.

**Fixed:** Use the common ship-race lookup for those paths while preserving the native story exception.

**Source:** [Story.cs](../../Assets/Scripts/Runtime/Game/Story.cs), [StoryMissionSelect.cs](../../Assets/Scripts/Runtime/Game/StoryMissionSelect.cs), [NewGamePlus.cs](../../Assets/Scripts/Runtime/Game/NewGamePlus.cs).

**Checked by:** [ModStoryRaceTests.cs](../../Assets/Scripts/Tests/EditMode/SavesMods/ModStoryRaceTests.cs).

### Gameplay and multiplayer

#### F26 — Recruitment in cached lounges

**Before:** Old/cached station lounges generated before crew eligibility could remain without their normal recruitment opportunity.

**Fixed:** Give an eligible cached lounge one normal 25% roll. Persist winning and losing rolls, preserve saved visitors and existing offers, and keep normal campaign/Kaamo exclusions.

**Source:** [AgentGenerator.cs](../../Assets/Scripts/Runtime/Game/AgentGenerator.cs), [Inventory.cs](../../Assets/Scripts/Runtime/Game/Inventory.cs), [Shop.cs](../../Assets/Scripts/Runtime/Game/Shop.cs).

**Checked by:** [CrewTests.cs](../../Assets/Scripts/Tests/EditMode/Story/CrewTests.cs).

#### F27 — Destroyed shuttle pad reservations

**Before:** A dead, missing or despawned shuttle could stop updating before releasing its reserved dock pad.

**Fixed:** Free its current reservation and clear dock state. Valid finished shuttles retain their intended reservation.

**Source:** [ShuttleRoutes.cs](../../Assets/Scripts/Runtime/Space/World/ShuttleRoutes.cs).

**Checked by:** [SpacePointsTests.cs](../../Assets/Scripts/Tests/EditMode/Universe/SpacePointsTests.cs).

#### F28 — Incidental encounter readiness

**Before:** Incidental dialogue could interrupt combat or hacking and lock controls while the player was still vulnerable.

**Fixed:** Gate local encounters on real player/scene readiness: combat, hacking/docking, mining, input holds, cutscenes, launch and travel. Use live hostile state rather than the scanner UI counter.

**Source:** [LocalPilot.cs](../../Assets/Scripts/Runtime/Net/Events/LocalPilot.cs), [EventRunnerEncounters.cs](../../Assets/Scripts/Runtime/Net/Events/EventRunnerEncounters.cs).

**Checked by:** [EncounterReadinessTests.cs](../../Assets/Scripts/Tests/PlayMode/EncounterReadinessTests.cs), [BaseEncounterPlayTests.cs](../../Assets/Scripts/Tests/PlayMode/BaseEncounterPlayTests.cs).

#### F29 — Paused rapid rehosting singleton

**Before:** A replacement NetworkManager could lose singleton ownership while the retired manager awaited destruction during paused rehosting.

**Fixed:** Assign singleton ownership to the new manager during the transition.

**Source:** [NetGame.cs](../../Assets/Scripts/Runtime/Net/Multiplayer/NetGame.cs).

**Checked by:** [CoopSessionTests.cs](../../Assets/Scripts/Tests/PlayMode/CoopSessionTests.cs).

#### F30 — Revived ship handover

**Before:** A flying network handover clone could inherit the spawn plan initial-dead flag after the original ship had been revived.

**Fixed:** Clear startsDead for the flying copy while leaving the original authored plan unchanged.

**Source:** [NetProxy.cs](../../Assets/Scripts/Runtime/Net/Multiplayer/NetProxy.cs).

**Checked by:** [MultiplayerHandOverTests.cs](../../Assets/Scripts/Tests/PlayMode/MultiplayerHandOverTests.cs).

#### F31 — Co-op event completion credit

**Before:** Crew credit could be omitted when a co-op event completed without the host participating.

**Fixed:** Credit the crew once on completion, preserving repeat-completion protection.

**Source:** [EventMissions.cs](../../Assets/Scripts/Runtime/Net/Events/EventMissions.cs).

**Checked by:** [CoopCampaignTests.cs](../../Assets/Scripts/Tests/EditMode/Multiplayer/CoopCampaignTests.cs).

#### F32 — Looped NPC/crew turret audio

**Before:** Authored loop clips could be layered as a fresh sound for every projectile.

**Fixed:** Use one owned looping AudioSource with invalid/hold/timeout/teardown stops and the existing 500 ms tail; route non-looping shots through bounded voices.

**Source:** [NpcMountedTurrets.cs](../../Assets/Scripts/Runtime/Space/World/NpcMountedTurrets.cs).

**Checked by:** [CrewTurretAudioTests.cs](../../Assets/Scripts/Tests/PlayMode/CrewTurretAudioTests.cs).

### Campaign sequences

#### F33 — Supernova 105 bomb and Specters

**Before:** Bomb timing/motion, fade continuation, Specter cloak/visibility and respawn offsets diverged from the reviewed native sequence.

**Fixed:** Use the shot clock for the nine/ten-second events, keep the bomb moving until deletion, hold/hide the player during the Specter shot, and correct wave placement.

**Source:** [SupernovaLevels.cs](../../Assets/Scripts/Runtime/Space/World/SupernovaLevels.cs), [SupernovaLevelsBomb.cs](../../Assets/Scripts/Runtime/Space/World/SupernovaLevelsBomb.cs).

**Checked by:** [CampaignStabilityTests.cs](../../Assets/Scripts/Tests/PlayMode/CampaignStabilityTests.cs).

#### F34 — Supernova 125 ambush and hacking exit

**Before:** Ambush offsets shared signs; handover could retain autopilot/facing, and finishing the hack could force undocking.

**Fixed:** Use independent offset signs, clear autopilot and face the ambushers at handover, then leave manual undocking to the player.

**Source:** [SupernovaLevelsBomb.cs](../../Assets/Scripts/Runtime/Space/World/SupernovaLevelsBomb.cs).

**Checked by:** [CampaignStabilityTests.cs](../../Assets/Scripts/Tests/PlayMode/CampaignStabilityTests.cs).

#### F35 — Supernova 154 radio-relative waits

**Before:** Pauses could run from the shot start rather than from the end of the relevant radio line.

**Fixed:** Start the affected pauses after the radio finishes.

**Source:** [SupernovaLevelsFinale.cs](../../Assets/Scripts/Runtime/Space/World/SupernovaLevelsFinale.cs).

**Checked by:** [CampaignStabilityTests.cs](../../Assets/Scripts/Tests/PlayMode/CampaignStabilityTests.cs).

#### F36 — Supernova 157 independent clocks

**Before:** Explosion and dialogue timing shared a clock in a way that could advance the finale incorrectly.

**Fixed:** Keep the blast clock advancing independently and wait for the dialogue-relative delay and blast threshold before the beam transition.

**Source:** [SupernovaLevelsFinale.cs](../../Assets/Scripts/Runtime/Space/World/SupernovaLevelsFinale.cs).

**Checked by:** [CampaignStabilityTests.cs](../../Assets/Scripts/Tests/PlayMode/CampaignStabilityTests.cs).

#### F37 — Siege wave and repair labels

**Before:** Wave display and repair phase thresholds did not consistently match the actual wave state.

**Fixed:** Use waves 1–5 and repair phases 1–4 throughout the fourteen localized graph variants.

**Source:** [siege_breakers.gof2mission.bytes](../../Assets/Resources/GoF2Base/events/siege_breakers.gof2mission.bytes).

**Checked by:** [SiegeMissionTests.cs](../../Assets/Scripts/Tests/EditMode/Events/SiegeMissionTests.cs).

### Map, UI and localization

#### F38 — Map depth, overview and centring

**Before:** Average-depth bounds and pixel-gain centring could clip distant systems or destabilize movement on deep mod maps.

**Fixed:** Track near/far visible depths, frame from the nearest depth, extend the far plane and ease map-space offsets.

**Source:** [StarMap.cs](../../Assets/Scripts/Runtime/App/UI/StarMap.cs), [StarMapScene.cs](../../Assets/Scripts/Runtime/App/UI/StarMapScene.cs).

**Checked by:** [StarMapDepthTests.cs](../../Assets/Scripts/Tests/PlayMode/StarMapDepthTests.cs), [MouseDragInputTests.cs](../../Assets/Scripts/Tests/PlayMode/MouseDragInputTests.cs).

#### F39 — Facility spacing

**Before:** Unsupported last-child styling made the intended row-edge spacing unreliable in UI Toolkit.

**Fixed:** Use supported symmetric child margins with compensating container margins for tier, choice and action rows.

**Source:** [Facility.uss](../../Assets/UI/Station/Facility.uss).

**Evidence:** Complete UI/PlayMode validation and runtime log review.

#### F40 — NPC builder translations

**Before:** Five NPC-ship builder labels fell back to English in supplementary locales.

**Fixed:** Add mbNpcShips, mbNoNpcShips, mbNewNpcShip, mbChangeNpcShip and mbPickNpcShip in all thirteen supplementary locale files.

**Source:** [GoF2Localization](../../Assets/Resources/GoF2Localization).

**Evidence:** All thirteen locale keysets match at 5,158 keys; JSON syntax and complete suites pass.

#### F41 — Chinese hero name

**Before:** Chinese Maxwell text omitted the middle initial.

**Fixed:** Retain the canonical middle initial in the localized text.

**Source:** [text_zh.json](../../Assets/Localization/text_zh.json).

**Evidence:** Localized JSON review and complete suites.

### Unity player compatibility

#### F42 — NetcodeConfig serialized layout

**Before:** The actual Linux player reported a NetcodeConfig serialized layout mismatch. Asset-only reserialization did not resolve it.

**Fixed:** Explicitly serialize the internal importance multiplier and reserialize the matching configuration. Preserve existing field values, initialization and network messages.

**Source:** [GhostSendSystem.cs](../../Packages/com.unity.netcode/Runtime/Snapshot/GhostSendSystem.cs), [NetcodeConfig.asset](../../Assets/NetcodeConfig.asset).

**Evidence:** Fresh Linux build/startup, independent runtime error gate and two actual local players connecting, launching and redocking. Android runtime behavior remains unverified.

## Cubemap findings and the scope of the lighting fix

The native Hull lighting error was reproduced with GPU controls: a raw 0.2 reflection value became approximately 0.628 at the migrated default exposure. The repair converts legacy manual terms into URP 17.7 lighting units, retaining the expected legacy result after exposure. Standard Lit/Unlit controls and related rendering checks were included. The final implementation changes HullForwardPass.hlsl; the five investigated Cloak/unlit/effect shaders retain baseline behavior.

Official latest/previous APK digests were verified. All 25 reflection cubemaps, their 150 faces and metadata matched. Six sky-star cubes also matched. The 38 nebula cubes were intentionally reduced from 2048 to 1024 on mobile; matching lower mips remained nonblack with very small differences. Resource bindings and four asteroid specular masks were checked.

These results establish a specific Hull lighting defect and cache robustness repairs. The exact Honor 6c white-outline, newest-release mobile cubemap and HDR-display reports were not reproduced on physical devices. No speculative uncompressed/RGBA fallback or larger mobile texture allocation was added.

## Validation results

| Check | Result |
|---|---|
| Complete EditMode | 5,616 passed; zero failed or skipped; 78.278 s |
| Complete PlayMode | 558 passed; zero failed/inconclusive; 11 reviewed optional ignores; 569 total; 2,983.614 s |
| Native Editor orbit coverage | Exactly IDs 0–134 executed and passed |
| Save/map initialization | Two expected failures before repair; 102 related EditMode and 53 UI/flight checks passed afterward |
| Interstellar flight | All thirteen cases passed after correcting entry-pose sampling |
| Fresh Linux player | Build succeeded; representative orbit/menu/hangar rendering had zero missing materials or lost shaders |
| Native player tour | All 135 native orbits plus 12 warmed repeat transitions passed, then returned to hangar 78 |
| Actual multiplayer | Two isolated local players connected, launched and redocked; both reports and independent runtime-log gates passed |
| Actual recording | 4.000 s, 120 frames, 30 FPS H.264, 960×536 from a 960×540 viewport; three decoded frames inspected; no full-video black segment detected |
| Kaamo selection | Three 10 s phases, 233 native stock types, 120 public selection calls; all phases passed |
| Idle menu/hangar | Three minutes each; 60 FPS median and 60 FPS 1% low in both samples |
| Final asset/GUID scan | 28,889 files; zero errors; 60 reviewed warnings |
| Localization | Thirteen supplementary locale files, identical 5,158-key sets; changed JSON/event files parse |

The eleven ignores are reviewed fixture conditions: three missing external-mod fixtures, seven recording-export fixtures without output folders, and the first-start path for a project without bundled content. Their exact case/reason pairs, full case counts, all passed cases and exact native-orbit IDs are checked by the evidence gate. The raw aggregate Skipped:Ignored was not silently treated as a blanket pass.

The final orbit tour ran at a 960×540 viewport with a 30 FPS cap. Each one-second orbit sample had a 30 FPS median; the lowest reported 1% low was 23 FPS and the largest sampled frame was 42.7 ms. Those short samples do not characterize loading hitches. All five final contact sheets and selected full-size orbit 0/27/78/101/115/134 captures were reviewed.

Representative 60 FPS player checks had medians of 60 FPS and 1% lows of 59–60 FPS. Kaamo's 600 frames per phase measured 16.666–16.667 ms medians and 16.795–16.853 ms p99; selection calls cost 23.208 ms CPU total and the selection phase allocated 3,074,064 bytes. These are capped desktop observations, not phone or uncapped-headroom measurements.

The menu idle sample's worst frame was 17.4 ms. The hangar sample had a 109.4 ms worst frame despite its 60 FPS median/1% low. That hitch is retained in the evidence.

Native helper offscreen scene captures are 1600×900. Actual-screen map/HUD captures and performance samples use the 960×540 viewport. Earlier doubled offscreen panel logos and a blank audit still were rejected; the temporary capture probe was corrected and the player rebuilt. No gameplay repair was inferred from those diagnostic artifacts.

## Memory, GPU and machine safety

Heavy Unity work shared a lock with the other Unity chat. Jobs used lowered scheduling priority, a two-core CPU quota, bounded memory scopes, disabled scope swap and capped player rendering.

| Stage | Soft/hard memory cap |
|---|---|
| EditMode | 12/14 GiB |
| PlayMode | 9/10 GiB |
| Build | 20/22 GiB |
| Actual players | 7/8 GiB; paired players share the scope |

A guard stopped only this audit's scopes if host available RAM fell below 8 GiB or aggregate VRAM exceeded 18 GiB. No guard fired. Across the final stages, sampled host available RAM stayed at or above 24.182 GiB and aggregate host resident VRAM peaked at 10.338 GiB.

The 1,238.48 s native tour's scope peaked at 1.428 GiB including compositor/file cache. Unity's sampled RSS peaked at 952.08 MiB and its own resident VRAM at 982.82 MiB; sampled process swap was zero. The full PlayMode scope peaked at 7.524 GiB and the build scope at 20.002 GiB.

The settled hangar window had a +0.57 MiB anonymous-memory quartile change and effectively flat own VRAM. The raw 95 s warmed-repeat window had +4.26 MiB RSS and +4.03 MiB VRAM quartile changes, including loading peaks; phase hints can lag during the final station load. Five-second samples may miss short peaks. These runs provide bounded lifetime observations and do not establish long-duration leak-free behavior or phone thermal performance.

All audit Unity/player scopes had exited at handoff. The publication/documentation follow-up starts no Unity workload.

## Coding and compatibility decisions

- Runtime-created Unity objects have explicit owners. Shared assets are retained; private room, map, dust, VR and capture resources release on their owner's lifetime.
- Capture cancellation, iterator disposal and scene teardown restore state through idempotent cleanup and finally blocks. Global event callbacks unsubscribe before fallible tool teardown.
- Lazy persistent state is initialized before edits; temporary effective visibility overlays are not written back as permanent base state.
- Currency calculations widen before arithmetic and use saturation at supported limits. Existing public int-returning callers keep their contract.
- Save replacement keeps the temporary file beside its destination. This closes the delete-before-move gap without claiming fsync/power-loss durability.
- Original-save translations use reversible bit permutations and retain unknown bits.
- Mod export improves recovery through staging; it is not presented as an atomic transaction over all files.
- Native campaign timing uses the correct independent clocks. Player control and manual-undocking behavior follow the reviewed native contract.
- The embedded Netcode field receives an explicit serialization attribute and matching asset data. Network message formats and existing field types are preserved.
- Engine APIs and rendering units were checked against this project's Unity 7/URP version rather than assuming the installed skills' Unity 6 defaults.

## Test and harness corrections

Several changes repair test setup or observation rather than game behavior:

| Fixture area | Correction |
|---|---|
| FPS display | Reacquire the live UI document after reload; preserve production counter behavior |
| Stick scrolling | Hold input for actual elapsed time; retain the existing 900 units/s production speed |
| Saved-game rules | Apply intended fixture settings after NewGame/FreePlay resets; set medals/quantities before the operations that persist or consume them |
| Scaled station spawns | Inspect setup transforms before native steering; retain later flight/player-clearance and error checks |
| Interstellar arrival | Capture the scene-loaded entry pose before carried flight; preserve the original ±10 tolerance and runtime drive behavior |
| Facing | Use the equivalent chord bound for the existing 0.01-degree limit instead of an unstable acos result near parallel vectors |
| Isolation | Restore preferences/session/mod state, use private data roots and apply platform-correct console expectations |
| Standalone capture | Validate actual completed-frame screenshots and decoded video independently of Editor-only recording fixtures |
| Multiplayer audit | Use private loopback namespaces, local-mode preferences and the ordinary ChooseStart API; do not change the intentional new-game picker |
| Runtime logs | Reject serialization/layout and unhandled exception errors independently of a helper report ending in OK |

Historical failed XML reports and source stamps remain intact. Derived verdicts identify their raw hashes; earlier successful runs were not retagged for later source revisions.

## Intended behavior preserved

The cleanup retains saved-game rules/new-game setup, the free Kaamo interface tools, amount-before-Mount layout, RandomEvents renaming and Unity 7 UWP absence. The maintainer's explicit FXAA/post-processing control removals were not reversed.

The following feedback remains a design or compatibility matter: crew booster exclusion, separate crew cargo, one-owned-hull storage limits, the Khador/Slipstream replacement, each homing shot retaining its fired-at target, crew engagement range/arbitrage, mining rewards and bulk-sale placement. Debug mission starts remain nonsaving test games. The escape-pod IOU is an authored random zero-payout result. Local sentry repair was absent in both the historical and current beam candidate rules.

## Unresolved reports and remaining limits

| Report | Disposition / evidence still needed |
|---|---|
| Exact mobile cubemap/white-outline/HDR symptoms | Physical device, graphics API/display setup and matching reproduction |
| Map input after first wormhole/void invasion | Matching save and input/device path; bounded station action and slow-frame checks passed |
| Phone dialogue Continue/Skip failure | Exact phone/input state; current control fixtures passed |
| Phone idle hangar/Kaamo slowdown | Device profiling and thermal/driver reproduction; desktop capped checks passed |
| Android economy screenshot | Screenshot consistently matches Default economy; selected-save economy was not verified |
| Large-hull/high-FOV camera | Exact hull, FOV, camera settings and reproduction |
| Android installer/updater reports | Exact package/version and platform installer logs |
| iOS fork mining/input switch report | Separate fork/device issue; not established as current-main regression |
| Rapid photo names | Source-only same-second filename collision lead; actual rapid-shutter collision not reproduced |

Some defects predate this release window, and some older reports were already fixed in main or resolved by settings. Complete issue/thread dispositions and direct discussion links are retained in the validation audit, investigation log and normalized ledgers.

Already-deleted blueprint progress cannot be reconstructed if it is absent from the save. Previously converted original-save JSON lacks reliable original-format provenance for automatic retrospective repair. New import/export operations use the corrected mappings.

Physical Android/iOS/Windows, HDR-display and VR runtime verification were not performed. Automated mission starts, graph checks, free-play orbit tours and bounded campaign scenarios do not mean every campaign objective was naturally completed by a human.

## Evidence, preservation and publication

The original chorus-layers checkout and its pre-existing changes were preserved. Work was isolated on codex/main-stability-cleanup and the validated implementation was fast-forwarded onto local main. The user's publication request targets the origin fork, not the upstream author's repository. No issue was closed/commented on and no Discord message was posted.

Exactly 1,874 enumerated generated import/settings changes were restored. Six temporary test scenes with metadata and two temporary C# helpers with metadata were archived and removed. The audited source fingerprint and repaired asset hashes remained unchanged. The final asset check's 60 warnings comprise 57 generated project/props metadata warnings and three existing type-name warnings whose source files are byte-identical to baseline.

The local ignored evidence bundle is Build/StabilityEvidence/2026-12-06/manifest.json with 227 hashed selected files at completion of the implementation round. It includes raw tests/stamps, normalized discussion/forum ledgers, reviewed images, recording analysis, resource samples/trends, cleanup/integrity records and exact validation tooling. Its supplemental fourteen-file artifact snapshot covers managed game/Netcode assemblies and serialized player data. The fingerprint is a defined input subset, not a hermetic byte-reproducible build claim.

Private preferences, whole Discord transcripts, account data, APKs, decompressed release archives and game binaries are excluded from the curated evidence copy. The evidence bundle remains ignored locally; the fix report, validation audit, historical investigation log, source changes and regression tests are tracked in Git.
