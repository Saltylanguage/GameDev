# Data-driven authoring and Windows validation

[Working state](../WORKING_STATE.md) | Status: complete

- Handoff schema: 1
- Handoff ID: 2026-12-17-1701-codex-data-driven-authoring-and-windows-validation
- Owner: Codex
- Branch: BevBranch
- Baseline commit: 7295395c
- Date: 2026-12-17
- Supersedes: none

## Summary

Authors can check Forest Edge Journey offers, the numeric Mutation catalog,
and scenario rosters from Unity. Windows packaging uses the same preflight.
[Data-driven content authoring ticket](https://trello.com/c/EOmpcq81)

## Changes

- **Validate Journey** identifies the asset behind each Inspector error.
  **Salty Game → Simulation → Validate Authored Content** checks production
  content and the Dev Lab examples before an author starts a test.
- **Meadow Rabbit** provides a reusable species rule asset. **Authoring Meadow**
  selects it in the Dev Lab and starts with five Meadow Rabbits, 400 Plants,
  and zero Foxes. See the [authoring guide](../UPGRADE_AUTHORING_GUIDE.md#validate-species-scenarios-and-upgrades-together).

## Decisions and assumptions

- The species variant and roster are authoring examples. Movement Speed 2.6
  makes the authored value easy to distinguish from the ordinary Rabbit's 2.2.

## Validation

- Unity 6000.4.6f1 passed all seven `JourneyMapAssetTests`, four
  `SpeciesUpgradeAssetCatalogTests`, and the focused Dev Lab PlayMode test.
  Seed 10100 reproduced the opening and restored a checkpoint.
- The invalid Windows build stopped on negative Starting Population in roster
  slot 2 and named the scenario asset. After removal of the invalid probe, the
  Windows development build succeeded. A separate Authoring Meadow proof
  package included both new assets, Larger Minimum Litter and Shelter Shrubs.
  The standalone player reached Phase 01 Complete with five Meadow Rabbits,
  zero predators, and 5 Field Data.

## Risks and incomplete work

- Evidence is local under `artifacts/journey-authoring-build-20261217-163744/`.
  The proof used a Dev Lab startup scene. The ordinary player launch and clean
  machine distribution are separate release checks.

## Next useful step

Document a repeatable Windows build and smoke-test path from the normal player
entry point. [Build and release pipeline validation](https://trello.com/c/deybblFd)
