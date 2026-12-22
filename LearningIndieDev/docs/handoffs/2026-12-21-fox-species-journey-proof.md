# VS-A7 Fox Journey and species presentation

[Working state](../WORKING_STATE.md) | Status: ready-for-review

- Handoff schema: 1
- Handoff ID: 2026-12-21-fox-species-journey-proof
- Owner: Codex
- Branch: BevBranch
- Baseline commit: c6a19d86e7978283b32737af03fb2321d6552656
- Date: 2026-12-21
- Supersedes: none

## Summary

[VS-A7](https://trello.com/c/IiCOUGOz/168-vs-a7-bring-additional-playable-species-into-the-slice)
now has a Forest Edge Fox proof route through the Expedition Planner. The
existing Rabbit route remains the default. The Fox route offers predator
Mutations, two habitats and a choice between Seedfall and Seed Cache. Fox
Field Data stays in the expedition and resets when another begins. Permanent
progression currently has a Rabbit catalog, so this proof does not deposit
Fox Field Data into a permanent wallet.

## Changes and observations

- A Journey map can reference a species-specific map. The existing Forest Edge
  map references the Fox proof in `Assets/Data/TestData/ForestEdgeFoxProof`.
  **Salty Game → Journey → Create Forest Edge Fox Proof** is the one-time
  authoring helper. It refuses to overwrite the existing folder.
- Fox map and result text identify the played species and explain the local
  Field Data. The map names the first trailhead. The result lists Fox
  Mutations carried in the run.
- The Desktop test Genome now resolves the independently usable test asset
  directly and remains bound through the first tick. Profile-backed Genome
  refresh resumes when test Genome is disabled.
- The five sandbox portraits were inspected in the rendered game. Owl now has
  its own board sprite, as verified in the follow-up below. Balance remains open.
- [VS-A3](https://trello.com/c/wf9cwfhD/164-vs-a3-scriptableobject-trinket-skeleton-with-verifiable-dummies)
  already has the Panic Piggy Bank authoring/runtime proof and focused cases.
  Its technical evidence was reviewed and its EditMode test class passed
  35/35. The card's team acceptance remains open.

## Owl board art follow-up, December 21

The supplied Owl preview matched all 2,384 opaque pixels of the existing
`Chrono_Owl_Tile_Face.png` source at 12x preview scale. The existing source
was exported to a 32x32 point-filtered sprite in the animal atlas. The board
now selects the Owl crop and retains the separate Eagle mapping. The planner and
inspector already used the Owl portrait.

The graphical five-species PlayMode check passed 1/1 at 1920x1080. It checks
that the Owl board crop matches the Owl atlas sprite. The Owl screenshot was
inspected. [Results](../../artifacts/visual-evidence-20261221-150822/PlayMode-results.xml)
· [Owl board and portrait](../../artifacts/visual-evidence-20261221-150822/vs-a7-sandbox-owl.png)

## Validation

- Clean Unity 6000.5.5f1 EditMode passed 912, with 0 failures and 1 skipped.
  [Results](../../artifacts/unity-tests-20261221-142407/EditMode-results.xml)
- The final clean PlayMode suite passed 134, with 0 failures and 7 skipped.
  It includes the five-portrait check. [Results](../../artifacts/unity-tests-20261221-143848/PlayMode-results.xml)
- The focused Fox route completed 12 rounds twice at seed 10100, checked
  Mutation carryover, selected a Fox for portrait inspection and checked the
  next Journey reset. [1920×1080 results and captures](../../artifacts/visual-evidence-20261221-143759/PlayMode-results.xml)
  · [map](../../artifacts/visual-evidence-20261221-143759/vs-a7-fox-map.png)
  · [results](../../artifacts/visual-evidence-20261221-143759/vs-a7-fox-results.png)
- All 20 combinations of five sandbox species and the two independent test
  injections passed. The profile-backed Fox Genome first-tick check passed.
  [Injection results](../../artifacts/unity-tests-20261221-141814/PlayMode-results.xml)
  · [Profile refresh result](../../artifacts/unity-tests-20261221-142105/PlayMode-results.xml)
- The five-portrait graphical test passed at 1920×1080. The captures were
  inspected. [Results](../../artifacts/visual-evidence-20261221-143541/PlayMode-results.xml)
  · [Fox](../../artifacts/visual-evidence-20261221-143541/vs-a7-sandbox-fox.png)
  · [Owl](../../artifacts/visual-evidence-20261221-143541/vs-a7-sandbox-owl.png)

## Review and next work

The changes are local and uncommitted. Existing unrelated design documents
were preserved. The graphical checks establish the technical route and visible
portraits. [The VS-A7 results comment](https://trello.com/c/IiCOUGOz#comment-6b2981abf05f03214e7c5b36)
records the evidence. A human playability decision remains open on VS-A7. The next
technical dependency is [VS-A1](https://trello.com/c/wsmjVY20), which needs
the wrapping and water topology decision before [WTR-01](https://trello.com/c/AhPFXox7).
No balance approval or M2 acceptance is implied.
