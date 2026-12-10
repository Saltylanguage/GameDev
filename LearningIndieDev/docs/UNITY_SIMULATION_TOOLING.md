# Unity simulation tooling

This is the repeatable execution layer for the cellular-automata prototype. It
turns an Inspector-authored scenario, a set of seeds, and the same simulation
code used by the game into reviewable test results and JSON experiment reports.

Player-facing per-expedition upgrades are now called **Mutations**. Existing
commands, file names, report fields, and C# types retain “upgrade” where needed
for compatibility. Rabbit Genome allocation input and frozen provenance are
implemented for the research runner. These remain Species-Simulation runs;
they are not Biome-Simulation evidence.
Species, Mutation, Genome, matchup, and balance-tooling work follows
[`SG-005 — Upgrade and Ecology Balance`](Studio%20Guidelines/SG-005-UPGRADE-AND-ECOLOGY-BALANCE.md).

## Rabbit Genome build input (October 20)

`-RabbitGenomeNodeIds` takes comma-separated IDs in allocation order. The
default catalog is the production `Assets/Data/Genome/RabbitGenome.asset` map.
Use `-RabbitGenomeCatalogPath` to opt into a different explicit map, including
the separate Gene Lab POC catalog. Research validates species identity,
uniqueness, implemented/purchasable offers, prerequisites before dependents,
the eight-point capacity, and resulting rule bounds. It does not require a
player profile, spend currency, or grant tree access.

```powershell
$pocCatalog = 'Assets/Data/TestData/Genome/RabbitSelectionPOC/RabbitSelectionPOC.asset'
.\CellSim.ps1 -Command Run -Execution Auto `
    -ScenarioPath Assets/Data/ProductionData/CellularSimulation/Scenarios/ForestEdge.asset `
    -PlayerSpeciesId rabbit `
    -RabbitGenomeCatalogPath $pocCatalog `
    -RabbitGenomeNodeIds 'fertile-droppings,poc.rabbit.efficient-digestion' `
    -SeedStart 10100 -SeedCount 2 -GridWidth 8 -GridHeight 8 `
    -StartingPopulations 'plant=20,rabbit=4,fox=0' -RunTicks 20 -StepIntervalSeconds 0.1
```

Omit `-RabbitGenomeNodeIds` for a natural-rules baseline. Do not pass placeholder
nodes such as Burrows Preview. Genome effects apply before initial population
seeding and ordered Mutations, including when Rabbit is a background species.
Generic continued-phase schedules and Mutation policies preserve that frozen
Genome. Paired-lockstep diagnostics use a separate runner and reject Genome
allocations explicitly. This does not export the full Desktop journey's shop,
map and cashout flow.

Report schema **38** adds `genomeInput`: contract versions, catalog and registry
fingerprints, ordered node IDs, full resolved node data, capacity use, and
explicit Fertile Droppings seed/scent settings. Each run records the same
`genomeFingerprint` as its report header. POC values remain provisional.

Portable exports accept the same scientific arguments through
`tools/Export-CellSimSnapshot.ps1`. The export freezes the entire explicit
Rabbit map and validates it on restore, so later asset edits do not reinterpret
the selected build. For a future baseline-versus-build batch, export natural
scenario inputs with the explicit POC catalog path and omit the node-ID flag;
individual batch conditions can then add legal allocations. Old exports with
no frozen Genome catalog cannot gain a Genome by changing arguments: re-export.

**Scheduled-loadout correction:** schema 38 also corrects an existing handoff
that applied a scheduled initial Mutation loadout twice. The phase runner now
receives Genome-adjusted natural rules and applies each declared cumulative
Mutation loadout once. Older scheduled reports with a nonempty initial
loadout need fresh matched evidence; do not silently compare them as equivalent.
Schedules still declare the complete active Mutation loadout for each phase.

See the [delivery handoff](handoffs/2026-10-20-2245-codex-multi-node-genome-research-runner.md)
for verification and the distinction between technical smoke and ecology trials.

**Consecutive-phase migration notice (2026-09-05):** the game-side run and
Play Mode report now expose versioned phase windows, ordered upgrade acquisition
timing, and boundary checkpoints. The existing `CellSim Run` command remains a
fresh independent window by default; its opt-in schedule flags provide a
generic continuation smoke path without silently changing old commands. The
EX-010-specific schedule is complete and its bounded result is recorded in the
experiment package. See the [migration plan](CONTINUOUS_SIMULATION_FLOW_PLAN.md)
and [evidence validity register](CONTINUOUS_SIMULATION_EVIDENCE_IMPACT.md).
Do not use old reports as evidence of continued-world behavior, and do not
generalize EX-010 beyond its approved scenario, schedule, and seed panels.

> **Current status:** the project supports `Auto`, `Live`, and `Clean` execution
> lanes. A ready Editor can run focused work through Pipeline; a closed project
> can run reproducible CLI-managed batches. Busy, Safe Mode, and unreachable
> locked states stop with diagnostics instead of triggering broad process or
> lock cleanup.

```mermaid
flowchart LR
    A["CellularSimDataAsset\nInspector-authored scenario"] --> B["Immutable CellularSimData\nrun-start snapshot"]
    B --> C["Seeded initial grid +\nsimulation runner"]
    C --> D["Population history +\nrun activity + fingerprint"]
    D --> E["Ignored artifacts/\nJSON report or NUnit XML"]
    E --> F["Human review, Codex analysis,\nand focused next experiment"]
```

