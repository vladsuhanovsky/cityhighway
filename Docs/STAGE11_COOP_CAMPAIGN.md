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
