# Stage 11 — cooperative and campaign baseline

Do not change mission targets, fixed seeds, player counts, maps, difficulty
presets, reward/progression rules, or existing save formats until baseline
evidence is collected. Existing campaign has 12 missions across Moscow,
Amsterdam and Chongqing: 8 competitive and 4 cooperative, covering all three
co-op difficulties. Berlin and Paris are available for standalone play.

## Batch 1

- Centralize terminal campaign evaluation (match victory plus the existing
  mandatory additional objective where present). Preserve existing Passed
  semantics. Active and wrong-mode games cannot pass.
- Show a debrief with independent victory status and actual versus target
  (contracts, bridges, road pieces or final crisis). This is an explanation
  of the existing result, not a new progression currency or medal.
- 12 new terminal mission tests run the actual fixed setups with the
  standard bot in all seats, require legal completion within 5000 actions,
  compare the outcome with independent evaluation and replay, and log
  victory, target, actions and pass/fail for each mission. A bot loss is not
  automatically a regression. Existing midgame checkpoint tests remain.
- 6 further tests run Berlin and Paris at each co-op difficulty with
  three standard bots and a fixed seed, require terminal completion and
  report actual team result. No requirement that bots win every game.

CI pending. These are automated playthroughs, not human acceptance or
an estimate of campaign win probability. No profile writes or new
progression flags in the new tests. The debrief still needs manual RU/EN
layout validation. Next inspect the terminal logs, fix proven blockers,
then add mission briefing/goal visibility, failure/retry UX and optional
objectives/medals in separate packages, keeping existing progression
compatible. Cooperative roles and network acceptance remain later work.


## Batch 1 verified results — 2026-12-11

PR #319 exact head 73767055f4e026a856a4558579e5347ee6fe0de8:
six applicable workflows successful, four experimental matrices skipped.
Edit Mode workflow 48823389632 job 150123295834: 2541 total, 2534 passed,
0 failed, 7 intentionally ignored. All 18 new terminal tests passed.

| Mission | Actions | Victory | Additional objective | Passed |
|---|---:|---|---|---|
| 01 | 48 | yes | none | yes |
| 02 | 53 | no | bridges 1/1 | no |
| 03 | 57 | no | contracts 0/2 | no |
| 04 | 74 | yes | none | yes |
| 05 | 101 | no | road pieces 19/12 | no |
| 06 | 102 | yes | contracts 2/2 | yes |
| 07 | 136 | yes | road pieces 30/18 | yes |
| 08 | 129 | no | none | no |
| 09 | 25 | yes | none | yes |
| 10 | 62 | yes | none | yes |
| 11 | 62 | yes | final crisis 0 (max 8) | yes |
| 12 | 58 | yes | none | yes |

All 12 reached the terminal state legally and replayed consistently;
8/12 mission objectives satisfied (4/8 competitive, 4/4 cooperative).
The six standalone co-op tests all won: Berlin orders 4/4, 6/5, 6/6
at Easy/Normal/Hard with final crisis 0/0/0; Paris orders 4/4, 5/5, 6/6
with crisis 0/1/0. One fixed all-bot run per case is not a win-rate estimate;
the competitive failures are not evidence of an impossible mission.
Keep current seeds and targets.

## Batch 2 — campaign selection and briefings

Chapter I groups the eight competitive missions; Chapter II groups the four
cooperative missions. Show profile completion count/progress bar, explicit
locked/available/completed status, map, scenario, mode and mandatory goal
on each card. All 12 mission briefings can be inspected, including locked
missions, but only unlocked missions may be started/replayed. The briefing
adds mission-specific narrative guidance and starting road stock/company
composition from the authoritative catalog. The menu rechecks current owner,
unlock status and the existence of the save slot immediately before launch.
The list retains its scroll position only for the same owner.

The campaign menu previously treated a null parsed primary as an empty slot.
A malformed primary or backup-only slot now blocks starting a new mission,
with explicit recovery/discard actions and confirmation. Recovery uses the
existing SaveFileStorage validation and archive path, checks owner and
unlocked mission setup, and bounds the archived primary size. Discard
affects only the scoped campaign primary/backup, not completed progress,
ordinary saves or archived files. Resume reloads the file and rechecks
active profile and mission setup. This is a menu guard, not a new disk format
or comprehensive integrity/authentication guarantee. No automatic recovery.

17 new Edit Mode cases: mission states, launch gating, unreadable/backup-only
slots, resume scope and exact setup, distinct EN/RU briefing text for all
missions. New CI pending. No UI screenshots or device playtest yet.
Manual acceptance: verify chapter ordering, progress count, locked briefing
and disabled launch, available and completed launch, scroll on 720p,
keyboard/controller navigation, profile change, valid save continuation,
corrupt/missing primary with backup, explicit recovery/discard/cancel.
Check actual visual layout and existing overlay back behavior. RU/EN copy
uses the existing RU fallback for other languages. No medals, live
objective tracker or co-op roles yet. Next implement live mission objective
visibility and result/retry navigation after CI.

