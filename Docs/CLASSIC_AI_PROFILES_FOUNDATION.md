# Stage 9 — classic bot policy foundation

## Evidence and scope

PR #299, HEAD 5601b5c79a71dca0c7fc449401b1399848610d48, independent experiment run 48540928905: aggregation job 149144176063 reported 3024 games, 16 candidate cells evaluated, 0 candidate cells. All four applicable workflows succeeded. This does not establish that either experimental setting improves skill. Keep the current SmartBot weights.

This branch is independent of the experiment infrastructure changes and starts from main 67016498536121c29184db4cd4a0197fc63b5210. PR #299 must be reviewed/merged separately.

## Foundation

- ClassicBotDifficulty: Standard and Training map to existing Smart and Random policies respectively; no new selectable strength yet.
- ClassicBotPersonality: Balanced, CompactNetworks, OwnRoads. These identifiers represent planning preferences, not increasing strength. Experimental profiles are only instantiated through an explicitly named factory entry point. They are not exposed in ordinary gameplay.
- The laboratory uses the same experimental factory and constants for report metadata; seed formula, compared seat, baseline policy and other coefficients are unchanged.
- PlayerSlot uses the production factory with legacy BotLevel mapping, including the existing fallback to Smart for an unknown legacy value. No serialization fields or existing enum values are changed.
- Tests: settings parity, experimental instance isolation, rejection of unknown core identifiers, legacy slot mapping, and seeded game parity. New Unity checks require CI.

## Next steps (not implemented)

1. Define and measure additional strength levels and distinct behavior axes; do not rank unconfirmed coefficient changes as harder.
2. Version stable profile IDs and add save/load/replay compatibility tests before exposing selection in the menu.
3. Add localized per-bot difficulty and personality selection and explicitly preserve legacy defaults.
4. Extend the lab to compare complete difficulty/personality combinations on independent maps, scenarios, and 2–5 seats; evaluate legal actions, completion, score, duration, and economy.
5. Approve only calibrated levels; keep cooperative scenario difficulty and Magnate AI outside this classic policy change.

No changes to the game rules, default bot coefficients, Magnate policy, UI, or persistence schema.

## Follow-up — calibration trials

See [CLASSIC_AI_CALIBRATION_TRIALS.md](CLASSIC_AI_CALIBRATION_TRIALS.md) for five new experimental variants, report/export verification, replay coverage and the next exploratory matrix. The rollout gates above remain in force; none of the new variants is a calibrated difficulty level.
