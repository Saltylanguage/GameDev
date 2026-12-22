# Tile authoring workflow

Use this guide when adding or changing terrain for the cellular simulation board. It applies to the authored blob-tile families and the simulation's atlas-backed renderer.

## Non-negotiable rule

The neighboring terrain and active simulation atlas define the art contract. A new tile is acceptable only when its edge, interior density, and palette read consistently in the board at gameplay scale.

## Before making art

1. Inspect the current simulation presentation and how it selects terrain sprites.
2. Inspect the exact neighboring source tiles and identify the terrain represented on each edge.
3. Record the visual family, valid neighbor-mask coverage, atlas name, and any fallback behavior before drawing.
4. Choose the smallest source cell or family change that preserves the shared atlas contract.

## Authoring contract

- New terrain cells are 64x64 pixels at 64 pixels per unit. This keeps one cell at one world unit.
- The current `Terrain_01.spriteatlasv2` uses named terrain sprites in `Assets/Art/Terrain/Blob/64/`. Preserve its naming and GUID contract; add source art to the correct family and verify atlas packing rather than introducing runtime resource-name loads.
- Build terrain as individual source cells and valid blob-mask variants, not as a full-board screenshot or a floating prop.
- Use the existing terrain palette and material language first. Generated images may be used only as private concept references; never paste their unrelated texture into a production tile.
- Preserve the established mask and edge language across every required variant; no one sprite should create an unintended seam at a board boundary.
- Do not use a hard geometric mask, rectangular tint, or one-off patch as a shortcut. Judge each variant beside its real neighboring tiles.

## Required preview loop

1. Create the tile sheet outside `Assets/` first, under local-only `artifacts/`.
2. Compose it into a preview with the real neighboring tiles on every side.
3. Inspect the preview at native scale and at the actual game-camera scale.
4. Reject it if any boundary reads as a rectangle, pasted texture, cone, or isolated prop.
5. Only then add accepted source files under `Assets/Art/Terrain/Blob/64/<family>/`, preserve `.meta` files, and confirm the sprite atlas packs the required names.
6. Run the focused terrain asset contract and inspect the current simulation board/terrain preview before calling the art accepted.

## Unity implementation pattern

- Keep terrain presentation in the existing atlas/resolver path; `TerrainTileResolver` owns the normalized 47-mask contract.
- Live terrain samples four cells around a shared vertex and draws the selected
  image between cell centers. Preserve matching grass/dirt coverage on shared
  edges across all 16 corner states. Validate islands, holes and straight edges
  using actual images; mask validity alone does not establish visual continuity.
- Verify source sprite names, atlas packing, and the board renderer together. Do not add a second importer or a separate runtime loading convention for a new family.

## Verification checklist

- [ ] Every production image has a matching `.meta` file.
- [ ] Sheet dimensions are exact multiples of 64 pixels.
- [ ] The sheet's row order is correct for Unity's lower-left sprite-rect origin.
- [ ] The preview includes the real surrounding tiles, not a neutral background.
- [ ] The required neighbor-mask variants are visible and readable in the actual simulation presentation.
- [ ] `git diff --check` and `.meta` parity pass.
- [ ] Rejected concepts stay under `artifacts/` and are not referenced by runtime code.

## Current example

Forest Edge flourishes live in `Blob/64/ForestEdgeFlourishes/` and
share the existing terrain atlas. They overlay grass at 60% cell size.
Shrubs can also appear on grass edges. Keep their `Noesis` texture label:
the package importer premultiplies alpha for the custom board renderer, avoiding
colored rectangles around otherwise transparent artwork. The V2 atlas importer
must also explicitly set its default platform compression to Uncompressed:
DXT compression can introduce RGB into fully transparent packed pixels even
when the individual imports are correct. Preserve source PNGs. The current set
contains ten flourishes (three mushrooms, three shrubs and four flowers).
Visible shrubs mark gameplay cover on their own tile and the four directly
adjacent passable land tiles.

The Grass terrain family is authored as named 64x64 sprites and packed by
`Terrain_01.spriteatlasv2`. `TerrainTileResolver` selects among the 47 normalized
eight-neighbor masks. The Island Survivor jungle-gate example and its
`WorldRuntime` loader were removed with that slice on 2026-09-18; they are not
part of this workflow.

## Author a Shelter Shrubs upgrade

