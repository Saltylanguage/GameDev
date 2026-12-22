# Journey Upgrade Systems Process Design

**Document PDD-JU-001 · Draft 0.1 · December 10, 2026**

Internal review draft for Salty GameDev. The [Requirements Document](JOURNEY_UPGRADE_REQUIREMENTS.md) gives the scope and acceptance criteria. The [design and build plan](JOURNEY_UPGRADE_DESIGN_AND_BUILD_PLAN.md) preserves the research, both system diagrams, and the comparison with the current game.

## 1. Purpose and participants

Build the first playable Trinket discovery into the existing Forest Edge Field Data path. Start with Panic Piggy Bank in Shop 1, add Second Wind after the payout path is verified, then use the same opening to compare what the two effects change. Schedule broader progression work after the design review of those results.

| Participant or system | Responsibility |
| --- | --- |
| Player or playtester | Choose the Genome and route, make round and shop decisions, and explain which outcomes influenced each choice. |
| Journey session and ledger | Own the route position, confirmed discovery, round decisions, Field Data transactions, and terminal settlement. |
| Simulation and presentation | Resolve the actual creature event and applied effect in the simulation. Present the result on the board, in Field Updates, or in settlement. |
| Design reviewer and sprint planner | Confirm pilot rules and the evidence required to proceed. Review results and decide the next slice. The team assigns implementation and review owners during planning. |

Proceed from the December 10 reference baseline, ProjectMain at 1067b4ea. The source has authored Forest Edge route and shop boundaries, seeded Mutation offers, a Field Data wallet and ledger, and an Editor-assigned Panic Piggy Bank effect. The live comparison and Rest Stop equip flow remain pilot work.

## 2. Player process

| Step | What happens | Requirements |
| --- | --- | --- |
| P-01 · Launch | Select Rabbit and Forest Edge. Confirm the route and equipped Genome. Preview known pressures and example eligible Mutation paths. Freeze the resolved configuration at the existing launch boundary. | JU-R01, JU-R09 |
| P-02 · Run and draft | Run to the ordinary round decision. Settle the round and review the pressure recap. Choose an eligible Mutation or Skip. Reveal the confirmed result, then offer existing population controls where that round permits them. Continue. | JU-R02, JU-R05, JU-R06, JU-R08 |
| P-03 · Finish Simulation 1 | Resolve the usual node reward at the end of the six-round node. Return to the map and select Shop 1. Treat node reward and shop discovery as separate decisions. | JU-R02, JU-R03, JU-R06 |
| P-04 · Visit the first Rest Stop | Show discovery in Shop 1 after the normal node reward is resolved. Select one eligible Trinket and confirm Equip, or Pass. Show the equipped state. Keep the shop's existing spending and return-to-map flow. | JU-R03, JU-R04 |
| P-05 · Enter Simulation 2 | Return to the map, then enter the next simulation. Continue with the selected survivors, Mutation build, wallet and one-slot state. Use the new node’s authored board and pressures. | JU-R04, JU-R07, JU-R09 |
| P-06 · Observe the effect | For Second Wind, see which Rabbit got energy and follow it through the same round. For Panic, weigh the available Mutation against the previewed Skip payout. Where available, spend or save the FD after confirming the choice. | JU-R05, JU-R06, JU-R07, JU-R08 |
| P-07 · Review | Record the pilot at the end of the second simulation or at earlier termination. A real clear or failure follows existing route rules. At a true finish, show survival, observations, wallet, and the applicable permanent settlement. A later score may add a distinct breakdown. | JU-R08, JU-R10, JU-R11 |

### Exceptions the player can encounter

- Population reaches zero. Follow existing failure and settlement rules. Capture where the run ended, even when it ended before the first Rest Stop.
- Fewer eligible Mutations remain. Show the valid choices that exist and preserve current empty-offer behavior. The Panic payout requires a real pending ordinary offer.
- Player selects a Trinket then returns to the map before confirming. Keep the slot empty and the discovery pending. A confirmed Equip or Pass resolves discovery once.
- The player opens an already resolved discovery or round decision. Show the result and current wallet. The same confirmation adds zero additional effects or receipts.
- A question about Second Wind eligibility cannot be settled from a mock. The review needs explicit rulings for ordinary burrow entry, energy at cap, and simultaneous hunt resolutions before making those cases pass/fail checks.

