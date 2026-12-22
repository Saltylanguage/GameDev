# Project context

This document records durable product and design context that should carry across
Codex desktop and IDE conversations. Keep it concise, update it when a decision
changes, and do not treat research references as approved implementation work.

**November 18, 2026 species identity and roster:** Josh confirmed Rabbit, Fox,
Owl, Deer, and Wolf as the planned playable test roster. Rabbit is the
player-facing and canonical gameplay identity; new runtime and authoring data
use species ID `rabbit`. Profile stores written with the old `hare` ID and
Genome node prefixes migrate on load. Dated experiments and handoffs retain
their recorded names and inputs. The pinned M2 review remains the existing
Forest Edge/Rabbit route; adding the other species is separate test-first work
under VS-A7 and does not approve ecology or balance values.

## Unity plugin skills and project fit

**Field Data navigation, October 18:** Keep node-end Field Data settlement but
remove its population controls. After each simulation or shop, return to the
map and wait for the player to click the next ready node. Preserve the run/tick,
wallet and upgrades while waiting; entering a new simulation node creates a
fresh grid under the November 10 population rule below. Ordinary round-1–5 population
controls remain. Final success returns to the completed map; starting a fresh
journey is a separate action. This supersedes earlier pre-shop round-6 controls.

The Unity plugin provides on-demand specialists across these areas:

- Editor, search, and packages: `unity-cli`, `generate-editor-search-query`,
  `unity-package-management`.
- UI: `ui`, `ui-uitk`, `ui-ugui`, `ui-imgui`.
- 2D assets: `2d-pixel-perfect`, `sprite-editor`, `sprite-segment-3x3grid`,
  `manage-sprite-atlas`, `tilemap-palette-create`,
  `tilemap-ruletile-createempty`, `tilemap-ruletile-createfromsegment`.
- Rendering and performance: `migrate-birp-to-urp`, `urp-postprocessing`,
  `shader-graph-create-custom-node`,
  `validate-urp-render-graph-renderer-feature`, `optimize-text-mesh-pro`,
  `optimize-web`.
- Audio: `audio-setup-mixers`, `optimize-audio`.
- Other systems and integrations: `initialize-ai-navigation`,
  `physics-3d-collision`, `localization`, `build-live-game`,
  `setup-multiplayer-services`, `setup-vivox-voice-chat`,
  `implement-in-app-purchases`, `levelplay-unity-integration`, and
  `new-unity-project` for greenfield work.

This project also has Unity CLI's `com.unity.pipeline` package installed at
`0.7.0-exp.1`. When this project's Editor is open, `unity-cli` can connect to
it, discover its available commands, inspect or change live Editor state, and
run supported Editor operations, including capability-gated C# evaluation.
The project automation has two lanes: `Live` reuses a ready Editor for fast,
focused feedback, while `Clean` starts a CLI-managed batch Editor for full-suite
acceptance and reproducible evidence. `Auto` selects the available lane and
stops on busy, Safe Mode, or unreachable locked states. It does not require the
developer to close a healthy Editor before every check. The project also
registers a project-pinned `unity mcp` server for Codex; a Codex restart or new
task loads configuration changes. Use the project path to target this Editor
when others may be open, and include caller/skill attribution on direct
`unity command` calls.

Use the most specific available skill when a request enters its area. The
project routing, current constraints, CLI/package boundary, and canonical
verification commands are recorded in
[`UNITY_PLUGIN_WORKFLOWS.md`](UNITY_PLUGIN_WORKFLOWS.md). `unity-cli` covers
editor/build/test workflows and editor search is for read-only asset lookup.
Sprite and atlas skills apply to actual authored asset work; Tilemap/RuleTile
skills apply only to features that use Unity Tilemap.

Project decisions remain the authority for fit: Noesis/XAML and its MVVM
boundaries are the player UI architecture; the cellular board is a batched
Noesis renderer using the custom terrain resolver and authored SpriteAtlas;
authored terrain and its import settings follow the project guides; Unity 6/URP
versions and validation follow
[`AGENTS.md`](../AGENTS.md) and
[`UNITY_ENGINEERING_STANDARDS.md`](UNITY_ENGINEERING_STANDARDS.md). Unity UI
skills apply when a request specifically targets their Unity UI technology,
not as a reason to migrate Noesis. Plugin availability supplies implementation
guidance; it does not select product scope, approve a dependency/service, or
replace project validation. Pair the relevant Unity skill with Ponytail for
minimal choices and Correctness-First Engineering when the work has material
uncertainty or regression risk.

## Current game direction

