# Magnate command checkpoint — foundation v1

The approved Magnate 2.0 scope is a uniform road fleet and the existing turn structure.
No fleet classes, individual upgrades or multimodal transport.

## Implemented

Opt-in `LogisticsGame(..., recordCommands: true)` stores successful build/upgrade-road,
upgrade-hub, finish-build, truck-plan, clear-plan and finish-planning commands. Failed
commands and rejected phase transitions are not recorded. Each command captures the
round, company and phase. A plan includes a copy of the exact planned-traffic dictionary
used in path finding, not merely the destination. No journal allocation in ordinary games.
Existing simulation Random calls remain the same; a count is tracked for verification.

`CaptureCommandCheckpoint()` returns detached versioned DTOs with generated seed,
simulation seed, names and bot flags, a copy of the initial configuration, original run ID,
initial and final fingerprints, and up to 8192 commands. Only call after a command returns,
not from callbacks during resolution. Restore uses a fresh standard generated city, exact
seed and configuration, validates both fingerprints and every command boundary, then
replays commands. It returns an isolated new game or rejects the checkpoint. Live game,
profile and existing save files are untouched. Restored game continues recording and keeps
the same completion identity.

The SHA-256 logical fingerprint covers the ordered map geometry and roads, hubs/investment,
round, phase, turn order, player balances, truck routes and plans, cargo and FIFO pending
production, recipes and district counters, events, contracts, last traffic and round
report, board phase and clock, and RNG call count. It is not a cryptographic signature
or authentication mechanism. Direct state/config mutation outside commands is not
recoverable; final verification fails instead of silently accepting a different state.

## Scope and limitations

Only same-rules, same-runtime standard generated maps and default difficulty presets
(with approved economy flags and normal opening/random-first-player options) are
supported by restore. Custom diagnostics, tutorial map, arbitrary config and future
versions are not supported. Regeneration is checked against the initial fingerprint;
changes to the generator/rules/runtime may make a historical checkpoint incompatible.
The map seed is the actual accepted generated seed, distinct from the simulation seed.
No general-purpose serialized System.Random state; simulation RNG is reconstructed by
the command history, not reset to the initial seed after replay.

The separate decision RNG in MagnateView is not yet persisted. The tests supply identical
future bot decision streams to both games; that proves deterministic model continuation,
not yet application-level resume. No disk reader, atomic save/backup, runtime UI,
automatic capture, public replay publication, reward commit logic or scene restoration
is connected. JsonUtility round-trip tests are a prototype contract, not authorization
to read untrusted files. Final-state verification and run ID alone do not authenticate
untrusted data or prevent deliberate modification.

## Acceptance and next package

Tests exercise standard/economy bot matches at Build and Plan, continuation to terminal
state, JSON DTO round-trip, original run ID, independence of copies, preserved traffic
planning arguments, rejected commands, ordinary recording-off parity, malformed
envelopes and mutation detection. CI pending. Specific checkpoint fixtures with a
nonempty pending queue, contested cargo, events and closures still need targeted coverage.

Next: persist/restore the bot decision RNG or replay its accepted choices with an explicit
versioned future policy; validate at stable UI boundaries, strict bounded UTF-8/JSON
envelope and separate atomic primary/backup slot, corruption/recovery tests, profile
ownership and exactly-once result credit tests. Then integrate local save/resume and
visual state restoration with manual Unity acceptance. Classic save/replay is unchanged.


## CI follow-up: immutable match identity

Edit Mode run 48718052785 at 863170940822f2b1202fcdbdeb5b405b299a9b1f:
2422 cases, 2416 passed, 1 failed, 5 skipped. All 16 new checkpoint cases passed.
The existing LogisticsGameExposesReadOnlyRunIdWithoutAllowingReassignment test
detected the newly introduced private setter. Fixed by assigning the getter-only
property in a private constructor; the public constructor creates a fresh ID,
and validated restoration supplies the original ID before initial recording.
No public constructor accepts an external ID. The original reflection guard is
unchanged. Added regression covering fresh games with identical inputs and
two successive restores preserving identity. New CI verification pending.