## Research stat overrides and gradual Fox introduction (schema 39)

**Schema 41** adds ordered `populationInterventions` records containing species,
signed actual amount, source, tick, phase and placement seed. Whole-run Herbivore
and Predator stat lines expose `REM` separately from `ADD`; removals reconcile
final population without appearing as simulation deaths. Checkpoints retain the
ordered intervention records. This is feature accounting, not a new balance
experiment. See [population decisions](POPULATION_DECISIONS_PLAYTEST.md).

The later **schema 40** population Genome slice adds per-run
`populationPoolCapacity` and `boundaryPopulationAdded` totals. The new Genome
attributes `population.starting` and `population.pool-capacity` apply at journey
initialization and to replenishment capacity, respectively; they are not
Mutation animal-stat overrides. Headless purchase policies use the same pool
gate and report `population-pool-full`. Historical schema-39 reports predate
this rule. See the [population contract](Research/2026-10-21-Hare-population-pool-and-Genome-nodes.md).

`CellSim Run -SpeciesStats 'rabbit:energy.forage-threshold=25'` exposes the existing
registry-backed research override. It resolves an isolated natural-rule input
before Genome and Mutations; production assets are not edited. The same flag
works in frozen portable exports/replays.

`-FoxIntroductionTicks '75,150,225,300,375,450,525,600'` introduces one authored
Fox after each listed tick, using the existing deterministic population-addition
path. It requires an explicit continuing legacy phase schedule and positive
phase length. Ticks must be unique, increasing phase boundaries before the
final tick. Policies, authored phase schedules and paired-lockstep diagnostics
are excluded. Failed placement stops the run with the seed/tick diagnostic.

For the proposed two-minute comparison, use sixteen `none` phases of 75 ticks
at 0.1 seconds per tick. All arms use those same empty boundaries. Two initial
Foxes plus eight later introductions means ten Foxes introduced in total,
regardless of births and deaths. Placement uses open passable tiles, rather
than a new edge-entry migration mechanic.

Schema **39** adds requested stat overrides, resolved Rabbit feeding threshold,
and the introduction schedule to the header/provenance. Each scheduled run
records actual arrival tick/count and before/after/cumulative populations,
plus exact first successful Rabbit feeding, mating and birth ticks (`-1` if not
observed). Arrival events also appear in the runtime log with the same seed,
tick and population values. Portable compact and detailed outputs retain these
records. Introductory population counts must be included in mortality/birth
accounting; a temporary zero-Fox gap is not irreversible extinction while more
arrivals are scheduled.

Scheduled ecology reports without a Rabbit purchase policy now observe their full
declared tick window even after Rabbit extinction. The default runtime runner,
gameplay and purchase-policy journey failure still stop as before. This is
necessary to observe predator starvation and later introductions. The first
October 21 baseline attempt inherited the journey stop and is explicitly
rejected in its experiment record; use the corrected panel and its frozen
source, not that partial attempt, for fixed-window comparisons.

See the [proposed comparison scope](Research/2026-10-21-Feeding-and-Fox-introduction-comparison.md).
Execution requires the recorded human scope approval under SG-001.

## Mortality on shared plant/animal tiles (October 21)

Wilt, resource consumption and population-limit removal now identify the
removed resource layer explicitly. A plant disappearing under an animal is
reported as a plant death with no creature ID; the animal retains its identity.
Actual creature deaths on planted tiles retain their creature context.

The mortality correction kept the schema-38 field shapes; the research
intervention additions above subsequently advance the report to schema 39. Older reports
can count plant wilt as animal deaths and retain incorrect entity/age labels;
do not silently reinterpret them as fixed output. The October 21 screening
bundle retains its raw reports and a separately validated derived correction.
See the [fix and early-loss diagnosis](Research/2026-10-21-Hare-early-loss-diagnosis.md).

## Starting population overrides

### S4-style Editor manual testing (updated 2026-12-07)

Select the `SpeciesSimulationPreview` component while in Play Mode. Its Inspector
now has **Reset to Start**, **Apply S4 Fixture**, **Start**, **Pause**,
**Advance One Simulation Tick**, and **Resume** controls. Reset an auto-started
preview before applying the fixture. The fixture uses the authored Forest Edge
layout with bounded edges, Rabbit, 400 Plants, 15 Rabbits, 10 Foxes, 0.1-second
steps, and six 100-tick phases with coupled responses off. Settings apply to
the current preview session. Verify the tick-zero counts and fingerprints in
the Inspector. Historical 36×20 comparisons used a different layout.

Single-tick advancement stays paused until a phase decision or completion.
Choose a Mutation or Skip in the Game view at a decision; stepping never
chooses for you. Seed 5 is a short-path observation example with General
Movement initially offered. Initial offers still depend on the seed. Following
a Movement/Avoidance pick, its uncapped Trailblazer partner stays available and
the third skill rotates. These are mechanics checks, not balance evidence.