### Local order assignments

Open Assign orders in the cooperative HUD. Cycle lead and support independently per city order. The same company cannot fill both roles on one order. Done shows a compact summary. Offline checkpoint games save roles immediately and restore valid assignments on open orders. Old checkpoints default to no assignments. Smart bots prioritize deadlines, then lead, support and unassigned orders, falling back to the original planner when needed. Unassigned final-round orders prompt for a lead. Online, training and practice notes stay local and transient. No scoring or replay format changes. Check the scroll area and focus on Deck and verify the hover highlights in both languages.

### Team planning and results

In Assign orders, review proposed leads by numbered order before applying. Vacancies are processed earliest deadline first. Load counts two per lead and one per support. Ties favor more remaining pieces, then seat order. Existing roles are preserved. No new lead is proposed for a company with zero pieces or one already supporting that order. See the route checks below for eligibility and private payment hints.

Cooperative results start with company contributions in seat order. Roads count links, pieces sum lengths, bridges count bridge links and completed contracts use final personal scoring. City orders and crisis are team-wide. Switch to Score breakdown to inspect the existing ranking. Replay tests compare both team and individual totals across the four cooperative missions. Manual checks pending for Deck, long names and focus after accepting suggestions.

### Route eligibility and cooperative screening

Lead suggestions now require a planned shared route through currently available roads, enough combined pieces and a candidate who can contribute at least one segment. The path is a heuristic, not a guarantee of affordability or an optimal allocation. Only the acting human after handoff can see an immediate build hint based on legal payments or a free build. That signal never enters the public recommendation. Manual assignments remain unchanged.

Local .NET screening using Unity-compiled assemblies and verified map files. Repeat with the explicit CompareCoopLeadPolicies Edit Mode test. Berlin, Paris, Moscow and Amsterdam, 2/3/5 companies, identical bot seeds within each comparison. Standard seeds 18100–18103, RepairYear 18200–18207, GreaterMoscow 18300–18307. Mode 0 has no assignments, 1 fills vacant leads by workload and pieces, 2 adds route eligibility. Both assisted modes accept recommendations when the open order IDs change. No manual roles or private hand signals.

| Scenario | Difficulty | Games per policy | Wins 0 / 1 / 2 | Expired orders 0 / 1 / 2 |
|---|---|---:|---|---|
| Standard | Normal | 48 | 48 / 48 / 48 | 7 / 1 / 1 |
| Standard | Hard | 48 | 41 / 47 / 47 | 16 / 9 / 9 |
| RepairYear | Normal | 96 | 96 / 96 / 96 | 19 / 10 / 10 |
| RepairYear | Hard | 96 | 83 / 87 / 87 | 39 / 22 / 22 |
| GreaterMoscow | Normal | 96 | 96 / 96 / 96 | 13 / 4 / 4 |
| GreaterMoscow | Hard | 96 | 85 / 93 / 93 | 29 / 10 / 10 |

All 1440 games finished without rejected actions. Only two of 480 matched cases changed any recorded terminal metric between modes 1 and 2. No additional wins from route filtering in this sample. Strong ceiling effect for Normal smart bots. Keep rules and difficulty unchanged pending human playtests and held-out seeds. Check private hints during hot-seat handoff, repairs and permit use.

### Map hints and independent comparison

Hover or focus a city order to highlight its districts and the missing roads in the suggested route. An additional outline marks roads the active human can build now using the existing affordability display. Built links remain part of the shared network. The preview does not select or construct a road. Manual verification remains for 2D and 3D contrast, controller focus, overlay transitions and hot-seat handoff.

Run CompareHeldOutCoopLeadPolicies explicitly for seeds 19100–19111 across the same four cities, three scenarios and two difficulties with 2, 3, 4 and 5 seats. All 1152 combinations completed under all three policies in a local .NET harness using the project assemblies. The matched scenarios reuse seed numbers. These counts describe the simulation, not human win probabilities.

| Difficulty | Policy | Wins / 576 | Expired orders | Actions |
|---|---|---:|---:|---:|
| Normal | No assignments | 576 | 79 | 32416 |
| Normal | Load and pieces | 576 | 18 | 33545 |
| Normal | Route filter | 576 | 18 | 33605 |
| Hard | No assignments | 508 | 191 | 34208 |
| Hard | Load and pieces | 533 | 109 | 36020 |
| Hard | Route filter | 533 | 107 | 36027 |

