# Forest Edge upgrade systems roadmap

**Planning draft · December 12, 2026**

## Outcome

A player can equip a Genome and choose a habitat before launch, choose Journey upgrades in response to what happens, and spend Field Data on a Trinket that fits the run. A successful finish turns unspent Field Data into species data for the next Genome purchase. The player can explain what changed in the habitat and what they gained or gave up by spending.

The first implementation runs through the normal GalapagOS Rabbit expedition. The current Forest Edge Rest Stop gives us a place to test acquisition. The rules for offers, purchases, and effects can support other placements as the Journey layout evolves.

### The three pillars

| Pillar | Player choice | First example |
| --- | --- | --- |
| Genome and map | Choose what you bring and what habitat pressure you face. Genome research is permanent. Equipped choices and the selected scenario are set at launch. | Equip Long Stride to make Faster Movement eligible. Later, choose between standard Forest Edge and a variant with one more starting Fox. |
| Journey upgrades | Adapt during the current Journey. Mutations change the Rabbits. Terrain upgrades change the board. | Draft Faster Movement to help Rabbits break pursuit, or choose Shelter Shrubs at Rest Stop to add cover on the next board. |
| Trinkets | Pay Field Data for an effect that changes what a specific event is worth. One equipped slot lasts for this Journey. | Second Wind rewards a confirmed escape with energy. The litter Trinket rewards the first successful litter of a round with Field Data. |

