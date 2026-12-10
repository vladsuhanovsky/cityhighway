# Stage 9 — exploratory calibration of classic AI

## Baseline and scope

PR #299 independent evidence: 3024 games, zero of sixteen candidate cells met the confirmation criteria. PR #300 standard/legacy factory: Edit and Play Mode passed at 12f7a9cd2fec64c6ad91e9a2977285d82eb28417. These findings do not establish new difficulty tiers.

This package extends only the laboratory. Existing ordinary player slots still create Smart or Random exactly as before. No new difficulty label, save schema, network protocol or game rule is introduced. Cooperative and Magnate remain unchanged.

| Laboratory variant | Axis | Only changed field |
|---|---|---|
| Standard | control | none |
| CompactNetworks | personality | Lambda 1.1 |
| OwnRoads | personality | ForeignCost 3.5 |
| ReserveBuilder | personality | PieceReserve 4 (baseline 2) |
| Expansionist | personality | PieceReserve 0 (baseline 2) |
| RiskAverse | personality | UseLuck false (bot no longer deliberately draws luck cards) |
| NoTrades | skill ablation | UseTrades false |
| NoUpgrades | skill ablation | UseUpgrades false |

Ablations measure the contribution of capabilities, not assumed rankings. NoTrades can also affect responses to deals. NoUpgrades concerns the bot's endgame improvement behavior. A profile and a capability trial can be composed in the factory, but the paired matrix varies one field at a time to isolate effects.

## Technical checks

The editor and CLI accept all eight variants; report metadata must match the exact adjustment. Existing 3-variant confirmation plan remains frozen: the new variants may only be analyzed without --plan, so they cannot receive confirmed candidate status under that plan. Real Unity export fixture now covers 16 complete cells (2/5 seats, 8 variants, 2 seed blocks: 112 games), plus limited and cancelled runs. Node checks exact coverage. New replay tests compare full recorded commands, checkpoint load plus remaining commands, and final serialized state; these do not claim bot RNG restoration after reloading or persistence of experimental selection.

## Proposed exploratory series (not yet run)

Use maps Amsterdam and Chongqing and 3/4 seats to cover gaps from the previous series, scenario Standard, three disjoint 8-block ranges 5400–5407, 6400–6407, 7400–7407. Each range contains 32 cells and 896 games, total 2688. Keep exact variants and action limit constant, use distinct empty output directories and retain logs/HEAD.

For each of 5400, 6400, 7400, substitute SEED and a unique OUT:

```text
Unity.exe -batchmode -nographics -quit -projectPath "<project>" -executeMethod AiBalanceLabWindow.RunSmartMatrix -balanceMaps amsterdam,chongqing -balanceScenarios Standard -balanceSeats 3,4 -balanceVariants Standard,CompactNetworks,OwnRoads,ReserveBuilder,Expansionist,RiskAverse,NoTrades,NoUpgrades -balanceSeed SEED -balanceMatches 8 -balanceActions 5000 -balanceOutput "OUT" -logFile "OUT.log"
node Tools/ai_balance_confirmation.mjs "<OUT5400>" "<OUT6400>" "<OUT7400>" --min-effect 5 --out exploratory-trials.json
```

This is an exploratory proposal, not the previous frozen plan or a claim of statistical confirmation. Assess legal completion, score direction, seat-adjusted win share, duration, and (after #299 integration) economy diagnostics. Negative effects can motivate a weaker skill level only after replication. Positive effects require fresh confirmation before promotion.

## Remaining rollout gates

- Merge and reconcile #299 and #300 after review; rerun CI on integrated HEAD.
- Run full exploratory series and review candidate behavior; no rankings before data.
- Freeze a new independent plan with unseen maps/seeds for promising variants, confirm it separately.
- Only then introduce versioned per-slot profile IDs, migration/fallback for old saves and settings, explicit mode gating, localized menu and controller acceptance. Command replay compatibility is already tested, but persistence of profile selection and future bot decisions across save/load is a separate task.
- Keep visual acceptance of the player book separate.

No full exploratory results or Unity test success are claimed in this document until the new CI completes.

### Integration and exploratory CI (2026-12-10)

PRs #299 (four successful workflows), #300 (two), and #301 (three) were checked at their respective heads; none was merged into main when this integration branch was created. #300 and #301 are ancestors of this branch; the validated #299 infrastructure and diagnostics are integrated by content, with the analyzer and tests reconciled explicitly. The prior 3024-game experiment, frozen plan, and zero-of-sixteen result remain unchanged.

New `Docs/AI_BALANCE_EXPLORATION_PLAN.json` freezes stage9-exploration-v1 with purpose exploratory. A separate opt-in CI workflow runs three sequential ranges of 896 games (2688 total), with 32 cells per range. Standard control plus seven alternative variants, Amsterdam/Chongqing, 3/4 seats, Standard scenario, seeds 5400/6400/7400, eight blocks each. The shared sealing pipeline verifies exact grid, completeness, HEAD, plan digest, run and attempt, and file hashes; it never mutates Unity-owned raw output. The report retains economy metrics, duration and score/win comparisons. Even with a prespecified exploratory plan, no result can receive confirmation-candidate status. Old plan and previous workflow remain separate. Ordinary Edit Mode skips long simulations.

Next gate: inspect completed exploratory results, then decide which capability/personality effects merit independent confirmation and which may be exposed. Do not rank strength or write experimental profile IDs into ordinary saves or expose menu choices yet. Existing Smart/Random behavior, cooperative and Magnate modes, settings and save/network schemas remain unchanged. After the integration PR has passed all applicable checks, merge the integrated content into main only with user approval; do not separately merge duplicate changes. Actual new experiment results are pending CI.
