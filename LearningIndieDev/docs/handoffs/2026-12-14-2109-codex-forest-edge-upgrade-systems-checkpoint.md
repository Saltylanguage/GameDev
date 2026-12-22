# Forest Edge upgrade systems checkpoint

[Working state](../WORKING_STATE.md) | Status: ready-for-review

- Handoff schema: 1
- Handoff ID: 2026-12-14-2109-codex-forest-edge-upgrade-systems-checkpoint
- Owner: Codex
- Branch: BevBranch
- Baseline commit: 1a60a04b
- Date: 2026-12-14
- Supersedes: none

## Summary

Local BevBranch now has the paid Second Wind loop, an Expedition Planner choice for one extra opening Fox, and a Litter Trinket in the normal Rest Stop. The latest comparison covers natural playthroughs and one controlled settlement check. See the project evidence before making the human decision about value or offer placement.

## Changes

- FE-12 and FE-14 ran eight normal-route arms across two seeds with Second Wind Buy and Pass and with Faster Movement taken or skipped. The matched comparison, raw inputs, and early extinction control are in the [results](../../artifacts/forest-edge-fe12-fe14-20261214/FE-12-FE-14-results.md).
- FE-16 exposes standard Forest Edge and One Extra Fox in the planner. It retains the selected input in the run checkpoint and keeps the existing opening grid placements. On seed 10100 the extra Fox raised opening chases from 7 to 13. Both variants afforded the 20 FD purchase. [Pressure variant](../../artifacts/forest-edge-fe16-20261214/FE-16-pressure-variant.md)
- FE-18 offers Second Wind, Litter Trinket, and Pass with one slot. Buying Litter Trinket costs 20 FD and pays 5 FD when the first successful Rabbit litter arrives each round. The 25 FD integration fixture produced an immediate named payout and settled 57 FD from the real wallet. [Litter payout](../../artifacts/forest-edge-fe17-fe19-20261214/FE-18-litter-trinket.md)

## Decisions and assumptions

The 20 FD prices and 5 FD litter credit are the roadmap test values. The [worked example](../../artifacts/forest-edge-fe17-fe19-20261214/FE-17-litter-offer-worked-example.md) holds ordinary income fixed. The live comparisons report actual outcomes. An existing Birth image is the litter payout placeholder pending the [art handoff](../../artifacts/forest-edge-fe17-fe19-20261214/Trinket-icon-handoff.md).

## Validation

Six feature PlayMode checks passed at 1280×720, including the normal Litter Trinket wallet, FE-11 and One Extra Fox. The separate graphics regression recovered the original population-controls check. The portable build and its existing self-test passed. The final clean Unity run passed 898 EditMode tests and 127 PlayMode tests, with one and seven skipped respectively and zero failures. The checkpoint fix keeps the correct next decision boundary after restore. Both equipped and unequipped tests replayed through later rounds. Portable exports now fingerprint all 65 shared compiler inputs.

[Full EditMode results](../../artifacts/unity-tests-20261214-211211/EditMode-results.xml) · [Full PlayMode results](../../artifacts/unity-tests-20261214-211211/PlayMode-results.xml) · [Feature PlayMode results](../../artifacts/visual-evidence-20261214-165157/PlayMode-results.xml) · [Population controls regression](../../artifacts/visual-evidence-20261214-210326/PlayMode-results.xml)

## Risks and incomplete work

FE-19 recorded no eligible litter after the Rest Stop across twelve main runs and six Reproductive Drive follow-ups. The first twelve all completed. The follow-ups had two early failures at tick 1096 that forfeited 28 FD and 8 FD and paid nothing. Pass deposited the most permanent Rabbit Data in every main group. In the strongest Second Wind survival case, seed 10100 with Faster Gestation finished with six Rabbits on Second Wind and three on Pass.

[Three-choice comparison](../../artifacts/forest-edge-fe17-fe19-20261214/FE-19-three-choice-comparison.md) · [Reproductive Drive follow-up](../../artifacts/forest-edge-fe17-fe19-20261214/FE-19-reproductive-drive-follow-up.md)

## Next useful step

FE-13 is ready for independent team playthroughs using the [team brief](../../artifacts/forest-edge-fe12-fe14-20261214/FE-13-Second-Wind-team-playthrough.md). The FE-15 pilot change and any litter pricing or placement decision depend on that review. The captures and evidence above are local to this workspace.



