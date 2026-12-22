# VS-A1 water and wrapping review

[Working state](../WORKING_STATE.md) | Status: topology decision pending

- Handoff schema: 1
- Handoff ID: 2026-12-21-vs-a1-water-topology-review
- Owner: Codex
- Branch: BevBranch
- Baseline commit: c6a19d86e7978283b32737af03fb2321d6552656
- Date: 2026-12-21
- Supersedes: none

## Findings

[VS-A1](https://trello.com/c/wsmjVY20) asks the team to record the water and
wrapping rules before [WTR-01](https://trello.com/c/AhPFXox7). Forest Edge has
wrapping enabled, but its authored outer water rim leaves no playable cells on
opposite screen edges. Consequently, its current topology has no land seams.
The interior lake and the coast block land movement. Other shaped maps can
connect opposite screen edges when the cells belong to the same landmass.
The scenario owns the wrapping setting.

The procedural-water prototype described by WTR-01 was absent from this
checkout and the Git refs inspected. The existing water appearance represents
missing land cells. The review therefore cannot establish how the prototype's
rivers, ponds or islands will behave once integrated.

## Decision requested

The recommended contract keeps wrapping configurable per scenario and keeps
island presets bounded. A river may connect across opposite screen edges when
its scenario wraps and the edges form a valid connection. Ponds, lakes and
coastlines remain impassable to land traversal. Preserve the same topology in
recorded replays. The team can instead choose bounded procedural-water maps or
wrapping for all map types. The decision is pending and no production topology
was changed during this review.

## Validation

- The new Forest Edge rim regression passed 1/1 in clean Unity EditMode.
  [Results](../../artifacts/unity-tests-20261221-145921/EditMode-results.xml)
- The map topology tests passed 16/16 in clean Unity EditMode.
  [Results](../../artifacts/unity-tests-20261221-145942/EditMode-results.xml)
- The normal Main Menu Rabbit Journey launch passed 1/1 in graphical PlayMode
  at 1920×1080. The shoreline and named Journey captures were inspected.
  [Results](../../artifacts/visual-evidence-20261221-150000/PlayMode-results.xml)
  · [Shorelines](../../artifacts/visual-evidence-20261221-150000/forest-edge-shorelines.png)
  · [Journey](../../artifacts/visual-evidence-20261221-150000/named-rabbit-journey.png)
- `git diff --check` passed. Git reported an existing LF/CRLF warning for the
  Forest Edge Journey asset.

## Next work

Record the selected contract in project guidance. Locate the WTR-01 prototype
or establish its implementation source before validating procedural-water
integration. Check wrapped river continuity, bounded islands, land movement
at shores and deterministic replay against the selected contract. Existing
local VS-A7 work and unrelated design documents remain in the working tree.
