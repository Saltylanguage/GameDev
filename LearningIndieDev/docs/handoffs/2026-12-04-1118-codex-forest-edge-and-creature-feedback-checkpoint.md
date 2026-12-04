# Forest Edge and creature feedback checkpoint

[Working state](../WORKING_STATE.md) | Status: ready-for-review

- Handoff schema: 1
- Handoff ID: 2026-12-04-1118-codex-forest-edge-and-creature-feedback-checkpoint
- Owner: Codex
- Branch: ProjectMain
- Baseline commit: 518fd97f
- Date: 2026-12-04
- Supersedes: none

## Summary

This checkpoint gives Josh and Sim a common `ProjectMain` starting point for
Forest Edge and creature-scale presentation. It includes the local work from
the Forest Edge shoreline, creature continuity, and feedback passes.

## Changes

- Forest Edge on the 46×29 grid uses a 94% mainland radius and a one-cell outer
  water rim. The scenario has 832 playable land cells, an enclosed lake, and
  visible shorelines. Shaped maps connect reciprocal screen edges when both
  cells are on the same landmass. Portable replays carry the saved topology.
- The simulation shows creature names, relationship and progress details,
  pursuit and mating timing, and automatic Follow. Field Updates is filtered
  to the played species and gives each participant its own perspective on
  combat. Selecting a loss or successful hunt opens its carcass while present.
- The GalapagOS simulation window includes the latest board, inspector,
  viewport, hotkey, and playback work. Chrono's Deer, Wolf, and Owl portraits
  and five original simulation feedback icons are integrated in Unity.

## Decisions and assumptions

- This is a development baseline for separate branches. The initial Forest
  Edge map sizing exploration precedes a baseline camera decision. The current
  change expands playable land by tuning generation.
- Runtime assets include their Unity metadata. Unity-generated scratch scenes,
  test output, and source review or music audition artifacts stay local.

## Validation

- The portable Release build and replay self-test passed on the checkpoint
  source. The focused 1920×1080 Forest Edge capture shows the 832 land cells
  and the preserved lake. The focused Rabbit, Fox, and Deer feedback cases
  verified the two combat perspectives and exclusion of an uninvolved species.

## Risks and incomplete work

- Event sound routing is the next audio task. The current palette plays
  legacy reactions. The played-species Field Updates stream still needs to
  supply the event cue triggers, followed by an in-game listening pass.
- Map or shoreline work can meet creature-presentation work in the board
  renderer and simulation window. Audio routing and event presentation meet
  in the simulation shell. Sync edits to these shared files before merging.
- The expanded land area needs a full player route and balance review.

## Next useful step

Josh and Sim can each branch from this `ProjectMain` checkpoint. Keep the
event sound routing work and the next shoreline or map work in their own
branches so the overlapping files can be reviewed together.
