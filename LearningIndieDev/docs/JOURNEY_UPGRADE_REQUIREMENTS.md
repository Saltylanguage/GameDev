# Journey Upgrade Systems Requirements

**Document RD-JU-001 · Draft 0.1 · December 10, 2026**

Internal review draft for Salty GameDev. The proposed first slice uses the Rabbit Forest Edge Field Data route. The [Process Design Document](JOURNEY_UPGRADE_PROCESS_DESIGN.md) describes the player flow, delivery gates, and test script for these requirements.

## 1. Outcome and scope

The player can plan a build before launch, adapt it after observing the habitat, and recognize the payoff when a Trinket interacts with a Journey choice. The first pilot compares Second Wind and Panic Piggy Bank after the same opening and first Rest Stop. The paper walkthrough uses two six-round simulations and stops after recording the second node’s outcome. The authored test route continues beyond that observation cutoff.

| Status | Design boundary |
| --- | --- |
| Existing product rules | Per-species research and equipment, frozen launch inputs, selected-species Mutation targeting, route survival, Field Data spending, and permanent settlement. Ordinary research needs to be equipped to make associated Mutations eligible. Named starter effects and authored exceptions follow their existing rules. |
| First runtime slice | Opt-in first-shop discovery with Panic Piggy Bank or Pass. Equip connects to the current declining-round Skip payout. |
| Expanded pilot | Add Second Wind to the same offer. Capture a matched Forest Edge comparison and player feedback. |
| Later decisions | Guided offer recipe, selectable scenario variants, versioned stretch score, additional Trinkets, production acquisition and replacement, and longer-term authoring. |

All new behavior below is proposed for review. The late November Panic prototype and its 10-FD payout are baseline evidence. The Rest Stop discovery, mock outcomes, and Second Wind energy amount are design examples.

## 2. Requirements and acceptance

| ID | Milestone | Requirement | Acceptance evidence |
| --- | --- | --- | --- |
| JU-R01 | Pilot baseline | At launch, resolve the Rabbit, Forest Edge scenario and route, seed, and read-only species Genome snapshot. Preserve the distinction between owned and equipped nodes, associated draft eligibility, and explicit starter grants. Show the selected scenario and relevant eligible paths in the setup concept. | Record the exact catalog, active IDs, capacity, profile snapshot, starter grants and seed. An owned but unequipped node contributes zero ordinary offers through that node. The candidate eight-node loadout fits the current fixture. Introductory exceptions are checked through their existing path. |
| JU-R02 | Pilot baseline | Use the existing round and node reward boundaries. At an ordinary reward decision, show eligible distinct Mutations and Skip. A choice applies once to the selected species for the current Journey. Offer generation respects prerequisite, exclusion, linked offer and rank rules. | Validate the authored picks through the production eligibility checks. Show fewer choices when the pool is small. Confirm a candidate, a repeat rank, a blocked prerequisite, a reduced pool and an empty pool. A selected Mutation remains active on the next board. |
| JU-R03 | First runtime slice | Resolve the ordinary Simulation 1 node reward, return to the map, and explicitly enter Shop 1. Show a separate discovery with Panic Piggy Bank and Pass. The expanded pilot adds Second Wind. Explain each offered effect’s trigger, target and limit before confirmation. | Node reward, shop spending and navigation remain available through their established entry points. The player can confirm an offered item or Pass. Reading the offer or reopening the map leaves the decision open and leaves equipment unchanged. |
| JU-R04 | First runtime slice | One slot starts empty. The first confirmed Equip or Pass resolves discovery once. Equip stores a Journey-local selection and makes it available for subsequent play. Pass leaves the slot empty. The build, selected survivors, wallet and remaining Trinket state follow the supported transition to a new board. | Equip and Pass both reach Simulation 2. Before Equip, the run gains zero Trinket effects. Opening the next board uses that node’s habitat, preserves selected-creature identity, and retains the confirmed state. A fresh Journey starts with its own local state. The existing launch-assigned test fixture still works. |
| JU-R05 | First runtime slice | When the selected-species population closes below its opening count and a real ordinary round offer is still pending, equipped Panic Piggy Bank previews and pays 10 FD on a confirmed Skip. Apply it once per eligible round. | Confirm 26 → 36 FD in the paper case, with a named ledger entry. Choose a Mutation, keep population flat or growing, exhaust the offer pool, Skip a node reward, resolve a round as extinction, or repeat the same action and observe zero additional Trinket awards in each case. Reopening preview alone leaves the balance unchanged. |
| JU-R06 | First runtime slice | Use existing spending eligibility and ordering after the reward decision. Show the Panic payout and any spend as separate transactions, with the resulting balance. | At an eligible ordinary round, the paper case can buy 5 Plants for 10 FD and return to 26 FD, or carry 36 FD forward. A rejected purchase preserves the board and balance. Node-end settlement follows its existing population-control rules. |
| JU-R07 | Expanded pilot | Second Wind uses the first eligible confirmed unaided escape by a selected Rabbit in a round. Resolve the applied positive energy amount against the Rabbit’s energy bounds. Allow at most one refund for that round and name the recipient in the cue and ledger or Field Updates. | Verify first and later escapes, reset at a new round, last-tick ordering, multiple same-tick escapes, ineligible causes, energy near cap, and a node transition. The cue reports the actual applied delta for the same Rabbit as the event. Resolve the full-energy and ordinary burrow cases before fixing expected outcomes. |
| JU-R08 | Expanded pilot | Provide a pressure recap at draft, a visible equip state, and feedback at the payoff’s normal point in the UI. Distinguish route outcome, run observations, Field Data and permanent rewards at a true terminal result. | Walk a player through existing GalapagOS setup, map, simulation, shop, round settlement and results. The player can identify the trigger, the outcome, and the choice it affects. Verify failure or a pilot cutoff is labeled accurately and follows the route’s current settlement behavior. |
| JU-R09 | Both runtime slices | Preserve the existing path for older profiles, non-pilot routes and supported replays. Capture enough provenance to replay the enabled path using the configured effects and ordered actions. | Compare Unity and portable execution for the supported pilot path. Validate baseline route behavior, older profiles and preserved replay compatibility. Match stable IDs, relevant snapshots, ordered decisions, effect results and ledger receipt identities. |
| JU-R10 | Pilot comparison | Compare player choices and system outcomes under frozen inputs. Include early failures and actual opportunity counts when interpreting either branch. | Record run and build ID, scenario and seed, starting profile, offer order, choices, outcome and failure tick if applicable. Record escape outcomes per resolved chase and same-Rabbit feeding. For Panic, record eligible offers, skips, payout, spending and later pressure. Capture player explanations separately. |
| JU-R11 | Later review | Introduce stretch score only after a testable profile defines the inputs and rules shown at launch. Report contribution lines separately from Field Data and permanent rewards. | Score replay gives the same result for the same profile and evidence. Birth-based contributions use distinct qualifying individuals with birth provenance, and purchased individuals remain distinguishable. Compare matching profiles and disclosed assistance rules. |
| JU-R12 | Later review | Assess guided offers, alternate map pressures and new Trinket timing through separate content slices. Each addition declares its eligibility, timing, scope and use limit. | Compare guided and existing seeded offers, including reduced pools and linked choices. An alternate habitat changes what players value. A manual or scoring Trinket has inspectable inputs and a repeatable outcome. |

