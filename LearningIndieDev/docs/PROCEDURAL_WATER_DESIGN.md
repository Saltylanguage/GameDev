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

## Choose water at game start

1. From the Main Menu, load a profile and open **Expedition Planner / Launchpad**.
2. Choose a scenario and player species, then continue to **Water & Launch
   Options**. **Scenario** uses the authored water settings. **Dry** explicitly
   disables water. **Pond**, **Lake**, **River**, and **Island** set a launch-only
   override.
3. Use **Less** and **More** to change the basin or island size. Use **Narrow**,
   **Wider**, and **Run river vertically** to tune a river. Enter a Journey seed
   or choose **Reroll** to advance it. The opening map preview updates immediately.
4. Check the green land, sand shore, and blue water in the preview. A message
   explains any invalid seed, disconnected river, or insufficient space for the
   starting population. Adjust the settings before launching.
5. Choose **Launch Expedition**. The opening board uses the previewed seed and
   water settings. The override applies to this launch without editing the
   scenario asset.

The scenario owns wrapping. Island requires a bounded scenario. For the current
planner choices, select **Five Species Sandbox** in step 1 to use an island.
Forest Edge retains its authored wrapping setting.

## Topology and replay

- Each scenario owns its wrapping setting. Island presets require a bounded
  scenario, with water along the outer board edges. The planner preserves the
  scenario's setting and explains how to choose a bounded scenario.
- Ponds and lakes are enclosed basins. Rivers cross the board in the selected
  direction. On a wrapped scenario the channel connects at its opposing edges.
- A shaped layout can cut a channel. The generator can route a river between
  the playable coasts of a shaped map, following the seeded channel where
  possible. It reports an error when the playable layout prevents a crossing.
  Reroll the seed or choose another layout in that case.
- Water blocks movement. Shore is passable. Drinking requires a neighboring
  water cell, including diagonal contact. Plants do not start or spread onto shore.
  Inland rivers, ponds and lakes have a one-cell band along shared water edges.
  The outer ocean has a two-cell band on the land side where the landmass has
  an interior. Narrow landmasses retain a one-cell band so plants can grow.
- The generator uses the Journey seed plus the water seed offset. It runs before
  initial species placement. Later Journey nodes use their existing node seeds.
- Water settings and the generator version contribute to the ruleset fingerprint.
  Portable snapshot version 3 carries the settings, and checkpoints retain the
  generated board. Existing snapshots without procedural water remain supported.

## Shore presentation

Shore uses softened sand overlays derived from the recovered
[Desert full texture](../Assets/Art/Terrain/Source/Desert_Full.png). The
overlays use the existing Grass transition shapes and draw over the grass base
and beneath the water layer. The shore's movement and drinking rules remain
visible in cell inspection. The separate Desert biome remains optional.

The water generator adds small seeded variations to basin contours and river
banks, along with sparse highlights inside the water edge. River width is the
nominal channel width, with occasional one-cell extensions on either bank.

The outer coast includes diagonal water contact at corners, followed by one
additional band across shared edges. This limits diagonal growth while keeping
straight stretches two cells wide. The outer ocean is water connected to the
board boundary through the island preset or through non-playable space. Inland
water uses shared edges for its one-cell band, even when a river reaches the
map edge. Non-playable interior holes follow the inland rule.
Shaped scenarios also receive an outer coast when no water preset is selected.
Small shrub flourishes can appear on shore and provide nearby habitat cover.
The generator is version 4, which changes fingerprints for procedural-water
and shaped-map scenarios. Final visual approval remains open.
See the [tile authoring guide](TILE_AUTHORING_GUIDE.md#regenerate-the-shore-overlays)
for the source and preview workflow.