General Movement now has a level-10 cap and is in both Rabbit offer pools. Threat
Avoidance keeps the stable `threat-exposure` ID and `threat-response` alias,
adds eight percentage points of pre-contact avoidance per level, and grants
no flee speed. Snapshot contract v2 records the avoidance ability explicitly;
prediction input v2 and the reports carry that effect. Fingerprints therefore
change. Historical reports retain their original meanings.

The preview Inspector also shows **Extra Crowding Cost Remaining** and
**Crowded Animal-Ticks / Energy Lost** for the selected species. Crowding
Tolerance L1/L5/L10 leave 90%/50%/0% of the original extra cost; ordinary
metabolism continues. An animal-tick is one eligible crowded animal on a
metabolism tick, including at L10. Energy lost counts the actual extra
deduction, clipped at zero, and excludes ordinary metabolism. Reports expose
the same values as `crowdingMetabolismTicks` and `crowdingEnergyLost` in total
and phase activity. They support matched comparisons; they do not measure
counterfactual savings. The slashline's cAVI counts crowding deaths; energy
depletion remains a starvation death. After a Hide/Crowding pick, its uncapped
Warren partner also stays available through phase offers.

Seed Dispersal adds one percentage point of planting chance per level, capped at
level 10. It checks for a nearby passable empty tile before rolling, creates a
normal grass plant on success, and spends one stored food only after creation.
The Inspector and reports expose `seedDropAttempts`, `seedDropSuccesses`,
`seedDropFoodCreated`, and `seedDropReserveSpent`; ordinary plant births remain
in the existing `Births` counter. Efficient Digestion and Seed Dispersal remain
paired in the normal Rabbit offers for the Gardeners path.

The `CellSim` lane helpers were restored on 2026-10-14. `Doctor`, a focused
Clean EditMode test, and a one-seed Clean experiment produced retained results;
the worker's separate closed-Editor batch preflight also passed. This clears
the wrapper blocker before the larger S4 experiment checkpoint. The Live lane
still needs a check with a ready Pipeline Editor. See the
[tooling handoff](handoffs/2026-10-14-1533-codex-cellsim-wrapper-restoration.md).

Use an explicit experiment input to compare starting populations without editing
the production scenario. For example, the proposed S4 fixture can be launched as:

```powershell
.\CellSim.ps1 -Command Run -Execution Auto -SeedStart 10100 -SeedCount 1 `
    -ScenarioPath Assets/Data/ProductionData/CellularSimulation/Scenarios/ForestEdge.asset `
    -StartingPopulations 'plant=400,rabbit=20,fox=10' `
    -PlayerSpeciesId rabbit -RunTicks 600 -StepIntervalSeconds 0.1