## 3. Rules to resolve in review

| Decision | Needed by | Proposal or question |
| --- | --- | --- |
| JU-D01 | First runtime slice | Confirm one Journey-local slot, Equip or Pass at Shop 1, and the view at later shops during the pilot. |
| JU-D02 | Expanded pilot | Define unaided escape, whether ordinary burrow entry qualifies, same-tick priority, the first-at-cap rule, and the refund. The UI example uses +4 energy. |
| JU-D03 | Pilot baseline | Confirm exact route and offer fixture, one verified reachable seed and one early-failure seed, and the human-play procedure. |
| JU-D04 | Later review | Decide which to test first after the pilot: guided offers, a map variant, or stretch scoring. Decide production Trinket acquisition and replacement after reviewing the single-slot result. |

## 4. Sources

- [Design and build plan](JOURNEY_UPGRADE_DESIGN_AND_BUILD_PLAN.md) and [expanded node map](diagrams/journey-upgrade-node-map-expanded.svg) and [tier-to-target map](diagrams/journey-upgrade-targets-expanded.svg).
- [Upgrade System Direction](UPGRADE_SYSTEM_DIRECTION.md), [Gene Lab and Journey progression PDD](GENE_LAB_JOURNEY_PROGRESSION_PROCESS_DESIGN.md), and [current project context](PROJECT_CONTEXT.md). Later FD2 decisions and current source control when earlier documents differ.
- [Field Data session](../Assets/Scripts/Game/Simulation/FieldDataJourneySession.cs), [Field Data ledger](../Assets/Scripts/Game/Simulation/FieldDataJourneyLedger.cs), and [Panic prototype handoff](handoffs/2026-11-25-1347-codex-vs-a3-panic-piggy-bank-trinket.md).
- [Project working state](WORKING_STATE.md), [upgrade and ecology balance guide](Studio%20Guidelines/SG-005-UPGRADE-AND-ECOLOGY-BALANCE.md), and [VS-A3 delivery reference](https://trello.com/c/wf9cwfhD).

