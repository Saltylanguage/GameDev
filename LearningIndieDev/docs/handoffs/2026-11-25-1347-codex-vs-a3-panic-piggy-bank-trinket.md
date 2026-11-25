# VS-A3 Panic Piggy Bank Trinket

[Working state](../WORKING_STATE.md) | Status: ready-for-review

- Handoff schema: 1
- Handoff ID: 2026-11-25-1347-codex-vs-a3-panic-piggy-bank-trinket
- Owner: Codex
- Branch: codex/vs-a3-trinkets
- Baseline commit: 8ff51921
- Date: 2026-11-25
- Supersedes: none

## Summary

The first [VS-A3](https://trello.com/c/wf9cwfhD) prototype adds an authored
Trinket and tests its effect in the existing Field Data test Journey. Panic
Piggy Bank makes a bad round a decision point for the player.

## Changes

- Panic Piggy Bank pays 10 Field Data when the selected population closes a
  round below its opening count and the player skips an available Mutation.
  Taking the Mutation, skipping an empty offer, and skipping a shop or node
  reward earn no Trinket payout.
- Unity resolves the authored asset to an immutable Journey Trinket. The
  session checks the closed round and the existing ledger records the payout
  once per eligible round. The normal Field Data remainder and forfeiture
  rules apply.
- The round screen previews the payout in the Skip button and marks the
  Trinket award in the Field Data breakdown.

## Decisions and assumptions

- Scope and amount are provisional test inputs. This prototype exercises one
  condition and one effect. Standard acquisition, inventory, and Trinket
  offer timing still need a player-flow decision.
- Assigning a Trinket in the Unity Inspector exposes the Field Data test
  route in the Editor. The standalone runner uses the ordinary configuration.

## Validation

- CellSim Batch and Workbench Release builds passed. Batch self-test passed.
- Full Unity EditMode passed 836, with 0 failures and 1 skip, after adding the
  new shared Trinket source to the portable replay fingerprint list. Results
  are in `artifacts/unity-tests-20261125-135353`.
- Full Unity PlayMode passed 111, with 0 failures and 7 skips. The legacy
  size migration test now expects the authored dimensions even if the local
  Editor starts with a saved override. Results are in
  `artifacts/unity-tests-20261125-135545`.
- Five focused Unity EditMode cases passed under
  `artifacts/unity-tests-20261125-134642`. They cover declining populations,
  stable populations, accepting a Mutation, an empty offer, an unequipped
  Trinket, and duplicate choice submission.
- The focused 1920×1080 PlayMode check passed under
  `artifacts/visual-evidence-20261125-134847`. Both images were inspected.
  In the controlled three-to-two Rabbit round, Skip awarded 10 FD and the
  wallet went from 2 to 12 FD. The breakdown showed the separate payout.

## Risks and incomplete work

- One controlled population loss can verify the choice and receipt. Playtest
  value, repeat use, and balance across different Journey starts remain open.

## Next useful step

Try the test Trinket from an Editor session. Open `GalapagOSDesktopTest` and
enter Play Mode. Select `GalapagOS Desktop Test Camera` and assign
`Assets/Data/TestData/PanicPiggyBank.asset` to **Field Data Test Trinket** on
the Species Simulation Preview Inspector. Open Simulation, choose
**Continue to Journey**, then **View Field Data Test Route** and
**Start This Route**.
An eligible round shows **SKIP · +10 FD**. The test route needs a Mutation
offer to make the trade available.