Hard, 144 games per seat count and policy. Wins without assignments versus route-filtered assignments were 94 vs 115 (2), 134 vs 136 (3), 137 vs 139 (4) and 143 vs 143 (5). Across 576 matched Hard cases the latter turned 47 losses into wins and 22 wins into losses. No win/loss changed between the two assisted modes. Fewer expired orders came with more actions. Leave difficulty unchanged pending human sessions. Inspect two-seat reversals before tuning the policy.

Both local runs produced identical outcome CSVs including action counts. For two seats on Hard, 33 losses became wins and 12 wins became losses. The latter all reached crisis 10–12. Start the next audit with Amsterdam / GreaterMoscow / 19107 and Berlin / GreaterMoscow / 19103. Both losses had zero expired orders. Other reversals: Amsterdam GreaterMoscow 19104 and 19108, RepairYear and Standard 19101, Berlin Standard 19103 and 19111, Moscow GreaterMoscow 19104, Paris RepairYear 19103 and Standard 19100 and 19110.

### Crisis forecast and Hard scaling experiment

The HUD previews scheduled growth and all orders due at the next round boundary if none are completed. It excludes future events and separately flags a potentially fatal adverse event at the current crisis. A completed order can reduce crisis before that boundary. The first round never charges growth or deadlines. No new save fields.

Two Hard two-seat GreaterMoscow losses with assigned leads and zero missed orders (seeds from the earlier comparison) reached the same limit by different paths. Both started at 2, had seven growth ticks, three adverse events and one completion worth two points of relief. Berlin 19103 reached 10 on growth after round 13. Amsterdam 19107 reached 10 on an adverse event in round 14. The unassigned runs completed five orders with final crisis 3 and 0 respectively.

Run CompareHardSeatScaling explicitly. Local .NET simulation, four cities and three scenarios as above, Hard, seeds 20100–20111. Each cell has 144 games. Values are wins without assignments / with automatic route-filtered leads. Each variant changes only one setting on a fresh test config.

| Companies | Default target / limit | Default wins | Trial target | Wins | Trial limit | Wins |
|---|---|---|---|---|---|---|
| 2 | 5 / 10 | 93 / 109 | 4 | 98 / 111 | 11 | 103 / 121 |
| 3 | 6 / 10 | 133 / 138 | 7 | 132 / 138 | 9 | 128 / 134 |
| 4 | 7 / 10 | 140 / 141 | 9 | 137 / 140 | 8 | 138 / 137 |
| 5 | 8 / 10 | 142 / 142 | 11 | 123 / 129 | 7 | 129 / 132 |

For five assigned companies the larger target took 13668 actions versus 10963 by default (+24.7%). The lower limit took 10669. Prioritize testing the limit changes with humans before adopting any preset. These are smart-bot results and the seed numbers repeat across maps and scenarios. No production difficulty changes. Verify HUD height at 720p, long translated text, and the warning before/after an order is delivered.

All 3456 games completed. The pre-change and forecast-enabled local outcome CSVs had identical SHA-256 hashes, including terminal crisis, order counts and action counts.

### Mixed-team screening and campaign acceptance

Local .NET harness, seeds 21120–21131, four cities, three scenarios, 2–5 seats. One Training (random policy) bot at seed modulo seat count, remaining bots Standard. Only Smart bots respond to assignment priorities. A training bot is not a proxy for a human. CompareMixedHardScaling covers 3456 games with the previous target and crisis trials. CompareTeamCompositions covers 6912 games with default settings, three difficulties and matched all-Smart controls. Each cell below shows wins out of 144 with route-filtered leads.

| Companies | Easy mixed | Normal mixed | Hard mixed | Hard all Smart | Hard mixed trial target | Hard mixed trial limit |
|---|---:|---:|---:|---:|---:|---:|
| 2 | 138 | 67 | 6 | 100 | 10 | 8 |
| 3 | 144 | 143 | 84 | 133 | 84 | 66 |
| 4 | 144 | 144 | 119 | 142 | 119 | 105 |
| 5 | 144 | 144 | 138 | 141 | 130 | 122 |

The two experiments share the 1152 default mixed Hard cases. Of 144 mixed two-company games with assignments, 138 hit the crisis limit on Hard, 74 on Normal and 1 on Easy. Other losses ended below the cap. The lower cap hurts three-company mixed teams, while raising it by one for two companies yields only two more wins. Do not select a global preset from all-Smart outcomes. Keep existing balance until observed human sessions.

Campaign briefings now show personal bests. Passed missions show the next medal threshold or top award. Resume checks require a game payload and validate the catalog seed when a start header exists. Legacy snapshots remain eligible for normal load validation. Temporary-file tests exercise backup rotation, foreign owner rejection, archival and restoration in missions 1, 8, 9 and 12. Manual acceptance remains for actual user profiles, controller focus, small-screen layout and retry after a failed write.
