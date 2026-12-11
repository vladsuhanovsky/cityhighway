# Stage 10 — expanded Magnate balance experiment

PR #316 exact head 598c7856c54eb833644870345fdf898fb8148cca passed all six
applicable workflows. Two opt-in earlier matrices skipped as intended.
Manual mentor and preview acceptance is still pending. No merge performed.

## Fixed plan: stage10-magnate-expanded-v1

Compare the existing ordinary rules against the complete economy preview:
priority admission + production chains + two-round backlog +
specialized production + dynamic district demand. No fleet upgrades,
no additional vehicle types, no multimodal transport.

Four difficulties (Easy/Normal/Hard/Expert), four company counts (2/3/4/5),
two rule sets, 64 shared input seeds per cell (16000–16063 inclusive).
32 cells, 2048 matches, 1024 paired comparisons (64 distinct seeds reused
across the 16 difficulty/company-count strata). Seed maps and initial hub
placements must agree within each pair; first-turn order mismatch is counted,
not silently filtered or treated as identical. The existing BalanceSimulation
uses its own seeded LogisticsBot decision stream and random first player
with normal opening construction. This is an all-bot comparison, not a
human study or a causal decomposition of the five changes.

Record game completion, total deliveries, mean score and reputation,
overcapacity, intended and actual traversals, jam and oversized stops,
chain lifecycle and recipes, hub count/levels, investments, ownership,
roads/highways, district development and tolls. For each seat, retain opening
rank and initial truck hub IDs. Compare score/delivery/jam/investment by seat
and initial turn rank; distinguish the game's official tie-break winner from
fractional shared win rate. Raw starting hub identifiers support later map
analysis, not a randomized causal test of location advantage.

Each stratum reports paired mean deltas and 2000-resample deterministic
bootstrap marginal 95% intervals, resampling whole seed-pairs, with positive,
negative and zero counts. These are exploratory descriptive intervals without
multiple-comparison correction; reused maps across strata are not independent.
No auto-tuning, selection of winners, or change to default rules. Any proposed
tuning needs a fresh held-out seed range and human acceptance.

## CI / integrity

Four serial difficulty shards (512 games each), using the existing Unity
license concurrency group and pinned Unity version. Completed cells are
exported incrementally; incomplete shards are retained for diagnosis and
not accepted as a result. A Node summary job requires all four complete
shards in the same workflow attempt, verifies options, seed order, generated
map identity, paired initial conditions, winner/tie convention, traffic and
cargo conservation, absence of removed fleet features and preview leakage.
Reports include head, run and attempt IDs plus SHA-256 per raw shard.
If rerunning the workflow after a failure, rerun all jobs so all four shard
artifacts belong to the same attempt. Partial results are not a completed matrix.

Four ordinary Edit Mode regression cases compare real matched diagnostic
runs (8 games on seed 15999, outside the experiment range).
Sixteen Node contract cases exercise complete synthetic 2048-game fixtures,
tie handling, opening order mismatches and invalid inputs. All sixteen
validator callbacks passed a direct JS execution against the actual source
with an assertion shim; full Node/Unity CI is still pending. Synthetic
fixtures are not gameplay results.

## Next decision

Inspect the completed artifact, compare each stratum separately, and
identify any regressions or fairness concerns. No balance outcome is claimed
before the full matrix validates. Manual save/reopen, mentor, UI/Deck and
city-growth acceptance still required before default enablement.


## Verified results — 2026-12-11

PR #317 head 1e3e6bc9eb052e9a70f98730b22d68ea3c9f735c,
workflow 48775254363, attempt 1. All seven applicable workflows passed;
two earlier opt-in matrices skipped. Downloaded summary artifact
16528472469 and all four raw shard artifacts (16521636418, 16524023026,
16527166008, 16529102580); independently matched the four raw SHA-256
digests to the summary. 2048 completed games, 1024 pairs, 16 strata, no
opening-order mismatches. Equal weight per stratum (64 games per variant).

| Difficulty | Legacy deliveries/game | Preview | Change |
|---|---:|---:|---:|
| Easy | 36.38 | 43.57 | +19.8% |
| Normal | 34.00 | 39.86 | +17.2% |
| Hard | 32.29 | 37.86 | +17.2% |
| Expert | 29.46 | 33.98 | +15.3% |
| All | 33.03 | 38.82 | +17.5% |

Deliveries improved in 805/1024 paired comparisons; all 16 stratum mean
delivery deltas and their marginal bootstrap intervals are positive.
All 16 jam-stop delta intervals are negative. Total jam stops 32016 -> 8077
(-74.8%); oversized stops 3789 -> 4069 (+7.4%, no stratum interval wholly
on one side of zero). Pooled traversal fraction 332483/402754 (82.55%) ->
379085/401355 (94.45%). Equal-stratum mean seat score 70.99 -> 93.26
(+31.4%); reputation 26.02 -> 35.51. Hub growth levels 6952 -> 6989.
Preview chain lifecycle: started 4780, input delivered 3294, output released
2910 (88.3% of inputs), completed 2293 (78.8% of released), discarded 384,
pending 0, deferred 759. Developed district instances 4485, growth levels
6858; deliveries to already developed districts 18624. Mean deliveries
gain rises from +8.5% at two companies to +26.0% at five. Do not equate
higher scores with better human experience or use these data to alter
ordinary scores/rewards; variants have different economy rules.

Opening-rank signal: pooled fractional win share of second starter across
four difficulties is 39.45% legacy / 41.41% preview at three companies
(equal-share reference 33.33%), and 33.59% legacy / 28.78% preview at five
(reference 20%). This is descriptive; the same maps recur across difficulty
strata, and initial rank is not independently manipulated. No conclusion
that catch-up causes the effect.

### Follow-up: held-out order counterfactual

New fixed plan stage10-magnate-order-heldout-v1: 4 difficulties x 2 company
counts (3,5) x 2 order policies x 32 previously unused input seeds
16100–16131 = 512 games, 256 pairs. Both arms enable the complete economy
preview. Control retains score-sorted catch-up ordering; counterfactual
rotates the existing start index without sorting by score, while preserving
the trailing subsidy, map, initial hub placements, first-turn order and
all other rules. Lab-only magnateRotateOrder defaults false; ordinary and
preview game setup/checkpoint rules are unchanged. Reuse shared validator
and require matched initial orders rather than merely counting differences.
Report paired second-rank fractional win share changes, all ranks, score
spread, throughput-related diagnostics, chain outcomes and score. Pool
the four difficulties by seed before bootstrap, not as independent maps.
Three new ordinary NUnit cases plus 11 synthetic Node contract cases
(the latter passed direct JavaScript callback execution with assertion
shim; full CI pending). Four serial Unity shards, full validated summary
only; no automatic tuning. Do not adopt rotation just for lower second-rank
win share if other fairness or gameplay metrics deteriorate. Manual
acceptance remains required. No merge performed.