```

This is a fixture example, not the complete S4 upgrade schedule or an approved
balance run. `-StartingPopulations` also works with `CellSim Baseline` and the
underlying `tools/Run-CellularExperiment.ps1`. The underlying Unity argument is
`-startingPopulations`. Values use the scenario's stable, case-sensitive species
IDs, separated by commas. They replace the explicit starting-count dictionary;
they do not change starting probabilities. Omit the argument to use the asset's
authored counts. Counts must be nonnegative whole numbers, species IDs must
exist, and duplicate IDs or totals over grid/scenario capacity are rejected.
When grid size and populations are supplied together, both are validated as
one configuration. The experiment request and report retain the inputs and
actual tick-zero populations.

## What this enables

### Reliable development feedback

- Run the project’s Edit Mode and Play Mode tests from one PowerShell entry
  point, either through a ready Editor or a clean CLI-managed batch.
- Give a developer or coding agent concrete NUnit XML and Unity logs to inspect
  after a failure.
- Detect the project’s Unity version from `ProjectSettings/ProjectVersion.txt`;
  pass `-UnityPath` only when Unity is installed somewhere nonstandard.
- Keep experimental output outside source control in `artifacts/`, so generated
  reports and visual evidence never create noisy changes or accidental commits.
- A completed `SpeciesSimulationPreview` Play Mode run now automatically writes
  `artifacts/playmode-last-run.json` and `artifacts/playmode-last-run.md`. The
  JSON keeps the full per-tick population history, ruleset fingerprint, seed,
  scenario path, per-species activity, behavior-state ticks, tracked entity
  transitions, per-death cause events, and the ordered per-run upgrade contract
  snapshots (including modifier values and fingerprints); the Markdown is the
  quick human/agent summary. Play Mode schema 10 and experiment schema 28 report
  eligible attempts separately from blocked gates. FSM mating ticks are
  pre-resolution decision intent; resolver outcomes are reported independently.
  Phase-aware reports also include phase windows, acquisition timing, and the
  checkpoint-compatible state contract. Older reports remain readable as
  historical artifacts.

### Deterministic simulation experiments

- Run one scenario across a contiguous, explicit seed range.
- Reproduce an individual result using its seed and the report’s ruleset
  fingerprint.
- Compare two scenario revisions with the same seed range instead of judging
  balance from unrelated random runs.
- Capture the full population history for every known species and each tick,
  plus final minimum, maximum, average, and extinction-rate summaries.
- Capture per-species run activity: births, food actually consumed, movement,
  combat damage/kills, total deaths, directly resolved mortality causes, and a
  reconciled reproduction funnel. The funnel classifies each reproduction
  candidate once as energy-, mate-, group-, chance-, or space-blocked, or as a
  successful attempt. Eligible attempts passed energy, mate, and group-cap
  checks and reached chance or birth-location processing. Plant births include
  successful seed drops.
- Use either a `CellularSimDataAsset` in `Assets/` or a fresh default scenario
  snapshot. Neither path mutates active runtime state.
- Support arbitrary species IDs already defined by `CellularSimData`; reports do
  not assume plant, herbivore, and carnivore are the only possible entries.

### Better human and AI collaboration

- Turn a balance question into a small, auditable experiment: name the scenario,
  hold the seed range fixed, make one change, then compare the JSON reports.
- Let an agent inspect source, invoke the same commands through the available
  execution lane, and explain results from recorded evidence instead of a visual
  guess.
- Keep the shipping domain code free of editor automation. Batch-only concerns
  live under `Assets/Editor/SimulationTools/`; shell orchestration lives under
  `tools/`.
- Capture optional graphics-enabled Play Mode checkpoints for review without
  changing the normal headless test path.

## Commands

Run these from the Unity project root, `LearningIndieDev`:

```powershell
# PowerShell (the .\ prefix runs the project-local command).
.\CellSim.cmd Help
.\CellSim.cmd Test
.\CellSim.cmd Test -Mode EditMode
.\CellSim.cmd Visuals
.\CellSim.cmd Visuals -ReplayReportPath artifacts\cellular-experiment-...\report.json -ReplaySeed 10100
.\CellSim.cmd Run
.\CellSim.cmd Run -SeedCount 50
.\CellSim.cmd Run -RunTicks 100
.\CellSim.cmd Run -RunDurationSeconds 60 -StepIntervalSeconds 0.1
.\CellSim.cmd Run -ScenarioPath Assets/Data/CellularSimulation/Scenarios/ForestEdge.asset -PlayerSpeciesId rabbit -ExperimentalFeatures bev-experimental -CombatMode opposed-roll -UpgradeId tough-hide
.\CellSim.cmd Run -ScenarioPath Assets/Data/CellularSimulation/Scenarios/ForestEdge.asset -PlayerSpeciesId rabbit -ExperimentalFeatures bev-experimental -CombatMode opposed-roll -UpgradeSequence tough-hide,tough-hide
.\CellSim.cmd Run -ScenarioPath Assets/Data/ProductionData/CellularSimulation/Scenarios/ForestEdge.asset -PlayerSpeciesId rabbit -ExperimentalFeatures bev-experimental -CombatMode opposed-roll -UpgradeId threat-exposure
.\CellSim.cmd Run -ScenarioPath Assets/Data/ProductionData/CellularSimulation/Scenarios/ForestEdge.asset -PlayerSpeciesId rabbit -ExperimentalFeatures bev-experimental -CombatMode opposed-roll -UpgradeId threat-exposure -PreContactAvoidanceChance 0.10
.\CellSim.cmd Run -ScenarioPath Assets/Data/CellularSimulation/Scenarios/ForestEdge.asset -PlayerSpeciesId rabbit -PhaseLengthTicks 40 -PhaseUpgradeSchedule 'none;none;none'
.\CellSim.cmd Report
.\CellSim.cmd Baseline -SeedCount 20
.\CellSim.cmd Compare -BaselinePath artifacts\cellular-experiment-...\report.json -ReportPath artifacts\cellular-experiment-...\report.json
.\CellSim.cmd Validate -ReportPath artifacts\cellular-experiment-...\report.json
```

Threat Exposure progression is capped at level 10. Level 1 grants `+0.75`
flee speed and `+0.08` avoidance; each level through level 10 adds another
`+0.08` avoidance, reaching a maximum of `0.80`. The legacy ID
`threat-response` remains accepted for historical reports and loadouts.

For a continuous run, capture a checkpoint only while the run is frozen at a
decision boundary (`SimulationRunState.CreateCheckpoint()` or
`SpeciesSimulationRunner.CreateCheckpoint()`). The checkpoint copies the
current grid, absolute tick, phase metadata, population history, effective
upgrade snapshots, acquisition timeline, and completed phase results. Restore
it with `SimulationRunCheckpoint.Restore()` or
`SpeciesSimulationRunner.RestoreCheckpoint(...)`; mutating the restored grid
does not mutate the source run. This is a deterministic research handoff, not
player save/load, and it does not turn the existing fresh-window CLI into a
scheduled continuation runner.

For a bounded headless continuation smoke test, supply both a phase length and
an explicit cumulative loadout schedule:

```powershell
.\CellSim.cmd Run `
    -ScenarioPath Assets/Data/CellularSimulation/Scenarios/ForestEdge.asset `
    -PlayerSpeciesId rabbit `
    -RunTicks 120 `
    -PhaseLengthTicks 40 `
    -PhaseUpgradeSchedule 'none;stronger-block;stronger-block-2'
```

Each semicolon-delimited entry describes the full loadout effective for that
phase; `none` means an empty loadout. The command records acquisition timing
and phase windows in the schema-25 report. This generic schedule path is an
integration smoke test, not authorization to execute a research experiment.
EX-010 used its own human-approved schedule and authored intervention contract;
its bounded result is recorded in the experiment package. Any future research
schedule needs a new approval and contract.

