# Magnate 2.0 — multimodal and persistence design gates

Status: proposed design, not implemented gameplay or a save format. The existing game uses
LogisticsGame with a generated city, a Classic Game as its board, a System.Random instance
and a distinct report run ID. CityHighwaysApp.StartMagnate constructs a new city and game,
then MagnateView.Begin. The Classic ContinueGame/SaveFile path is separate (see SAVE_RECOVERY.md).
Do not repurpose that slot or expose a Continue button until actual deterministic restoration passes.

## Transport classes first

The mixed-fleet experiment uses three road vehicle classes with one of each at a normal
three-truck start per company. Express rejects heavy/oversized freight, gains one movement
point when empty or carrying perishable cargo; HeavyHauler gains two for heavy/oversized
cargo and loses one otherwise (minimum two). Standard has the original rules.
All road, closure, storm, toll, event and cargo rules remain in force. Bonus trucks are
standard, and the previous optional paid speed upgrade is independent. The mixed-fleet
bot also accounts for actual movement budget and only considers reachable compatible hub freight;
this is a bundle comparison, not identification of the effect of each speed modifier.

## Future multimodal prototype

1. Preserve the existing road map and ordinary cargo contract. Introduce a separate
   directed service graph of valid rail/port terminal pairs, with stable service IDs and
   no automatic graph changes during a round. A first experiment should use only one mode
   (rail) and an explicitly configured small deterministic route list. No airport or water
   routing inferred solely from straight-line distances.
2. Model a shipment as a stable cargo ID with ordered legs (road pickup, terminal service,
   road delivery) and a single location/vehicle/service custody state. Terminal transfer
   consumes a round boundary. A service has explicit departure, arrival, duration and
   capacity, so two companies cannot load beyond its capacity. No same-round chaining,
   no simultaneous duplicate custody, and no loss of existing cargo on rejected booking.
3. Terminal service and queues are public infrastructure for the first prototype. Define
   fee, reservation fairness, cargo restrictions, closures, terminal capacity and waiting
   expiry before permitting a paid action. Do not equate transport transfer with production:
   production creates a new cargo, transfer preserves the original one.
4. Existing cargo rewards/contract credit occur only at final delivery; intermediate
   transfers are not deliveries. Preserve perishable age, damage and escort/bribe semantics
   unless an explicit new rule is approved. A road-only path remains legal.
5. The bot must compare feasible road-only and combined paths using actual travel/wait
   time and fees; log terminal load, rejected bookings, lost/expired goods, completion,
   costs and deliveries by service. Run matched-seed comparisons with unchanged baseline.
6. Only after an accepted experiment, design player-facing terminal/leg previews, RU/EN
   labels, controller focus, accessible visual cues and physical vehicle animation.

## Persistence: implementation order and acceptance

A real checkpoint must represent one authoritative state, not just the map or setup.
Use a separate versioned Magnate envelope and storage scope. Do not silently interpret
Classic files as Magnate or overwrite a Classic slot.

- Header: format version, rules/config version, requested and generated map identity,
  immutable map snapshot or verified stable map hash and generator version, player/profile
  identity and the original run ID. Restore run ID on resume; do not report rewards twice.
- State: full config (including opt-in experiments), round/phase/current seat/turn order,
  construction-round counters, company balances/reputation/statistics, road ownership and
  highway flags, traffic, hubs and investment ledgers, all trucks/routes/plans/classes,
  cargo fields and custody, pending production FIFO/ready round and recipe, contracts and
  progress, events/closures, next identifiers, demand counters and all diagnostic totals.
  Retain generated map geometry or reject a mismatched map without changing the saved file.
- Randomness: System.Random has no supported portable state export. Decide between an
  explicitly versioned serializable RNG for new games (requires baseline regression) and
  replaying an authoritative complete command log from immutable initial inputs. Do not
  pretend the initial seed alone restores mid-match RNG. Bot decisions must also use recorded
  commands or explicitly restored bot RNG. Prefer one approach and verify before wiring UI.
- Checkpoint only at a stable command/round boundary, never halfway through Resolve,
  loading, or animation callbacks. Strict bounded parser, unique IDs, referential integrity,
  legal phase/ownership/route/cargo links and nonnegative bounded counters. No construction
  of arbitrary object types from input. Separate atomic primary/backup files and explicit
  recovery. Reuse safe storage primitives where applicable.
- Acceptance: serialize/restore at Build and Plan boundaries, after overload, cargo
  reassignment, pending production, class assignment/upgrade, and after events; execute
  identical subsequent commands and compare canonical state and final result. Test corrupt,
  truncated, oversized, future-version, foreign profile and map mismatch without destructive
  writes. Test same run ID and no duplicate completion/profile award. Include ordinary
  baseline, experimental setup, two/five seats and real application exit/reopen.
- Only then add Continue/Discard and recovery UI; practice/tutorial remain isolated,
  online support is separately gated. No existing save or replay schema changes in this
  package. No persistence implementation claimed.

Stage 10 release gate remains measured balance, visual/interaction acceptance and
backwards compatibility, not merely a green headless simulation.
