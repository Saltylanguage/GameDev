# Procedural water

## Current scope

[WTR-01](https://trello.com/c/AhPFXox7) adds opt-in, seeded water generation to
scenario boards. Existing scenarios keep their current behavior until an author
selects a water preset. The topology decision is recorded in
[Project context](PROJECT_CONTEXT.md).

## Author and preview

1. Select a **Cellular Simulation Scenario** asset in Unity. Work on a copy when
   exploring a production scenario.
2. In **Procedural Water**, choose **Pond**, **Lake**, **River**, or **Island**.
   **None** leaves the existing board generation unchanged.
3. Adjust **Size Percent** for the basin or island footprint. For rivers, use
   **River Width** and **River Runs Vertically**. **Seed Offset** changes water
   independently of the species placement seed.
4. Open **Salty Game → Simulation → Procedural Water Preview**. Select the
   scenario and enter the Journey seed, or use **Reroll seed** to advance it.
   The preview shows land, passable shore, and impassable water. It warns when
   the authored starting populations cannot fit the previewed seed.
5. Start the scenario in the simulation with the same Journey seed. Inspect
   shore and water cells on the board to see their movement rules.

The preset and tuning live on the scenario. The preview is an Editor tool.
Player-facing controls for choosing or rerolling water at game start remain
open for WTR-01.

## Topology and replay

- Each scenario owns its wrapping setting. Island presets require a bounded
  scenario, with water along the outer board edges.
- Ponds and lakes are enclosed basins. Rivers cross the board in the selected
  direction. On a wrapped scenario the channel connects at its opposing edges.
- A shaped layout can cut a channel. The generator checks connectivity using
  the scenario's playable cells and seam connections and reports an error when
  the river cannot cross. Reroll the seed or choose another layout in that case.
- Water blocks movement. Cardinally adjacent shore is passable and provides
  drinking access. Plants do not start or spread onto shore.
- The generator uses the Journey seed plus the water seed offset. It runs before
  initial species placement. Later Journey nodes use their existing node seeds.
- Water settings and the generator version contribute to the ruleset fingerprint.
  Portable snapshot version 3 carries the settings, and checkpoints retain the
  generated board. Existing snapshots without procedural water remain supported.

## Presentation and remaining review

Water uses the existing water atlas and its vertex transitions. Shore currently
uses the existing grass visual family and exposes its rules in cell inspection.
A distinct authored shore family and final land/shore art review remain open.
Verify the actual atlas transitions at gameplay scale before enabling a
production scenario by default.
