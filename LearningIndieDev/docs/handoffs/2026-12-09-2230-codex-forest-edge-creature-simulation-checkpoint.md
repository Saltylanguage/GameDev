# Forest Edge creature simulation checkpoint

[Working state](../WORKING_STATE.md) | Status: ready-for-review

- Handoff schema: 1
- Handoff ID: 2026-12-09-2230-codex-forest-edge-creature-simulation-checkpoint
- Owner: Codex
- Branch: codex/creature-movement-cap
- Baseline commit: 3302d633
- Date: 2026-12-09
- Supersedes: none

## Summary

This feature-branch checkpoint gives Josh and Sim a shared build of the
creature-scale simulation work against the December 4 `ProjectMain` baseline.

## Changes

- A creature can move at most one adjacent cell per tick. Baseline Rabbit and
  Fox movement takes two and three ticks per cell respectively on ordinary
  ground. Terrain cost can extend that wait.
- Field Updates plays audio for the played species and links encounter
  participants. Named Mutation effects, Camouflage feedback, and phase loss
  counts help explain what happened during play.
- Playable species can starve. Live creatures seek water, drink at reachable
  shores, and rest or sleep. Shrub cover affects detection, rest, and shore
  choice. Critical thirst can take precedence over a distant predator sighting.
- Played Rabbits court through four stages. Courting reserves the pair, shared
  experiences advance the relationship, and their first successful mating
  establishes Family status. A surviving partner can court again.
- Forest Edge regression fixtures use playable coordinates, and the Inspector
  preset uses the authored bounded layout.

## Decisions and assumptions

- Movement, survival, and Rabbit social timings are provisional. The current
  implementation preserves the one-step cap even when a modifier speeds up a
  creature. The opening Camouflage offer is also provisional.

## Validation

- The standalone Release build and replay self-test passed.
- All 219 selected species and burrow EditMode tests passed before the final
  PlayMode fixture seed update. The full EditMode and PlayMode runs exceeded
  their 270-second limits and produced no result reports.
- All six focused 1920×1080 PlayMode checks passed. Authored seed 10100
  completed all four nodes, and its seed 10108 restart reached the first shop.
  The first-shop regression uses seed 10100, with the same strict shop and
  node-reset checks. The other checks covered the funded shop, extinction,
  restart, and phase recap. The isolated report is in
  `visual-evidence-20261209-224225/PlayMode-results.xml`.

## Risks and incomplete work

- With no rewards selected, seed 10101 went extinct in the first node. Its
  final Rabbit died in combat at tick 346. This remains a balance follow-up.
- The species priority selector, Emergency Burrow option, and individual
  level-up Traits are pending.
- Other branches may overlap in `SpeciesSimulation.cs`, the simulation shell
  and board, or the Forest Edge fixtures. Review those files during integration.

## Next useful step

Use `codex/creature-movement-cap` to review or integrate this work. Keep any
follow-up changes to Forest Edge survival tuning separate from this checkpoint.
