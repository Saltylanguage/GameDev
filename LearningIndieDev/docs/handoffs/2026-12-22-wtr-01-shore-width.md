# WTR-01 shore width

[Working state](../WORKING_STATE.md) | Status: visual review pending

- Handoff schema: 1
- Handoff ID: 2026-12-22-wtr-01-shore-width
- Owner: Codex
- Branch: BevBranch
- Baseline commit: e21db141
- Date: 2026-12-22
- Previous pass: [continuous coast](2026-12-22-wtr-01-continuous-coast.md)

## Rule

Inland rivers, ponds and lakes use one land cell along each shared water edge.
The outer coast includes diagonal contact in its first band, then grows one
additional band across shared edges. Straight stretches are two cells wide
and diagonal corners can reach three. Narrow landmasses retain planting space.
The ocean remains distinct from inland water that reaches a board edge.

## Implementation

- Generator version 4 limits diagonal growth in the second ocean band and
  follows shared edges for inland water. The existing topology handles seams.
- The second ocean band is omitted on narrow landmasses when it would consume
  more than half of the land beyond the first band.
- The tile preview helper uses the same width rules. No production art assets
  changed in this pass.
- Added tests for diagonal ocean width and inland edge coverage.

## Validation

EditMode passed 961 tests with 1 skipped. PlayMode passed 139 with 7 skipped.
Both suites had zero failures.
[EditMode results](../../artifacts/unity-tests-20261222-141435/EditMode-results.xml) ·
[PlayMode results](../../artifacts/unity-tests-20261222-140840/PlayMode-results.xml).
Focused population and procedural-water checks passed 66 and 30 tests.
The portable batch self-test passed. Graphical Planner checks passed 2/2 at
1920×1080. The river and island boards were inspected.
[Graphical results](../../artifacts/visual-evidence-20261222-141813/PlayMode-results.xml) ·
[River](../../artifacts/visual-evidence-20261222-141813/shore-board-river.png) ·
[Island](../../artifacts/visual-evidence-20261222-141813/shore-board-island.png)

The terrain change shifts Forest Edge seed 10100's first Rest Stop from 27 to
38 FD. Second Wind Buy and Pass use seed 10104, with a 24 FD opening and a
refund at tick 621.

## Review

Inspect the river and island at play scale. Changes remain local and
uncommitted on BevBranch.
