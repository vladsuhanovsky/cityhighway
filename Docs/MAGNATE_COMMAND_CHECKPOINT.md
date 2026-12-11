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


## Local storage and bot decision stream (next package)

PR #310 exact head 7484e3c44eab711f8f89a50a8f84c15129a33736: all four
applicable workflows passed (Edit, Play, Main Menu guard, Interface Editor).
The two experimental matrices skipped as intended. No merge yet.

`MagnateBotRandom` version 1 wraps a separate System.Random(17), counting
NextDouble calls (the only random API currently used by LogisticsBot). Restore
advances the same stream by the recorded bounded draw count, up to 1,000,000.
Tests compare against the original stream and continue both games with their
own RNG after loading. The existing MagnateView has NOT been wired to this stream.

`MagnateCheckpointStorage` is a local, single-thread storage service, with
owner-keyed paths `magnate/<sha256(owner)>/checkpoint.json` and `.bak`.
Only the existing validated local/Steam profile owner format is accepted.
An envelope includes version 1, canonical JSON payload and payload SHA-256
(not a signature). Metadata includes original owner, UTC time, play duration,
practice flag, bot RNG version/count and command checkpoint. The format is
private and only accepts same-version canonical serializer output. Strict
UTF-8, max 8 MiB, existing depth-bounded duplicate-rejecting JSON parser,
bounded command arrays and metadata are checked before reconstruction.
Other callers of the shared parser keep the original 256-item array limit.
Each read/write/rotation reconstructs and verifies the logical match. No
terminal matches may be written or loaded. A foreign path or owner, different
match, rewind or diverging history is rejected. Before replacement, the old
verified primary is written atomically to the backup and then the new primary
is written atomically. No automatic backup fallback, no overwrite of a damaged
or newer primary, no new save if only a backup remains. Explicit recovery
validates the backup first, archives the original primary (bounded by 8 MiB),
then atomically replaces it without changing the backup. Explicit scoped
discard removes only the primary and backup, not archived copies.

21 NUnit cases cover old RNG parity, disk continuation on both rule sets,
301-command history, previous-version backup, explicit recovery, missing
primary, foreign scope/new match/rewind, seven corrupt-file cases, six
rehashed invalid payloads, and invalid candidates/Classic path isolation.
New CI pending. No new gameplay rules, no disk access from MagnateView or
application startup, no automatic save/continue button, no changes to
Classic storage or rewards. Future integration must preserve setup/player
profile mapping, scene and animation boundaries, practice status, elapsed
time, and exactly-once completion semantics; local storage hashes do not
authenticate a hostile file. Verify real Unity close/reopen and Deck/Windows
I/O before shipping. Full replay validation on every write is deliberately
conservative; profile cost before frequent autosave.


### Storage CI follow-up

At 2f7381883614bb283b3ce0aa1dc6d96ea0d3779f both Unity jobs aborted
before running any tests (CS0104, MagnateCheckpointStorageTests.cs:41,
ambiguous System.Random / UnityEngine.Random). Explicitly alias System.Random
in the test fixture; no production RNG changes. The social replay guard failed
its old source regex requiring a property initializer, although PR #310 moved
the getter-only ID assignment into a private constructor. Update the guard to
require the immutable property, fresh ID for public construction, validation
and a single constructor assignment, no post-construction reassignment, and
validated restoration of the original ID. Existing NUnit reflection guard is
unchanged. New regex assertions were checked against actual repository source;
full CI rerun pending. No claim that storage round-trip tests have passed yet.


## Economy preview UI integration

PR #311 corrected head c073942bfd343410460442d9bf0bdcdcf5518618:
all five applicable workflows passed (Edit, Play, Social replay guard,
Main Menu guard, Interface Editor); the two opt-in matrices skipped.
No merge yet.

This iteration connects the existing checkpoint service ONLY to the no-rewards
Magnate 2.0 economy preview. Ordinary Magnate, training, campaign, Classic and
cooperative saves are not changed. The new-game preview button displays
"Continue Magnate 2.0" if the active profile has a primary or backup slot.
The modal offers continue, explicitly confirmed backup recovery (archives
previous primary), and explicitly confirmed discard. If no slot exists, the
button starts a new preview. Each operation rechecks profile ownership.
A local profile may be assigned the existing persistent campaign owner ID on
explicit preview launch if it does not yet have one; no change to progression.

Recording is enabled only for previews. The view uses the tracked bot RNG
(seed 17, same decision stream), and autosaves once when the initial scene
is ready, then once per round at a stable boundary after movement. Save,
save-and-exit, and confirmed exit without saving are available in the
in-game menu. Saving during pending movement/animation, loading, terminal
state or owner mismatch is rejected. OS quit/pause attempts a best-effort
stable save; if unavailable, the previous checkpoint remains. The ordinary
view continues using System.Random(17).

Resume reconstructs and validates the model, restores saved seat names/bot
flags, difficulty, elapsed time and bot draws, and rebuilds the scene through
the existing loading screen. Current display/sound preferences are used;
previous movement animation is not replayed. The preview marker and practice
flag are restored explicitly rather than relying on transient GameSetup
fields. A finished preview only removes a readable checkpoint with its exact
run ID and active owner. A failed cleanup leaves the slot for explicit recovery
or discard. No profile, club, wallet, achievement or match-statistics credit
is enabled. Ordinary rewarded Magnate persistence is a later task requiring
exactly-once reward protection.

15 additional NUnit cases cover stable-boundary/scope gates, restoration
of setup, rejection of reward-bearing or ordinary rule checkpoints, backup
recovery and matched terminal cleanup. New CI pending. No actual scene
reopen or controller/layout verification has yet been performed in Unity.
Manual acceptance: start preview (two or three companies), build and plan,
save/exit, restart app, resume and compare round, companies, truck positions,
routes, queues and score; ensure no repeated previous-round animation, play
through final round, confirm no rewards and no stale slot. Verify autosave
after movement, backup recovery, failure staying in game, exit-without-save
confirmation, Steam/local owner isolation, 720p/Deck focus. Camera selection,
transient HUD and previous visible journal are intentionally not restored.
The autosave cost of replay verification should be measured on target devices.
