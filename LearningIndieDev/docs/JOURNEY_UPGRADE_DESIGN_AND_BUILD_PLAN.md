# Journey upgrade design and build plan

**Draft for design review, December 10, 2026**

Bevin reported that Salty liked the overall structure in their design meeting. The three tiers below carry that direction forward. Offer weights, Trinket acquisition and limits, score rules, scope, and sequencing are proposals for review. Existing approved product rules remain in [Upgrade System Direction](UPGRADE_SYSTEM_DIRECTION.md) and [Project Context](PROJECT_CONTEXT.md).

| Design view | What to read |
| --- | --- |
| [Expanded node map](diagrams/journey-upgrade-node-map-expanded.svg) | The original dark flow with oval nodes, now expanded into the rules and choices under each tier. |
| [Expanded tier-to-target map](diagrams/journey-upgrade-targets-expanded.svg) | The green, blue, and rust arrows show which tier touches each shared target, from species stats to round feedback and settlement. |

## Player experience

Choose what you want to bring into a Journey. Watch the animals meet the first pressure. Draft an adaptation, notice what it changes, and decide whether to build on it or pivot. Find a Trinket that changes the value of a recognizable moment. The outcome should give you a reason to make a different choice on the next round or the next Journey.

| Tier | What the player controls | Timing and scope |
| --- | --- | --- |
| **Permanent upgrades** | Research and equip Genome nodes. Select an available Map profile with a known starting world and declared scenario rules. | Research ownership persists. Freeze the equipped Genome by species and the selected scenario at launch. Ordinary research makes a Mutation eligible. A named starter effect may apply at launch when its rule explicitly says so. Active Genome effects apply to the matching species even when that species is not the player selection. |
| **In-Journey upgrades** | Choose a Mutation or Skip at a round break. Use Field Data to buy any available intervention or shop effect through the existing route flow. | The chosen Mutation applies in order to the selected species for the rest of this Journey. Keep normal prerequisites, exclusions, and rank limits. Wallet purchases have their own receipt and scope. |
| **Trinkets** | Discover an eligible effect, equip it or Pass, then benefit when its condition is met or choose when to use it. | The pilot proposes one active slot at the first Rest Stop. The equipped item has a stated trigger, target, result, and use limit. Its remaining state carries into a new node and ends with the Journey. Future ownership, additional slots, and replacement rules still need a decision. |

### Guide the draft using what the player just saw

1. At launch, show the map's known pressures and examples of Mutations the loadout makes eligible. Preserve explicit introductory exceptions and linked offers.
2. At round end, show a small recap of the relevant pressure, such as fox losses, hunger, or a full burrow. Then offer up to three distinct eligible Mutations. The proposed recipe gives the player an immediately useful choice, a plausible continuation, and another direction when the pool supports all three. Show fewer when necessary and keep Skip available.
3. At a Rest Stop, the pilot presents one or two usable Trinkets and Pass. Show the requirement before equipping. For example, Bolt-Hole becomes relevant once Burrowing is active, and its charge is usable only when the current board has a valid empty burrow near a threatened Rabbit. Confirm a discovery once and activate the confirmed selection for future play.
4. Start the next round or node with the applied build. The selected survivors and their identity carry to a new node. The new habitat supplies other populations, terrain, and shelter opportunities under that node's rules.

### Give each payoff a visible moment

| Timing | Example | What the player should see |
| --- | --- | --- |
| **After an event resolves** | **Second Wind** proposes an energy refund on the first eligible unaided escape each round. | Which Rabbit escaped, what energy changed, and whether that Rabbit reached food afterward. |
| **Player action** | **Emergency Bolt-Hole** proposes one rescue into a valid nearby empty burrow. | The threatened Rabbit, the destination, and the remaining use before committing. |
| **After a confirmed round choice** | **Panic Piggy Bank** awards 10 Field Data in the current prototype when the player skips a real offer after their population declines. | The amount on Skip and one ledger receipt after confirmation. Taking the Mutation, a stable round, an empty offer, and a node-reward Skip all yield zero Trinket FD. |
| **Journey results** | **Family Album** proposes a bounded score bonus for a kit from a qualifying litter that survives to the finish. | The specific qualifying litter and the bonus as a line item. |

Pursuits, shelter, and families provide combinations without a named set bonus. Keen Senses and movement can lead to a completed escape, then energy recovery and a feeding opportunity. Burrowing and Larger Litters can help a family survive while increasing food demand. Shelter near a feeding route makes the same upgrades more relevant than shelter the animals rarely reach. The first draft should teach one such interaction before broadening the catalog.

### Keep clear, score, and currency legible

