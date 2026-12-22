# WTR-01 planner water controls

[Working state](../WORKING_STATE.md) | Status: in-progress

- Handoff schema: 1
- Handoff ID: 2026-12-21-2035-codex-wtr-01-planner-water-controls
- Owner: Codex
- Branch: BevBranch
- Baseline commit: e21db141
- Date: 2026-12-21
- Supersedes: none

## Summary

The [WTR-01](https://trello.com/c/AhPFXox7) planner now lets a player choose
and preview seeded water before launching. The opening simulation uses the
previewed settings. Scenario assets retain ownership of wrapping.

## Changes

- Add scenario-default, dry, pond, lake, river, and island choices to the
  Expedition Planner. Expose basin size, river width and direction, and the seed.
- Show the opening map, land and shore counts, and actionable validation when
  the selection cannot launch. Bounded islands require a bounded scenario.
- Carry the launch override through simulation preparation without changing
  authored scenario assets. Route rivers along playable coasts on shaped maps
  when a straight channel would be clipped.
- Add deterministic generation, topology, planner, and profile launch tests.

## Decisions and assumptions

- The scenario owns wrapping under the [VS-A1 decision](2026-12-21-1524-codex-vs-a1-scenario-owned-water-topology.md).
- The current planner offers Five Species Sandbox as its bounded scenario.
  Forest Edge remains wrapped. Water choices apply to the launch only.
- Shore uses the existing grass visual family during this proof.

## Validation

- Three graphical planner and profile-to-Journey checks passed at 1920×1080.
  [Results](../../artifacts/visual-evidence-20261221-203347/PlayMode-results.xml) ·
  [River preview](../../artifacts/visual-evidence-20261221-203347/planner-water-river.png) ·
  [Bounded island preview](../../artifacts/visual-evidence-20261221-203347/planner-water-island.png) ·
  [Forest Edge river](../../artifacts/visual-evidence-20261221-203347/planner-river-journey.png)
- The portable Batch self-test passed, including procedural water JSON replay.
- Full clean Unity suites passed with 947 EditMode and 139 PlayMode tests,
  zero failures, and 1 and 7 skipped respectively.
  [EditMode](../../artifacts/unity-tests-20261221-203420/EditMode-results.xml) ·
  [PlayMode](../../artifacts/unity-tests-20261221-203420/PlayMode-results.xml)

## Risks and incomplete work

- Dedicated shore artwork and final land/shore transition review remain open.
- The planner's current bounded choice is the sandbox. A bounded Forest Edge
  scenario would need its own authored scenario and Journey configuration.

## Next useful step

Review the shore transition at gameplay scale and author a distinct shore
family. Keep production scenario defaults unchanged until the art is reviewed.