## 3. Forest Edge paper walkthrough

Use the same approved profile, seed, offer fixture and opening choices for both branches. Capture unscripted player answers before suggesting the example pick. The fixture candidate has Heightened Senses, Long Stride, Efficient Digestion, Burrowing, Expanded Burrows, Shared Burrows, Seed Dispersal, and Litter Upgrade equipped. The catalog and active rule set determine actual eligible picks. In the current Rabbit catalog, Long Stride opens Faster Movement and Heightened Senses covers Keen Senses and Long Vision.

| Simulation 1 round | Candidate choice | What the test should capture |
| --- | --- | --- |
| 1 | Keen Senses | The player’s reason to prepare for pursuit and any baseline chase evidence. |
| 2 | Faster Movement via Long Stride | Whether the player expects earlier detection and faster movement to work together. |
| 3 | Efficient Digestion | The observed food pressure and the tradeoff with another useful choice. |
| 4 | Burrowing | Whether references to shelter in the recap or board make the choice understandable. |
| 5 | Expanded Burrows | Whether the prerequisite is active and the player can explain what capacity changes. |
| 6 | Resolve the normal node reward | Capture wallet and survivors, then return to the map. Enter Shop 1 and split the two branches here. |

The following script proposes observation points and decisions for the six post-stop rounds. Confirm the actual offers and pressures during fixture work.

| Simulation 2 round | Second Wind branch | Panic Piggy Bank branch |
| --- | --- | --- |
| 1 | Watch a confirmed unaided escape. Follow the Rabbit receiving energy through its next feeding opportunity. Log other escapes in the same round. | Observe the round and check whether the real offer is eligible for a payout. Use a stable-population example if available to show the usual Skip. |
| 2 | Record whether the player follows a movement or food option after seeing the payoff. | Paper fork: 14 → 10 Rabbits and 26 FD. Compare taking Seed Dispersal with Skip for 10 FD. Replay Skip and buy 5 Plants, then Skip and save. Verify separate 10-FD transactions and the 36 or 26 FD balance. |
| 3 | Check a fresh round resets the use limit. Compare eligible escape exposure and same-Rabbit follow-through under the alternate choice. | Look for food use and hunger after an intervention. If the next pressure is pursuit and Shared Burrows is eligible, compare that shelter pick with an eligible Skip. |
| 4 | Record whether repeated refunds change the next useful pick and whether the player sees the cue without help. | Compare the value of keeping the wallet with taking an available Mutation. Keep the reason the player gives. |
| 5 | Observe the effect under the final ordinary draft of the node. Capture any competing pressure that makes escape recovery less useful. | Check additional eligible or ineligible outcomes that naturally occur. Capture whether repeated payouts would encourage neglecting recovery. |
| 6 | Capture survival, Chase/Trinket totals and follow-through at the pilot cutoff. | Capture survival, the full award and spend log, and remaining Field Data at the pilot cutoff. |

### Evidence for comparison

| Question | Evidence to collect | Interpretation |
| --- | --- | --- |
| Does movement help find chances for Second Wind? | Matched baseline, movement only, Second Wind only and both when fixture and exposure support them. Log resolved chases, confirmed unaided escapes, eligible triggers, applied energy, Rabbit ID, and whether that Rabbit fed in the round. | Compare rates using the relevant opportunity count. Feeding after a refund shows a sequence to investigate. Matched branches are needed to estimate what the combination changed. |
| Does Panic create a useful recovery choice? | Log the same declining round as Take, Skip/spend and Skip/save. Keep offer IDs, opening and closing population, timestamps, ledger receipts, spend and next-round food and hunger. | A useful choice can change with pressure. Check whether the incentive repeatedly beats useful adaptations or encourages preventable losses. |
| Do players recognize the interaction? | Ask after the same decision what triggered it, what changed, and why they chose their next action. Capture all starts and whether each player reached the stop. | Treat the player explanation, observed behavior and simulated outcome as separate evidence. Review all three before approving broader content. |

## 4. Delivery gates

