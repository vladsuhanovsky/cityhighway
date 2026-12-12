# Magnate 2.0 — interactive economy rules and lessons

PR #314 corrected head 107e5744cb0282279dd69946e8f48f9de848c49f:
all six applicable workflows passed (Edit, Play, river/bridge clearance,
main menu, interface editor, social guard); both opt-in matrices skipped.
Manual visual and save/reopen acceptance is still pending.

The preview's in-game menu now opens the full rules locked to Magnate and
the actual match configuration. The road section distinguishes priority
admission from legacy gridlock. Interactive economy is a single scrollable
section with only the examples enabled by the actual rules. The ordinary
rulebook remains legacy; no new tutorial flags or profile completion records.

The Tutorial page also has a separately labeled Magnate 2.0 lesson, using
the normal preview rule preset. This opens a scrollable modal without
starting a match or replacing a save. Four independent resettable examples:

- Road capacity: add ordinary trucks, toggle street/highway, resolve a
  single open-road bottleneck in priority order. Real multi-road reservation,
  oversized exclusivity, events and route budgets are outside this example.
- Production: choose a processor, deliver input, advance the round, deliver
  the resulting public shipment. Uses the real processor recipe; assumes a
  free slot and does not award points or create cargo in the real match.
- Queue: start with a full level-one hub, wait or free a slot, advance one
  release attempt. Initial attempt plus two extra rounds; release or discard.
- Demand: count final deliveries and apply the level at next round, with
  the actual threshold/cap and relative destination weight. No direct
  reward/capacity changes.

All examples are intentionally simplified, local UI state. They do not
write settings, change save files, or run the live economy. The existing
first-round action coach and legacy tutorial remain unchanged; the new
lesson is supplemental, not a fully playable guided preview tutorial.
The existing live-game rules modal timing behavior is unchanged.

20 Edit Mode cases (policy, thresholds, recipes, queue outcomes, scope,
bilingual UI) plus one Play Mode case exercising all four examples with
NavigationSubmitEvent and reset. New CI pending. RU/EN copy follows the
existing language branch; remaining languages currently use the RU fallback
as in the surrounding Magnate rulebook. No new gameplay mechanics.
Manual acceptance: open the lesson from Tutorial, try all four examples,
close and reopen, verify current ordinary and preview rulebooks, check
keyboard/gamepad focus, 720p/Steam Deck scroll and text wrapping. Then
run a normal preview match and verify the actual UI and rule descriptions.


## Adaptive in-match mentor

PR #315 exact head a3d8aa75495e95b3a1f8d7717890dccf525c9600:
all six applicable workflows passed (Edit, Play, river/bridge clearance,
main menu, interface editor, social guard); both experiment matrices skipped.
No merge yet.

A separate read-only phase policy now guides the actual preview game rather
than requiring a scripted sequence. It observes successful opening
construction, selection of an owned truck, a real current-seat route or pickup
plan, and movement. Clear/replan or restoring an existing route selects
the corresponding current step. Existing next/truck/cargo/done highlighting
is reused. Construction and planning remain fully optional, and no new
commands, difficulty changes, rewards, profile settings or save fields are
introduced. The existing legacy coach is untouched.

The optional note is selected from actual public economy state: previous
over-capacity road in construction, queued output, released shipment, input
shipment, developed districts, or basic road capacity. It never requires an
event that may not occur on the current map. Notes are not completion goals.
The card is hidden during bot turns, handoff, results and blocking modals;
movement has its own public instruction (except game-over). On narrow
screens it hides while a popup is open but retains valid HUD highlights.
Repeated frames reuse observations unless UI/model/phase/selection changes.
The Examples button deep-links the current-rulebook economy section.
The Hide tips button and preview menu allow opting out or reopening.

Auto-start is restricted to a fresh preview with exactly one human company.
A resumed or hotseat preview offers manual activation from the menu; no
mentor status is persisted. All-bot matches cannot start the mentor.
No ordinary Magnate or Classic change. The view reconstructs its advice
from live model state after manual reactivation.

18 new Edit Mode cases cover scope, phase transitions, highlight targets,
successful versus rejected construction, active-seat plan/clear/restore,
deep-link scope and a complete simulated match with repeated read-only
observations verifying unchanged checkpoint fingerprints, command history
and decision RNG. New CI pending. No new Unity visual/UI capture or manual
acceptance performed. Check actual controller focus, card positioning at
720p, hide/reopen, first round, route changes, bot/handoff, movement, preview
resume, and contextual notes on a developed map. This is a phase-aware
mentor, not a separately scripted guided mission with guaranteed economic
events. Expanded multi-seed balance remains the next task.