Shelter Shrubs is a terrain choice within
[Journey upgrades](Sprints/FOREST_EDGE_UPGRADE_ROADMAP_DRAFT.md#the-three-pillars).
It changes the next board. Mutations are the Journey choices that change the Rabbits.

1. In Unity, choose **Assets → Create → Salty Game → Journey → Terrain Upgrade**.
   Give the asset a stable **Upgrade Id**, a **Display Name**, and a **Shrub Count**
   from one to six. The Forest Edge proof asset requests three shrubs.
2. Assign it to **Terrain Upgrade** on the Forest Edge **Rest Stop** asset.
   Select **ForestEdgeJourney** in Unity and click **Validate Journey** in the
   Inspector. If it finds a problem, click **Select** beside the message to
   open the relevant asset. Start a new Forest Edge Journey to pick up edits.
   Finish the first cycle, choose the terrain upgrade at **Rest Stop**, resolve
   the Trinket offer, and enter **Burrow Study**.
3. On the new board, look for the larger shrubs near the center. Select the
   upgrade in **Field Updates** to inspect the first planted tile. Planted shrubs
   use the existing cover rule for their own tiles and adjacent dry, passable
   land.

Placement uses the seeded board and a stable board order. It keeps existing
creatures and terrain resources and only uses suitable unoccupied grass, so a
board can fit fewer shrubs than the requested count. This proof uses the existing
Forest Edge shrub sprites. The Rest Stop terrain choice is free for this test.

## Regenerate the shore overlays

The 64px `Shore` sprites use the existing Grass transition shapes and the
recovered [Desert full texture](../Assets/Art/Terrain/Source/Desert_Full.png).
The original 128px Desert masks use a different transparent-mask convention.
The shore overlays retain the current shared-vertex shape contract and draw
between the grass base and water in the board renderer. The generator softens
the recovered yellow sand while retaining its grain. The simulation uses a
one-cell band along the shared edges of inland water and up to a two-cell band
beside the outer ocean. Ocean corners include diagonal contact, and the second
band grows across edges. Narrow landmasses retain space for plants.

Generate candidates outside `Assets` from the project directory.

```powershell
.\tools\Build-ShoreTerrainTiles.ps1 `
  -SourceSand .\Assets\Art\Terrain\Source\Desert_Full.png `
  -OutputDirectory .\artifacts\shore-art-review
```

Inspect the river and pond previews at native scale and in the Unity board.
After accepting changes, copy the 47 candidates into `Blob/64/Shore` while
preserving the existing `.meta` GUIDs. Run `TerrainTileAssetContractTests`
and the graphical `PlannerWater` checks to verify atlas packing, shared edges,
and the live board. The original sand source stays outside the packed atlas.

Water-edge highlights are generated from the preserved
[water base sprites](../tools/ArtSources/WaterBase). Generate candidates with

```powershell
.\tools\Build-WaterEdgeDetails.ps1 `
  -SourceDirectory .\tools\ArtSources\WaterBase `
  -OutputDirectory .\artifacts\water-edge-review
```

The helper keeps the silhouette and the outer four pixels unchanged. Review
the candidates with the shore and water at play scale, then copy accepted PNGs
into `Blob/64/Water` while preserving their `.meta` files.

### Edit the shore in LibreSprite

Open [the editable shore sheet](../tools/ArtSources/Shore/Shore_64.ase) in
LibreSprite. The sheet has 64×64 cells and a transparent background. Keep its
dimensions and cell positions unchanged. The accompanying
[manifest](../tools/ArtSources/Shore/Shore_64.json) maps each cell to its tile
name. A [PNG preview](../tools/ArtSources/Shore/Shore_64.png) is also included.

Save an edited copy outside `Assets`, then split it into candidate tiles from
the project directory. On this machine LibreSprite is installed at
`E:\LibreSprite\libresprite.exe`.

```powershell
.\tools\Review-ShoreInLibreSprite.ps1 -Import `
  -Sheet .\tools\ArtSources\Shore\Shore_64.ase `
  -Manifest .\tools\ArtSources\Shore\Shore_64.json `
  -OutputDirectory .\artifacts\shore-edited-candidates `
  -LibreSprite 'E:\LibreSprite\libresprite.exe'
```

Point `-Sheet` at the edited copy when importing changes. The script writes
PNGs to a fresh candidate directory and leaves Unity `.meta` files alone.
Review the candidates, copy accepted PNGs over the corresponding files in
`Assets/Art/Terrain/Blob/64/Shore`, and run the terrain and graphical planner
checks described above. Preserve shared edges when painting. The generator
produces the original pass again if run, so keep the edited sheet and accepted
tiles together when adopting hand edits.

To make a new editable sheet from the current tiles, export to a fresh folder.

```powershell
.\tools\Review-ShoreInLibreSprite.ps1 -Export `
  -TilesDirectory .\Assets\Art\Terrain\Blob\64\Shore `
  -OutputDirectory .\artifacts\shore-sheet-export `
  -LibreSprite 'E:\LibreSprite\libresprite.exe'
```