- **Clear condition** is the route objective. Use the existing survival condition for the pilot. Keep separate Species and Biome success measures.
- **Journey score** is a possible stretch layer with declared rules at launch. Start with a few outcomes players can pursue, such as survivors and Journey-born kits still alive. A future explicit Trinket bonus can have its own line. Compare scores under the same declared profile and intervention rules.
- **Field Data** pays for Journey-local decisions. Reuse the existing ledger and settlement order. A conditional Skip payout should compete with a genuinely useful Mutation.
- **Persistent rewards** use the route's current settlement and profile rules. A later scenario unlock should name its own condition and currency or achievement relationship before it is connected to the profile.

### Research translated into design rules

| Research point | Design consequence |
| --- | --- |
| Familiar actions can earn new value and effects can have readable timing windows. | Keep escape, shelter, birth and Skip legible on their own. Name the trigger and show the actual payoff in the live cue, recap, or ledger. [Balatro](https://store.steampowered.com/app/2379780/Balatro/) · [Wingspan](https://wingspan.rulepop.com/#bird-powers) |
| Location and visible goals can change the value of the same build. | Reuse the authored map and pathing. Later compare two habitats with different shelter, food, or water arrangements under a declared score profile. [The Loopler](https://store.steampowered.com/app/4150860/The_Loopler/) · [Cascadia](https://www.alderac.com/wp-content/uploads/2025/04/Cascadia_BaseGame_Rulebook_Optimized.pdf) |
| Prerequisites and incoming threats can be shown before the player acts. | Preview what a Mutation can make eligible, and show the threatened animal and a valid target before a manual rescue. [Hades](https://www.supergiantgames.com/blog/hades-updates/) · [Into the Breach](https://subsetgames.com/itb.html) |
| Regular picks, rare discoveries, and shifting pressure support different phases of a build. | Give Mutation drafting a rhythm, use the first Rest Stop for a distinct Trinket choice, and vary later map pressures once the core loop is readable. [Slay the Spire](https://store.steampowered.com/app/646570/646570) · [Against the Storm](https://wiki.hoodedhorse.com/Against_the_Storm/Beginner%27s_Guide) |

## Comparison with the current game

Source inspection on December 10, 2026 used clean `ProjectMain` at `1067b4ea1b68020f2c643772ddf4945331519fa3`. The remote branch tip matched at the time of inspection. This comparison identifies source behavior and planned gaps. It does not establish that a new playtest route passes.

| Area | What exists on this baseline | What the expanded design needs |
| --- | --- | --- |
| **Genome and profile** | Per-species owned and active IDs, frozen snapshots and fingerprints, a Rabbit catalog with eight active capacity points, and separate research, equipment, and rank checks. FD2 and older Genome economy constants coexist. | Reuse the resolved FD2 profile and launch path. Show relevant eligibility in launch and draft previews. Preserve existing saves, named starter grants, and species identity. Avoid broadening Genome stats, prices, or reset rules as part of this pilot. [Genome contract](../Assets/Scripts/Game/Species/SpeciesGenomeContract.cs) · [FD2 definition](../Assets/Scripts/Game/Species/FieldDataPermanentProgressionDefinition.cs) |
| **Map and route** | Scenario assets resolve roster, starting counts, population bounds, and topology. Journey map and node assets describe connected nodes, condition snapshots and some population encounters. | Compose the first pilot from the existing Forest Edge route. Later introduce selectable alternate profiles and explain their pressures. The generalized event families and player-earned Map upgrades in the chart are design scope. [Scenario authoring](../Assets/Scripts/Game/Simulation/ScenarioDefinitionAsset.cs) · [Journey nodes](../Assets/Scripts/Game/Simulation/JourneyNodeAsset.cs) |
| **Mutation offers** | The Field Data session caches seeded, shuffled round and node offers, caps displayed choices, checks prerequisites and exclusions, and handles Burrowing requirements and rank limits. Long Vision and Keen Senses have a linked-offer rule. | Add an opt-in authored pilot sequence validated by the same eligibility rules. Test a guided draft separately, including the linked-offer and reduced-pool cases. [Offer creation and eligibility](../Assets/Scripts/Game/Simulation/FieldDataJourneySession.cs#L1164) |
| **Rest Stop and new boards** | The Field Data fixture has four six-round simulations and three shops. The runner can start the next simulation node, and selected-creature continuity is documented. Existing nodes own their reward and spending rules. | Add a single Trinket discovery decision at the first shop after resolving its existing node reward. Capture what carries across and what the new map supplies. Keep the paper pilot cutoff at the end of the second simulation. [Field Data route asset](../Assets/Data/TestData/FieldDataStarterDefinition.asset) · [Node transition](../Assets/Scripts/Game/Simulation/SpeciesSimulationRunner.cs#L152) · [Continuity decision](PROJECT_CONTEXT.md) |
| **Trinket acquisition** | The Inspector resolves a test asset and passes one immutable `JourneyTrinket` into `FieldDataJourneySession` at creation. The supported authored effect is the declining-round Skip bonus. | Keep definitions immutable and add explicit Journey-local equipment state at the Rest Stop. Record equip or Pass with the resolved effect and activation boundary. Keep the existing launch-assigned fixture compatible. [Trinket definition](../Assets/Scripts/Game/Simulation/TrinketDefinitionAsset.cs) · [Session](../Assets/Scripts/Game/Simulation/FieldDataJourneySession.cs) · [Editor/test route](../Assets/Scripts/Game/Presentation/SpeciesSimulationPreview.cs) |
| **Panic Piggy Bank** | The session inspects the settled phase, checks an unresolved real offer, and previews the payout. The ledger identifies the award by round and Trinket ID. | Prove the same preview and receipt after selection at the Rest Stop. Preserve its exact condition and once-per-eligible-round behavior for the pilot. Verify take, stable, empty, node-reward, and duplicate paths. [Session reward check](../Assets/Scripts/Game/Simulation/FieldDataJourneySession.cs#L194) · [Ledger receipt](../Assets/Scripts/Game/Simulation/FieldDataJourneyLedger.cs#L227) |
| **Second Wind and feedback** | `CreatureProgression.UpdateHunts` already confirms escapes and can award XP or emit a cue. XP awards cap and apply their own deduplication or avoidance rules. Field Updates already presents board events. | Read the hunt-resolution point for a stable simulation event. Keep eligibility explicit, because XP history is conditional and capped. Add the actual energy change and a matching receipt before using the UI as evidence of a synergy. [Hunt resolution](../Assets/Scripts/Game/Simulation/CreatureProgression.cs#L516) · [Field Updates](../Assets/UI/HUD/Scripts/VM_SimulationShell.cs#L1911) |
| **Score and rewards** | Run metrics and phase results exist. Field Data is settled in the Journey ledger. FD2 settles successful profile rewards separately. | A declared, versioned Journey stretch-score profile and a score receipt are design additions. Reuse outcomes as inputs. Keep both currencies and the survival clear rule independently traceable. [Run and phase results](../Assets/Scripts/Game/Simulation/SimulationRunResult.cs) · [Permanent settlement](../Assets/Scripts/Game/Presentation/FieldDataPermanentResults.cs) |
| **Replay and migration** | The portable definition and retained-manifest tests already validate snapshots and ordered actions for the established path. | Verify the exact coverage of the current Trinket route, then include discovery, equipment state, activation boundary, and resolved effect values in the enabled path. Validate old replays and profiles using their existing rules before making the new path standard. [Portable definition](../Assets/Scripts/Game/Simulation/FieldDataPortableDefinition.cs) · [Replay parity tests](../Assets/Tests/Editor/FieldDataReplayParityTests.cs) |

The playability notes report a December 9 clear on seed 10100 and an early failure on seed 10101. Both are useful for choosing a first reachability pair. Recheck them against the actual pilot fixture before using them as evidence for the new mechanics. [Working state](WORKING_STATE.md#december-9-forest-edge-survival-route-check-local)

## Proposed build sequence

The order below starts with the smallest shared seam and makes each expansion depend on a concrete result. Owners, sprint commitments, and estimates can be set after the team reviews the scope. The existing [VS-A3](https://trello.com/c/wf9cwfhD) skeleton and [S6 control record](Sprints/S6-control-record.md) are the project references for boundary and ownership.

| Stage | What to build | Ready to advance when |
| --- | --- | --- |
| **0. Establish the pilot baseline** | Freeze the current route, build, profile, seed, offer inventory, and action sequence. Verify the authored paper picks fit an actual equipped Genome within capacity. Identify the earliest reliable Rest Stop and a separate early-failure example. Run the two-node paper script with human choices recorded before presenting the authored picks. | The team can point to the exact stage where each scripted offer can occur, reproduce a reachable first stop, and explain where normal play diverges from the paper path. |
| **1. Make Panic discoverable at the Rest Stop** | Implement one opt-in offer with Panic Piggy Bank and Pass in the existing first shop. Resolve the normal node reward first, preserve shop spending, and record the confirmed Trinket separately from its definition. Connect the existing Skip preview and ledger to the equipped state. | Both choices can continue to the next node. The effect begins after equip. The eligible Skip earns one 10-FD receipt, repeated navigation or submission cannot award it twice, and the ordinary route still follows its established decisions. |
| **2. Add the Second Wind event and effect** | Use the existing confirmed-escape decision to emit or resolve the needed event through the shared simulation seam. Choose the eligible selected Rabbit and apply an explicit bounded energy change. Add one refund per round, a stable same-tick order, and a board cue backed by the applied result. Offer Second Wind alongside Panic. | Deterministic tests cover first escape, later escapes, a new round, ineligible sources, the last tick, and node transitions. Unity and portable evidence agree on event identity, effect, and resulting state for the supported replay. |
| **3. Run the two-node Forest Edge comparison** | Use the shared opening, first Rest Stop fork, and six post-stop rounds. Compare movement alone, Second Wind alone, both, and baseline under matched inputs where feasible. Replay a declining round as take, skip and spend, and skip and bank. | Players can describe the trigger, outcome, and reason for the next pick. Follow a Rabbit from escape to feeding and verify that a real 10-FD decision can change the player's spending. Record all starts and early failures alongside the branches that reach the stop. |
| **4. Improve discovery and add scenario variety** | Compare the existing seeded offer style with the guided draft on the same catalog. Add one alternate authored map pressure profile and a truthful preview once both initial paths are readable. Start an inspectable stretch score with a small set of existing measures if the team wants score comparison. | Eligible follow-ups appear often enough to discover, alternative builds remain useful, and the second map changes what players value. Explain score lines, preserve clear and payout rules, and compare versions under the same profile. |
| **5. Expand a proven system** | Consider Bolt-Hole for manual timing, Family Album for an end result, new scenario profiles, and extra Trinket slots as separate slices. Decide production acquisition and persistence after testing the existing slot. Extend content and authoring as demand becomes clear. | Each addition has a known timing, target, limit, replay path, and meaningful choice. New encounters and Biome rules use their own success measures. Release scope follows human design and playability review. |

## First engineering handoff

The first runtime slice is **Panic Piggy Bank at the first Rest Stop**. Reuse the existing session, ledger, route state, and Noesis round and shop views. Keep the resolved definition separate from the player's selection. Define a single confirm or pass action with an explicit activation boundary. Use the same decision payload for the result screen and any replay path. Add one real offer and one receipt before extending authoring to the second effect.

For **Second Wind**, use the source resolution of a chase to identify an actual escape. A provisional record should identify the Journey, round and tick, hunter and Rabbit, the cause of resolution, and the energy delta when a refund is applied. Use the hunt's start or other stable identity for deduplication, with a deterministic order if several escapes resolve together. Decide whether a normal burrow entry qualifies and how an energy cap affects the first eligible opportunity before tuning the amount. Apply and report only through the shared rules, and treat a live cue as a presentation of the result.

The existing [upgrade concern record](<Planning Concerns/upgrade-system.md>) covers stable attribute IDs, immutable provenance, order, research assets, compatibility, species identity, and separate scorecards. Apply it at the affected implementation boundaries. Keep playtest-only content isolated and use existing explicit handlers while the two effects establish their needs.

### What to capture in the first review

- **Candidate Genome for the walkthrough.** The eight equipped nodes are Heightened Senses, Long Stride, Efficient Digestion, Burrowing, Expanded Burrows, Shared Burrows, Seed Dispersal, and Litter Upgrade. Heightened Senses covers both Keen Senses and Long Vision. FD2 checks research prerequisites when nodes are bought and can freeze this set with its prerequisite nodes owned outside the eight equipped slots. This is a source-backed fixture candidate. The exact seeded offers and effect prerequisites still need a playable check. [FD2 eligibility and freeze rules](../Assets/Scripts/Game/Species/FieldDataPermanentProgressionDefinition.cs)
- **Shared opening across six rounds.** Keen Senses, Long Stride, Efficient Digestion, Burrowing, Expanded Burrows, then node settlement. Verify build-specific eligibility before the fixture is presented as playable.
- **Second Wind branch.** Record unaided escapes per resolved chase, which Rabbit received energy, when it fired, and whether that Rabbit fed. A larger raw escape count can reflect more chases. Compare rates and follow-through.
- **Panic branch.** In the paper example, a population drop from 14 to 10 creates a choice between Seed Dispersal and Skip for 10 FD. Five plants cost 10 FD. Verify spend, consumption and next-round hunger. Compare a later fox-loss round where taking Shared Burrows can be the better answer.
- **Player readout.** Ask what happened that made the player change their next pick before supplying an explanation. Record their words separately from the chase, wallet and survival evidence. Include early failures and eligibility exposure.

### Decisions to take into the next design review

1. Keep the first Rest Stop pilot at one Journey-local slot with equip or Pass, including what a subsequent shop shows.
2. Choose the exact Second Wind event and cap semantics, including confirmed normal shelter and energy-bound cases.
3. Agree on a reachable Forest Edge fixture, candidate comparison actions, and how to handle early failures without discarding them.
4. Decide when to introduce guided offers, map access, and a score target after the core interaction is understood.