Shelter Shrubs is a Journey upgrade for the next board, proven at the Forest Edge Rest Stop before Burrow Study. A habitat variant that a player unlocks and selects across Journeys belongs to Genome and map. [Shelter Shrubs authoring](../TILE_AUTHORING_GUIDE.md#author-a-shelter-shrubs-upgrade)

### Agreed economy and test values

- Resolve the Rest Stop refresh before offering **Buy & Equip** or **Pass**. Backing out leaves the offer pending and the refresh resolved. A player who is short sees the offer, the shortfall, and Pass.
- A Trinket purchase and equipment change commit together. The same Journey wallet receives ordinary income, pays for the Trinket, and supplies the ending balance for settlement. Routine Rabbit and Plant purchases at round breaks are outside this pilot.
- **Second Wind costs 20 Field Data (FD).** Each Rabbit can recover up to **4 energy once per round** by escaping an active Fox pursuit. Running clear or entering an ordinary burrow can qualify. The feedback reports the actual gain.
- **The litter Trinket costs 10 FD for now.** It pays **5 FD** for the first successful litter of the played Rabbits each round while equipped. Two paying rounds earn back the price before settlement.
- On a successful Rabbit finish, use the existing baseline of **10 FD per Rabbit Data** before research modifiers and **10 Research Data**. Rabbit Data buys Rabbit research. Research Data funds shared research and Genome loadout resets. A failed Journey forfeits its run wallet and pays no permanent rewards.
- Panic Piggy Bank stays in the existing prototype history and goes back to economy design review. The paid pilot starts with Second Wind.

For the worked example, hold ordinary income after the offer at 40 FD, arrival balance at 40 FD, successful finish, and base conversion. Buying Second Wind leaves **60 FD → 6 Rabbit Data**. Buying the litter Trinket with three payouts leaves **85 FD → 8 Rabbit Data**. Passing leaves **80 FD → 8 Rabbit Data**. An existing balance of 14 Rabbit Data reaches the 20 needed for Efficient Digestion in all three cases, assuming the player already owns Tough Hide. These numbers illustrate the choice. Live reviews use actual incomes and outcomes.

Create a Trinket asset from **Assets → Create → Salty Game → Trinket**. In the Inspector, set a unique Trinket ID, display name, effect, effect value, and **Field Data Price**. Add the asset to **Additional Trinket Offers** on the Rest Stop node. A price of zero uses the Rest Stop default. Each offer shows its own cost and, when needed, how much more Field Data the player needs.

## Ten-week plan

The five sprints are relative two-week blocks. Their labels are for this roadmap. Trello sprint IDs, dates, owners, estimates, and team availability are open. The project’s planning reference is about 20 hours per developer per two weeks. Fit the committed cards to actual capacity and account for remaining S6 work.

### Sprint 1 · Weeks 1–2 · Verify and define the loop

| Draft card | Deliverable and completion check | Dependency or parallel work |
| --- | --- | --- |
| FE-01 · Verify the normal Forest Edge opening | Launch normally and freeze the first legal sequence that reaches the Rest Stop and can be repeated. Record build, seed, profile, equipped Genome, ordered choices, survivors, Mutations, and wallet. Record one early failure and its cause or last known state. | Can start from the current game. Prior seeds are candidates for this path. |
| FE-02 · Define the Rest Stop flow | Show refresh, then Buy & Equip or Pass, map return before confirmation, and entry to the next board. Show how the pending offer reopens without another refresh. | Can run alongside FE-01. |
| FE-03 · Trace one purchase across two Journeys | Keep the numbered example above as a reference. Trace a Genome choice, a draft pick, a Trinket purchase, settlement, and a permanent purchase on return. | Reviewed design reference for purchase and results. |
| FE-04 · Define the purchase rules | Agree on the one slot, price and shortfall display, confirmation, Pass, repeated input, and Journey reset. | Shares the offer states with FE-02. |
| FE-05 · Define Second Wind | Specify open-ground and burrow escapes, energy bounds, full-energy behavior, same-tick order, last-tick behavior, and the refund record. | Can be reviewed independently of shop visuals. |
| FE-06 · Prepare the buy-or-pass comparison | Write the repeatable opening and evidence checklist for escape opportunities, same-Rabbit feeding, and settlement. | Uses the recorded opening from FE-01. |

**Sprint exit.** A teammate can reproduce the normal opening and use the purchase, effect, and reporting rules to start implementation.

### Sprint 2 · Weeks 3–4 · Make paid Second Wind playable

| Draft card | Deliverable and completion check | Dependency or parallel work |
| --- | --- | --- |
| FE-07 · Buy and equip Second Wind | Use the normal wallet. Buy at 40 or exactly 20 FD, show the shortfall at 19 FD, and support Pass and back-out. Confirm one debit and one equipped item through the next board. | Purchase logic and offer UI can build against FE-04 in parallel. Check the foundation in VS-A3. |
| FE-08 · Apply the Second Wind refund | Credit each qualifying Rabbit once per round, above ground or while sheltered. Cover repeat escapes by the same Rabbit, multiple Rabbits escaping on the same tick, the energy cap, full energy, and a refund on the last tick of a round. Keep a record of the applied amount and escape cause. | Runs alongside FE-07 once the equipped item is available to simulation. |
| FE-09 · Show the Second Wind payoff | Show one cue by the Rabbit or burrow and one Field Updates entry from the same refund record. Keep the entry readable after a board change and the cue readable in Reduced Motion. | Start with sample receipts while FE-08 is built. See FE-ART-01. |
| FE-10 · Settle the actual Journey wallet | Route the normal Rabbit Forest Edge finish through the existing wallet-based settlement once. Show successful deposits and failed-run forfeiture. Verify retry and reopen against duplicate awards. | Can develop against fixed balances alongside purchase and effect work. |
| FE-11 · Verify launch through Gene Lab | Run Buy, Pass, and early failure through the normal launch. Trace the actual wallet through settlement, a Gene Lab purchase, and eligibility on a new Journey. Record repeatable inputs and check compatible profiles and supported replay behavior. | Integration check after FE-07 through FE-10. |

**Sprint exit.** A teammate can buy Second Wind, see the actual refund, finish with an auditable balance, and use the deposited data on the next build.

### Sprint 3 · Weeks 5–6 · Measure value and readability

| Draft card | Deliverable and completion check | Dependency or parallel work |
| --- | --- | --- |
| FE-12 · Compare Second Wind with Pass | Use matched runs with the same Faster Movement pick. Count resolved chases, eligible escapes, actual refunds, same-Rabbit feeding, and actual settlement. Retain early failures. | Uses FE-06 and the integrated build. Can run alongside FE-13. |
| FE-13 · Review internal team playthroughs | Collect observations from Bevin, Salty, and Chrono as available. Capture what each noticed, why they bought or passed, and whether they would make the same choice again. | Team feedback can proceed alongside the scripted comparison. |
| FE-14 · Compare builds with and without Faster Movement | Compare take versus skip at the same Mutation offer and Buy versus Pass at the Trinket offer. Report how movement changes escape exposure and useful refunds. | Reuse FE-12 recording and count both escape types. Use a verified opening where the offer appears through the normal draft. |

**Sprint exit.** The team can point to what the Trinket changed, what was understood, and which finding to act on. If exposure is too low, record how often players reached the offer and what evidence is missing. Record automated evidence and the team’s decision separately.

### Sprint 4 · Weeks 7–8 · Revise and test a launch choice

| Draft card | Deliverable and completion check | Dependency or parallel work |
| --- | --- | --- |
| FE-15 · Fix and replay the biggest pilot issue | Pick one problem from Sprint 3, define the expected improvement, and replay the case. If the team accepts the pilot as-is, use the capacity for the next confirmed interaction. | Uses the Sprint 3 decision. |
| FE-16 · Add a selectable Forest Edge pressure variant | Let the player choose standard Forest Edge or one extra starting Fox in the planner. Make both available for the test. Preserve the selected variant in run inputs and compare how it changes the build or purchase decision. | Can build separately from FE-15. Reuse existing woodland and Fox art first. |

**Sprint exit.** The first Trinket has a reviewed iteration and the team has evidence about whether a pre-launch pressure choice changes what it values in a build.

### Sprint 5 · Weeks 9–10 · Test a meaningful shop choice

| Draft card | Deliverable and completion check | Dependency or parallel work |
| --- | --- | --- |
| FE-17 · Work through the litter offer on paper | Use the worked example above and the 10 FD prototype price and 5 FD payout. Explain when to buy either item or save the wallet. | Reviewed design reference for FE-18. |
| FE-18 · Add the paid litter Trinket | Put both items in the same offer. Credit 5 FD once per round on the first successful litter while equipped. Verify multiple kits, two same-tick litters, last-tick birth, round reset, and balance through settlement. | Reuse FE-07 purchase rules. Simulation and payout UI can use the same record. See FE-ART-02. |
| FE-19 · Compare the litter Trinket, Second Wind, and Pass | Test two seeds on standard Forest Edge with Faster Movement and Faster Gestation as the two build paths. Reproduce the same pre-offer state within each three-way comparison. Record chases, paying litter rounds, use of refunds, food, survival, wallet, and settlement. | Up to 12 runs if all four openings reach the offer. Report early failure and divergent actions. |

**Sprint exit.** The team can name a situation where each offer choice makes sense and point to evidence. If one choice wins across both builds or rarely gets a chance to trigger, record the next smallest test before changing its values.

## Art and icon tickets for Chrono

Chrono is the proposed art owner, subject to availability. UI engineering owns import, wiring, and screenshots in the actual screens. The existing [image dictionary](../../Assets/UI/ImageResources.xaml) already includes woodland art, Fox and Rabbit portraits, and icons for Escape, Birth, and Burrowing.

| Draft card | Deliverable and completion check | Needed |
| --- | --- | --- |
| FE-ART-01 · Second Wind icon | One transparent icon that reads as an energy recovery effect. It must be distinguishable from the existing Escape and Escape Instinct icons. Check it on the offer card, the small board cue, and Field Updates. The same icon can serve all three if it reads at each size. | Sprint 2. UI supplies the rendered sizes and palette or a screenshot early. Existing art can stand in while the feature is wired. |
| FE-ART-02 · Litter Trinket icon | One transparent icon that communicates a litter-linked reward and reads distinctly from both Second Wind and the generic Birth event. Check it in the two-choice offer and the payout line. | Sprint 5. Can start once the team confirms the item name and visual direction. |
| Conditional · Forest Edge variant marker | Start with existing woodland art, the Fox icon, and an explicit “One extra Fox” label. If both options still look interchangeable in the planner, request one small variant marker and verify it at the rendered size. | Sprint 4 only if the planner review shows a need. |

Hand off the editable source and transparent export, agreed sizes, and intended placements. Use visible text as well as the icons for cost, shortfall, equipped state, and reward amount. Register new art through [SG-006](../Studio%20Guidelines/SG-006-NOESIS-IMAGE-RESOURCE-PIPELINE.md) and check it at the size where players will actually see it.

## Trello handoff

- Add one roadmap reference under **Roadmap & Milestones** and link draft card IDs to their executable cards. For each card, carry over the finish check and dependencies. Add the assignee, estimate, and actual sprint ID when the team schedules it. Use **Backlog & Ideas** for unscheduled cards and **Upcoming Work** for the agreed next sprint.
- FE-02 through FE-05 and FE-17 capture reviewed design. Link them as references or include them as acceptance checklists on implementation cards. FE-01 still needs its normal-route verification, and FE-06 needs a playthrough script based on the verified opening.
- Link [VS-A3](https://trello.com/c/wf9cwfhD) as the active Trinket foundation for FE-07 and FE-08. Keep its authored skeleton and prototype verification distinct from the new player purchase, effects, and icons.
- Reference [FD2-T10 settlement UI](https://trello.com/c/Cqfr2WyU), [FD2-T11 Gene Lab economy](https://trello.com/c/YJwJtQ2e), and [FD-T14 replay evidence](https://trello.com/c/XB3Yc2j7) as completed foundations. FE-10 and FE-11 prove reuse in the normal Rabbit Forest Edge flow.
- Link the two icon cards to their UI consumers and the existing [art production pipeline card](https://trello.com/c/agj7hFde). The existing [Forest Edge feedback review](https://trello.com/c/xqXLWakH) is a reference for presentation checks.
- Check the [S6 control card](https://trello.com/c/VaZ4dO81) before scheduling capacity. The [kickoff workflow](../SPRINT_KICKOFF_WORKFLOW.md) defines the distinction between backlog, upcoming work, and an active sprint.

### Discord handoff after the board update

Share the roadmap card and the first scheduled cards with Salty. Summarize the decision to build in the normal Rabbit Journey, the 20 FD Second Wind pilot, the three-pillar goal, and the first execution item. Call out the two proposed Chrono icon cards and which handoffs still need owners or estimates.
