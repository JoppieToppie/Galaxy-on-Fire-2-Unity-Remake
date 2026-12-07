# Upstream stability cleanup port

This branch starts at upstream main 7f99dad68ae772ee99217f874235edace5fb0948. It ports implementation 73b9f7bd5 and full report 0d3f148a1 without the fork's 90 earlier changed paths. The fork main remains unchanged.

The original implementation-round full suites, actual-player checks and resource observations are preserved with their original source fingerprint. They are not relabelled as a run on this upstream-based tree.

## Port adjustments

- Keep all production fixes from the implementation commit. Three-way application preserves upstream's map implementation and locale content.
- Keep map readiness, close and instant-view controls inside StarMapDepthTests using the existing reflection fixture helpers. This avoids importing the fork-only StarMapMapScene API and its unrelated custom-map feature.
- Preserve every original assertion and tolerance. The overview helper calls the real SetOverview/UpdateCamera path, then samples the completed animation state; the system helper builds the actual production system view.

## Fresh validation

Fresh upstream-based EditMode and PlayMode checks are pending. The upstream PR remains a draft while this validation is incomplete. No fresh upstream-based standalone player, physical mobile, HDR-display or VR validation is claimed.