For an approved multi-node experiment, set `-PhasesPerNode` and provide one
semicolon-delimited starting-population override map per node. The played
species must be omitted because its count carries over; all other species and
resources reset from the scenario, then the supplied node map overrides any
listed counts. Example: `-PhasesPerNode 6 -NodeStartingPopulations
'fox=4;fox=16'` uses four Foxes in node one and sixteen in node two while
carrying the Rabbit count forward. An empty map or `none` keeps that node's
authored nonplayer counts. The report records the schedule and opening
population history.

`CellSim.cmd` launches PowerShell with a process-only execution-policy bypass; it
does not change the machine's saved policy. It dispatches to the underlying
commands below when their full options are needed:

| Command | Use it for |
| --- | --- |
| `CellSim Doctor` | Run fast Unity CLI and licensing diagnostics without launching a full Editor. |
| `CellSim Test` | Run all Unity tests; add `-Mode EditMode` or `PlayMode` for a focused suite, and use `-Execution Auto`, `Live`, or `Clean`. Test name, assembly, and category filters are supported. |
| `CellSim Visuals` | Run graphics-capable PlayMode evidence in the selected execution lane and capture settings, late-running, rewards, and results PNGs; use `-TestFilter` to focus it. Add `-ReplayReportPath ... -ReplaySeed ...` to replay one headless report result with its scenario, player species, seed, and grid settings. |
| `CellSim Run` | Generate a JSON report for a seed range in the selected execution lane; `-RunTicks` sets an explicit tick count, while `-RunDurationSeconds` and `-StepIntervalSeconds` remain available for legacy duration-based runs. These options override the run window without changing the authored scenario asset. ForestEdge/Rabbit runs with `-ExperimentalFeatures bev-experimental` also emit and validate `statline.csv` before returning. Add both `-PhaseLengthTicks` and `-PhaseUpgradeSchedule` (semicolon-separated cumulative loadouts, with `none` for an empty phase) to opt into a deterministic continuation schedule; `-PhasesPerNode` enables fresh-node boundaries, with optional `-NodeStartingPopulations` for fixed per-node nonplayer counts. The wrapper waits briefly for the report file to become readable before parsing it. |
| `CellSim Report` | Turn the latest JSON experiment into readable Markdown. |
| `CellSim Baseline` | Run all tests, then an experiment and its Markdown report in one command. |
| `CellSim Compare` | Compare two explicit reports. Matching seed ranges are required for an A/B balance conclusion. |
| `CellSim Validate` | Independently recalculate and cross-check the herbivore slash-line in a report. |

`CellSim Run` accepts signed 32-bit seeds, including negative seeds retained in
older diagnostic reports, so an individual historical run can be replayed
without remapping its seed.

```powershell
# Both Unity test suites.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Invoke-UnityTests.ps1

# One test suite when the change is domain-only or scene/UI-only.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Invoke-UnityTests.ps1 -Mode EditMode
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Invoke-UnityTests.ps1 -Mode PlayMode

# Graphics-enabled prototype checkpoints; Auto reuses a ready Editor or starts a clean run.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Invoke-UnityVisualEvidence.ps1 `
    -UnityPath 'F:\Editor\6000.4.6f1-x86_64\Editor\Unity.exe'

