# Forest Edge upgrade systems review checkpoint

[Working state](../WORKING_STATE.md) | Status: ready-for-review

- Handoff schema: 1
- Handoff ID: 2026-12-17-1144-codex-forest-edge-upgrade-systems-review-checkpoint
- Owner: Codex
- Branch: BevBranch
- Baseline commit: 1a60a04b
- Date: 2026-12-17
- Supersedes: none

## Summary

BevBranch contains the verified Forest Edge upgrade slices for branch review.
The normal Rabbit Journey now connects launch choices, round drafts, Rest Stop
terrain and Trinket choices, on-board feedback, and permanent settlement.

## Changes

- [FE-07 through FE-11](https://trello.com/c/6psFVhbN) connect the Second Wind
  offer to the Journey wallet, a qualifying escape, the board and Field Updates,
  settlement, and a Genome purchase on the next Journey. A Rabbit can recover
  up to four energy once per round after it escapes an active pursuit.
- [FE-16](https://trello.com/c/hog9U63Z) adds One Extra Fox alongside standard
  Forest Edge in the planner and keeps the option in the run checkpoint.
- [FE-18](https://trello.com/c/0ja0qiJz) and [FE-19](https://trello.com/c/CfNSk2Ts)
  add the Litter Trinket, an editable Field Data price per asset, and an actual
  payout for the first successful Rabbit litter per round. The selected seed
  10114 opened at 28 FD and produced one 5 FD payout after the Rest Stop. The
  10 FD Buy arm settled 57 FD for 5 Rabbit Data. Pass settled 62 FD for 6.
- [VS-A4](https://trello.com/c/IKjreLWW) makes round-draft cards explain the
  offered level, effect and action. [VS-A5](https://trello.com/c/5QZIUMoD) adds
  Shelter Shrubs as an authorable Rest Stop terrain choice. Seed 10100 opened
  at 25 FD and placed three shrubs in the same cells on matched replays. Bevin
  confirmed that Field Updates made the shrubs easy to find in Burrow Study.
- [M2-08](https://trello.com/c/DPPvzn9u) reports the final habitat and whole
  Journey, recorded loss causes, measured Rabbit Mutation effects, and a
  distinct heading for ending a Journey early.

## Decisions and assumptions

- **Journey upgrades** is the second pillar. **Mutations** change the Rabbits.
  Shelter Shrubs is a Journey terrain upgrade for the next board. A permanent
  habitat unlock for future Journey launches belongs to Genome and map.
- The 10 FD Litter Trinket price, 20 FD Second Wind price, and free three-shrub
  offer are prototype values. The seeded litter comparison describes one opening.
  See the [roadmap](../Sprints/FOREST_EDGE_UPGRADE_ROADMAP_DRAFT.md#the-three-pillars)
  and [terrain guide](../TILE_AUTHORING_GUIDE.md#author-a-shelter-shrubs-upgrade).

## Validation

- `dotnet run --project tools/CellSim.Batch/CellSim.Batch.csproj -- self-test`
  passed the portable replay, checkpoint, and world identity checks.
- The feature PlayMode checks on Unity 6000.4.6f1 verified seed 10100 Buy and
  Pass through settlement and Gene Lab, the 25 FD Shelter Shrubs choice and
  no-refresh comparison, seed 10101 natural extinction, and a voluntary exit.
  The results checks verified the final habitat name and recorded loss causes.
- Artifact folders are local test evidence. Shelter Shrubs captures are in
  `artifacts/visual-evidence-20261217-103536/`. The latest focused results captures
  are in `artifacts/visual-evidence-20261217-111955/` and
  `artifacts/visual-evidence-20261217-112019/`. The Litter Trinket comparison is
  in `artifacts/forest-edge-fe19-litter-price-20261217/results.md`.

## Risks and incomplete work

- Team playthroughs, player comprehension of the results, the dedicated art
  handoff, and balance review remain open. This checkpoint is an implementation
  and verification record for BevBranch.

## Next useful step

Use the normal Forest Edge launch and the seeded routes above for team review.