- **December 17, 2026 Journey upgrade terminology.** The three pillars are
  Genome and map, Journey upgrades, and Trinkets. Mutations change the Rabbits
  during a Journey. Shelter Shrubs is a Journey terrain upgrade selected at
  Rest Stop for the next board. A permanent habitat unlock belongs to Genome
  and map. See the [Forest Edge upgrade roadmap](Sprints/FOREST_EDGE_UPGRADE_ROADMAP_DRAFT.md#the-three-pillars).

- **December 4, 2026 creature interaction tone:** Give major creature
  interactions a readable start, time to see what the animals are doing, and a
  distinct outcome. Use the expressive timing of classic woodland cartoons. A
  fox can sniff, perk up with an exclamation, then give chase. Show the activity
  on the board and its progress in the creature card, and record the outcome in
  Field Updates when it happens.

- **November 27, 2026 creature continuity:** Surviving individuals of the
  species selected for the journey carry their identity, state and family
  history into the next simulation node. Each new board starts with its
  authored populations for the other species and resources. Rabbits hiding
  in burrows surface on the new board. The existing event records can be
  linked to the same individuals across nodes. The creature history view,
  inheritance rules and goals remain open. See the
  [S6 design record](Sprints/S6-control-record.md#november-27-continuity-for-the-selected-species).

- **November 27, 2026 sprint control:** S5 is Closed after the accepted Field
  Data and GLJP work; unfinished WTR-01 was carried into the active
  [S6 Track A technical-foundations sprint](Sprints/S6-control-record.md).
  Track A is a staged technical preparation for M2, not an approval to complete
  every listed feature in the November 16–29 window. The current subset is
  VS-A1, WTR-01, VS-A3, VS-A6 and VS-A7. Josh owns the active subset and Sim
  may assist as available. Remaining estimates and review assignments are
  open. The full Rabbit Fun Pass play review and its
  three-response player accept/revise gate are reforecast after the Track A
  checkpoint; the representative Forest Edge/Rabbit route and ten M2 outcomes
  remain the acceptance contract. See the [transition handoff](handoffs/2026-11-27-1436-codex-s5-closeout-s6-track-a-kickoff.md).

- **November 19, 2026 Forest Edge wrapping:** Josh chose connected left/right
  and top/bottom grid edges for the authored Forest Edge route. Scenario assets
  now own topology; the Desktop preview and experiment runner inherit it unless
  explicitly overridden. The D5 visual review scenario also retains its
  existing wrapped setup. Other scenarios remain bounded. This changes
  movement, perception, combat, feeding, and reproduction at the seams, so
  earlier bounded route outcomes do not establish the new route's balance.
  No population or species values were approved by this change. See the
  [implementation handoff](handoffs/2026-11-19-codex-forest-edge-wrapping.md).

- **December 21, 2026 water and wrapping decision (VS-A1):** The user selected
  scenario-owned wrapping and bounded island maps. Each scenario owns whether
  its screen edges wrap. Ponds and lakes remain barriers to land movement.
  A river may continue across opposite edges only in a wrapping scenario when
  the water connection is valid. Island presets are bounded. Other layouts
  retain their authored wrapping setting, with land seams restricted to the
  same landmass. Replays preserve the original topology and generation inputs.
  The [WTR-01 proof](PROCEDURAL_WATER_DESIGN.md) now generates seeded water on
  scenario layouts and validates river continuity through the actual topology.
  Islands require bounded scenarios. Expedition Planner now previews and selects
  launch-only water settings while preserving scenario wrapping. The shore
  uses softened historical Desert sand with current Grass transition shapes.
  Inland shore follows shared water edges for one cell. The outer coast uses
  up to two cells, with diagonal contact on the first band to close corners.
  Narrow landmasses retain planting space.
  Shaped scenarios also receive the outer coast
  without a water preset. Drinking requires neighboring water. River banks
  and basin contours have seeded variation. Final visual approval remains open.
  See the [VS-A1 handoff](handoffs/2026-12-21-1524-codex-vs-a1-scenario-owned-water-topology.md).

- **December 2, 2026 shoreline wrapping:** Inland lakes and outer coastlines
  block traversal. In wrapped shaped maps, opposite screen-edge cells connect
  along their shared row or column when both belong to the same landmass.
  Portable replays use the exact connections saved with their original run.

- **November 18, 2026 cozy individual-led direction:** Josh selected
  low-population simulations where individual animal events matter, accepting
  the additional architecture risk. Fox overhunting remains the opening
  pressure; avoidance, survival, and faster reproduction remain indirect,
  species-level choices, and animals act autonomously. Surviving Rabbits retain
  identity, state, and event history across the run. New Rabbits may inherit a
  tunable share of parental stats and event-derived effects; the exact
  inheritance rules remain open. Rabbit reproduction proceeds through
  eligibility, mate encounter, successful mating, litter, and offspring
  survival/maturity. Rabbit inspection surfaces useful state/history and
  contextual individual, lineage, and run goals, such as speed 5, five living
  lineage Rabbits, or acquiring Burrows. An intelligent event-tracking and
  presentation system is necessary work; its model and UI need further design.
  This supersedes count-only Rabbit carryover as the target while leaving
  nonplayed-species persistence unchanged pending a separate decision. See the
  [S6 design record](Sprints/S6-control-record.md#november-18-cozy-individual-led-simulation-direction).

- **November 16 vertical-slice planning (recorded November 17):** Josh listed
  wrapping, ponds/rivers, a verifiable ScriptableObject Trinket skeleton,
  Mutation cards, terrain upgrades, a cozier creature-scale simulation and
  additional playable species into Track A before balance work. Josh will help
  Sim on that track. Track B defers the all-screen UI, VFX, Field Report and
  audio treatment; the reward-screen prototype sets its polish benchmark.
  The existing M2 gate and M3 content boundary need explicit reconciliation,
  especially the new playable-species scope and the conflict between mandatory
  wrapping and bounded island maps. See the [meeting handoff](handoffs/2026-11-17-0741-codex-m2-vertical-slice-meeting-tracks.md).

- **November 11–13, 2026 carcass feeding and Fox energy first pass:** A lethal
  attack now leaves the prey's authored energy as a shareable meat resource;
  each eater consumes only enough to fill its stomach, with any remainder
  available to another Fox. Rabbit energy value is 96; provisional Fox upkeep is
  2 energy every 25 ticks, or 48 per 600-tick node. This gives a maintenance
  ledger of one Rabbit per two Foxes, not an ecological survival ratio. The
  approved [carcass-value experiment](Research/Experiments/S6-Fox-Carcass-Value-20261111/CONTRACT-DRAFT.md)
  completed 340 accepted runs: 100 matched seeds per 2:1 scale arm and 20 per
  fixed-six-Fox control. At the same 2:1 ratio, seed-level Fox-starvation
  incidence was 47%, 82%, and 100% at 2/1, 4/2, and 6/3; Rabbits were extinct in
  all of those seeds. No production values changed and Josh's balance decision
  remains pending. Review the [factual report](Research/Experiments/S6-Fox-Carcass-Value-20261111/REPORT.md),
  [separate AI analysis](Research/Experiments/S6-Fox-Carcass-Value-20261111/AI_ANALYSIS.md),
  [implementation handoff](handoffs/2026-11-11-carcass-feeding-first-pass.md),
  and [S6 decision record](Sprints/S6-control-record.md#november-11-carcass-feeding-and-fox-energy-first-pass).
  For future balance work, use the [Rabbit–Fox balance index](Research/HARE_FOX_BALANCE_INDEX.md)
  to retrieve comparable studies and their validity limits without pooling
  incompatible Fox energy models.

- **November 9, 2026 sprint direction:** Josh approved
  [S6 — The Fun Pass](Sprints/S6-control-record.md) for November 16–29, following
  the November 15 S5 boundary. The immediate M2 question is whether one complete
  Rabbit journey offers consequential choices, readable pressure, distinct
  strategies, and a reason to replay. Josh fixed Fox overhunting as the opening
  pressure and avoidance, survival, and faster reproduction as the three
  temporary Mutation answers; see the [S6 design record](Sprints/S6-control-record.md#november-9-predator-first-design-decision).
  The [current-source diagnostic](Research/Experiments/S6-Predator-First-Diagnostic-20261109/REPORT.md)
  found the first node too lethal on its 12-seed panel. Use short, reproducible
  November-build comparisons to guide playtests and assess fun through player
  feedback. This supersedes the older S6 persistence and Genome forecast.
  November GLJP code from `BevBranch` is integrated into `feature/s6-fun-pass`;
  The planned S6 kickoff was pending at this November 9 checkpoint; the
  November 27 Track A control above supersedes that schedule. See the
  [GLJP handoff](handoffs/2026-11-09-gljp-salty-handoff.md).

- **November 10, 2026 node-boundary correction and historical evidence:** The implemented transition carries only the played species' population count, recreates individuals with default state, and restores static starting counts for other species and resources. The November 18 cozy direction supersedes count-only Rabbit carryover as the design target; the implemented rule and its evidence remain historical/current-code context until changed. The earlier [retained-world Fox sweep](Research/Experiments/S6-Fox-Start-Sweep-20261110/REPORT.md) remains historical and its node-two outcomes do not apply. In the [corrected 100-seed-per-arm sweep](Research/Experiments/S6-Fox-Node-Reset-20261110/REPORT.md), 16/18/20 Foxes caused 19/15/20 first-node failures and 55/51/61 cumulative node-two failures. A follow-up [12-seed lower-count diagnostic](Research/Experiments/S6-Fox-Soft-Opening-20261110/REPORT.md) tested 8/10/12 Foxes: each had 2/12 first-node failures and 4/2/3 cumulative node-two failures. Its intervals are wide and no arm triggered confirmation; one 10-Fox run depleted Plants by node-two close. No tested count is approved for balance. See the [S6 decision record](Sprints/S6-control-record.md#november-10-node-boundary-design-correction) and [analyses](Research/Experiments/S6-Fox-Node-Reset-20261110/AI_ANALYSIS.md), [lower-count analysis](Research/Experiments/S6-Fox-Soft-Opening-20261110/AI_ANALYSIS.md); no authored balance value changed.

- **Gene Lab and journey progression (GLJP, November 9, 2026):** Permanent
  Gene Lab research unlocks eligibility for journey Mutations; it does not
  automatically apply the Mutation. Equipping a Genome node is distinct from
  owning its research, and an explicit starter gene may grant an ability at
  journey launch. Heightened Senses connects Long Vision and Keen Senses as
  separate journey choices; Seed Dispersal is the single seed-planting unlock;
  Escape Instinct maps to the existing Threat Avoidance behavior. Reproductive
  Drive, litter size and gestation remain separate dimensions. Larger Litters
  adds one maximum litter per Mutation rank through rank 3; rank 3 raises the
  minimum to 2 when needed. The production Rabbit reproduction-chance baseline is
  0.5. Population Reserves adds five Rabbits to the per-simulation-node purchase
  allowance per researched rank, starting from 10; it does not cap births or
  survivors. Burrowing uses the implemented 24-energy dig cost (provisional),
  requires eight empty neighboring cells, holds three Rabbits by default and
  lasts 200 simulation steps; family hiding, Shared Burrows and Expanded
  Burrows are implemented. Faster Gestation's journey effect, minimum-litter
  Mutation rank cap, final research costs/prerequisites and Open-ground Sprint
  terrain rule remain unresolved; do not reuse the October 29 POC costs/effects
  as current decisions. Bevin has designated the November build as canonical and stopped further October-value comparisons; completed October results remain historical only. See the [GLJP status and change log](GLJP_SPRINT_STATUS_2026-11-08.md),
  [PDD](GENE_LAB_JOURNEY_PROGRESSION_PROCESS_DESIGN.md) and
  [SDD](GENE_LAB_JOURNEY_PROGRESSION_SDD.md).

  **November 11, 2026 update:** The older unresolved-cost/effect statements in
  this dated summary are superseded. Bevin confirmed the supplied progression
  diagram as authoritative for all listed research costs, ranks, and
  prerequisite paths. In particular, Burrowing and Crowding Tolerance each
  cost 10 Hare Data; the 24-energy burrow-dig cost remains provisional. Faster
  Gestation and Open-ground Sprint journey Mutations are implemented with
  provisional values. The Long Vision/Keen Senses linked-offer selection fix
  passed focused session, visual PlayMode, and Seed Dispersal regression tests.
  Current full-suite outcomes and outstanding visual review are recorded in
  [GLJP finish plan](GLJP_FINISH_PLAN.md).

- **Population decisions playtest slice (October 21, 2026):** Local round-boundary
  controls implement the existing 10 Field Data prices for +/-1 Rabbit, +/-1 Fox,
  and +/-5 Plants. Rejected changes cost nothing; paid removals are recorded
  separately from simulation deaths. The first two-simulation route adds a
  provisional Rest Stop (up to 10 Rabbits, 10 Plants, or no change) and Seed Cache
  (50% +10 Plants / 50% -5 Plants, or leave; no Data cost). Encounter values freeze
  at journey preparation, and reopening cannot reroll the cache. The live ledger
  shows observed Plant-count change, while decisions show food pressure, refill
  limit, and starvation counts. This supplies player agency without preventing
  food exhaustion. These values are playtest defaults, not approved balance.
  See [feature contract](POPULATION_DECISIONS_PLAYTEST.md).

- **Food exhaustion and population pool (Josh, 2026-10-21):** Unchecked Rabbits
  should be able to exhaust food and fail through starvation. Balance should
  provide understandable consequences and player agency. Population pool
  capacity is the player's replenishment/HP allowance: base **50**, with
  **+10 per active capacity Genome node**. Ordinary refresh/population grants
  fill only to that limit; special rules can explicitly override it. It is not
  a survivor cut at round transitions. Natural births can exceed it. A separate
  early Genome investment gives **+5 starting Rabbits** for a new journey without
  increasing capacity. See the [implementation/design record](Research/2026-10-21-Hare-population-pool-and-Genome-nodes.md).
- **Simulation tooling direction (2026-10-09):** Bevin wants the readable,
  per-run Excel format from the manual playtest to be an automated output,
  keeping choices, populations and short explanations together. The end goal
  is setting up, running and reviewing simulations without prompting an AI.
  The first slice exports existing reports; generated observations and actual
  player feedback remain distinct. A local Windows CellSim Workbench now wraps
  setup, saved presets, run-count preview, validation, deliberate Run, progress,
  safe stop/resume and exports around the existing compiler/executor. The current
  setup covers neutral Plant/Rabbit/Fox frozen inputs and the six-round flow;
  it pins each experiment's exact inputs and runner, preserving historical work.
  Readability, ease of use/understanding and modularity are the priorities for
  iteration. Exports now open on a context-rich summary with survival rates;
  per-run observations are concise by default with detailed output optional.
  A third Run data sheet splits the same review examples into typed columns
  for user-built pivots/charts, including whole-run and round slash-line metrics.
  Bevin explicitly chose the same 200 examples, rather than all 4,800 batch runs;
  full matching-run rates remain on Batch summary. Missing/invalid numeric rates
  stay blank with separate source statuses so pivot averages retain meaning.
  The setup UI now keeps a live strategy/purchase matrix visible while options
  change, with a clickable condition preview, descriptions and thirty supported
  population/map/stat comparison controls. Presets retain comparison lists;
  the existing compiler and pinned runner remain the execution authority.
  Keep evidence/calculations, workbook presentation and UI/process adapters
  separate so improvements reuse the same scientific facts.
  Creating snapshots in the app and independent distribution remain future work.
  See [Workbench](CELLSIM_WORKBENCH.md) and
  [worksheet export](CELLSIM_EXCEL_EXPORT.md).

- **Journey meeting direction (2026-10-07):** success should mean surviving to tick 600 with an ecology viable through tick 700. The viability test is still undefined. Upgrades acquired in one journey simulation carry into the next journey simulation; persistence into a freshly started journey or permanent progression remains a separate decision. This journey carryover decision supersedes the earlier simulation-boundary reset assumption for that flow. Preserve 600/40/25 as historical research; SimMasterBev owns discovering a new starting population with a more personal pace of kills, births, and other events. DNA/secondary long-running simulator work is deferred for now. See the [meeting decisions](Meeting%20Briefs/2026-10-07-Journey-and-Ecology-Balance-Agenda.md#meeting-decisions).

- **Journey meeting decisions (2026-10-14):** Bevin guides phase-clear
  criteria during initial playtesting; no population or event-metric formula
  is fixed yet. Failure ends the whole journey with no cash-out: currency and
  temporary upgrades gained during that run are lost. Permanent Desktop
  upgrades and unlocked upgrade or feature availability survive, including
  permanent unlocks earned during that run; their conditions are not designed.
  For the current playtest, a successful profile journey records one completion
  and grants 1 Rabbit Data plus 1 Research Data; failed or early-ended runs pay
  nothing. These rates are provisional.
  Field Data carries between its phases and nodes; other currency types can
  leave a successful journey for Desktop Genome
  upgrades. Intended Field Data purchases include removing Rabbits, changing
  Fox and Plant populations in either direction, and buying a random event.
  Costs, limits and first-slice scope were open at that meeting; the October 15
  Field Data baseline below now defines them for its test. Exact permanent
  wallets remain open. The 100-rabbit Burrow Genome unlock is a hypothetical example,
  not an approved requirement. See the
  [meeting decisions](Meeting%20Briefs/2026-10-14-Simulation-Focus-and-Journey-Economy-Notes.md#meeting-decisions).

- The living design and engineering document templates are [`GDD_TEMPLATE.md`](GDD_TEMPLATE.md)
  and [`TDD_TEMPLATE.md`](TDD_TEMPLATE.md). Use them to capture player-facing
  decisions separately from implementation contracts; completed sections should
  replace placeholders rather than becoming a second set of informal notes.
- The first coupled species treatment is [`HARE_FOX_ITERATIVE_TREATMENT.md`](Species%20Design/HARE_FOX_ITERATIVE_TREATMENT.md);
  its execution plan is [`HARE_FOX_IMPLEMENTATION_PLAN.md`](Species%20Design/HARE_FOX_IMPLEMENTATION_PLAN.md);
  use it as the working design reference for the Forest Edge rabbit/fox balance
  fixture until the interaction experiments produce evidence for promotion.
- The repeatable shorthand for this workflow is **Species Design Treatment** or
  **Iterate Species Design**; [`SPECIES_DESIGN_TREATMENT_TEMPLATE.md`](Species%20Design/SPECIES_DESIGN_TREATMENT_TEMPLATE.md)
  is the reusable treatment format.

- The project is pivoting toward an iterative roguelike centered primarily on
  cellular automata. The working elevator pitch is **"cellular automata as a
  roguelike."**
- Broad prototyping is giving way to production planning and a focused vertical
  slice. The active workstreams are the upgrade-driven core loop, a deliberately
  small species/scenario roster, separate player and developer experiences,
  visual direction, audio feedback, and the first persistent roguelike unlock
  loop. [`ROADMAP.md`](../ROADMAP.md) records their dependencies and gates.
- **October 16 roadmap checkpoint (historical):** [`ROADMAP.md`](../ROADMAP.md)
  version 2.4 was the production baseline then: M0 and M1 are complete, Sprint 2 is closed, and Sprint 3
  closed on 2026-09-29. S3 delivered a safe, recoverable Forest Edge game-state
  loop, understandable Mutation effects, and bounded visual polish/UI
  integration. Josh accepted M1 using distributed retained evidence; later
  changes may need retesting. S4 closed on 2026-10-15 with the matched-seed
  research and Desktop active-profile launch foundation published; full
  three-build in-game acceptance and independent review remain open. P1-032
  returned to Backlog for Sim's launch-input review and a real app relaunch
  check. A local profile-choice save/restore foundation now exists, with
  per-profile currency, progression
  IDs, simulation ticks, and playtime; economy settlement remains deferred.
  The [Active S5 control](Sprints/S5-control-record.md), kicked off October 16,
  published all 16 Field Data tickets for October 19-November 15, 2026. Josh's
  [playability goalpost](Sprints/S5-playability-goalpost-2026-10-16.md) makes a
  polished two-simulation/one-shop route the first S5 review gate. All 16 cards
  remain visible for tonight's priority meeting with Sim; final commitment,
  owners and acceptance changes await that meeting. Josh removed the protected
  16h review reserve and will handle review in separate dedicated time. The
  57–95h Field Data range exceeds the conservative 80h sprint floor by 15h at
  its upper end before unestimated ecology/playability work. Permanent content
  remains separate; simulation corrections are candidates for the meeting.
  S6/S7 dates still needed reforecasting at that checkpoint; the November 9
  S6 plan above supersedes that forecast. The
  October 16 [FD-T01 entry decision](FIELD_DATA_ENTRY_REVIEW.md) retains the
  larger map as the Desktop Simulation entry; the five-node Field Data test
  was selected from that map. Bevin accepted the composition boundary and waived further review on October 16.
  The November 18 M2 Q21 decision narrows that entry: normal players see the
  authored Journey, while the Field Data test-route button is visible only in
  Developer Mode. This preserves developer test access.
  The October 17 route correction adds a five-node preview and explicit Start
  action after selection; income modifiers are shop-only, while free round and
  node choices contain species upgrades.
  The
  GalapagOS Desktop is the canonical player home; the standalone Lab remains a
  legacy/developer route until deliberately migrated.
- The initial vertical-slice content selection is Forest Edge with rabbit as the
  player species, fern as support, fox as opposition, and Trailblazer, Warren,
  and Gardeners as the three intended builds. The rationale and validation gaps
  are recorded in [`VERTICAL_SLICE_SELECTION.md`](VERTICAL_SLICE_SELECTION.md).
- **Energy budget direction (Josh, 2026-10-08):** Each species should have a
  species-specific base energy cost per tick, including while sheltered.
  Movement, mating, and crowding costs are additional. Josh chose to retain
  the current effective animal rates: Rabbit 0.125 energy per tick (charged as
  1 every 8 ticks) and Fox 1 per tick. Terrain movement cost affects travel
  speed rather than energy. Josh chose a flat, species-configurable energy
  charge for each completed move, independent of terrain, with a provisional
  Rabbit rate of 0.125 energy per move and Fox rate of 0.5 energy per move. The
  movement charges are not implemented and are deferred to a separate post-S4
  balance pass; other species' rates and plant energy semantics remain open.
  See the
  [S4 control record](Sprints/S4-control-record.md).
- **Tree direction (2026-09-28):** Trees are intended as living ecosystem content
  even if they never become a player-selectable species. They should visibly
  grow over simulation time and provide meaningful benefits to animals, making
  the board feel more alive. Candidate identities include connected groves and
  animal-assisted seed dispersal. Playability, exact interactions, growth timing,
  and production scheduling remain open; evaluate whether their growth and
  ecological effects are readable within the current expedition pace before
  changing the global simulation cadence.
- **Field Data design baseline (2026-10-15):**
  [Field Data and Journey Loop Design v1.0](FIELD_DATA_JOURNEY_DESIGN.md)
  is the standalone first-slice authority. It covers one journey wallet,
  ordered round income, six fixed population controls, the Rabbit shop pool,
  free round/node rewards, shop reordering, and a continuous five-node route
  with 18 round payouts. The Step 1–5 design review is complete; implementation
  and self-play are pending. Reorders start at 10 FD random / 100 FD chosen,
  rise 10% per successful paid reorder within a shop, round the random charge
  up and keep chosen at exactly 10× it; next shop resets prices. Internal
  comparisons use 200 matched fixed seeds. Block removal of the final selected
  individual, keep population controls before nonterminal shops, and defer
  permanent-currency conversion and the next content addition. Preserve the
  selected scenario, same simulation state through shops and banked Desktop
  currency/unlocks. Values are provisional, not balance findings. The
  [numbered checklist](FIELD_DATA_DESIGN_PLAN.md) tracks pending delivery.
- **FD2 permanent progression direction (2026-10-21):** The accepted FD1
  journey now has a bounded design for moving successful-run value into
  permanent progression. Success deposits leftover FD into only the selected
  species wallet at a provisional 10 FD : 1 data rate, rounded down, and grants
  a provisional fixed 10 Research Data; a global Research upgrade adds +10%
  multiplicatively per level for later settlements. Failed journeys lose only
  run-earned FD. Generic legacy profile currency migrates to Research Data;
  prior Genome ownership/loadouts remain. The first permanent tree is Rabbit:
  its path license and nodes use Rabbit Data, unlocked nodes remain permanent,
  active configuration stays within the existing capacity of 8, and a paid
  Research Data reset clears only the active Rabbit loadout without refunding
  node costs. The first-test settings are recorded in the [FD2 tuning
  sheet](FIELD_DATA_PERMANENT_PROGRESSION_TUNING_SHEET.md): three conversion
  levels cost 10/20/30 Research Data; reset costs 20 Research Data; and the
  five Rabbit nodes each cost 5 Rabbit Data and use 2 capacity points. Their
  supported effects were approved for the first slice; these values remain
  test settings rather than measured balance. See the [FD2 Process Design](FIELD_DATA_PERMANENT_PROGRESSION_PROCESS_DESIGN.md),
  [FD2 Solution Design](FIELD_DATA_PERMANENT_PROGRESSION_SOLUTION_DESIGN.md),
  and [FD2 ticket draft](FIELD_DATA_PERMANENT_PROGRESSION_TICKET_DRAFT.md).
  All 12 FD2 tickets were published to the board's 🎯 Upcoming Work list on 2026-10-21, assigned to Bevin (Nick Nevins) and marked Owner/Reviewer: Bevin; no sprint placement was made. The ticket draft contains the verified card links.
- The player develops a cell and its ruleset over the course of a run. Levels,
  currency, or both may purchase new rules and improve existing ones.
- The earlier standalone six-round contract has two distinct upgrade systems; the journey carryover decision above changes its simulation-boundary reset assumption for the journey flow. **Mutations** are acute
  adaptations offered at five decision points during one six-round Species
  Simulation and reset when it ends. They are offered after rounds 1–5; at each
  point, the player chooses one of three Mutations or Skip. Skip currently has
  no bonus or penalty; any future skip reward is a separate deferred economy
  rule. Mutations never enter Biome Simulations. A
  species' **Genome** is a permanent library of options unlocked with banked
  scientific data in the Gene Lab.
- Mutation hints, prompts, and descriptions are concise qualitative
  interpretations of repeatable, predictable impacts established through
  Stat-Line evidence. They communicate the direction a Mutation takes the
  species without exposing a full statistic breakdown or reducing the choice
  to numeric values. When the evidence cannot support a precise claim, use a
  simpler directional abstraction rather than presenting a noisy result as a
  guarantee.
- For the S3-04 V1 bridge, the five existing experimental Rabbit Mutations form
  the rotating phase offer pool. Each boundary shows three distinct applicable
  Mutations or Skip. A Mutation is hidden when its effect would be invalid at
  the current species stats, including the capped Rabbit Reproductive Drive and
  its coupled Fox Brood Drive response. A selected Mutation may be offered
  again later; selecting it again increases its level and applies its effect
  again. Repeatable Rabbit Reinforcements remain a separate phase-boundary
  purchase that adds one Rabbit to the next phase when Field Data, board space,
  and population limits allow. The S3 behavior is a V1; further Mutation and
  interface iteration remains future work. A broader Mutation economy or
  future Skip bonus remains deferred.
- Current Genome progression direction (2026-10-01; playtest gate updated October 20): the player permanently
  unlocks a species' full Genome tree, then configures resettable upgrades. The
  implemented playtest Gene Lab opens after three successful journey cashouts; the first
  Rabbit Genome selection teaches the different playstyle paths. Rabbit Data
  buys the tree and active upgrades. Resetting refunds the active allocation
  and costs a flat Research Data fee; the fee amount and node prices remain
  balance values. Stat rewards stack unless a node says otherwise. Active
  Genome configuration remains frozen at launch and applies to every population
  of its species, including when that species is not controlled by the player.
  See the [P1-029 design
  handoff](handoffs/2026-10-01-0154-codex-p1-029-first-hare-genome-contract.md).
  Species-Simulation rules combine natural rules, the active Genome, and the
  selected species' ordered Mutations. Biome-Simulation rules combine natural
  rules and each participating species' active Genome only.
- Species Simulations may reward focal-species success. Biome Simulations judge
  cross-species Genome configurations against scenario-specific biodiversity,
  stability, balance, and recovery goals. A Genome option can help its species
  while harming a biome without invalidating either mode.
- The long-term objective is to develop a diverse, resilient ecosystem rather
  than maximize one species, master every species, or complete every data set.
  Improving one Genome may create a readable imbalance that encourages the
  player to run and develop plants, herbivores, and predators in response.
- **Working two-stage game concept (2026-09-22; exploratory, not a finalized
  specification):** Bevin reported a direction being discussed with Salty in
  which the player first tries to survive as a species as long as possible to
  earn data; eventual population collapse without intervention is expected in
  this phase. The player then takes that data to a second game area and spends
  it on species upgrades to build a healthy environment that cannot collapse.
  The player beats the scenario and advances only after reaching that healthy
  environment. The upgrade set, data award, area transition, and measurable
  definition of a healthy, collapse-resistant environment remain open. The
  current [product brief](PRODUCT_BRIEF.md) still defines the bounded vertical
  slice and should not be silently treated as replaced by this concept.
- Implemented Genome boundary (updated 2026-10-20): per-species profiles,
  permanent Rabbit-tree access, resettable allocation receipts, eight-point
  capacity, approved playtest prices, successful-journey settlement and the
  Fertile Droppings ability are implemented. Authored stat nodes now use the
  existing signed-additive attribute registry. Desktop freezes node values,
  allocation order, and catalog/registry fingerprints, then applies every
  participating species' Genome before population initialization and ordered
  Mutations. New journeys rebuild natural rules; running journeys remain
  frozen. The [stat bridge handoff](handoffs/2026-10-20-1237-codex-genome-stat-node-runtime-bridge.md)
  records regression evidence. Multiple-node selection now has a working
  [Gene Lab POC](Research/2026-10-20-Gene-Lab-selection-POC.md) with explicit
  test assets, branch navigation, capacity/prerequisite feedback, persistence
  and next-journey activation. Further production nodes/economy and new abilities
  remain open. CellSim now accepts legal ordered Rabbit allocations against
  explicit catalogs, records complete resolved values, and freezes catalogs
  in portable exports. Generic phases/policies are supported; paired-lockstep
  diagnostics and the full Desktop route export are not. See the
  [runner handoff](handoffs/2026-10-20-2245-codex-multi-node-genome-research-runner.md).
  Named Genome loadouts and Species Mastery remain non-gating.
- Upgrade and species work follows
  [`SG-005 — Upgrade and Ecology Balance`](Studio%20Guidelines/SG-005-UPGRADE-AND-ECOLOGY-BALANCE.md):
  use shared stats and capabilities for early value estimates, then require
  matched species, matchup, and mode-appropriate ecosystem evidence before
  approving balance.
- Candidate upgrades act on relative grid positions. Examples include adding
  `+1 block` to the cell directly above the player or gaining an attack effect
  on horizontally adjacent cells. These examples communicate the direction;
  they are not a finalized combat model or rules API.
- *Digseum* is a high-level reference for the intended iterative progression
  loop. It is inspiration for product direction, not a specification to copy.
- The Island Survivor slice was retired on 2026-09-18. Its scene, runtime code,
  dedicated tests, validator, and Island Chores runtime art were removed from
  the Unity project. Older handoffs and art notes remain historical records;
  do not treat them as current assets or architecture. Generic grid, grid
  patterns, and the cave-generation domain remain reference foundations for the
  active cellular-automata work.
- The Main Menu → GalapagOS Desktop → Simulation route is the canonical player
  flow. The standalone Lab and `CellularAutomataPrototype` remain a separate
  legacy/developer test route; their composition and tests must not depend on
  the retired Island Survivor runtime.
- **November 16 M2 launch correction:** Desktop Simulation opens a constrained
  Species & Scenario Selection screen before the Journey map. Rabbit/Hare and
  Forest Edge are selected; Rabbit/Hare is the only available player species,
  while the other shown species appear as locked silhouettes. The sequence is
  selection → Journey → first reward → first simulation. This is a player-facing
  route change, not a new playable-species or scenario unlock.

## Cellular-automata roguelike concept

**Continuous-state implementation (2026-09-06):** one expedition retains one
evolving ecosystem across all six simulation rounds. At a reward break, buying
an upgrade or skipping it is followed by Continue from the same board and next
absolute tick. Creature/resource state, prior perception state, seed,
progression, telemetry, and the retained runner survive. Only an explicit new
expedition/restart resets the world. CF-0 through CF-5, including phase/final
Stat-Lines, boundary checkpoints, the opt-in headless schedule, and the approved
EX-010 ten-phase comparison, are implemented and verified. See the
[architecture migration plan](CONTINUOUS_SIMULATION_FLOW_PLAN.md),
[evidence impact](CONTINUOUS_SIMULATION_EVIDENCE_IMPACT.md), and
[documentation audit](CONTINUOUS_SIMULATION_DOCUMENTATION_AUDIT.md).

The current player contract is six rounds of 10 seconds of simulation time,
with five Mutation/Skip decisions after rounds 1–5. At a 0.1-second simulation
step this is 100 ticks per round; simulation speed and pauses determine actual
wall time. The ten-round/200-tick EX-010 schedule is historical research
evidence, not the player contract. In-memory continuation does not introduce
player disk save/load. Stat-Line and predictive-AI evidence must name its
research or player window and upgrade acquisition timing.

**Historical continuous-state plan, superseded across simulation-node boundaries on November 10:** treat continuous state as the canonical runtime design. The
graphics-capable desktop/Simulation gate is accepted at both target resolutions.
The Windows player smoke and corrected Forest Edge/Rabbit run are complete; finish
the remaining player-facing Mutation choices, outcome language, and
reward/persistence loop. Full-session duration/memory measurement is optional
stretch work, not a product acceptance gate.
The first Genome identity/profile/snapshot slice and data-driven authoring
skeleton are now implemented. Production effect catalog, authored
capacity-cost semantics, economy, interactive profile actions, and simulation
behavior application remain intentionally open until their design and evidence
are approved.
Any new predictive-AI or balance claim requires its own approved research
contract; it is not implied by the accepted EX-010 result.

The central design opportunity is to make cellular-automata rules the player's
build, progression, and interaction language rather than using cellular automata
only as a behind-the-scenes map generator. A cell's offsets, effects, thresholds,
and other rule parameters may become upgradeable game content.

Keep the early architecture flexible enough to explore:

- Directional offense, defense, support, movement, and resource effects.
- Rules represented through reusable relative-offset `GridPattern` data.
- Rules gained, upgraded, combined, or replaced during a run.
- Deterministic simulation where seeds and rule loadouts can reproduce bugs.
- Clear presentation of which cells a rule reads, writes, attacks, or protects.

The vertical-slice player agency, phase cadence, win/loss conditions, reward
timing, persistence boundary, launch target, and non-goals are defined in
[`PRODUCT_BRIEF.md`](PRODUCT_BRIEF.md). Opposing-cell behavior, detailed economy,
and rule-combination semantics remain open design questions. Do not silently
settle them in foundational grid code.

## Noesis presentation direction

- Noesis/XAML with ViewModels is the intended presentation stack for menus,
  HUD, settings, rewards, results, and other player-facing controls.
- Project-owned XAML images and icons are resolved through
  [`SG-006 — Noesis Image Resource Pipeline`](Studio%20Guidelines/SG-006-NOESIS-IMAGE-RESOURCE-PIPELINE.md):
  each asset is keyed in `Assets/UI/ImageResources.xaml` and consumed with a
  `StaticResource`. The custom simulation-board sprite atlas remains a
  runtime renderer input and is not an XAML image consumer.
- The 2026-09-09/10 Main Menu polish pass adds an authored meadow background,
  CRT-style boot and desktop handoff treatments, focus-state work, and a
  procedural chime while preserving the existing navigation contract. Its
  handoff is **Needs Review**: title/brand and promotion of generated art are
  not approved yet. New Settings, Species Collection, Expedition Setup, and
  Field Notes images are concept references only until separately reviewed.
- For now, use a corner radius of `12` as the visual default for top-level UI
  windows and major panel containers. This is a tentative baseline rather than
  a rule for every button, badge, or smaller nested control.
- Simulation and domain code remain UI agnostic. A Unity composition/controller
  layer projects completed simulation state into UI-ready ViewModels and applies
  player commands through explicit methods; neither `Grid<T>` nor simulation
  rules reference Noesis, XAML, or Unity UI types.
- The live cellular board is a high-throughput view, not a conventional list of
  controls. Compose it through XAML, but render its cells through one dedicated
  Noesis custom-rendering control backed by a presentation snapshot. This keeps
  the visual tree small while preserving Noesis styling and overlays.
- A templated `ItemsControl` is appropriate for paused cell inspection,
  debugging, and authoring tools. Do not use a `ListBox` or one XAML element per
  cell as the primary full-screen simulation renderer: its selection/layout
  overhead and virtualization do not help when every cell is visible.
- Profile the board in a real Noesis view before optimizing further. Prefer
  shared resources, solid brushes, and redraws only when a simulation tick or
  relevant presentation state changes.
- The `CellularAutomataPrototype` scene now composes a Noesis shell through
  `SpeciesSimulationNoesisHost` and `VM_SimulationShell`. The shell
  owns the running, paused, rewards, results, global settings, and species-rule
  authoring controls. No runtime IMGUI fallback remains.
- The shell also edits global run settings (grid size, seed mode, population
  bounds, duration, step interval, and starting probabilities) through an
  explicit apply command. Settings are validated and applied only before a
  session starts, so an active run cannot be mutated underneath the simulation.
- The Noesis shell now also edits the complete current species-rule surface:
  movement, attack, block, diet, reproduction, energy, perception, crowding,
  wilt, food reserve, and seed-drop settings. The edit contract is plain data
  and applies only to the next run; it does not expose the private draft or
  mutate an active simulation.
- The accepted Unity MVVM structure is recorded in
  [`UNITY_MVVM_ARCHITECTURE_PLAN.md`](UNITY_MVVM_ARCHITECTURE_PLAN.md): XAML
  views use `V_Panel_*`, Unity ViewModels use `VM_*`, Unity orchestration helpers
  use `Helper_*`, and plain C# domain code remains UI-agnostic. The GalapagOS
  Desktop is the canonical player home between Main Menu and Simulation. The
  standalone Lab is retained as a legacy/developer route. Noesis visual
  states present authoritative flow states supplied by the simulation/helper
  layer; XAML is not the gameplay state machine.
- The cellular species preview uses the Noesis shell as its single runtime UI
  path. The former IMGUI board/settings fallback has been removed, so terrain
  and species presentation cannot silently diverge between two renderers.
  The board now receives an immutable `SimulationBoardSnapshot` through
  `VM_SimulationBoard`; the legacy shell ViewModel remains the compatibility
  composition surface until the safe naming pass.
- T4–T6 below are retained implementation checkpoints for the standalone Lab
  route. Roadmap v2.3 supersedes their original navigation topology with Main
  Menu → GalapagOS Desktop → Simulation while preserving their profile, launch-
  request, stable-ID, and results-return contracts.
- T4 establishes the Main Menu contract: `VM_MainMenu` and
  `V_Panel_MainMenu.xaml` expose Profile Selection, Continue, and Quit. Profile
  state is owned by `Helper_ProfileSession`. Continue is unavailable until a
  profile has been created or selected; the current player route loads the
  GalapagOS Desktop, while the minimal `Lab` scene remains available for its
  retained route and tests.
- T5 establishes the GalapagOS Lab shell: `VM_Lab` and `V_Panel_Lab.xaml` host
  Overview, Research, Species Archive, Expedition Setup, and Settings feature
  pairs beneath one Noesis root. The feature data is representative and UI-only
  until the persistence and simulation handoffs are implemented.
- T6 establishes the first end-to-end handoff: Expedition Setup creates an
  immutable `SimulationLaunchRequest`, `Helper_SceneTransition` loads the
  authored `CellularAutomataPrototype` Simulation scene in `Single` mode, and
  the results surface can return to Lab using the persisted profile session.
  The initial slice uses ForestEdge, rabbit, and seed 10100 as the authored Lab
  launch defaults; upgrades remain an empty ordered list until progression is
  connected.

## CellularSimData direction

- `CellularSimData` is the implemented scenario definition that groups global
  settings, starting population settings, species rules, and terrain data for
  one simulation ruleset.
- An expedition receives a frozen base-data snapshot at launch. Authoring edits
  affect a new expedition, not the current world. Player upgrades deliberately
  create a new immutable effective rules snapshot at a frozen phase boundary;
  they never mutate rules mid-tick or reinitialize cells. The retained-run
  boundary path is implemented in the current `NF/ConsecutiveRuns` branch, with
  phase-window telemetry and checkpoint handoff contracts now available for
  research integration.
- Initial-grid creation remains a factory concern; simulation stepping remains a
  domain concern; `Grid<T>` remains a generic data container.
- `SpeciesId` is now the primary stable identity for species rules, cells,
  simulation, initialization, results, and preview settings. The old
  `SpeciesArchetype` enum remains only as an obsolete compatibility shim.
- `TerrainId` and `TerrainDefinition` now provide a small data-driven terrain
  registry owned by `CellularSimData`. `SpeciesCell` keeps terrain identity and
  occupant identity separate, with passability, movement cost, presentation
  color, and resource metadata available to the simulation.
- Population snapshots now use read-only `SpeciesId`-keyed metrics while
  preserving compatibility accessors for the original three species.
- `CellularSimData` now produces a versioned, deterministic SHA-256 fingerprint;
  data-backed runs and results carry it for A/B comparison and replay metadata.
- Alpha offspring is the first focused custom rule: configured species can
  produce chance-based alpha newborns with health and energy bonuses. Alpha
  configuration is part of the immutable ruleset and its fingerprint; special
  qualification and inheritance are still exploratory.
- `CellularSimDataAsset` is the first Inspector authoring path. It converts
  serialized scenario values into a fresh immutable `CellularSimData` at run
  start and is never mutable run state. It currently uses bare/grass terrain
  defaults; the existing runtime settings UI remains the fastest experiment path.
- `SpeciesDefinitionAsset` and `ScenarioDefinitionAsset` now provide the
  reusable authoring pipeline: species assets share one rule surface through
  plant/herbivore/carnivore role subclasses, and scenarios compose three to six
  species assets into immutable runtime data. Starting probability belongs to
  each scenario/species entry rather than the reusable species asset. The first
  authored library contains fern, reed, rabbit, deer, snail, beetle, fox, wolf,
  owl, and stoat, plus a compatibility-only baseline scenario.
- The authored baseline was proven equivalent to the legacy defaults by matching
  the ruleset fingerprint and final grids for deterministic seeds 10100-10104.
  Three 20-seed scenario reports are recorded in the dated handoff journal; they
  are balance experiments, not product-tuned defaults.
- Species awareness is immutable `SpeciesRules` data: vision is currently a
  Moore-range `GridPattern`, while intelligence is an initial priority tier.
  Perception reads a source grid, `SpeciesNavigation` uses seeded breadth-first
  search over the existing movement pattern, and the simulation applies the
  chosen one-cell move through its normal claim and crowding rules. This
  preserves deterministic source/next-grid stepping without embedding
  pathfinding in `Grid<T>`.
- Each creature can move at most one adjacent cell per tick, including across
  a connected map edge. One tick per cell is the fastest cadence. Slower
  creatures wait whole ticks between steps, and entering higher-cost terrain
  takes longer. The provisional threshold for a one-tick step on ordinary
  ground is 2.7 speed, which a base Rabbit reaches with one rank of Long Stride.
- Occupied entities gain one age at the beginning of each tick, so newborns
  finish their birth tick at age zero. Resource terrain applies its authored
  regrowth every tick, including while a creature occupies the same cell.
- Creature and resource layers remain independent through movement, mortality,
  feeding, reproduction, wilt, and population-limit removal. Depleting a terrain
  resource sets its energy to zero without erasing the terrain or an occupant;
  later regrowth can restore the resource layer.
- Creature hunger is represented by `Energy`. Each species has an authored
  `ForageBelowEnergy` threshold for ordinary foraging and hunting. The threshold
  survives runtime edits and upgrades and is included in the ruleset fingerprint.
- Starving is a status derived from a creature's current energy and effective
  species rules. The five playable species have provisional thresholds. A
  starving animal seeks its normal diet before discretionary activities and
  defers mating. Threat responses still take precedence. Upgrade modifiers can
  change the threshold or add a movement-speed modifier that applies while
  Starving. The creature card shows the status alongside activity.
- In player Rabbit simulations, mating progresses through Attraction, Courting,
  Bonding, and Bonded. The provisional minimum waits are 8, 36, 72, and 32
  ticks. The Rabbits must be together and eligible to move to the next stage.
  Attraction can change partners and resets after an interrupted encounter.
  Courting reserves both partners for each other. After the first successful
  mating, they share Family status and stop seeking mates while both are
  alive. Committed pairs carry between nodes, and a surviving Rabbit can
  start a new courtship when its partner dies.
- The live simulation now uses Rabbit social interactions alongside those
  stages. Attraction requires a second calm encounter after a break. Bonding
  requires a shared meal, nearby rest, or shelter in the same burrow. Shared
  experiences build affection. Mutual affection shortens waits. Newborns
  mature after 64 ticks, and parents, offspring, and siblings cannot court
  each other. The initial social waits are 8, 24, 38, and 22 ticks.
- In live runs, creatures become thirsty where the map offers a shoreline.
  They walk to reachable dry ground next to water and drink there. Long
  dehydration harms them. Fatigue builds during activity and recovers during
  Resting and Sleeping. Threats and urgent needs can interrupt recovery.
  Dehydrated prey can seek water when a visible predator is distant and
  outside attack range. Phase recaps report the played species' dehydration
  losses when they occur.
- Shrubs provide cover on their tile and adjacent dry land. Creatures can
  seek nearby cover before resting, and ordinary thirst can favor a sheltered
  shore within two extra steps. Dehydrated creatures use the nearest
  reachable shore. Cover improves rest recovery and restricts first visual
  detection of prey to two cells. An existing pursuit, scent trail, or
  close encounter still works in cover.
- A creature's `FoodReserve` is finite carried material for seed dispersal, not
  its hunger state. A successful seed drop consumes one reserve. Creature
  reproduction similarly conserves ordinary energy: the configured reproduction
  amount is transferred from the parent to the newborn. Plant propagation and
  alpha bonuses remain intentional environmental/special-rule energy sources.
- Rebuilding rules through the runtime editor or an upgrade must preserve the
  species role. Role is authored identity, not a default inferred by those paths.
- The current priority policy is deliberately small: hungry creatures seek
  visible food; intelligence tier one or higher may prefer a viable visible mate
  after the reproduction energy threshold is met. It is a prototype policy, not
  a general AI system. Scent remains deferred because it needs a separate
  stateful field/diffusion model rather than a delayed sight check.
- If a future cross-system message mechanism becomes necessary, restrict it to
  discrete output events after a completed tick. A global bus must not mutate
  simulation state mid-tick; direct calls remain preferable for a single local
  consumer.
- Future custom rule work should stay focused on a concrete mechanic such as
  sight; editor work should add terrain presets or preview asset selection only
  when that authoring workflow is needed.

## GalapagOS desktop direction

- The official player-facing desktop inspiration baseline is the light pastel
  eco-OS concept recorded in [`ART_STYLE_GUIDE.md`](../ART_STYLE_GUIDE.md) and
  [`docs/Art Direction/Concepts/GalapagOS_Desktop_UI_Concept_Options_v1.png`](Art%20Direction/Concepts/GalapagOS_Desktop_UI_Concept_Options_v1.png).
- The current de-facto simulation layout and visual north star for future
  generated GalapagOS views is documented in
  [`GalapagOS Simulation View — High-Fidelity Concept v1`](Art%20Direction/Concepts/GalapagOS_Simulation_View_High_Fidelity_v1.md).
  It is a concept-quality reference only; runtime state and production assets
  remain authored separately.
- The intended shell is **Meadow Desktop**: bright ecology backgrounds,
  desktop icons, pale cream and light-green windows, dark-brown contrast, and
  restrained pastel accents. **Lab Notebook** is the preferred treatment for
  research and collection surfaces; controlled **Classic Eco OS** window
  stacking is optional utility inspiration rather than a requirement for core
  navigation.
- The GalapagOS desktop must support multiple player-facing app windows open
  at the same time. Each window can be moved and closed independently; window
  orchestration belongs to the desktop shell and must not leak into `VM_Lab`.
- The Forest Edge journey uses a horizontally scrolling forest panorama with
  three playable trailheads, asymmetric trails, circular icon-only nodes, and
  hover details. Its current visual graph has 13 stages and 29 markers; later
  encounter content remains provisional. Final artist artwork replaces the
  panorama behind live route and node UI. See [`JOURNEY_PROTOTYPE.md`](JOURNEY_PROTOTYPE.md)
  for the implementation and art coordinates.
- The player desktop app ecosystem is planned in
  [`GALAPAGOS_DESKTOP_APP_ECOSYSTEM_PLAN.md`](GALAPAGOS_DESKTOP_APP_ECOSYSTEM_PLAN.md),
  with the detailed player-facing feature contract in
  [`GALAPAGOS_DESKTOP_FEATURE_SET_PLAN.md`](GALAPAGOS_DESKTOP_FEATURE_SET_PLAN.md).
  Core apps are Settings, Species Collection, Gene Lab, My PC, Music Player,
  History/Data Record, Biome/Ecology Lab, and Expedition Planner, with Field
  Guide, Research Inbox, and Habitat Gallery as recommended additions.

## Cellular simulation iconography direction

- The preferred species visual language is the supplied colorized reference:
  bold, compact geometric silhouettes with flat fills, high contrast, and one
  or two immediately identifiable features per species (ears, antlers, beak,
  mane, tail, shell, and so on).
- The monochrome reference sheets are useful for silhouette and pose research;
  the colorized sheet is the stronger target for in-game presentation.
- Keep the existing role colors for readability: plants green, herbivores blue,
  and carnivores red. Species-specific shape and a restrained accent color can
  provide identity without weakening the role language.
- The accepted emotional direction for Forest Edge event feedback is **"deadly
  but cute"** when a Fox hunts and **"sad but cute"** when a Rabbit is hunted.
  Threat, escape, attack, kill, and feeding must remain visually distinct. The
  proposed cue vocabulary is in
  [`SIMULATION_EVENT_VISUALS_IDEATION.md`](Art%20Direction/SIMULATION_EVENT_VISUALS_IDEATION.md).
- The Noesis board now consumes transparent raster atlases derived from the
  supplied animal and terrain references instead of the previous hard-coded
  vector silhouettes. The atlas build is deterministic and preserves the
  source's compact, high-contrast visual language.
- Terrain presentation is separate from simulation state: `TerrainTileResolver`
  derives the authored normalized neighbor mask during board snapshot creation
  and selects the matching variant for the grass or desert family. Neighbor
  masks and atlas indices do not belong in `SpeciesCell` or `CellularSimData`.
- New terrain tile sources use 64x64 pixels at 64 pixels per unit. Other
  explicitly legacy art keeps its original resolution unless separately
  migrated. Island Chores runtime atlases were removed with the retired slice.
- The reference set contains animal symbols but no dedicated plant symbol.
  Plant-resource terrain currently uses the grass tile family; add a dedicated
  plant atlas before displaying a separate plant glyph rather than borrowing an
  animal icon. See [`CELLULAR_SPRITE_TILING_PLAN.md`](CELLULAR_SPRITE_TILING_PLAN.md).
- Unity automation now routes tests, visual checks, and seeded experiments
  through `Auto`, `Live`, and `Clean` execution lanes. A ready Editor can serve
  focused work through Pipeline; clean batch runs remain the acceptance lane.
  The seeded `CellularSimData` runner emits ignored `artifacts/` reports
  containing scenario path, seed range, ruleset fingerprint, population history,
  final-population summaries, and per-species activity totals (births, food
  consumed, movement, combat, and directly resolved mortality causes). Live and
  clean runs execute the same experiment implementation; see
  [`UNITY_SIMULATION_TOOLING.md`](UNITY_SIMULATION_TOOLING.md).
- The serious research program for turning this evidence seam into an
  auditable AI-assisted ecology laboratory is defined in
  [`Research/AI_ASSISTED_ECOLOGY_LAB_RESEARCH_PLAN.md`](Research/AI_ASSISTED_ECOLOGY_LAB_RESEARCH_PLAN.md).
  It is proposed research, not an approved replacement for the production
  roadmap; promotion requires reproducible evidence and a human decision.
- `CellSim` is the project-root command surface for this workflow: `Doctor`,
  `Test`, `Visuals`, `Run`, `Report`, `Compare`, and `Baseline`. The first population-only baseline
  was superseded after correcting terrain-resource identity and layered population
  counts. The current schema-4 BaselineParity reference over seeds 10100-10119
  averaged 10.25 final herbivores with one extinction; its recorded herbivore
  deaths were predominantly starvation deaths. Treat the older schema-2
  all-extinction result as superseded, not current balance evidence.
- Deferred generalization work and its triggers are tracked in
  [`CELLULAR_SIM_TODOS.md`](CELLULAR_SIM_TODOS.md). Do not introduce dynamic
  terrain registries or arbitrary rule plugins until a concrete use case
  activates the corresponding TODO.

## Procedural cave generation research

Sebastian Lague's video **"Procedural Cave Generation (E01. Cellular Automata)"**
is a design and engineering reference for the existing cave prototype and for
understanding cellular-automata simulation fundamentals:

- Video: https://www.youtube.com/watch?v=v7yyZZjF1z4
- Companion source: https://github.com/SebLague/Procedural-Cave-Generation

The relevant technique represents a map as a two-dimensional binary grid, fills
it from a reproducible random seed, keeps its boundary solid, and repeatedly
smooths it by counting the eight cells surrounding each position. Later processing
should remove unusably small regions, ensure important areas are connected, and
translate the logical grid into project-native tiles and collision data.

For cave-shaped generation experiments, prefer this project-shaped design:

```text
Generation settings
    -> seeded random grid
    -> cellular-automata smoothing
    -> region cleanup
    -> connectivity validation
    -> tile and collision presentation
```

Keep the responsibilities separate:

- `CaveGenerationSettings`: dimensions, seed, fill percentage, and smoothing passes.
- `CaveMapData`: engine-independent logical grid.
- `CellularAutomataGenerator`: deterministic generation rules.
- `CaveRegionProcessor`: region cleanup and connectivity guarantees.
- `CaveTilePresenter`: conversion into authored tiles, visuals, and collisions.

Add Edit Mode coverage for deterministic seeds, solid boundaries, smoothing rules,
region cleanup, and connectivity. Add focused Play Mode acceptance coverage for
the presented entrance, traversal, collisions, and regeneration lifecycle.

## Guardrails

- Cross-developer AI collaboration may use Discord as a coordination and
  handoff layer, but the repository and Markdown context remain authoritative.
  A shared channel cannot guarantee identical private conversation context or
  local editor state. The staged integration plan is tracked in
  [`DISCORD_AGENT_COLLABORATION_TODOS.md`](DISCORD_AGENT_COLLABORATION_TODOS.md).

- Cellular automata is now the central product direction. Follow the player
  cadence, run-ending conditions, reward timing, persistence boundary, and
  target recorded in [`PRODUCT_BRIEF.md`](PRODUCT_BRIEF.md); revise that brief
  explicitly when playtest evidence changes a product decision.
- Procedural cave generation remains a useful prototype and possible supporting
  feature; do not assume that cave generation itself is the new core game loop.
- Do not replace the authored shoreline or jungle entrance with procedural output
  without an explicit design decision.
- Do not copy the tutorial into one large `MonoBehaviour`; adapt the concepts to
  the project's explicit, testable architecture.
- Generated layouts must be reproducible from a recorded seed so regression bugs
  can be recreated.
- Validate traversability and connectivity rather than assuming organic-looking
  output is playable.

## Noesis migration status

- Global settings, species-rule authoring, run controls, rewards, and results are
  now presented by `V_Window_CellSimulation.xaml` with
  `VM_SimulationShell`; local styles and templates live in
  `RD_SimulationShellResources.xaml`. The former IMGUI species editor is no
  longer part of the runtime path; older handoffs that describe it as a
  fallback are historical.
- `SpeciesSimulationBoard` is the first XAML game-board attempt. It is a single
  `FrameworkElement` custom renderer that receives an immutable
  `SimulationBoardSnapshot` and batches all cell rectangles through
  `DrawingContext`. It intentionally does not create one XAML element per cell.
- The board is presentation-only: simulation stepping still happens in
  `SpeciesSimulationPreview`/`SpeciesSimulationRunner`, `VM_SimulationBoard`
  creates the read-only projection, and the custom control only reads the
  snapshot and invalidates its visual when the tick changes.
- Elevated Unity validation on 2026-08-12 passed 75/75 Edit Mode tests and 4/4
  Play Mode tests after the custom board was added. Unity licensing handshake
  warnings remain machine-environment noise; they did not fail the suites.
- The same pass completed a 20-seed `CellSim Baseline` for seeds 10100-10119;
  the ignored report is `artifacts/cellular-experiment-20260812-061503/analysis.md`.