# Capture the same visual gate at the second target resolution.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Invoke-UnityVisualEvidence.ps1 `
    -UnityPath 'F:\Editor\6000.4.6f1-x86_64\Editor\Unity.exe' `
    -ScreenWidth 1920 -ScreenHeight 1080

# Focus the visual run on one test when needed; the default runs all PlayMode tests.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Invoke-UnityVisualEvidence.ps1 `
    -UnityPath 'F:\Editor\6000.4.6f1-x86_64\Editor\Unity.exe' `
    -TestFilter 'SaltyGame.PlayModeTests.CavePreviewPlayModeTests.CellularAutomataPrototypeCreatesAndAnimatesTheSpeciesPreview'

# Replay one selected seed from a headless report.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Invoke-UnityVisualEvidence.ps1 `
    -UnityPath 'F:\Editor\6000.4.6f1-x86_64\Editor\Unity.exe' `
    -ReplayReportPath artifacts\cellular-experiment-...\report.json `
    -ReplaySeed 10100 `
    -TestFilter 'SaltyGame.PlayModeTests.CavePreviewPlayModeTests.CellularAutomataPrototypeCreatesAndAnimatesTheSpeciesPreview'

# Twenty default-scenario runs, seeds 1 through 20.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Run-CellularExperiment.ps1

# 1,000 runs on a 64x64 grid; JSON and Excel-ready CSV are written together.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Run-CellularExperiment.ps1 `
    -ScenarioPath Assets/Data/CellularSimulation/Scenarios/ForestEdge.asset `
    -SeedStart 1 `
    -SeedCount 1000 `
    -GridWidth 64 `
    -GridHeight 64 `
    -PlayerSpeciesId rabbit

# Compare an authored scenario over a controlled seed range.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Run-CellularExperiment.ps1 `
    -ScenarioPath Assets/Simulation/Scenarios/Example.asset `
    -SeedStart 1000 `
    -SeedCount 50 `
    -PlayerSpeciesId herbivore

## Forest Edge diagnostic scenario fixtures

These TestData assets are manual, seeded comparison fixtures. Run them through
`Run-CellularExperiment.ps1` with the same seed panel and tick count when
comparing outcomes:

| Scenario | Starting setup | Use |
| --- | --- | --- |
| `Assets/Data/TestData/ForestEdgeNoFoxDiagnostic.asset` | 22 Rabbits using the production Rabbit asset; 40% plant start; no Foxes | No-Fox reference using the currently authored Rabbit rules. |
| `Assets/Data/TestData/ForestEdgeNoFoxRepro10Diagnostic.asset` | 22 Rabbits using `RabbitRepro10Diagnostic`; 40% plant start; no Foxes | Compare against the first fixture to explore a 10% Rabbit reproduction setting without Foxes. |
| `Assets/Data/TestData/ForestEdgeRepro10Diagnostic.asset` | 22 `RabbitRepro10Diagnostic` Rabbits; 40% plant start; six production Foxes | Compare against the second fixture to explore adding the starting Fox population. |

`RabbitRepro10Diagnostic.asset` is a species-definition fixture referenced by
the two 10%-reproduction scenarios; it is not a scenario to pass directly.
The first scenario follows the production Rabbit asset through its Unity GUID,
so its rules change when that production asset changes. The 10% Rabbit fixture
contains its own copied rules and may drift from production in other fields.
Check both species definitions before treating a comparison as a one-variable
experiment. These runs are diagnostic only; they do not approve production
balance values.

Example: run the three scenarios as a matched 20-seed, 600-tick panel from the
`LearningIndieDev` directory, then compare each report bundle:

```powershell
$scenarios = @(
    'Assets/Data/TestData/ForestEdgeNoFoxDiagnostic.asset',
    'Assets/Data/TestData/ForestEdgeNoFoxRepro10Diagnostic.asset',
    'Assets/Data/TestData/ForestEdgeRepro10Diagnostic.asset'
)
foreach ($scenario in $scenarios) {
    powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Run-CellularExperiment.ps1 `
        -ScenarioPath $scenario `
        -SeedStart 10100 `
        -SeedCount 20 `
        -RunTicks 600 `
        -PlayerSpeciesId rabbit
}
```

# Matched control/upgrade arm; use the same seeds for both invocations.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Run-CellularExperiment.ps1 `
    -ScenarioPath Assets/Data/CellularSimulation/Scenarios/ForestEdge.asset `
    -SeedStart 10100 `
    -SeedCount 20 `
    -PlayerSpeciesId rabbit `
    -UpgradeId faster-movement

# Diagnostic protection arm; use the same seeds for control and trial.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Run-CellularExperiment.ps1 `
    -ScenarioPath Assets/Data/CellularSimulation/Scenarios/ForestEdge.asset `
    -SeedStart 10100 `
    -SeedCount 20 `
    -PlayerSpeciesId rabbit `
    -UpgradeId stronger-block-2

# Experimental herbivore upgrade arm.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Run-CellularExperiment.ps1 `
    -ScenarioPath Assets/Data/CellularSimulation/Scenarios/ForestEdge.asset `
    -SeedStart 10100 `
    -SeedCount 20 `
    -PlayerSpeciesId rabbit `
    -ExperimentalFeatures bev-experimental `
    -CombatMode opposed-roll `
    -UpgradeId tough-hide

# Default-off coupled Rabbit/Fox response arm. The bundle is required and the
# report records the response flag plus both species' immutable snapshots.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Run-CellularExperiment.ps1 `
    -ScenarioPath Assets/Data/CellularSimulation/Scenarios/ForestEdge.asset `
    -SeedStart 10100 `
    -SeedCount 20 `
    -PlayerSpeciesId rabbit `
    -ExperimentalFeatures bev-experimental `
    -CombatMode opposed-roll `
    -UpgradeId tough-hide `
    -CoupledSpeciesResponses $true

# Repeated purchases model a higher upgrade level in one fixed-loadout run.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Run-CellularExperiment.ps1 `
    -ScenarioPath Assets/Data/CellularSimulation/Scenarios/ForestEdge.asset `
    -SeedStart 10100 `
    -SeedCount 20 `
    -PlayerSpeciesId rabbit `
    -ExperimentalFeatures bev-experimental `
    -CombatMode opposed-roll `
    -UpgradeSequence tough-hide,tough-hide

# Research arm backed by the production Scriptable Object catalog. The adapter
# resolves these IDs to immutable snapshots, applies those same values to the
# run, and records the snapshot metadata in report.json.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Run-CellularExperiment.ps1 `
    -ScenarioPath Assets/Data/CellularSimulation/Scenarios/ForestEdge.asset `
    -SeedStart 10100 `
    -SeedCount 20 `
    -PlayerSpeciesId rabbit `
    -UpgradeAssetSequence trailblazer-long-stride,warren-guarded-burrow

# Opposed-roll combat is the default. Legacy fixed damage remains available
# only for explicit historical replay or compatibility checks.
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Run-CellularExperiment.ps1 `
    -ScenarioPath Assets/Data/CellularSimulation/Scenarios/ForestEdge.asset `
    -SeedStart 10100 `
    -SeedCount 20 `
    -PlayerSpeciesId rabbit `
    -CombatMode opposed-roll
```

Each invocation makes a timestamped directory below `artifacts/`:

| Command | Output |
| --- | --- |
| `CellSim Doctor` | Fast Unity CLI and license diagnostics with preserved logs; it does not launch a full Editor |
| `Invoke-UnityTests.ps1` | NUnit XML and a Unity or Pipeline log for each requested test platform |
| `Invoke-UnityVisualEvidence.ps1` | PlayMode NUnit XML, Unity log, target-sized PNG checkpoints, and `replay-manifest.json` when replaying a report seed |
| `Run-CellularExperiment.ps1` | `report.json`, one-row-per-seed `report.csv`, `manifest.json`, the versioned `metric-dictionary.json`, plus the Unity batch log |
| `Test-CellSimArtifactBundle.ps1` | Validates required files, report/run/CSV row counts, report and metric-dictionary hashes, metric identity, and provenance fields before analysis |
| `New-CellSimReport.ps1` | Readable `analysis.md` beside the selected JSON report |

Experiment report schema 26 keeps `rulesetFingerprint` as the scenario-data
identity and adds `runProvenanceFingerprint` for the effective execution
configuration: scenario fingerprint, combat mode, attack-opportunity mode,
experimental feature/cooldown/avoidance chance, and ordered loadout. The sibling
report also identifies metric dictionary version 1. The sibling manifest
records the report and bundled metric-dictionary SHA-256 hashes, source commit and dirty state, scenario
asset path/GUID, and the Unity argument vector. `sourceTreeDirty` is the
pre-run state; explicit `sourceTreeDirtyBeforeRun` and
`sourceTreeDirtyAfterRun` fields make the execution window auditable. Report
hashes use canonical UTF-8 JSON with LF line endings so Git checkout
normalization cannot invalidate an otherwise matching artifact. Copy the
complete artifact directory when retaining evidence; a handoff summary alone
is not independently auditable raw evidence.

Use `-UpgradeAssetSequence` when a research arm should consume authored
Scriptable Object values. The comma-separated IDs are resolved from the
production catalog by `SpeciesUpgradePredictionInputAdapter`; unknown or
duplicate IDs fail before the run starts. For a research-only fixture catalog,
add `-UpgradeAssetCatalogPath Assets/...` so the same adapter resolves the
declared fixture assets without replacing them with production values. The
report includes `predictionInput` with the source catalog path, each ordered
snapshot's modifiers and fingerprints, plus `upgradeLoadoutFingerprint`. The
older `-UpgradeId` and `-UpgradeSequence` arguments remain available for
historical experiments and diagnostic arms.

The current experiment JSON schema is `26`. Historical schema-6 EX-002 and
schema-7 baseline reports remain valid for their bounded matrices; new outputs
record the schema version,
timestamp, scenario asset path,
seed range, grid settings, run window, player species, ruleset fingerprint,
upgrade ID/type/value and ordered loadout,
run-level results, full population timelines, final-population summary,
per-species activity totals, resolver food-action attempts/successes/failures,
and reproduction-funnel outcomes, tracked FSM entity snapshots, and tracked state
transitions, plus per-death events with proximate cause, entity/resource
identity, tick, age, and position. Schema 26 also records the selected combat
resolution mode and, for opposed-roll runs, each d20 attack/block roll with
its modifiers, totals, and outcome. Authored upgrade runs also record the
catalog path used to resolve the immutable snapshots. The historical
`-UpgradeValueOverride` flee-speed diagnostic is retired and now fails with an
explanation. Threat Avoidance diagnostics can use the explicitly recorded
`-PreContactAvoidanceChance` input. The companion CSV contains one row per seed with run metadata
and final population columns for every species, ready for Excel import. The generated Markdown report adds start/midpoint/end average
populations, average activity, reproduction, and mortality tables, per-seed outcomes, and
optional test-suite or comparison summaries. Continued runs additionally record
versioned phase windows with opening/closing snapshots, raw metric/event
windows, effective loadouts, and ordered acquisition records. CSV adds phase
count/window columns, and `New-CellSimReport.ps1` rejects malformed windows
before producing analysis. Authored upgrade runs additionally record the
prediction-input metadata used to resolve and apply their snapshots.

`CellSim Doctor` runs fast CLI and license diagnostics without launching a full
Editor. Normal commands inspect the exact project state and select a lane:

- `Live` requires Pipeline state `ready` and reuses that Editor.
- `Clean` requires the project to be closed and lets Unity CLI own the batch
  process lifecycle.
- `Auto` selects Live or Clean. Busy, Safe Mode, and unreachable locked states
  fail with their observed state and suggested next action.

The wrappers do not delete project locks, close pre-existing Editors, or kill
machine-wide licensing/package processes. A confirmed stale process or lock is
handled as a separate, explicit recovery action after its ownership is known.

By project convention, all EcoSim tests and research experiments use approved
elevated host permissions unless a request explicitly says otherwise. This is
required for Unity's licensing identity probe on this workstation. The
elevated default applies only to the requested validation/experiment command;
destructive, shared, or unrelated system actions still require their own
approval.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\CellSim.ps1 -Command Doctor
```

The project uses Unity `6000.4.6f1`; the tooling also resolves the installed
`F:\Editor\6000.4.6f1-x86_64\Editor\Unity.exe` location automatically when the
Hub-default path is absent.

`CellSim Baseline` combines the normal test suite, a seeded experiment, and a
readable Markdown analysis into one command. `CellSim Report` analyzes the most
recent experiment by default; `CellSim Compare` adds population and extinction
rate deltas against an explicitly selected baseline report.

## FSM behavior harness

Creature behavior is evaluated once per simulation tick by
`SpeciesBehaviorSystem`. The state is persisted on each creature cell, so the
same state survives aging, movement, feeding, and other cell-copy operations.
The initial state layer contains Wandering, Hunting, Eating, Mating, Sleeping,
Attacking, Threatened, and Dead. Existing movement/attack resolvers remain the
action executors; the FSM supplies the short-term decision and telemetry
boundary. Each creature cell carries a persistent `EntityId`, which survives
movement and state updates, is replaced for offspring, and is logged on tracked
transitions. Death paths emit `Previous -> Dead` before the cell is cleared and
append a structured `deathEvents` record at the removal point. This is
proximate-cause telemetry, not yet root-cause attribution: resource history and
attacker links remain future instrumentation.

Mating behavior ticks represent decision-phase intent; they are not
reproduction attempts. Reproduction is resolved later in the tick, after
movement, metabolism, starvation, and crowding may have changed eligibility.
Schema 6 therefore records a separate resolver funnel. A candidate is one live
parent with reproduction enabled when `ResolveReproduction` evaluates it, and
exactly one outcome is recorded. A successful attempt creates at least one
offspring; the existing births counter remains separate because a successful
attempt may create a litter. Schema 7 also separates behavior-state food
intent from resolver food actions; food attempts must reconcile exactly as
successes plus failures.

A successful predator attack can set the actor's persisted next-cell state to
Eating after its FSM decision was recorded as Attacking. Reports can therefore
show successful food actions with zero Eating decision ticks for that species;
those fields measure different stages of the tick.

The runtime `SimulationTestHarness` runs a named scenario over a fixed seed
range and checks initial composition, final player-population ratio, allowed
extinctions, and minimum state transitions. The Unity Editor menu command
`Salty Game > Simulation > Run FSM Test Harness` runs the Forest Edge fixture
over 20 fixed seeds and writes:

- `artifacts/fsm-test-report.json` for machine-readable per-seed results;
- `artifacts/fsm-test-report.md` for a compact human-readable table.

The same behavior telemetry is included in batch experiment reports and saved
Play Mode reports, so a failing population result can be correlated with state
usage instead of inferred from the final count alone.

## Authoring workflow

`CellularSimDataAsset` remains supported as the compact Inspector authoring path.
For reusable species libraries and multi-species experiments, use
`ScenarioDefinitionAsset`, which references `SpeciesDefinitionAsset` assets:

1. Create or select a **Salty Game / Cellular Simulation Data** asset.
2. Configure its global settings and species definitions.
3. Run the scene normally for visual iteration, or run a seed batch with
   `Run-CellularExperiment.ps1`; `Auto` reuses a ready Editor and otherwise uses
   a clean batch when the project is closed.
4. Compare reports using the same seed range. Promote a promising revision only
   after its observed change is explainable.

The asset creates a fresh immutable `CellularSimData` snapshot for every run.
Editing the asset affects a future run, never one that is already underway.

## Safety and ownership

| Guardrail | Reason |
| --- | --- |
| Commands target the exact project and route by state | Reuse a ready Editor safely while preventing a second Editor from contending for the same project. |
| Clean acceptance requires the project to be closed | Keep full-suite evidence reproducible and independent of warm Editor state. |
| `artifacts/` is ignored | Keep generated logs and reports local and disposable. |
| Reports require an output path below `artifacts/` | Prevent a batch command from writing arbitrary project files. |
| Scenario data becomes an immutable runtime snapshot | Make runs comparable and prevent data edits from changing an active result. |
| Species IDs and dictionary inputs are sorted at initialization | The same seed and logically identical ruleset produce the same initial grid regardless of dictionary insertion order. |

## Deliberate limits

This is an execution and evidence spine, not a simulation-engine rewrite. It
does **not** add a graphing dashboard, automated fun scoring, runtime rule
plugins, scent, generalized diet lists, custom terrain asset authoring, or a
custom Codex-to-Unity communication service. Those should be introduced only
when a concrete experiment requires them.

For current and deferred cellular-simulation work, see
[`CELLULAR_SIM_TODOS.md`](CELLULAR_SIM_TODOS.md). For the longer-term analytics
and automation ideas this tooling supports, see
[`SPECIES_IDEAS_SCRATCHPAD.md`](SPECIES_IDEAS_SCRATCHPAD.md).

## Troubleshooting

- **"Unity appears to be open"**: save and close the project in Unity, wait for
  the lock file to clear, and rerun. Do not delete `Temp/UnityLockfile` while
  Unity is active.
- **"Could not find Unity"**: pass the editor executable explicitly, for example
  `-UnityPath 'C:\Program Files\Unity\Hub\Editor\6000.4.6f1\Editor\Unity.exe'`.
- **A batch run fails**: read the log adjacent to the XML or JSON result first;
  it contains Unity compiler and Test Runner details. If Unity has just exited,
  the wrapper retries report parsing for a bounded period so a partially flushed
  JSON file is not mistaken for a completed report.
- **A scenario cannot be found**: pass a project-relative `Assets/...` path to a
  `CellularSimDataAsset`, not an operating-system path outside the project.
