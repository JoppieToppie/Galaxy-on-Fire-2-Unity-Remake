# Upstream stability cleanup port — PR #408

[Upstream draft PR #408](https://github.com/JoppieToppie/Galaxy-on-Fire-2-Unity-Remake/pull/408) applies the cleanup directly to upstream main **7f99dad68ae772ee99217f874235edace5fb0948**. The tested runtime/test commit is **7037d096234465b716d7781486ba3f65255a7828**; the follow-up documenting these results changes documentation only.

## Scope and preservation

The PR ports implementation 73b9f7bd5 and full report 0d3f148a1 while excluding the earlier fork feature delta across 90 paths. The 74 paths untouched by this cleanup are absent; the 16 overlapping paths retain upstream context plus the cleanup edits. The fork's main branch and original dirty chorus-layers checkout were preserved.

Patch comparison verified 131 non-overlapping fix-file blobs identical to the validated fork implementation and the exact added/removed cleanup line sequences in all sixteen overlapping files. The remaining adaptations are the map test controls and validation documentation.

## Port adjustments

The upstream map does not expose the fork-only StarMapMapScene player-check API. StarMapDepthTests therefore keeps readiness, close and instant-view controls inside the fixture using the existing reflection helpers. It calls the real SetOverview/UpdateCamera path and actual system builder. No custom map-scene feature or runtime diagnostic API was imported. Assertions and tolerances remain intact.

All five NPC-builder localization repair keys are retained in all thirteen upstream supplementary locales. Their keysets match at **5,157 keys**. The one-key difference from the fork is its pre-existing modsLoadingIcons feature key.

## Fresh upstream validation

Both full suites passed on source fingerprint **8a6d0ee65410c7e462e97363f619ff2b44f0b01e5eb2c860f8f840de07aa4bd9**.

| Check | Result |
|---|---|
| C# compilation | Zero compiler errors |
| Full EditMode | 5,604 passed, zero failures/skips; 76.320 s |
| Full PlayMode | 558 passed, zero failures/inconclusive; eleven reviewed optional ignores, 569 total; 3004.466 s |
| Native orbit cases | Exactly IDs 0–134 executed and passed |
| Complete test inventory | Matches the prior fork inventory except the twelve identified earlier fork-only EditMode feature cases |
| Final asset/GUID scan | 28,832 files, zero errors; sixty reviewed warnings |
| Generated-file cleanup | 1,855 enumerated Unity-generated changes restored; source fingerprint unchanged |
| Locale and document integrity | All thirteen locale keysets agree; source/document links and diff whitespace checked |

The twelve absent EditMode cases belong to earlier fork-only map-scene, material-variant and room-particle features. No cleanup regression case was removed. PlayMode's exact eleven optional case/reason pairs were reviewed and matched; raw reports and source stamps were preserved.

The asset-check warnings are 57 generated project/props files without metadata and three existing type-name warnings. Those three source files are unchanged from upstream main.

### Raw report identities

| Report | SHA-256 |
|---|---|
| edit-complete.xml | 00be6a54a08db87108190340155c5a45ce61933e2753ae88d7cf5665a97624e5 |
| play-complete.xml | 36fb36bc827e57a6dd3c42884bcd98f0596cf0d980ca84cdebe67b2b4a16f856 |

The local ignored evidence bundle is **Build/StabilityEvidence/upstream-pr-408**. It includes the complete raw XML/source stamps, exact test-inventory and patch-preservation comparisons, cleanup record, asset scan, resource observations and validation tooling. Its manifest records file hashes. Private preferences and full logs/transcripts are not published.

## Resource coordination

Fresh checks used the shared Unity lock, two CPU cores, lowered priority and disabled scope swap. EditMode had 12/14 GiB soft/hard caps and PlayMode 9/10 GiB. The guard stopped only this audit's scopes below 8 GiB host available RAM or above 18 GiB aggregate VRAM.

No guard fired. EditMode scope peak was 11.603 GiB; PlayMode scope peak was 7.194 GiB. Across these two runs, sampled host available RAM stayed at or above 27.196 GiB and host aggregate VRAM peaked at 10.422 GiB. Host totals, scope memory and Unity's own runtime allocations are different measures.

Both Editors and the resource guard exited. Subsequent cleanup/reporting used no Unity workload, allowing the other project to take the heavy-work lock.

## Earlier fork validation and remaining limits

The original implementation-round report remains tied to fingerprint 607881e9e69d83db8fcfe160cb917d2c8bef5caeeff5d6a1a5cd654075ac99bb: 5,616 EditMode passes, 558 PlayMode passes with eleven reviewed optional ignores, plus actual Linux rendering, recording, Kaamo, private multiplayer, idle and 135-orbit + twelve-repeat player checks. Those reports are not relabelled as runs on this upstream-based tree.

No standalone player was rebuilt from this upstream port. Physical Android/iOS/Windows, HDR-display and VR verification remain outside these checks. The exact mobile cubemap/HDR, phone input/slowdown and other device-specific reports remain reproduction leads. The PR is submitted as a draft for upstream review.

See the [full fix report](2026-12-07-main-stability-fix-report.md), [validation audit](2026-12-06-main-stability.md) and explicitly historical [investigation log](2026-12-06-main-stability-investigation-log.md).