| Stage | Implement or verify | Ready for review when | Trace |
| --- | --- | --- | --- |
| 0 · Establish the baseline | Freeze route version, build, species/Genome snapshot, catalog, seed and action order. Run the authored opening through existing rules. Check a reachable first stop and an early-collapse case. | A teammate can repeat both outcomes and identify the actual round, offer and route boundary. Working State reports 10100 reaching a clear and 10101 failing in prior checks. Revalidate them on the exact pilot fixture. | JU-R01, JU-R02, JU-R09, JU-R10 |
| 1 · Discover Panic at Shop 1 | Add opt-in discovery to the existing shop flow. Keep the definition separate from confirmed equipment. Connect the existing Skip preview and idempotent ledger receipt to the equipped state. | Equip and Pass complete the route transition. Test take, ineligible Skip, node reward, repeated input, map navigation, and plant spend. Verify the Editor-assigned test route remains compatible. | JU-R03–JU-R06, JU-R08, JU-R09 |
| 2 · Add Second Wind | Resolve the event at the shared confirmed hunt outcome. Apply a bounded energy change via the simulation, then let the UI show the resulting receipt. Present it alongside Panic in the same discovery. | Review the settled eligibility rules, deterministic first use and same-tick ordering, cap behavior, round reset, and event/receipt agreement in Unity and portable replay. | JU-R03, JU-R07–JU-R09 |
| 3 · Run the two-branch comparison | Execute the matched Forest Edge comparison and collect player feedback. Store a run manifest, event and receipt summaries, and separate factual, interpretive and decision records. | The design team reviews trigger clarity, branch decisions, exposure counts and early failures. Record the human decision and any change needed for a second run. | JU-R08–JU-R10 |
| 4 · Improve choice discovery | Compare guided and existing seeded offers. Evaluate one authored alternate pressure profile. Test a simple stretch score if the team selects it. | Verify tradeoffs on matching inputs. Each score line is independently reproducible and clearly separated from currency and survival. | JU-R11, JU-R12 |
| 5 · Expand proven behavior | Evaluate timed manual rescue such as Emergency Bolt-Hole, a bounded result effect such as Family Album, and production acquisition or slot expansion in distinct slices. | Each addition has an eligibility rule, effect target, timing, limit, outcome receipt and replay case. New scenario mechanics have their own review. | JU-R11, JU-R12 |

## 5. First engineering handoff

- **Journey state and ledger.** Use the existing Field Data session and ledger for equip/pass, ordinary Skip preview and the award. Persist eligibility and confirmation in the existing supported run decision history. Store the resolved definition separately from the equipped instance and keep each payout tied to the Journey, decision boundary and Trinket.
- **Runtime event.** Use confirmed hunt resolution as the candidate source for Second Wind. Keep a stable hunt or resolution identity, Rabbit, hunter, tick, cause, and applied energy delta. Share the rule between Unity and portable execution. Use the applied result to drive XAML and Field Updates.
- **Fixture and compatibility.** Gate the pilot route without changing normal offer weighting. Use the same eligibility checks for authored offers. Exercise the legacy launch-assigned Panic case, normal route, previously saved profiles and supported replay path.
- **Verification.** Start with targeted rules and determinism tests. Then walk the Noesis entry points with the playable fixture. Record the experiment, runs, report, analysis and human decision in the order defined by the project’s reporting guideline.

## 6. Reference material

- [Requirements Document](JOURNEY_UPGRADE_REQUIREMENTS.md), [design and build plan](JOURNEY_UPGRADE_DESIGN_AND_BUILD_PLAN.md), and [Field Data process](FIELD_DATA_PROCESS_DESIGN.md).
- [Field Data test route](../Assets/Data/TestData/FieldDataStarterDefinition.asset), [SpeciesSimulationRunner](../Assets/Scripts/Game/Simulation/SpeciesSimulationRunner.cs), [hunt resolution](../Assets/Scripts/Game/Simulation/CreatureProgression.cs), and [simulation HUD](../Assets/UI/HUD/XAML/V_Window_CellSimulation.xaml).
- [Replay parity tests](../Assets/Tests/Editor/FieldDataReplayParityTests.cs), [AI-generated reports guideline](Studio%20Guidelines/AI_GENERATED_REPORTS.md), [upgrade planning concerns](Planning%20Concerns/upgrade-system.md), and [VS-A3 delivery reference](https://trello.com/c/wf9cwfhD).

