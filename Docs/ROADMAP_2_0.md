# ViaTopia — development roadmap 2.0

Status: proposed product/engineering roadmap, agreed starting point for the stabilization batch on 2026-11-25. It supplements, does not silently close, the original roadmap issue #115 and visual issue #110.

## Working agreement

- Large coherent batches, separate commits for completed work; one Draft PR at a time. Wait for the user's manual test-completion message, then verify all applicable workflows succeeded on the exact final HEAD, including Edit Mode and Play Mode. Scheduled development is disabled at the user's request. Verify mergeability and squash merge with expected HEAD; open only one new Draft PR, never merge it before its own green CI. Stop for external or manual acceptance blockers; do not waive them.
- Preserve compatibility, deterministic game rules, existing menu and Interface Editor. Do not change live Steam/Supabase configuration without separate release setup.
- CI green is implementation evidence, not runtime acceptance. Distinguish verified code, automated test results, playtest hypotheses and release blockers.

## Stage 6 — stabilization (P0)

Batch 1, merged PR #134 (1b7c1b6): optional ring fix; geometry preflight; save/replay compatibility audit and version guard; 64-seed stress range plus determinism; reproducible diagnostics and City Generator Lab foundation; localization classifier and HUD audit; isolated Play Mode smoke and CI. Final HEAD 2e6f347: 1,341 Edit Mode tests and 2 Play Mode tests passed; localization audit passed (56 unresolved heuristic candidates). Manual Lab and visual acceptance remain open.

Next gates:
- [ ] Batch 4: optional 3D XZ layout audit using renderer-prepared rivers, planned hub footprints, road water clearance and crosswalk envelopes. City Generator Lab overlay and JSON exports; four baseline seeds recorded by CI. PR #137 merged (c162f93): 1,388 Edit Mode tests and Play Mode / Magnate river checks passed. Four CI reports contain 118 crosswalk-envelope conflict pairs; no other warning types in this sample. Visual inspection remains open.
- [ ] Batch 5: deterministic non-overlapping 3D crosswalk selection, shared audit counters and adjusted-node overlay, regression checks on original four seeds plus sixteen additional generated maps. PR #138 merged (b1fa164): 1,395 Edit Mode tests, Play Mode and Magnate river checks passed. Visual acceptance still open. Preserve topology and save compatibility.
- [ ] Batch 6: isolated checkpoint/load/replay continuation across five Classic city/scenario cases, all three co-op difficulties, all twelve campaign missions; four bounded deterministic Magnate matches and attached co-op UI smoke. PR #139 merged (9c366e4): final HEAD f50588e passed Edit Mode and Play Mode; standalone boot and actual full session/manual acceptance remain open.
- [ ] Batch 2: non-destructive load failure, bounded Classic/campaign save I/O, previous snapshot backup and explicit Editor recovery, save-summary localization. PR #135 merged (5a193f8): 1,352 Edit Mode tests, 2 Play Mode tests, Interface Editor and main menu visual guard passed. Manual recovery smoke remains open. Historical golden fixtures, runtime recovery UX, Magnate persistence and map revision identity remain open (see SAVE_RECOVERY.md).
- [ ] Full standalone boot/menu/game/return tests with isolated data; actual controller and Deck 1280x800.
- [ ] Resolve real localization defects, review unresolved scanner candidates; RU/EN visual matrix and no clipped text.
- [ ] Batch 3: split clock-only refresh from full HUD, add three profiler scopes, reuse score string, localize record/raid banner, add policy and runtime label tests. PR #136 merged (8fc9127): 1,377 Edit Mode tests, 3 Play Mode tests, Interface Editor and Social replay guard passed; shared license queue added. Actual profiling still pending; measure payment allocations and map repaint before further optimization.
- [ ] Measure current comparable City3D cold/warm startup, frame P95/P99 and memory across repeated games. Existing performance suite; no speculative speed claims.

## Stage 7 — City Generator Lab and graphics (P1)

Extend the Lab with bounded validated layout presets, river/hub/bridge/road clearance, 3D footprint checks, failed attempt trace and seed archive. Shared geometry between generator and renderer; retain generation reproducibility and save compatibility. Visual differentiation of city architecture and optional atmospheric effects only after measured budgets. Acceptance: agreed seed corpus and actual 2D/3D inspection, no invalid crossings or inaccessible required hubs.

Batch 1 (implementation pending CI): bounded diagnostic seed ranges (1–512, no Int32 overflow), quick/standard topology and 3D audit presets, fallback seed counts and boundary tests. These presets control diagnostic workload only, not map generation parameters. Failed-attempt tracing, seed archive browsing and visual acceptance remain open.

## Approved priority interlude — Profile 2.0 + Living City (P0/P1)

User approved [#145](https://github.com/vladsuhanovsky/cityhighway/issues/145) on 2026-11-26. After #144 merged (2f01c37; exact HEAD 12adad5: 1,461 Edit Mode tests, Play Mode, river geometry, Interface Editor passed; no C# warnings in Edit Mode log), temporarily defer configurable City Generator Lab layouts. See [Profile 2.0 + Living City](PROFILE_2_0_LIVING_CITY.md) for the detailed thirteen packages and acceptance gates. Begin with five primary routes, overview, canonical statistics, wallet header and legacy feature retention. Character/wardrobe assets, company/garage, cosmetic construction vehicles and avatars, observation camera and collection follow. Do not mark earlier manual acceptance or deferred Stage 7 tasks complete. Manual test confirmation stays in force.

## Stage 8 — interface and accessibility (P1)

Improve gameplay dashboards, map search and contextual action previews; preserve existing layers, controls and Interface Editor. Editable hotkeys and component scale, theme import/export and multi-resolution preview after UX review. Acceptance: mouse/keyboard/controller, localization, compact layout, reduced motion and color-independent ownership.

## Stage 9 — AI and Balance Lab (P1)

Unify deterministic headless simulations for mode/map/scenario/player count/AI policy; record win rates, duration, deadlocks, economy and confidence intervals. Add bot difficulty/personality only with measured fair behavior. Do not promise balance from a few seeded wins.

## Approved priority interlude — first-launch player book (P1)

Product decision 2026-12-09, [issue #291](https://github.com/vladsuhanovsky/cityhighway/issues/291): after the current AI lab PR, prioritize a short illustrated-style book over the main menu at first use, with welcome, Classic, Cooperative, Logistics Magnate and a final tutorial-selection page. Use a separate versioned per-profile acknowledgement, allow explicit dismissal and reopening from Training, never mark tutorial completion from reading the book. Route each selection into practice, preserving ordinary saves. Classic and Magnate have dedicated training maps; Cooperative currently practices on Moscow, so a suitable dedicated training map/scenario and objective validation remain implementation work. Include localization, compact layouts, reduced motion, controller/keyboard focus, profile isolation, and Edit/Play Mode tests. This is planned, not implemented. Resume Stage 9 measured difficulty selection afterward; earlier acceptance gates remain open.

## Stage 10 — Logistics Magnate 2.0 (P1)

Keep a uniform road fleet and the board-game turn model. Validate traffic admission, production chains and queues, hub specialization and development, district demand and visual city growth through an isolated playable economy preview. Individual fleet upgrades, vehicle classes and multimodal transport are cancelled by the user decision of 2026-12-11. Prior experiments below are historical evidence. Prioritize a readable interface, deterministic Magnate saves/replays and manual playtests before changing ordinary rules.

## Stage 11 — co-op and campaign (P2)

Playtest existing three difficulties, twelve missions and new maps first. Scenario objectives, campaign briefings, optional goals and medals, cooperative roles; avoid parallel duplicated progression systems. Acceptance: completion, failure/retry, checkpoint and profile isolation.

## Stage 12 — network/cloud reliability (P1)

Actual LAN/Steam/UGS acceptance; explicit identity and reconnect after restart, conflict handling and idempotent cloud writes, authoritative validation; difficulty/scenario/official-map record separation. Host migration only after protocol design. No live DB/schema changes in this batch.

## Stage 13 — withdrawn (custom maps and Workshop)

Product decision 2026-12-09: custom maps and Steam Workshop are excluded from the roadmap and release scope. Preserve historical numbering; no further modding development or Workshop integration is planned. Do not remove existing compatibility code or invalidate existing data as part of this decision.

## Stage 14 — experiments (P2)

Daily fixed-seed challenge first (evaluate existing related systems, separate local and verified server scores); sandbox, survival and multi-city career only after core UX/retention evidence. Tournament/ranking seasons post-release candidates.

## Stage 15 — commercial release (P0, begin external blockers in parallel)

Real registered AppID rather than 480, package dependency and native callbacks, published achievements, cloud quotas and privacy/recovery; standalone Windows release builds; Deck/controller; actual multiplayer and cloud service QA; closed playtest, demo/store assets and release notes. Workshop and custom maps are outside product scope, including the initial launch. No final signoff until all required gates pass.

Track release evidence and the full-project audit requested after Stage 15.1, independently of deferred Steam acceptance (15.2), in [Release and audit checklist](RELEASE_AND_AUDIT.md).

## Proposed measurements (not current performance claims)

60 FPS desktop and stable 30 FPS Deck at agreed hardware/settings; target P95 frame <=16.7ms for a 60 FPS configuration; ordinary map <=3s, complex generation <=5s, action response <=100ms; no sustained memory growth over repeated matches. Validate feasibility on actual hardware and define the workload before using these as gates.

No fixed delivery dates or unsupported completion percentages. Reprioritize after each measured acceptance batch.

Stage 7 progress: PR #141 merged (9d09bc8), 1,431 Edit Mode tests and Play Mode passed; the menu, Interface Editor, social replay and river guard path filters did not match its changed files. Next batch adds per-seed summary rows, independent counts, cancelled batch exports, paging, problem filtering and reproduction of requested seeds. CI and Editor UI acceptance pending. Layout parameter presets and attempt-by-attempt trace remain separate work.

Stage 7 progress: PR #142 merged (345babe8), 1,437 Edit Mode tests and Play Mode passed. Batch 3 implements bounded archive browsing/import, structural summary validation, partial-run support, baseline comparison by shared requested seed and the existing reproduction action. Geometry metrics compare only seeds passing in both runs. Twelve new Edit Mode cases cover import, malformed/oversized data, validation, bounded listing and comparison. CI and manual Editor acceptance pending; failed-attempt tracing and actual layout presets remain open.

Stage 7 progress: PR #143 merged (9d98b2d), 1,449 Edit Mode tests and Play Mode passed. Batch 4 adds opt-in generator attempt recording, stable rejection reasons and validation messages, partial counts, paginated Lab trace, automatic retry report export and a fixed tutorial diagnostic action. Eight new Edit Mode cases cover standard/tutorial traced vs untraced outputs, trace ordering/reset and report JSON. Existing attempt budgets, RNG calls and acceptance rules retained; exact historical golden map corpus, configurable layout presets and manual Editor/3D acceptance remain open. CI pending.

Stage 7 batch 4 follow-up (user-reported Unity Editor warnings): CI run 541 reproduced 27 distinct project CS0618 diagnostics, 22 from eleven unsorted object searches and five from obsolete UI Toolkit PreventDefault calls. Migrate all eleven searches to the single FindObjectsInactive overload (preserve Include/Exclude and existing ordering/ambiguity logic). Keep StopPropagation for Submit/Cancel, retain HUD trickle-down interception, and explicitly ignore focus navigation on active MapView NavigationMoveEvent. Four lookup regression cases cover inactive, disabled and duplicate configurations. No suppression pragmas, editor upgrade or gameplay changes. Recheck exact final HEAD compiler warnings and CI; manual controller focus/submit/cancel acceptance remains open.

Profile 2.0 interlude: #146 merged (3bed5cc), 1,468 Edit Mode tests, Play Mode, Interface Editor and main-menu visual guard passed. Batch 2 introduces catalog-backed appearance snapshots, validated optional modular rig binding/Inspector, item-only wardrobe thumbnails and fourteen new tests. Actual rigged assets and 3D profile/world presentation are not delivered; CI and manual visual acceptance pending. See Docs/PROFILE_2_0_LIVING_CITY.md.

Profile 2.0 progress: #146 merged (3bed5cc), 1,468 Edit Mode tests, Play Mode, Interface Editor and main-menu guard passed, no C# warnings in Edit Mode log. Character 2.0 batch 2 adds normalized appearance snapshots, explicit modular prefab bindings and an isolated Editor 3D Lab with a placeholder silhouette; nine additional Edit Mode cases. Actual production character art, skinning, animation, wardrobe integration and visual acceptance remain open. See Docs/PROFILE_2_0_LIVING_CITY.md. CI pending. Both authoring paths are currently experimental; consolidate appearance and rig strategy before runtime integration. Combined HEAD requires fresh CI.

Profile 2.0 batch 3a: #148 merged (a2bd19c); unified appearance normalization, canonical library entry points, compatibility adapter and Lab zoom/reset. Four additional Edit Mode cases and expanded assembly checks. CI pending. Actual runtime preview, asset fit and production rig selection remain open.

Profile 2.0 batch 3b: #149 merged (186f3fa); optional runtime ProfileAvatarRig preview integrated with Overview/Wardrobe, fixed resource paths, 2D fallback, bounded rotation/zoom and resource lifecycle. Five new Edit Mode cases. CI pending; no actual authored production prefabs, animation or measured runtime visual/performance acceptance. See Docs/PROFILE_2_0_LIVING_CITY.md.

Profile 2.0 batch 3c: #150 merged (eb7f313); explicit Editor generator for two static modular prototype prefabs, full existing catalog binding coverage and three new Edit Mode cases. Generated assets not committed; local generation and real preview validation pending. Production art and animation remain open.

Profile 2.0 batch 3d: #151 merged (af00a7d); shared Editor-only prototype asset persistence, read-only validator, three Edit Mode persistence/refusal/invalid-input cases. CI and manual rendering acceptance pending; production art and animation remain open.

Profile 2.0 batch 3e: #152 merged (77a3137); optional rigid-part prototype articulation and opt-in Still/Idle/Walk profile preview, three new Edit Mode cases and prefab round-trip extension. CI pending. Production skeleton/skinning, art, visual acceptance and city integration remain open.

Profile 2.0 batch 4a: #153 merged (062b23d); local company identity in Overview with bounded name, eight cosmetic paint colors, owned emblem selection, local ProfileBook persistence and six Edit Mode cases. CI pending. Actual fleet livery, city agents and character visual acceptance remain open.

Profile 2.0 batch 4b: #154 merged (695a1fe); Collection garage, four free vehicle categories, per-vehicle paint scheme and emblem visibility, live schematic preview, local persistence and nine Edit Mode cases. CI pending. Actual world vehicle models and construction FX not yet connected.

Profile 2.0 batch 4c: #155 merged (7ccc0c6); four reusable procedural 3D fleet visual types, per-renderer shared-material paint, explicit local-owner resolution contract and seven Edit Mode cases. CI pending. Actual garage 3D display, world construction event integration, emblem decals and performance acceptance remain open.

Profile 2.0 batch 4d: #156 merged (5438737); local GameView construction slice, road owner seat resolution, resource-to-machine mapping and capped per-scene reusable fleet pool. Eight Edit Mode cases; CI and runtime/manual acceptance pending. Magnate/bridge integration, actual committed-action semantics, decals and performance remain open.

Profile 2.0 batch 4e: #157 merged (ff898a2); local Magnate resolver and non-mutating cosmetic crane on newly claimed prebuilt bridges, owner transition baseline, safe deck placement, four Edit Mode cases. CI and runtime visual acceptance pending.

Profile 2.0 batch 5a: #158 merged (5c486e9); one local profile avatar reuses existing open pedestrian route in Classic/Magnate, optional articulation, city-scale bounds, safe fallback and observation position API. Four Edit Mode cases; CI and runtime/manual visual acceptance pending. Observation camera, full navigation and production art remain open.

Profile 2.0 batch 5b: #159 merged (91c22a2); shared Classic/Magnate find/follow/return control, existing board projection and x8 zoom cap, manual takeover and lost-target restore, four RU/EN keys and seven Edit Mode cases. CI and runtime/manual acceptance pending. Cinematic camera, marker, full navigation and final art remain open.

Profile 2.0 batch 6a: #160 merged (29aad63); shared garage 3D inspection stand and absolute procedural working motion for four vehicles, reset on pool reuse, two localization keys and six Edit Mode cases. CI pending. 3D body emblems and manual rendering/performance acceptance remain open; finish technical scope before visual phase.

Profile 2.0 batch 6b: #161 merged (e3cc650); eight existing company emblems supported as cab-door badge plaques in garage and construction, bounded scene-owned texture cache, hide/revoke/reuse cleanup and six Edit Mode cases. CI pending. Actual graphics/performance acceptance and final art remain open.

Profile 2.0 batch 6c: #162 merged (5d2f78e); bounded adjacent hub-pad avatar loop and optional independent in-city close-up window with orbit/zoom and scene-owned cleanup. Two localization keys, six Edit Mode cases; CI and runtime/manual acceptance pending. Not a full navmesh or cinematic full-screen mode. Continue collection framework/photo capture/stabilization before art phase.

Profile 2.0 batch 6d: #163 merged (d13ce2c); ten progress-derived exhibition items, three local display slots, collection UI foundation and explicit HUD-free PNG export from character close-up. 26 RU/EN keys, six Edit Mode cases; CI and runtime/manual acceptance pending. Actual diorama art and full-screen photo mode remain open.

Profile 2.0 batch 7: #164 merged (401646b); shared local cosmetic rollback and copy-on-write migration, camera/preview visibility and texture-loss handling, reduced-motion guard, destroyed fleet/walker recovery, six Edit Mode cases and manual acceptance checklist. CI pending. After green CI, shift to Character Art 2.0 + Wardrobe UI 2.0 per approved mockups; manual rendering/performance and remaining limited feature scope explicitly open.

Character Art 2.0 first art study: #165 merged (ef6807c); opt-in separate detailed procedural pair, legacy/2D fallback, larger podium preview and lighting, four Edit Mode cases. CI pending. No committed generated assets, final skinned art or city LOD yet. Continue wardrobe design against approved mockup after manual visual feedback.

Character Art production intake: #166 merged (5342f2b); candidate comparison and commercial licensing boundary, ignored local source/wrapper directories, optional professional Humanoid preview contract and explicit clip sampling. CI pending. Actual assets, real rig/animation acceptance, wardrobe mapping and city LOD remain open.


## Stage 7 resumed — experimental city layout presets

After #262 (main 18efca8, both Unity workflows green), resume the deferred City Generator Lab work while Scenario visual/rights/garment and device acceptance remain open. No promotion of rejected or static-only asset banks. The Lab single-city generator now offers Standard (existing layout), Compact v1 (20–25 locations, one airport, two stations, one port, spread 0.8), and Regional v1 (28–35 locations, two airports, two stations, two ports, spread 1.0). These are experimental fixed parameter sets, not production balance targets or guaranteed generation success. Both new layouts retain the 60-attempt budget and unchecked deterministic seed stride, existing placement/road/water validation, and report a failure rather than falling back to another profile. Optional existing 3D audit and selected JSON export apply to each preset; reports and traces retain versioned profile IDs. Standard range/batch/archive comparisons and fixed tutorial generation remain unchanged; batch reproduction explicitly resets the single-city selector to Standard. No save/replay/game setup changes or new map formats. Five new Edit Mode cases exercise standard equivalence, deterministic experimental layouts, bounds/hub counts and unknown preset rejection. CI, wider seed corpus and actual 2D/3D visual acceptance remain pending; do not infer generation yield or release readiness from these tests. Custom free-form parameters, preset-aware batch summaries/comparison and production selection are separate future work.


Stage 7 preset batch follow-up: #263 merged (481146e), exact HEAD 42d7b69 passed Edit Mode, Play Mode and Magnate river geometry validation. The Lab now runs the selected versioned preset across 1–512 requested seeds with existing cancellation, failure archives and optional 3D audit. Schema 2 summaries record generation profile and per-seed attempt counts; accepted seeds must match the unchecked retry stride. Legacy schema 1 summaries remain readable as Standard with unknown attempt counts. Unknown profiles, mixed-profile additions and invalid accepted-seed/attempt metadata are rejected. Reproduction uses the archived profile, not the current selector. Cross-profile comparisons require explicit opt-in and matching audit mode; same-profile regression comparison remains the default. Completed-seed validation pass rate, generated/first-attempt counts, total/mean recorded attempts and shifted seeds are shown; partial runs are not full-corpus evidence. Eight additional Edit Mode cases include a fixed eight-seed corpus for each experimental layout (100–107), archive compatibility and validation. CI and broader 512-seed/3D visual acceptance remain pending; no measured success rate claimed before runs complete. No gameplay, save, tutorial, standard generator or Scenario asset changes.


Stage 7 custom layout follow-up: #264 merged (2d92e89), exact HEAD 3bc4fa6 passed Edit Mode, Play Mode and Magnate river geometry validation. Add explicit single-city Custom v1 mode in City Generator Lab: 1–2 airports, 1–3 stations, 1–2 ports, target 16–45 locations, minimum 12 to target, and spread 60–100 percent (placement distribution, not board dimensions). Exactly two center locations are requested. Valid input is not a guarantee of feasible generation; the existing 60-attempt budget and geometry/water/map checks remain in force, no alternate layout fallback. Target count is a ceiling, not a guarantee; set minimum equal to target for exact count or failure. The selected diagnostic report retains a detached parameter snapshot with custom-v1 identity, including invalid input failures, and the window can reuse its settings and requested seed. Custom settings do not enter game setup, saves or fixed-preset batch archives; seed ranges remain fixed-preset only until parameter-aware archive versioning is implemented. No new river shapes or density-of-buildings controls yet. Fifteen new Edit Mode cases cover input limits, rejected generation without attempts, bounded default custom generation and report snapshot/reproduction. CI and actual local 2D/3D visual acceptance remain pending.


Stage 7 custom batch follow-up: #265 merged (c5ab241), exact HEAD d5d7dd0 passed Edit Mode, Play Mode and Magnate river geometry validation. Custom v1 now supports the same bounded 1–512 seed range and optional 3D audit as fixed presets. Schema 3 archives contain one copied custom parameter set (serialized as a one-entry array); schemas 1/2 remain fixed-layout archives with no custom parameters. All six custom values participate in layout equality, mixed configurations are rejected on row addition, and cross-configuration comparisons require explicit opt-in even when both use custom-v1. The selected batch configuration and seed range can be restored in the editor; individual reproduction uses the archived parameters, audit mode and requested seed. Cancellation retains completed rows. Nine new Edit Mode cases include a real four-seed default custom corpus and replay of archived parameters, schema validation and equality of all six settings. These are implementation checks, not a measured 512-seed success rate. Existing game setup, production generation and saves are unchanged. CI and visual acceptance pending. Building density and river variation remain separate future work.


Stage 7 visual planning follow-up: #266 merged (f3df9e1), exact HEAD 9e020f0 passed Edit Mode, Play Mode and Magnate river geometry validation. Extend the existing scene-authored exact-map CityGenerationTuning component: building and tree density retain 0.5–1.5 multipliers, center and regular-district building height 0.75–1.25, port/industrial density 0.5–1.5 in addition to global density. All default to one; nonfinite inputs use one. Airport/industrial height unchanged. Apply height before existing height-sensitive road/marker clearance, not by scaling finished meshes; height changes can alter accepted building positions and subsequent tree/decal plans. Authored prefab replacement scale is not changed. City Generator Lab adds on-demand flat planning comparison of the selected valid in-memory generated city against defaults, using the same CityPlanner and hub placement with active relief explicitly ignored, counts and mean planned height plus clipped footprint-envelope overlay. Does not create a scene, alter Relief or persist Lab sliders to runtime tuning. Runtime scene-authored tuning is separate; no map topology, save, game rule or default generator changes. Five additional Edit Mode cases cover nonfinite values, determinism, density/height/industrial checks; existing tuning tests extended. Actual 3D mesh, occlusion, prefab, target performance and visual acceptance remain open. No new river styles or game setup selection yet.


PR #267 CI follow-up: Edit Mode run 47935183843 on e432d92 reported 2,249 passed / 2 failed of 2,251; Play Mode and river geometry passed. The two new assertions incorrectly included outlying villages in the district footprint count and expected regular-district height scaling on district-null outskirts. Preserve existing outskirts geometry and shadow-footprint policy. Check district footprint correspondence and unchanged outskirts explicitly; distinguish district and outskirts counts and district-only mean height in Lab. No new generation algorithm changes in this fix; fresh CI required.

PR #267 merged (0f15be3) after Unity Edit Mode, Unity Play Mode and Magnate river geometry validation all passed on 4bb6e0c.

Stage 7 river variation in City Generator Lab adds opt-in Custom v2 for a single seed or a batch. Choose exactly 0–2 tributaries and scale the main river's lateral amplitude and tributary bends to 75–125%. Every candidate uses the existing hub placement, bridge, road and water checks. The retry stride and 60-attempt cap per seed still apply. Infeasible configurations report failure with the candidate trace. Standard, Tutorial, fixed presets and Custom v1 retain their original river generation. Schema 4 batch archives store the Custom v2 parameters and restore them for seed reproduction and comparison. Schemas 1–3 remain readable with their original layouts. River settings stay in editor diagnostics and do not enter game setup, saves or replays. Broader seed-corpus validation and manual 2D/3D visual acceptance remain open.

Этап 7, проверка PR #268 на расширенной выборке. Все три workflow прошли на d3d6528. На seed 431 при 0 притоков и извилистости 75% проверка графа обнаружила пересечение дорог r037 и r038. Теперь Custom v2 применяет эту проверку до выбора карты. Кандидат с ошибкой получает статус `road-geometry`, после чего генератор продолжает в пределах 60 попыток. Для seed 431 добавлена регрессия, для трёх профилей рек — проверки на seed 100–115 в Edit Mode.

Контрольный прогон генератора и проверок карты, воды, дорог и хабов на seed 0–511 с остальными параметрами Custom по умолчанию:

| Притоки | Извилистость | Прошли проверки | С первой попытки | Максимум попыток |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 75% | 512/512 | 511 | 2 |
| 1 | 100% | 512/512 | 511 | 2 |
| 2 | 125% | 512/512 | 510 | 2 |

Результат относится к этой выборке и трём конфигурациям. Ручная приёмка 2D/3D и измерение производительности остаются открытыми.

Этап 7, проверка 3D-геометрии Custom v2 в Unity 6000.6.8f1. По 16 карт (seed 100–115) для трёх профилей, всего 48. Проверка использует подготовленные линии воды и площадки хабов, которые рассчитывает 3D-рендерер. Она подтверждает, что устья входят в воду главной реки, у каждого хаба есть площадка, маркеры хабов вне воды и набережных, а мосты проходят над водой. JSON-отчёты и архивы пакетов доступны в артефакте Edit Mode в каталоге `city-3d-layout/custom-v2`. Повтор первого seed из каждого архива даёт тот же отчёт 3D-геометрии.

У профилей 0/75% и 1/100% предупреждений нет. У профиля 2/125% на seed 109 и 114 площадка порта `g03` попала в полосу набережной. Расстояния до оси реки составили 0,139 и 0,130 единицы сцены соответственно при требуемом 0,155. Эти случаи сохранены как `hub-bank-overlap` для проверки расстановки портов. Проверка геометрии выполняется без построения мешей. Ручная визуальная приёмка и производительность на целевом устройстве остаются открытыми.

PR #268 слит в `main` (04ade84) после прохождения Edit Mode, Play Mode и проверки геометрии рек на HEAD 39e303c.

Этап 7, площадки портов у устьев. Расстановка сверяет выбранную площадку с подготовленными линиями воды 3D-рендерера. Если площадка попадает на набережную, поиск повторяется с проверкой сухого подъезда, границ карты и отступа от дорожного полотна. В тесных местах поиск ограничен радиусом 0,69 единицы сцены. Если подходящей площадки нет, сохраняется прежняя и аудит продолжает показывать предупреждение.

Локально прошли 23 теста Unity Edit Mode и 13 проверок геометрии рек. В повторной выборке из 48 карт предупреждений нет. Сравнение отчётов до и после изменения показало, что переместились только площадки портов `g03` на seed 109 и 114. Топология всех 48 карт совпала. Визуальная приёмка и производительность на целевом устройстве остаются открытыми.

PR #269 слит в `main` (658db5f) после прохождения Edit Mode, Play Mode и проверки геометрии рек на HEAD a91e43f.

Этап 7, разбор предупреждений 3D-аудита. В City Generator Lab сводка показывает число завершённых seed с каждым кодом предупреждения. Выбор кода фильтрует список и сохраняет возможность воспроизвести seed с параметрами исходного пакета. В подсказке строки перечислены её коды. Фильтр работает с текущими и импортированными пакетами, формат архивов не менялся.

Расширенный прогон в Unity 6000.6.8f1: seed 0–127 для каждого из трёх профилей, 384 карты. Все карты прошли проверку топологии. При двух притоках и извилистости 125% аудит нашёл один случай `road-water-clearance` на seed 62, дорога `r039` от аэропорта к порту. Служебное продолжение притока перескочило область слияния, поэтому 3D-русло подошло к оси дороги на 0,172 единицы сцены при требуемом 0,185. Теперь обрезка в этом случае проверяет исходную точку слияния. Отступ на seed 62 вырос до 0,245. Локально прошли 65 тестов Edit Mode и 13 проверок геометрии рек. Ручная приёмка 2D/3D и производительность на целевом устройстве остаются открытыми.

В повторном прогоне все 384 карты прошли без 3D-предупреждений. Для каждого запрошенного seed совпали принятый seed и количество локаций, дорог и хабов.

PR #270 слит в `main` (5e895c5) после прохождения Edit Mode, Play Mode и проверки геометрии рек на HEAD 26a9249.

Этап 7, сравнение кодов 3D-предупреждений. City Generator Lab показывает, на каких общих seed каждый код появился или исчез. В расчёт входят карты, прошедшие проверку в обоих пакетах. Отчёт выявляет замену одного кода другим при прежнем общем числе предупреждений. Из сравнения можно воспроизвести выбранный seed с настройками текущего пакета. Частичные архивы, форматы отчётов и явное разрешение сравнивать разные профили сохранены.

PR #271 слит в `main` (1808158) после прохождения Edit Mode и Play Mode на HEAD 176c3ca.

### Контрольные ракурсы City Generator Lab

Фиксированная выборка использует Custom v2 с двумя притоками и извилистостью 125%. Для каждой карты сохраняются обзор, крупный план (1440 × 810), запрошенный и принятый seed, параметры генерации и JSON 3D-аудита.

| Seed | Что проверить |
| ---: | --- |
| 62 | Устье притока, дорога `r039` от аэропорта к порту, соседние мосты |
| 109 | Площадка порта `g03` и подъезд со стороны маркера |
| 114 | Площадка порта `g03`, набережная у устья и подъезд |

Для 2D откройте City Generator Lab, выберите Custom v2 и включите 3D-аудит. Остальные настройки Custom оставьте по умолчанию. Сопоставьте русло, дорогу или площадку в плане с крупным 3D-ракурсом и измерениями из JSON.

Для 3D запустите Unity 6000.6.8f1 в отдельном процессе с доступным графическим устройством. Перед запуском закройте другие экземпляры Unity с этой рабочей копией.

```text
-batchmode -quit -projectPath "<путь к проекту>" -executeMethod CityGeneratorLabVisualReview.Run -logFile river-visual-review.log
```

Файлы появятся в `artifacts/city-generator-lab-visual/review-…`. Команда строит город в пустой временной сцене с дневным светом и минимальным качеством. Для проверки качества в игре и замеров на целевом устройстве используйте соответствующий профиль графики и отдельный прогон в City3D Performance Suite.

Локальная контрольная отрисовка на Windows с Direct3D 11 дала шесть PNG и три JSON. Все три запрошенных seed были приняты и прошли 3D-аудит без предупреждений. На проверенных крупных планах дорога `r039` проходит по суше, а площадки обоих портов находятся за набережной. Проверка 2D-интерфейса и полный прогон в игре остаются открытыми.

PR #272 слит в `main` (4a57b3c) после прохождения Edit Mode и Play Mode на HEAD d8d9433.

### Парные снимки плоской и объёмной карты

Play Mode запускает плоский игровой `MapView` на тех же трёх seed. Проверка открывает карту, приближает дорогу `r039` или маркер порта `g03` и сверяет состояние партии до и после приближения. Для сохранения кадров запустите тот же тест в Unity с графическим устройством:

```text
-batchmode -projectPath "<путь к проекту>" -runTests -testPlatform PlayMode -testFilter CityHighways.PlayModeTests.CityGeneratorLabFlatReview -cityLabCapture -testResults river-flat-capture.xml -logFile river-flat-capture.log
```

Для каждого seed команда сохраняет обзор и крупный план 1440 × 810 в `artifacts/city-generator-lab-visual/flat-…`. На 2D-кадре отмечен игровой маркер порта, а на 3D-кадре видны площадка и подъезд. Кадры проверяют карту и её ориентиры. Полный интерфейс матча, прохождение партий и замеры производительности на целевом устройстве остаются открытыми.

Локально тест прошёл с Direct3D 11. Полный набор Play Mode в режиме без графики прошёл 6 из 6 тестов. Для трёх seed сохранены шесть непустых 2D-кадров. Крупный план seed 62 показывает дорогу между аэропортом и портом на суше. Крупные планы seed 109 и 114 показывают маркеры портов и соседние переправы.

PR #273 слит в `main` (cd30b69) после прохождения Edit Mode и Play Mode на HEAD f84ee36.

### Полные партии «Магната» на контрольных картах

На каждом из трёх seed с двумя притоками и извилистостью 125% три бота сыграли обычную партию из одного раунда стройки и 15 раундов перевозок. Для каждого seed два независимых запуска совпали по проверяемому состоянию игроков, хабов, дорог, грузов и фур после каждого хода, результатам движения и итоговому счёту. Проверка считает совершённые проезды по мостам по фактическим остановкам фур.

| Seed | Доставки | Проезды по мостам |
| ---: | ---: | ---: |
| 62 | 30 | 64 |
| 109 | 24 | 45 |
| 114 | 29 | 66 |

Локально прошёл полный набор Unity Edit Mode, 2 279 из 2 279 тестов. Это автоматические партии движка. Ручная партия через полный интерфейс, прохождение на целевом устройстве и замеры производительности остаются открытыми.

PR #274 слит в `main` (1faee68) после прохождения Edit Mode и Play Mode на HEAD 13a40a2.

### Время построения контрольной 3D-сцены

Для каждого seed запускайте отдельный процесс Unity с графическим устройством. Команда принимает seed 62, 109 или 114 и качество 0–2. По умолчанию используются seed 62 и качество 1.

```text
-batchmode -quit -projectPath "<путь к проекту>" -executeMethod CityGeneratorLabVisualReview.RunStartup -cityLabSeed 62 -cityLabQuality 1 -logFile startup-seed-62.log
```

В `artifacts/city-generator-lab-visual/startup-…` сохраняются первая сборка после запуска редактора и три повтора в том же процессе, параметры карты, сведения о среде и CSV по стадиям. Измерение охватывает `City3DScene.TryCreate`. Протокол P95/P99 кадров и памяти в полном матче остаётся в City3D Performance Suite.

Локальный прогон выполнен в Unity 6000.6.8f1 на Windows с Direct3D 11 и RTX 3060, качество 1. Для каждого seed запускался новый процесс Unity.

| Seed | Первая сборка, мс | Медиана трёх повторов, мс |
| ---: | ---: | ---: |
| 62 | 4 044,9 | 1 803,9 |
| 109 | 4 082,5 | 1 765,3 |
| 114 | 4 182,3 | 1 797,1 |

Принятые seed, число зданий и деревьев совпали между повторами. Замеры относятся к построению сцены в этой конфигурации редактора. Проверка полного матча, P95/P99 кадров, память и замеры на целевом устройстве остаются открытыми.

PR #275 слит в `main` (b15bab3) после прохождения Edit Mode и Play Mode на HEAD 296ca80.

### Интервалы кадров и память контрольной сцены

Play Mode проверяет создание и выгрузку 3D-сцены на seed 62 с качеством 1. В графическом режиме с флагом `-cityLabFrames` он трижды строит сцену в одном процессе, фиксирует камеру 1280 × 720 и после двух секунд прогрева записывает по 180 кадров. Сцена содержит начальную дорожную сеть и хабы, с неподвижной камерой и обновлением воды.

```text
-batchmode -projectPath "<путь к проекту>" -runTests -testPlatform PlayMode -testFilter CityHighways.PlayModeTests.CityGeneratorLabFrameReview -cityLabFrames -testResults river-frame-capture.xml -logFile river-frame-capture.log
```

Формат JSON совместим с City3D Performance Suite. Каталог `artifacts/city-generator-lab-visual/frames-…` также содержит PNG графической цели и счётчики памяти Unity до построения, при активной сцене и через два кадра после выгрузки.

Локальный прогон в Windows Editor на RTX 3060 с Direct3D 11 дал P95 2,69–3,22 мс и P99 2,88–3,55 мс. Это интервалы кадров редактора при выводе в текстуру, с фиксированной камерой и начальной сценой. Счётчик выделенной памяти Unity составил 608,2–608,7 МиБ при активной сцене и 561,9–562,2 МиБ после выгрузки. Полный Play Mode без графики прошёл 7 из 7 тестов. Сравнение памяти за полный матч и замеры P95/P99 на целевом устройстве остаются открытыми.

PR #276 слит в `main` (76241b5) после прохождения Edit Mode и Play Mode на HEAD 35d1918.

### Кадры и память в ускоренной партии с ботами

Флаг `-cityLabMatchFrames` запускает две полные партии из трёх ботов на seed 62 с качеством 1. После прогрева проверка выделяет четыре кадра на каждый ход стройки или планирования. Она обновляет дороги, хабы, дорожный трафик, пешеходов и позиции фур. Камера 1280 × 720 остаётся неподвижной. Сценарий выводит 3D-город в текстуру, с упрощённым показом фур в точках остановки.

```text
-batchmode -projectPath "<путь к проекту>" -runTests -testPlatform PlayMode -testFilter CityHighways.PlayModeTests.CityGeneratorLabFrameReview -cityLabMatchFrames -testResults river-match-perf.xml -logFile river-match-perf.log
```

Артефакты записываются в `artifacts/city-generator-lab-visual/match-frames-…`. JSON использует отдельную метку нагрузки `editor-playmode-bot-match`. CSV фиксирует результат партии и выделенную память Unity до строительства сцены, перед первым ходом, после раунда стройки, после восьмого раунда перевозок, по завершении матча и после выгрузки.

Локально обе партии закончились с 30 доставками и одинаковым счётом (67, 59, 67). По 372 кадрам на партию Windows Editor с Direct3D 11 и RTX 3060 дал P95 6,47–7,65 мс и P99 11,44–13,67 мс. Счётчик выделенной памяти Unity в финале показал 608,0–608,4 МиБ, после выгрузки — 559,8–560,1 МиБ. Полный Play Mode без графики прошёл 7 из 7 тестов. Обычный темп матча, полный игровой интерфейс и замеры на целевом устройстве остаются открытыми.

PR #277 слит в `main` (a7d6bb0) после прохождения Edit Mode и Play Mode на HEAD 1a3181a.

### Начало партии со штатным интерфейсом «Магната»

В Play Mode изолированный экран `MagnateView` проводит начальную стройку и первый раунд перевозок на seed 62 с тремя ботами. Проверка останавливается после анимации перевозок, в начале третьего раунда. В графическом режиме работают штатные таймеры ботов и анимаций, 3D качества 1 и панель UI Toolkit. Сцена и HUD выводятся в отдельные текстуры 1280 × 720.

```text
-batchmode -projectPath "<путь к проекту>" -runTests -testPlatform PlayMode -testFilter CityHighways.PlayModeTests.CityGeneratorLabHudReview -cityLabHudFrames -testResults river-hud-perf.xml -logFile river-hud-perf.log
```

Файлы `frames.json`, `hud.png` и `world.png` записываются в `artifacts/city-generator-lab-visual/hud-frames-…`. Сценарий измеряет начало матча в редакторе. Полная партия через интерфейс и проверка на целевом устройстве остаются открытыми.

На Windows с Direct3D 11 и RTX 3060 при ограничении 60 FPS и VSync 0 собрано 429 кадров. P95 составил 17,19 мс, P99 — 21,33 мс. Полный Play Mode без графики прошёл 8 из 8 тестов. Исправлен перенос подписи «Камера» в мини-карте. Проверка сверяет ширину текста и границы кнопок на 1280 × 720. На контрольном кадре ещё перекрываются подписи «Мостовая» и «Заводская».

PR #278 слит в `main` (64059a4) после прохождения Edit Mode и Play Mode на HEAD c1882e8.

### Подписи станций, полный HUD и производительность

Карта «Магната» размещает подписи, начиная с хабов. Для каждой подписи выбирается свободное место под маркером или над ним с ограниченным вертикальным сдвигом. Если места нет, подпись скрывается и снова проверяется при приближении. Тест на seed 62 проверяет, что названия «Мостовая» и «Заводская» видны и видимые подписи станций не перекрываются.

Тест штатного HUD проводит три компании с ботами через раунд стройки, 15 раундов перевозок и экран итогов. Для изолированного прогона отключена запись результатов в профиль, журнал и облако. Локальный Play Mode без графики прошёл 8 из 8 тестов.

Флаг `-cityLabFullHudFrames` запускает эту же партию с обычными таймерами, 3D качества 1 и камерой 1280 × 720. Команда сохраняет итоговый кадр HUD и 3D, CSV интервалов всех кадров после прогрева и счётчик памяти Unity до ходов, на итогах и после выгрузки.

```text
-batchmode -projectPath "<путь к проекту>" -runTests -testPlatform PlayMode -testFilter CityHighways.PlayModeTests.CityGeneratorLabHudReview -cityLabFullHudFrames -testResults river-full-hud-graphics.xml -logFile river-full-hud-graphics.log
```

Файлы сохраняются в `artifacts/city-generator-lab-visual/hud-match-frames-…`. Проверка игроком и замеры на целевом устройстве остаются открытыми.

Графический прогон на Windows Editor с Direct3D 11 и RTX 3060 завершился с 14 доставками и счётом 28, −17, −13. При ограничении 60 FPS и VSync 0 из 4 706 интервалов получены P95 16,75 мс и P99 18,86 мс. Счётчик выделенной памяти Unity показал 635,14 МиБ перед ходами, 650,78 МиБ на итогах и 581,36 МиБ после выгрузки.

PR #279 слит в `main` (96b2825) после прохождения Edit Mode и Play Mode на HEAD 785afde.

### Полный HUD на трёх контрольных картах

Play Mode без графики проводит штатный HUD до экрана итогов на seed 62, 109 и 114. Для карты 109 проверяется английский интерфейс, для карт 62 и 114 — русский. Проверки сверяют язык заголовка мини-карты и победителя, границы заголовка на экране итогов и отсутствие перекрытий видимых подписей станций. Язык меняется только в памяти тестового процесса и восстанавливается после каждой партии.

Флаг `-cityLabHudMatrix` включает 3D качества 1, обычные таймеры и отдельные графические цели HUD и города 1280 × 800 во всех трёх партиях. Для каждой карты сохраняются `hud.png`, `world.png`, `frames.json`, `frame-intervals.csv`, `match.csv` и `memory.csv` в отдельную папку `artifacts/city-generator-lab-visual/hud-matrix-…`. Идентификаторы отчётов содержат seed, разрешение и язык.

```text
-batchmode -projectPath "<путь к проекту>" -runTests -testPlatform PlayMode -testFilter CityHighways.PlayModeTests.CityGeneratorLabHudReview -cityLabHudMatrix -testResults river-hud-matrix-graphics.xml -logFile river-hud-matrix-graphics.log
```

Локально прошли 10 из 10 тестов Play Mode без графики и все три графические партии. Замеры выполнены в Unity 6000.6.8f1 на Windows с Direct3D 11 и RTX 3060, ограничением 60 FPS и VSync 0. Память в таблице — выделенная память Unity перед ходами, на итогах и после выгрузки.

| Seed | Язык | Доставки | Кадры | P95, мс | P99, мс | Память, МиБ |
| ---: | :--- | ---: | ---: | ---: | ---: | :--- |
| 62 | RU | 14 | 4 714 | 16,75 | 19,17 | 635,76 → 652,32 → 581,96 |
| 109 | EN | 35 | 4 709 | 16,77 | 19,26 | 640,83 → 653,47 → 583,56 |
| 114 | RU | 31 | 4 713 | 16,74 | 18,64 | 640,85 → 653,24 → 583,84 |

Этот прогон измеряет матчи с ботами в редакторе. Ручная партия, проверка физического контроллера и замеры в сборке на целевом устройстве остаются открытыми.

PR #280 слит в `main` (b89e481) после прохождения Edit Mode и Play Mode на HEAD e1f1057.

### Самостоятельная Windows-сборка и повторные загрузки города

Проверочная сборка запускает ту же сцену, главное меню и экран партии. Она последовательно открывает три одинаково настроенные тренировочные партии на карте Москвы. В каждом цикле проверяет панель игрового поля и 3D-сцену, затем возвращается в главное меню и проверяет выгрузку сцены. Настройки и файлы проверки используют отдельное имя продукта, регистрация Steam и UGS исключена из этой сборки.

```text
Unity.exe -batchmode -nographics -projectPath "<путь к проекту>" -buildTarget Win64 -executeMethod CityHighwaysBuildTools.BuildStandaloneSmoke -quit -logFile standalone-smoke-build.log
Builds/StandaloneSmoke/CityHighwaysSmoke.exe -batchmode -force-d3d11 -logFile standalone-smoke-player.log
```

Сборка сохраняет в папку `standalone-smoke-…` внутри своего `Application.persistentDataPath` общий CSV, три JSON с интервалами кадров в формате City3D Performance Suite и три CSV времени по стадиям построения. Для каждого входа измеряются полная загрузка до появления игрового поля, отдельно построение 3D-города, 180 кадров после двух секунд прогрева и выделенная память Unity до входа, в партии и после возврата в меню.

Контрольный прогон Windows Player прошёл три цикла на Unity 6000.6.8f1, Direct3D 11 и RTX 3060. Разрешение 1280 × 800, качество 3D 1, лимит 60 FPS, VSync 0.

| Вход | Загрузка партии, мс | Построение 3D, мс | P95, мс | P99, мс | Память до входа / в игре / после, МиБ |
| ---: | ---: | ---: | ---: | ---: | :--- |
| 1 | 4 144,22 | 3 620,27 | 16,77 | 16,88 | 256,13 / 323,50 / 324,44 |
| 2 | 3 049,32 | 2 594,64 | 16,68 | 17,18 | 324,44 / 325,75 / 326,38 |
| 3 | 3 044,84 | 2 589,01 | 16,76 | 17,22 | 326,38 / 326,38 / 326,44 |

После первого возврата счётчик памяти выше начального значения на 68,31 МиБ. Журнал Player содержит предупреждения о резервном режиме сегментации текста без ICU и освобождении `ComputeBuffer` сборщиком мусора при выходе.

Сценарий измеряет начало партии с фиксированными настройками. Ручное прохождение, физический контроллер, полный матч в сборке и замеры на Steam Deck остаются открытыми.

### Этап 8. Поиск по карте

В мини-карте появился поиск открытых мест по названию. Он показывает до пяти результатов с районом и переносит камеру к выбранному месту. Названия ищутся на языке интерфейса и в исходном написании, без учёта регистра. Закрытые районы не появляются в результатах. Play Mode проверяет английский запрос, исходное написание, пустой результат и переход через кнопку без изменения состояния партии.

PR #281 слит в `main` (ed03e8e) после прохождения Edit Mode, Play Mode, проверки главного меню и каталога достижений на HEAD e73c4dc.

### Полный «Магнат» в Windows Player

Флаг `-cityHighwaysFullMatch` запускает два матча на одной карте обычного генератора с запрошенным seed 62. Три бота играют через штатный HUD с обычными таймерами. Проверка сверяет принятый seed, число доставок и итоговый счёт, затем через кнопку на экране итогов возвращается в меню и проверяет выгрузку 3D. Профиль, журнал партий и облачные результаты при этом не записываются.

```text
Builds/StandaloneSmoke/CityHighwaysSmoke.exe -batchmode -force-d3d11 -cityHighwaysFullMatch -logFile standalone-full-player.log
```

Для каждого матча отчёт содержит интервалы кадров после прогрева и выделенную память Unity до загрузки, перед первым ходом, на итогах и после возврата в меню. Прогон без дополнительного флага также проверяет поиск Кремля и переход камеры через результат мини-карты в Windows Player.

Оба матча прошли в Windows Player на Unity 6000.6.8f1, Direct3D 11 и RTX 3060 при 1280 × 800, качестве 3D 1, лимите 60 FPS и VSync 0. Принятый seed — 62. Каждый матч завершился после 16 раундов с 24 доставками и счётом 11, 101, 59 по порядку компаний.

| Матч | Загрузка, с | Интервалы | P95, мс | P99, мс | Память в меню / перед ходами / на итогах / после возврата, МиБ |
| ---: | ---: | ---: | ---: | ---: | :--- |
| 1 | 4,17 | 4 527 | 16,69 | 17,14 | 259,63 / 328,63 / 335,25 / 337,44 |
| 2 | 3,02 | 4 529 | 16,70 | 17,12 | 337,44 / 337,06 / 339,13 / 339,75 |

После второго возврата счётчик выделенной памяти выше первого замера после возврата на 2,31 МиБ. Для оценки длительного роста памяти нужна более длинная серия. В журнале Player повторились предупреждения об ICU и освобождении `ComputeBuffer` сборщиком мусора при выходе.

Ввод в автоматическом сценарии имитирует событие подтверждения интерфейса. Ручная партия, физический контроллер и замеры на Steam Deck остаются открытыми.

PR #282 слит в `main` (17ec082) после прохождения Edit Mode и Play Mode на HEAD 005b0c2.

### Этап 8. Предпросмотр стройки в «Магнате»

Наведение на дорогу или хаб показывает стоимость доступного действия либо причину отказа. Покупка дороги, улучшение до магистрали и развитие хаба используют те же проверки, что и подсказки. Свободная дорога получает подсветку доступности и текстовое пояснение. Подсветка и подсказка очищаются при переходе к новому ходу или открытии окна настроек и правил.

Размер и положение подсказки у края карты рассчитываются по тексту и доступной области. Play Mode проверяет английскую стоимость и причины отказа, русскую подсказку хаба, границы компактного HUD 720 × 510, сброс подсветки и сохранение состояния до покупки. Физический контроллер и Steam Deck остаются пунктами ручной приёмки.

PR #283 слит в `main` (8f49a81) после прохождения Edit Mode, Play Mode и проверки главного меню на HEAD 6f9880d.

### Этап 8. Клавиши камеры и форматы предпросмотра

В «Настройки → Управление» настраиваются четыре направления поворота и наклона 3D-камеры и команда «север сверху». Можно выбрать клавишу от A до Z или Home. Одна клавиша назначается только одному действию камеры. Отдельная кнопка восстанавливает Q, E, R, F и Home. Эти же назначения используются при чтении старых или повреждённых сохранений настроек. Подсказки мини-карты показывают назначенные клавиши. При вводе текста и сочетаниях с Ctrl, Alt или Meta клавиши камеры пропускаются.

В карточке предпросмотра настроек можно выбрать формат 16:9, 16:10 или 64:27. Переключатель меняет пропорции макета, а разрешение игры остаётся выбранным в настройках экрана.

Категории в настройках открываются по действию подтверждения интерфейса. Play Mode проверяет переход в «Управление», сохранение и сброс назначений, отклонение конфликта, реакцию карты на переназначенные клавиши, отсутствие поворота при вводе текста и размеры макета. Ручная приёмка контроллера и Steam Deck, отдельные масштабы компонентов и импорт/экспорт темы остаются открытыми.

PR #284 слит в `main` (db169b1) после прохождения Edit Mode, Play Mode, проверки главного меню и Interface Editor на HEAD 6d81fd2.

### Этап 8. Масштаб мини-карты и обмен оформлением

В «Настройки → Доступность» размер мини-карты и текста подсказок задаются отдельно от общего масштаба. Поддерживаются значения 90–130%. Карточка предпросмотра отражает изменения сразу, игровые панели используют настройки при создании следующего экрана партии. Размеры кнопок мини-карты сохраняются. Подсказки учитывают высоту текста при размещении у края поля.

Оформление можно скопировать в буфер обмена как JSON версии 1 и применить через поле ввода после явного нажатия кнопки. Формат переносит палитру и свет меню, параметры мини-карты, масштабы, альтернативные цвета, метки владельцев и уменьшенное движение. Разрешение, звук, клавиши и данные игры исключены из формата. Перед применением проверяются версия, размер и допустимые значения.

Edit Mode проверяет обмен оформлением, старые настройки и отклонение некорректного импорта без частичного применения. Play Mode проверяет размеры мини-карты и подсказки при масштабе 130% в компактном HUD «Магната». Ручная приёмка, физический контроллер и Steam Deck остаются открытыми.

PR #285 слит в `main` (95d515e) после прохождения Edit Mode, Play Mode, проверки главного меню и Interface Editor на HEAD 9493af3.

### Этап 9. Лаборатория ИИ и баланса

В Unity откройте «City Highways → Лаборатория ИИ и баланса». Поддерживаются классика и кооператив на официальных картах со сценариями и существующими ботами, а также «Магнат» на сгенерированных картах со штатным логистическим ботом. В смешанной серии ровно один умный бот меняет место от seed к seed. Классика и кооператив используют фиксированные правила без выбора персонажей.

Серия принимает 2–5 игроков, 1–64 последовательных seed и ограничение до 5 000 действий на партию. Отмена между партиями сохраняет обработанные прогоны. Лимит действий, отклонённое действие, отсутствие перехода у бота «Магната» и ошибка генерации учитываются отдельно. Длительность хранится в действиях и ходах или раундах, экономика — в очках, влиянии, контрактах или доставках и плате за проезд.

Отчёт JSON версии 1 содержит настройки, результат каждого seed, запрошенный и принятый seed генерации «Магната», политику каждого места и доли побед с 95%-ми интервалами Уилсона. В знаменатель входят завершившиеся партии. Для кооператива считается победа команды, для классики используются победители движка, для «Магната» используется порядок экрана итогов. Отдельно записывается число ничьих по соответствующему критерию.

```text
Unity.exe -batchmode -nographics -quit -projectPath "<путь к проекту>" -executeMethod AiBalanceLabWindow.RunBatch -balanceMode Classic -balanceMap amsterdam -balanceScenario Winter -balancePolicy Mixed -balanceSeed 62 -balanceMatches 8 -logFile balance-lab-classic.log
```

Флаг `-balanceMode` принимает `Classic`, `Cooperative` или `Magnate`. Доступны `-balancePlayers`, `-balanceActions`, `-balanceCoop` и `-balanceMagnate`. Результаты пакетного запуска сохраняются в `artifacts/balance-lab`. Малая контрольная серия проверяет работу инструмента. Оценка баланса, настройка сложности и личностей ботов требуют отдельных серий.

Локальный прогон при трёх игроках на seed 62–69 завершил все 24 партии. Отклонённых действий, достижения лимита, остановок без перехода и ошибок генерации в этом наборе не было.

| Серия | Завершено | Среднее число действий | Средняя длительность | Итог выборки |
| :--- | ---: | ---: | :--- | :--- |
| Классика, Амстердам, «Зима», смешанные боты | 8/8 | 116,25 | 72,63 хода | 8 побед умного бота, 30 выполненных контрактов |
| Кооператив, Москва, сложный уровень, умные боты | 8/8 | 57,75 | 31,75 хода | 8 побед команды |
| «Магнат», обычная сложность | 8/8 | 93 | 16 раундов | 259 доставок, победы по местам 1 / 3 / 4 |

PR #286 слит в `main` (310abb3) после прохождения Edit Mode и Play Mode на HEAD f7e2612.

### Этап 9. Сравнение ботов с перестановкой мест

В классике со смешанными ботами переключатель «Повторить seed с каждого места» запускает один блок на seed. В блоке умный бот играет с каждого места по одному разу, остальные места занимают случайные боты. Карта, сценарий, число игроков и seed партии одинаковы во всех перестановках. Общий предел — 64 партии с учётом перестановок. Отмена действует между блоками.

Отчёт отдельного формата `cityhighways-balance-paired` версии 1 хранит каждую перестановку и её статус. Для каждого полного блока вычисляются средняя разница между очками умного бота и средними очками его соперников, а также средняя доля побед. При совместной победе доля делится поровну между победителями. 95%-й бутстреп-интервал разницы очков строится по 2 000 перевыборкам целых блоков seed и появляется при наличии двух полных блоков. Незавершённые блоки видны в JSON и исключаются из оценок. Формат обычных серий совпадает с предыдущей версией.

```text
Unity.exe -batchmode -nographics -quit -projectPath "<путь к проекту>" -executeMethod AiBalanceLabWindow.RunBatch -balanceMode Classic -balancePolicy Mixed -balancePaired -balanceMap amsterdam -balanceScenario Winter -balanceSeed 140 -balanceMatches 12 -logFile balance-paired-amsterdam.log
```

С флагом `-balancePaired` аргумент `-balanceMatches` задаёт число блоков seed. Проверки Edit Mode сверяют повторяемость JSON, перестановки, расчёт очков, остановленную серию и общий лимит.

Две контрольные серии с тремя игроками завершили 72 из 72 партий. Умный бот выиграл каждый матч в этих конфигурациях.

| Карта и сценарий | Seed | Полных блоков | Средняя разница очков | 95% бутстреп-интервал, очки |
| :--- | :--- | ---: | ---: | :--- |
| Амстердам, «Зима» | 140–151 | 12 | +120,65 | 111,14–130,06 |
| Москва, «Сезон поставок» | 220–231 | 12 | +123,38 | 118,44–128,49 |

Замеры относятся к сравнению со случайными ботами в этих двух конфигурациях. Подбор близких политик и испытания уровней сложности остаются открытыми.

PR #287 слит в `main` (6a64ed2) после прохождения Edit Mode и Play Mode на HEAD a8f099c.

### Этап 9. Сравнение вариантов умного бота

В классической серии с умными ботами включите перестановку мест и выберите сравниваемый вариант. Штатный вариант служит контролем. «Короткие сети» меняют коэффициент штрафа за длину сети `Lambda` с 0,7 до 1,1. «Свои дороги» меняет оценку чужой дороги `ForeignCost` с 2,5 до 3,5. Каждый вариант меняет один параметр, а остальные места занимают штатные умные боты. Настройки обычной игры остаются прежними.

```text
Unity.exe -batchmode -nographics -quit -projectPath "<путь к проекту>" -executeMethod AiBalanceLabWindow.RunBatch -balanceMode Classic -balancePolicy Smart -balancePaired -balanceVariant CompactNetworks -balanceMap amsterdam -balanceScenario Winter -balanceSeed 300 -balanceMatches 12 -logFile balance-variants-amsterdam-CompactNetworks.log
```

Флаг `-balanceVariant` принимает `Standard`, `CompactNetworks` и `OwnRoads`. Отчёт сохраняет сравниваемую политику, соперника, параметр и его значение. Для расчёта разницы очков и интервала используются полные блоки перестановок. Тест контроля проверяет нулевую разницу и равную долю побед у одинаковых ботов после всех перестановок.

На seed 300–311 с тремя игроками завершились все 180 партий. В каждой серии было 12 полных блоков по три перестановки.

| Карта и сценарий | Вариант | Доля побед | Средняя разница очков | 95% интервал, очки |
| :--- | :--- | ---: | ---: | :--- |
| Амстердам, «Зима» | Контроль | 33,33% | 0,00 | 0,00–0,00 |
| Амстердам, «Зима» | Короткие сети | 38,89% | +0,79 | −2,00…+4,04 |
| Амстердам, «Зима» | Свои дороги | 27,78% | −1,00 | −6,28…+4,11 |
| Москва, «Сезон поставок» | Короткие сети | 33,33% | +0,47 | −0,99…+1,93 |
| Москва, «Сезон поставок» | Свои дороги | 41,67% | +0,12 | −6,11…+7,53 |

Все интервалы для изменённых политик включают ноль. Уровни сложности сохраняют штатные параметры. Перед назначением варианта отдельному уровню нужны дополнительные серии по картам, числу игроков и сценариям.

PR #288 слит в `main` (65397ba) после прохождения Edit Mode и Play Mode на HEAD 377fa6f.

### Этап 9. Проверка вариантов по картам, сценариям и числу игроков

Пакетная команда `AiBalanceLabWindow.RunSmartMatrix` запускает отдельную парную серию для каждого сочетания карты, сценария, числа игроков и варианта. По умолчанию она проверяет Берлин и Париж, обычные правила и «Выборы мэра», столы на 2, 4 и 5 игроков и оба изменённых варианта. Все сочетания получают один диапазон seed. Сводка сохраняет интервалы по отдельным сочетаниям.

```text
Unity.exe -batchmode -nographics -quit -projectPath "<путь к проекту>" -executeMethod AiBalanceLabWindow.RunSmartMatrix -balanceSeed 500 -balanceMatches 8 -logFile balance-matrix-main.log
```

Для собственной матрицы задайте списки через запятую в `-balanceMaps`, `-balanceScenarios`, `-balanceSeats` и `-balanceVariants`. Команда проверяет до 32 сочетаний. В каждом действуют существующие пределы на перестановки и действия. В каталоге `artifacts/balance-lab/Matrix-…` сохраняются JSON каждого сочетания и `summary.csv` с долями побед, разницей очков, интервалами и количеством завершённых партий. CSV дописывается после каждого сочетания.

Две матрицы с одинаковыми 24 сочетаниями на разных seed завершили все 1 408 партий. Для каждого сочетания использовалось по восемь полных блоков.

| Seed | Завершено | Интервалы выше нуля | Интервалы ниже нуля | Интервалы включают ноль |
| :--- | ---: | ---: | ---: | ---: |
| 500–507 | 704/704 | 1 | 2 | 21 |
| 1400–1407 | 704/704 | 1 | 2 | 21 |

Сочетания с интервалами по одну сторону нуля различались между матрицами. Эти серии сохраняют штатные уровни сложности. Этап 9 остаётся открытым для проверки других вариантов поведения и выбора параметров уровня.


### Этап 9. Независимое подтверждение вариантов (предлагаемый критерий)

Инструмент `Tools/ai_balance_confirmation.mjs` читает существующие каталоги `Matrix-…` (summary.csv и JSON по сочетаниям), не изменяя игру. Он требует одинаковые наборы сочетаний, настройки и непересекающиеся диапазоны seed; единицей наблюдения остаётся целый блок перестановок. Незавершённая серия не допускается к отбору.

```text
node Tools/ai_balance_confirmation.mjs <Matrix-500> <Matrix-1400> <Matrix-new> --min-effect 5 --out confirmation.json
node --test Tools/ai_balance_confirmation.test.mjs
```

Предварительный, не утверждённый порог: минимум три непересекающихся диапазона, по восемь полных блоков на диапазон, средняя разница одного знака и не менее пяти очков по модулю в каждом диапазоне. Двусторонний точный знаковый тест по ненулевым разницам блоков (не тест среднего) с поправкой Холма по всем кандидатным сочетаниям должен дать скорректированное p ≤ 0,05; общая доля побед должна согласоваться с направлением относительно 1/N. Если в матрице есть штатный контроль, он должен воспроизвести нулевую разницу и долю побед 1/N. Статус candidate обозначает повод для отдельной проверки на новых, заранее выбранных seed и картах, а не разрешение менять уровень сложности. Порог необходимо согласовать до нового подтверждающего эксперимента; первые две матрицы уже изучены и являются разведочными. На исходных отчётах новый инструмент ещё не запускался. Штатные параметры остаются прежними.

PR #289 слит в main (8d69b92), Edit Mode и Play Mode прошли на 0edfca5. PR #290: обе Unity-проверки прошли на a05844b, но после squash #289 ветке требуется объединение с новым main и повторная проверка изменённого HEAD.

### Этап 9. Валидация первичных данных и план независимой серии

Анализатор сверяет метрики каждого полного блока с исходными очками, победителями и политиками всех перестановок, проверяет CSV, коды сценариев, завершённость и интервалы. В отчёте дополнительно показаны средние действия и ходы; знаковый тест устойчив к потере точности на больших сериях. Кандидат без собственного штатного контроля не допускается; без плана возможен только разведочный статус. Отдельный workflow запускает Node-тесты.

Предложенный план `Docs/AI_BALANCE_CONFIRMATION_PLAN.json` фиксирует Berlin/Paris, Standard/Elections, 2/5 игроков, контроль Standard и два варианта, новые диапазоны 2400–2411, 3400–3411, 4400–4411. Каждый диапазон: 24 сочетания, 1008 партий, всего 3024. Исключены уже просмотренные seed 500–507 и 1400–1407. Порог 5 очков предварительный; согласовать до запуска. Не смешивать с предыдущими разведочными данными. Трёхместные и четырёхместные столы и перенос на другие карты требуют отдельной серии.

```text
Unity.exe -batchmode -nographics -quit -projectPath "<путь>" -executeMethod AiBalanceLabWindow.RunSmartMatrix -balanceMaps berlin,paris -balanceScenarios Standard,Elections -balanceSeats 2,5 -balanceVariants Standard,CompactNetworks,OwnRoads -balanceSeed 2400 -balanceMatches 12 -balanceActions 5000 -logFile balance-confirm-2400.log
```

Повторить с seed 3400 и 4400 и отдельными логами, затем:
```text
node Tools/ai_balance_confirmation.mjs <Matrix-2400> <Matrix-3400> <Matrix-4400> --plan Docs/AI_BALANCE_CONFIRMATION_PLAN.json --out confirmation.json
```

План проверяет точный набор сочетаний, диапазоны, количество блоков, лимит действий и порог. Новые симуляции ещё не выполнены, прежние локальные архивы недоступны. Кандидат не означает готовность уровня сложности: после независимой серии нужны проверка длительности/экономики, перенос на новые карты и ручные партии. Этап 9 открыт; этап 10 не начат.

PR #290 слит в main (fcb1f03) после успешных Edit Mode, Play Mode и AI balance report validation на fcb6971. Независимый эксперимент этапа 9 ещё не выполнен.

### Приоритет 9.1. Книга игрока — первый пакет

Книга открывается поверх главного меню при первом входе локального профиля (включая существующие профили после обновления), имеет пять коротких RU/EN страниц и повторно открывается из «Обучения». Отдельное поле playerBookVersion в локальном профиле не изменяет достижения, статус учебных партий или облачные настройки. Подтверждение сохраняется при явном закрытии либо выборе тренировки. Внешний переход на другую страницу закрывает книгу без подтверждения. Подложка блокируется, фокус контроллера ограничен окном, Escape/B закрывает книгу. Размер ограничен относительно экрана, текст прокручивается; отдельной анимации перелистывания нет. Соревнование и Магнат используют существующие учебные карты; кооператив пока запускает существующую тренировку на Москве (не обычную партию). Отдельная компактная карта кооператива, проверка всех маршрутов и ручная приёмка 1280×800/масштаба/геймпада остаются открытыми. Добавлены шесть Edit Mode случаев; Unity и визуальная приёмка ещё не выполнены. Связано с #291.

Дополнение 9.1: при ревью обнаружен существующий дефект — тренировочный кооператив использовал обычное автосохранение и мог удалить сохранение при завершении. Защита SaveSystem запрещает запись/удаление для tutorial/practice, GameView не начисляет прогрессию и не публикует результаты тренировочного кооператива; его запуск не показывает общий стартовый брифинг. Добавлена проверка контрактов сохранений для всех трёх учебных маршрутов. Существующее поведение наград Classic tutorial не изменено. Отдельная кооперативная карта всё ещё требует экспериментальной проверки. Всего семь новых Edit Mode случаев; запуск Unity ожидается.

PR #292 CI follow-up: main menu guard passed 38/38 visual source tests, then localization audit failed on the dynamic prefix menu.player_book.start_. Interface Editor passed; Unity Edit/Play Mode runs were pending at inspection. All 19 book keys now have explicit references, including all page titles/bodies and training labels; add a Node regression checking exact key coverage in both catalogs. No audit exceptions or dummy prefix keys. Fresh CI required.

### 9.1 — cooperative training (second package)

PR #292 merged after 2298 Edit Mode, 13 Play Mode, 39 main menu checks and Interface Editor success, main 62912bc. New dedicated coop_training map: 6 districts, 12 locations, 17 short roads, 15 unique district pairs; connected graph checked during authoring. Training is opt-in via both the book and tutorial page, fixed seed 2027, two Smart allies, 3 orders to win, 2 open orders, 16 pieces/player, one initial personal contract, generous crisis/time settings. Events/luck/trades/upgrades disabled only in training. Ordinary cooperative difficulties and legacy practice factory unchanged. Five-step in-game coach follows state, can collapse/reopen, shows actual order/crisis values; won training marks the local learner profile, not briefing completion, and preserves ordinary checkpoints/rewards. RU/EN text and map names. Added map/rules and fixed-seed full-bot victory tests, coach state and completion tests, Play Mode book navigation and three callback checks. All new Unity tests await CI; simulated victory, actual launch of all three modes and visual/device acceptance not yet verified. Stage 9 measured difficulty remains pending after onboarding.

### 9.1 — onboarding hardening (third package)

PR #293 merged at f9e82e9 after 2307/2307 Edit Mode, 14/14 Play Mode and both UI guards passed. Fixed-seed Smart team won the dedicated cooperative lesson in CI. Consolidated all three training entry points into GameSetup.CreateTraining and CityHighwaysApp.StartTraining, explicit classic non-magnate flag; StartGame dispatches tutorial before ordinary preferences writes. Magnate practice no longer records ordinary wallet/statistics (the existing coach completion preference remains; classic tutorial rewards deliberately unchanged). Refactored first-run modal into reusable PlayerBookModal: background block/restore, profile-aware lifecycle and focus on Next/first training; failed local write rolls back acknowledgement. Added book spine, page markers, larger readable page, scroll sizing without animations. Added four Edit Mode cases for training routing and persistence rollback and one Play Mode case exercising actual modal, per-profile first-run, dismissal, external close, manual reopening. CI and actual visual/device acceptance pending; callbacks and setup routes are tested but end-to-end live loading of all modes is not claimed. Stage 9 measured confirmation still pending. No new Workshop work.

### 9.1 — corrections after player feedback

PR #294 merged a5c6d965 after all four CI workflows passed. Book is now a lazily created, opaque, separate full-screen page, not a translucent menu overlay. It hides and restores original menu children and no longer auto-opens on Home navigation. Automatic first-run only at menu creation for an unacknowledged profile without coop completion or legacy device-wide Classic/Magnate tutorial flag; manual reopening remains in Training. Existing acknowledgement is retained, no forced repeat after update. Wider 1120-unit page and responsive scroll, interactive rules Toll sandbox for Classic, two-segment shared network for Coop with actual crisis relief, and simplified hub-to-hub dispatch for Magnate; resettable and isolated. In-game Rules builds a locked mode without mode tabs; main menu keeps all tabs. Cooperative mode uses actual config and its own victory, shared contracts and turn explanations instead of competitive toll/individual ranking sections; Magnate rules use current config. Four new Edit cases, one new Play test, updated page smoke and one Node regression. CI and visual acceptance pending. Legacy global training flags cannot identify a specific profile, honored for compatibility. No balance or Workshop changes.

### 9.1 — settings follow-up after player feedback

PR #295 merged at 86945be after all four CI checks passed. User reported Settings > Controls extends beyond screen, and requested five camera controls be moved to Screen. Added bounded Settings-only page host and vertical ScrollView in central panel, fixed header/presets/categories/preview, standard scrollbar and focus reveal via Ui.StyleScroller. Moved camera speed, smoothing, left-button rotation, tilt inversion and zoom speed intact into Screen; keyboard mappings and mouse help remain Controls. No preference schema/default/preset change. Gameplay adds manual opening of the existing first-run book; manual preview no longer acknowledges onboarding, old completed flags remain untouched. Existing profile acknowledgement or legacy device tutorial flag can explain absent auto page; user's actual preferences cannot be inspected here. One new Play Mode UI scroll/category test and Node source guard; Unity CI and manual visual verification pending.

### 9.1 — interactive book lessons (visual acceptance feedback)

PR #296 merged at 8ca501b after all four checks passed. User asked for richer lessons on all three pages. Plan: shared large game board and progress/status; two short exercises per mode; Classic valid route and toll-free alternative; Coop own road + allied turn and deadline/expiry; Magnate build route then dispatch and compare paid vs free route; responsive scrolling and controller-operable buttons, reset and exercise switch, reduced-motion alternative, RU/EN, tests, visual acceptance. New BookLesson isolated model and BookLessonView implement six exercises with 300-unit drawn board, route highlights, status/metrics and instructional takeaway; cosmetic truck animation with detach/reset cancellation and reduced-motion immediate delivery. Classic uses default game toll/foreign-road rules, Coop default crisis changes, Magnate normal speed/toll/own-road discount. Example reward six points is illustrative, travel is simplified (no reputation, congestion, events or construction cost); no live save/economy/progression writes. Original rules sandboxes untouched. Added 3 Edit cases, 1 Play Mode interaction sequence, 1 Node localization/source guard. Unity CI and manual visual/gamepad acceptance pending. No new gameplay balance change.

Follow-up: compare both routes simultaneously; normal truck speed 6, upper 3 rival segments (1 round, toll 3), lower two owned roads of length 5 (effective 8 segments after discounts, 2 rounds, no toll). Distinguish projected vs earned points. Map labels track scenario immediately; route selection visibly highlighted. Detaching mid-trip resets the example, and reset cancels motion. Added a second Play Mode test for normal-speed animation, reset and detach/reattach. Actual UI layout remains subject to manual review.

### Этап 9. Сквозная проверка экспорта и запуск по фиксированному плану

PR #297 слит в main (a2db6b3), все три применимые проверки прошли. Книга: шесть упражнений реализованы, ручная визуальная приёмка остаётся открытой. Вернулись к лаборатории ИИ: сверены имена полей и статусов, коды сценариев, формат CSV и расчёт перестановок реального C#-производителя и Node-анализатора. Общий BalanceMatrixExport используется редактором и Edit Mode fixture; Node-верификатор читает фактические CSV/JSON после Unity CI. Smoke seed 8100–8101 (2/5 игроков, три политики, 42 партии), 8200–8201 (лимит действий, 4 незавершённых прогона), 8300 (отмена после одного блока, 2 партии). Это техническая проверка формата, не доказательство баланса. Интервал бутстрепа дополнительно ограничен наблюдаемым диапазоном блока.

Локальная команда без аргументов показывает заранее предложенный план, ничего не запускает:

```text
node Tools/run_ai_balance_confirmation.mjs
node Tools/run_ai_balance_confirmation.mjs --execute "<полный путь к Unity.exe>"
```

Вторая команда — явный запуск пользователем после согласования порога. Требует чистого checkout, фиксирует commit и SHA-256 плана, запускает три независимые матрицы последовательно в уникальную папку artifacts/balance-lab, хранит логи и manifest, останавливается при ошибке/неполной серии, вызывает анализатор с неизменённым планом. Артефакты игнорируются Git. Полный эксперимент 3024 партии не запущен, порог 5 очков остаётся предложенным; параметры ботов не менялись. Новая CI-проверка требует подтверждения на реальном Unity runner; локальное выполнение Unity недоступно.

### Этап 9. Независимый эксперимент — CI и диагностика экономики

PR #298 слит в main 6701649: Edit Mode 2319/2319, Play Mode и AI balance report validation успешно. В реальном CI проверены шесть экспортированных сочетаний и неполные серии. Создан отдельный workflow AI balance independent experiment: три последовательных диапазона по 1008 партий на точном HEAD PR, общий пул лицензии Unity, только выделенная ветка первого запуска или явный workflow_dispatch с идентификатором плана. Обычный Edit Mode не запускает длинную серию (opt-in тест пропускается без специального аргумента). План 2400/3400/4400 и предложенный порог 5 очков не изменены; пользователь поручил продолжать ближайшие задачи, поэтому запускаем исследование по ранее описанному плану, не меняя игровой баланс. Каждый диапазон сохраняет CSV/JSON, проверяется на точную сетку, получает manifest с commit, SHA-256 плана и файлов, run ID/attempt. Объединение допускает только полные диапазоны одного запуска; результат и первичные отчёты публикуются артефактами. При перезапуске отдельных jobs нужен полный новый запуск для общей попытки. Дополнительные описательные показатели — завершённые/проваленные контракты, выплаченный/полученный проезд, пробки, влияние — разница сравниваемого бота и среднего соперника по перестановкам и полным блокам; не дополнительные статистические критерии. Анализатор v3; проверка плана до запуска и регрессии. Unity CI и эксперимент ещё не завершены; уровни сложности/характеры не утверждены, параметры SmartBot неизменны. Этап 9.1 остаётся на ручной визуальной приёмке.

#### Этап 9. Исправление инфраструктуры независимого эксперимента (PR #299)

Первый запуск 48532598320 на ee1cd5c: Unity записала 1008/1008 партий в каждом из трёх диапазонов (3024 всего). Обычные Edit/Play и проверка анализатора зелёные. Серии 2400/3400 завершили тест, но seal получил EACCES на запись manifest.json в каталог Docker; серия 4400 записала все результаты, однако NUnit зафиксировал превышение 180000 мс (195.993 с). Итоговая агрегация пропущена; сырые архивы сохранены. Предварительный анализ предыдущей итерации не заменяет успешную автоматическую агрегацию; баланс не меняем. Исправления: Timeout(900000) только для opt-in теста; seal копирует точный набор сырых файлов в новый каталог RUNNER_TEMP, сверяет хеши, проверяет матрицу и пишет manifest только в staging; права оригиналов не меняются. Артефакты и пути привязаны к run attempt, смешивание версий/попыток запрещено, для повторного запуска нужен полный набор трёх серий. Добавлена Node-регрессия на read-only источник, запрет перезаписи, чужой HEAD/attempt, изменение байтов и посторонний файл. План, seed, статистические критерии, политика ботов и правила игры неизменны. Повторный CI на новом HEAD необходим; уровни сложности/характеры — следующий пакет после успешного эксперимента. Ручная приёмка книги остаётся открытой.

### Integration and exploratory CI (2026-12-10)

PRs #299 (four successful workflows), #300 (two), and #301 (three) were checked at their respective heads; none was merged into main when this integration branch was created. #300 and #301 are ancestors of this branch; the validated #299 infrastructure and diagnostics are integrated by content, with the analyzer and tests reconciled explicitly. The prior 3024-game experiment, frozen plan, and zero-of-sixteen result remain unchanged.

New `Docs/AI_BALANCE_EXPLORATION_PLAN.json` freezes stage9-exploration-v1 with purpose exploratory. A separate opt-in CI workflow runs three sequential ranges of 896 games (2688 total), with 32 cells per range. Standard control plus seven alternative variants, Amsterdam/Chongqing, 3/4 seats, Standard scenario, seeds 5400/6400/7400, eight blocks each. The shared sealing pipeline verifies exact grid, completeness, HEAD, plan digest, run and attempt, and file hashes; it never mutates Unity-owned raw output. The report retains economy metrics, duration and score/win comparisons. Even with a prespecified exploratory plan, no result can receive confirmation-candidate status. Old plan and previous workflow remain separate. Ordinary Edit Mode skips long simulations.

Next gate: inspect completed exploratory results, then decide which capability/personality effects merit independent confirmation and which may be exposed. Do not rank strength or write experimental profile IDs into ordinary saves or expose menu choices yet. Existing Smart/Random behavior, cooperative and Magnate modes, settings and save/network schemas remain unchanged. After the integration PR has passed all applicable checks, merge the integrated content into main only with user approval; do not separately merge duplicate changes. Actual new experiment results are pending CI.


### Stage 9 — exploratory results and decision-quality calibration

PR #302 HEAD 81ca13f8e24237f221985bf18c5e1a29f54c31b7: all four applicable workflows passed, prior confirmation intentionally skipped. Exploration run 48569299702, attempt 1, artifact 16418351675, plan stage9-exploration-v1 SHA-256 3cc9c4f30f5437a1f8fad3ab3fc3b482e2c543fa238156eef6861d40aa72c412. All 2688 games completed; all four controls neutral; 0/28 exploratory candidate cells, all failed the prespecified replicated-effect gate. Combined with the previous 3024-game study: 5712 games, no qualifying candidate. Equal-weight means across four map/seat cells (descriptive, not a significance test): ReserveBuilder +2.24, RiskAverse +1.49, CompactNetworks +1.33, NoUpgrades +0.50, NoTrades -0.19, Expansionist -1.20, OwnRoads -2.98 points. ReserveBuilder positive in all four cell means, OwnRoads negative in all four. Neither is confirmed; no promotion or strength label. NoTrades/NoUpgrades are not useful difficulty separators in this dataset.

Next package adds two opt-in skill trials: MinimumContracts keeps exactly the required minimum of available contracts while retaining smart subset scoring; BlindResources prefers legal hidden-deck draws when choosing a resource card, otherwise uses baseline selection. Each changes one toggle; ordinary Smart/Random behavior unchanged. The editor lab and analyzer support ten variants; real export fixture now covers 20 complete cells (140 games) plus limited/cancelled runs. Tests verify actual initial contract count and second-card decision, isolated toggles, reproducible paired reports and recorded-command replay/load.

New separate exploratory plan stage9-decisions-v1: Moscow/Paris, Standard, 2/5 seats, Standard/MinimumContracts/BlindResources, 12 blocks at 9400/10400/11400, 504 games per range, 1512 total. Prior plans unchanged. Dedicated opt-in CI seals and aggregates exact ranges with the same provenance pipeline; results remain exploratory. If effects are insufficient again, retain legacy difficulty and reconsider decision-policy design rather than indefinitely adjusting coefficients. Profile selection, persistence and UI rollout remain gated by evidence; no new gameplay options exposed. New tests and decision experiment pending CI. This branch is cumulative over #302; main remains unchanged until user authorizes integration.


### Stage 9 — decision experiment results and local personality rollout (2026-12-10)

PR #303 HEAD 045e5d845d54bf021f4a0eaf3ed926e1f92078e0: all four applicable workflows passed. Decision calibration run 48579055218, attempt 1, report artifact 16421628540, plan SHA-256 749a507e6e16d7d781f1845744eddc97b5f24b96e008128c45115b2ab863517b. All 1512 games completed; all four controls neutral; 0/8 exploratory candidate cells. Every alternative cell failed the replicated effect threshold. Descriptive mean score differences, challenger minus average opponent:

| Map / players | MinimumContracts | BlindResources |
| --- | ---: | ---: |
| Moscow / 2 | -6.833 | +0.472 |
| Moscow / 5 | -0.518 | -6.982 |
| Paris / 2 | -2.972 | -7.889 |
| Paris / 5 | -1.458 | -2.386 |

BlindResources in Moscow/5 had Holm-adjusted p=0.00056 but the middle seed range effect was -3.63, below the prespecified 5-point magnitude threshold, so it remains unconfirmed. Combined total across three studies: 7224 completed games; no qualifying candidate. Do not rank experimental strategies as easier/harder. Keep legacy Smart/Random levels; stop repeated tuning without a distinct design hypothesis.

Local competitive rollout: six optional Smart bot personalities are now strategic preferences, not rated skill tiers. Existing Balanced default is unchanged. Per-seat stable enum is serialized in GameSetup/SaveFile; missing or unknown IDs resolve to Balanced. The choice is applied by GameView on starting/resuming a game, only for local competitive Smart bot seats. Humans, Random bots, online, cooperative, Magnate, tutorial/practice and campaign ignore the stored style without destroying it. No network protocol or game-command format change. The new game menu keeps the existing bot-type and character buttons, adds a localized style button with explanation, and uses the existing gamepad focus/scroll infrastructure for the bounded player card. EN/RU only (currently supported catalogs). Preference changes persist through the existing start-game Save path and checkpoints; no claim of restoring bot RNG state after reload. Replay remains command-based.

Added regression coverage for settings/checkpoint round-trip, legacy/unknown IDs, eight exclusions, independent opponent styles, localized labels and focus eligibility. CI and physical/visual review of two/five seats, narrow displays, focus and language switching still required. Decision trials remain lab-only. Next: review the actual menu and gameplay in Unity, validate save/resume and controller on device, close stage 9 acceptance and move to next roadmap tasks. All changes remain in the cumulative PR, not main, until user approves merge.


### Stage 9 — local personality rollout verification

PR #304 exact HEAD bb4fac77e476ca3d6aed25a22ba6ce7f6802c948: Unity Edit Mode/Play Mode, Interface Editor, Main Menu visual regression guard and AI balance report validation all passed; prior three experiment workflows intentionally skipped. Code gate green, not a physical controller or visual acceptance. Main still unchanged at 6701649; the following cumulative branch includes the unmerged work. Manual review remains open (two/five seats, narrow displays, RU/EN, controller, checkpoint resume and onboarding book).

### Stage 10 — Magnate 2.0: traffic and production prototypes, first batch

The current Magnate has seven cargo kinds, road capacities, hub upgrades, contracts, simultaneous movement, an opening construction round, and deterministic seeded bot matches. Existing overload rule stops all trucks that reserved an over-capacity road. The first experiment adds PriorityAdmission as a separate opt-in policy: among intended road users reserve up to capacity in current round turn order, then by truck ID; oversized cargo retains exclusive reservation. Denied trucks receive the existing jam penalty, and the original road-traffic data remains intended load. No reallocation of unused downstream reservations; this is a conservative prototype rather than a real traffic simulation. Round reports distinguish intended versus actual crossings and snapshot capacity before next-round events.

The second opt-in experiment substitutes some regular cargo with a two-leg processing chain if a different hub and final non-hub destination each meet the five-piece topology distance threshold. Deliver the input to the processor; fragile output is released at the next round only, with the original chain ID and a new cargo ID. If the waiting queue is full or the game ends, count the unreleased output explicitly. No same-round second leg or recursive chain creation. Both legs use existing scoring, contracts and bot routing; no real manufacturing inventory, production time beyond the next round, or resource conversions outside this prototype. The substitution uses a deterministic cargo-ID condition and no additional random draws. Existing normal Magnate configuration is legacy traffic and chains off, without menu, save schema, scoring or network changes.

Balance Lab exposes both switches only for Magnate, CLI flags -balanceMagnateTraffic and -balanceMagnateProduction, with report totals (demand, actual crossings, overload road-rounds, jam/oversized stops, chain lifecycle). New Edit Mode cases exercise two capacity outcomes, successful/full-processor chain output, four combinations with repeat runs, and mode validation. A separate opt-in 64-game matrix compares legacy, priority admission, chains, and combined prototypes for Normal/Hard, 2/5 seats, requested seeds 12000–12003 (16 cells × 4 games). Node validator requires all cells and actual generated map IDs to match across variants, validates traffic and chain counts, and exports descriptive differences versus legacy plus raw report hash and commit/run provenance. Results remain pending CI; the four seeds are screening evidence, not confirmation.

Next: assess delivered cargo, congestion, score and chain-completion rates; test oversize/priority edge cases and backlog lifecycle as needed; evaluate fleet-upgrade and dynamic city prototypes separately. Keep ordinary rules unchanged until measured and manually accepted. Magnate persistence/replay architecture remains open; no new live save schema. Multimodal logistics is later work. Stage 9 manual acceptance and other historical external blockers are not waived.


### Stage 10 — first prototype results and fleet / production queue follow-up

PR #305 exact HEAD fc58e998882c33e80a3f43c4cd6016f8d7c7c269: six applicable CI checks passed (Unity Edit/Play, Interface Editor, Main Menu guard, AI report validation, Magnate matrix). User authorized merge; squash merge eba30550eb0999d97c4daea331b2803bc819e23a in main. Earlier cumulative PRs #299–304 closed as superseded, branches retained. Stage 9 physical/visual acceptance is still open.

Matrix stage10-magnate-prototype-v1, run 48611102798, attempt 1, summary artifact 16437215812, raw SHA-256 0db4b8d9b4299f9c7f692e34abecaf12aaa322d6079a2f2050ca910bb44df5a8. All 64 games completed; exact 16 cells validated. Equal-weight means across difficulty/seat cells, and pooled actual/intended traversal proportions:

| Variant | Deliveries/game | Jam stops (16 games) | Actual/intended |
|---|---:|---:|---:|
| Legacy | 31.25 | 791 | 73.7% |
| Priority admission | 39.3125 | 153 | 93.7% |
| Chains | 32.9375 | 832 | 72.0% |
| Priority + chains | 40.375 | 147 | 93.9% |

Priority admission alone improves mean deliveries by 25.8% and reduces jam stops by 80.7%. Normal/5 improves from 29.25 to 49.5 deliveries/game; all four cell means improve. Four requested seeds are only descriptive screening, not general proof. For combined chains, 85 started, 56 input deliveries, 41 outputs released, 39 completed, 15 discarded before release. Without priority, 79/43/32/25/11 respectively. Keep the existing default rules; investigate whether admission advantage replicates on new seeds and whether production output queue reduces losses.

Follow-up branch based on merged main: independent optional FIFO backlog for ready goods, first attempt next round, up to two further rounds before discard, no use of a waiting-cargo slot while pending, terminal accounting on game over. Counters distinguish deferred outputs (unique first deferrals), pending, released, discarded and completed. Invariant input deliveries = released + discarded + pending; pending zero at end. Existing chains-only discard policy stays available. A full production/inventory system remains deferred.

Fleet lab trial: one +1 movement-point upgrade per truck for four construction points, only during ordinary Build, current owner, empty and unplanned truck at a hub, not opening round. Bot considers one eligible purchase after ordinary road/hub investments if at least four rounds remain and two construction points stay reserved; choice is deterministic by waiting cargo count then truck ID. Upgraded movement, route estimate and planning load reflect bonus; cargo restrictions and road capacity unchanged. No new fleet class, UI or schema yet. Both switches default off and are editor/CLI-only (-balanceMagnateBacklog, -balanceMagnateFleet).

Follow-up test grid stage10-magnate-followup-v1: Normal/Hard × 2/5 players × 5 variants × requested seeds 13000–13007 = 160 games (20 cells). Interventions compare with their direct controls: priority vs legacy, chains vs priority, backlog vs priority+chains with immediate discard, fleet vs priority. Preserve per-seed deltas, exact generated map identities, lifecycle conservation and spending. Dedicated Node validator and eight synthetic regression tests; ordinary Edit Mode additions cover queue release/expiry, fleet authorization and real movement, determinism and mode validation. CI and fresh results pending. This is a separate exploratory comparison, not a balance-promotion gate. Next evaluate results, improve backlog/production and fleet if justified, then separately prototype dynamic city development and later multimodal transport; production UI/localization and Magnate save/replay architecture remain open. No manual gate waived.


### Stage 10 — follow-up evidence and specialization / district demand

PR #306 exact HEAD 8e295b29b1b637d1798e7eea197a81ce807f566a: Unity Edit/Play and dedicated follow-up matrix passed; previous prototype matrix intentionally skipped. Not merged as of this entry. New cumulative branch retains that tested implementation. Follow-up run 48623558263, attempt 1, artifact 16447430978, raw SHA-256 91e3b4839ce874e45abd3ac571261c972974c6192da8799b6f3f8ba1995f60e8. All 160 games / 20 cells completed.

| Variant (32 games each) | Deliveries/game | Jam stops | Input deliveries | Released | Completed chains | Discarded before release | Upgrades |
|---|---:|---:|---:|---:|---:|---:|---:|
| Legacy | 34.34375 | 1110 | 0 | 0 | 0 | 0 | 0 |
| Priority | 38.28125 | 292 | 0 | 0 | 0 | 0 | 0 |
| Chains | 40.03125 | 253 | 119 | 87 | 76 | 32 | 0 |
| Backlog | 40.40625 | 260 | 119 | 111 | 92 | 8 | 0 |
| Fleet | 38.375 | 264 | 0 | 0 | 0 | 0 | 99 |

Priority vs legacy +11.5% deliveries, -73.7% jam stops; positive delivery delta in 18/32 paired games, negative mean in Hard/2 (-1 delivery). Chains vs priority +4.6% deliveries. Backlog vs chains -75% discarded, 22 first deferrals, 16 more chains completed. Fleet vs priority +0.24% deliveries, 396 build points spent, no purchases in the two-player cells. Do not promote fleet upgrade or priority admission to production defaults based on these descriptive results. Use priority+chains+backlog as experimental control, fleet off.

New independent specialization prototype freezes the output recipe on the input when a processor is selected: airport -> perishable, station -> fragile, port -> heavy. Uses existing cargo value/normal speed/restrictions; intermediate inputs are not counted as district deliveries. Queue retains frozen type. Track released/completed output by cargo kind. Heavy output can require road investment; feasibility and expiry need evaluation.

New district demand prototype records completed deliveries to non-hub locations by district. Every three deliveries unlock one demand level, max two; growth takes effect at next round, weights 1/2/3 for eligible locations. No new topology, buildings, ownership changes, extra cargo slots or reward multipliers. Existing minimum distance and non-hub selection rules remain. Both experiments default off, editor/CLI only (-balanceMagnateSpecialized, -balanceMagnateDynamicDemand); specialization requires chains. Record growth levels, developed districts, deliveries to already developed districts.

96-game screening plan stage10-magnate-city-demand-v1: Normal/Hard x 2/5 players x four variants (control, specialized, dynamic demand, combined) x requested seeds 14000–14005. All cells use priority admission + chains + backlog, fleet off. Validate paired generated-map identity, recipe conservation, queue conservation, bounded demand and option isolation. 11 added regular Edit Mode cases and 11 synthetic Node validation cases; dedicated opt-in simulation test. Results pending. Next evaluate distribution/concentration and cargo-type delivery efficiency; actual production buildings/inventory and visual city development, new transport types, Magnate save/replay architecture and player-facing UI remain open. No manual gate waived.


### Stage 10 — scope revision and economy playtest (2026-12-11)

User decision: retain a board-game strategy with a uniform road fleet. Do not introduce individual vehicle upgrades, vehicle classes, rail, sea or air transport modes. Keep traffic admission, production chains, release queue, hub specialization, district demand, hub development and future visual city growth. Prior lab results are historical, not promotion criteria. #308 exact head dd3f2bc1152902c88d9f4cffd22a199f1754cfcd passed Edit/Play and 64-game mixed fleet matrix, but is superseded by this design decision. This branch is based on tested #307, excludes #308 implementation and retires the earlier paid-upgrade mechanics, editor/CLI switch and obsolete 160-game follow-up runner. Historical fleet option/counters retained solely for old report compatibility: true is rejected, counts stay zero. No vehicle changes in ordinary play.

Player-facing trial: New Game → Logistics Magnate → Try Magnate 2.0 (practice). Copies selected players and difficulty to a session-only setup, activates priority admission, chains, release backlog, specialized outputs and dynamic demand. Original new game and existing tutorial unchanged. No profile rewards, achievements, match statistics or club credit; no automatic continuation or save support. Trial marker, cargo list/detail annotations for both legs, output recipe, final destination, public pickup and delay, per-hub pending counts and district demand in location tooltip. Existing road and hub controls, one uniform truck class, no new actions. EN/RU presentation. 11 added setup-scope cases and one retired-option rejection; run normal Edit/Play CI. Actual visual usability, Deck navigation, translation review and balance await human testing. Development of actual building growth and full separate deterministic Magnate saves/replays is still open; do not activate economy preview by default or alter Classic persistence until acceptance.

Next: manually play the trial at Normal with 2–3 companies and inspect chains, queue behavior, dense roads and district demand; decide which rules are worth shipping. Implement deterministic command/state checkpoint architecture in a separate package (initial inputs, generator identity, command boundaries, RNG reconstruction or serializable RNG, full production queues, contracts, events, unique run ID, corruption and duplicate-reward guards). Physical development must be visual only until explicitly approved; no new transport mechanics. Update book/training only after preview rules are accepted.


### Stage 10 — deterministic command checkpoint foundation

PR #309 exact HEAD 4755ebb3751fd66abaa26d3444788646f4af5e69: four applicable workflows passed (Edit, Play, Main Menu guard, Interface Editor); old matrices intentionally skipped. Not merged as of this entry. The current cumulative branch adds opt-in command recording, versioned detached DTO, strict bounded replay validation, SHA-256 state comparison, original report run identity and continuation tests without new transport mechanics. See [checkpoint contract](MAGNATE_COMMAND_CHECKPOINT.md). 16 new test cases (three real bot continuation cases, recording parity, detached/rejected commands, ten malformed envelopes, direct mutation detection). CI pending; no player-facing save/load or disk format, separate bot RNG restore still open. Keep economy preview available for manual acceptance, then implement safe disk storage and application resume; visual growth remains separate. Do not merge superseded transport branches.


### Stage 10 — local Magnate storage foundation

#310 corrected head 7484e3c44eab711f8f89a50a8f84c15129a33736 passed all four applicable workflows. Immutable report ID is initialized only at construction (fresh for new game, original for restore); earlier failed guard preserved. Next package: resumable bot decision stream with original seed and tracked draws, owner-scoped bounded JSON envelope and payload integrity, validation by replay, separate atomic primary/backup, explicit archived recovery, rejection of foreign scope, divergent/rewound history and malformed data. 21 added NUnit cases. See [checkpoint contract](MAGNATE_COMMAND_CHECKPOINT.md). CI pending. Storage service is not yet attached to gameplay or menu; resume requires setup/profile binding, stable-boundary autosave and UI, exactly-once result protection and actual app reopen tests. No transport mechanics reintroduced. Ordinary and economy-preview gameplay unchanged; visual acceptance remains open.


### Stage 10 — player-facing preview save/resume

#311 corrected head c073942bfd343410460442d9bf0bdcdcf5518618 passed all five applicable workflows. Preview-only integration: profile-scoped slot dialog, explicit recovery/discard, scene-ready and round-boundary autosave, manual save/save-and-exit, best-effort stable suspend save, continuation with original city/commands/seed/bot RNG and seat configuration, skip already resolved animation, matched terminal cleanup. 15 additional scope/setup/storage tests. No rewards or ordinary-mode save changes. CI pending; full UI close/reopen and visual acceptance still required. Rewarded Magnate persistence, replay viewer, visual city growth, AI improvements and rulebook/training remain open. No transport complexity added. See [checkpoint contract](MAGNATE_COMMAND_CHECKPOINT.md).


### Stage 10 — visible district growth prototype

#312 corrected head ce7041b3ca96e689141b784341bb3ec592a057b1 passed all five applicable workflows. New package: two levels of district building height growth from existing demand, bounded procedural mesh ranges, unchanged footprints/roads/relief, no additional renderers, shape-encoded map/minimap badges with preview layer. Existing hub expansion remains intact. 17 Edit Mode cases plus one actual generated-city Play Mode smoke. CI pending. See [visual contract](MAGNATE_CITY_GROWTH.md). Same saved logical demand reconstructs visual growth; manual save/reopen, graphics/Deck acceptance and runtime measurement remain open. No individual vehicle upgrades/classes or multimodal transport. Next: manual economy/save/growth acceptance, targeted balance and interactive rulebook/training update; rewarded persistence remains behind exactly-once completion gate.


### Stage 10 — interactive economy rules and practice

#314 head 107e5744cb0282279dd69946e8f48f9de848c49f passed all six applicable workflows; matrices skipped. Added preview-specific full rules with correct priority admission and enabled economy examples, plus separate tutorial modal. Four resettable exercises cover road capacity, processor recipe and two-leg delivery, queue release/expiry, district demand. 20 Edit Mode cases + one Play Mode interaction smoke; CI pending. No new reward or save behavior. Legacy coach stays intact; fully guided playable preview tutorial, manual UI/save/growth acceptance, targeted balance and rewarded persistence remain open. See [lesson contract](MAGNATE_ECONOMY_LESSONS.md).


### Stage 10 — adaptive live economy mentor

#315 head a3d8aa75495e95b3a1f8d7717890dccf525c9600 passed all six applicable workflows. New preview-only live coach uses current phase, actual accepted opening construction/owned-truck planning, and public production/queue/demand/traffic observations. Nonblocking advice, existing HUD highlights, hide/reopen, direct interactive examples, no legacy tutorial/profile/save/reward changes. Fresh single-human auto-start, resumed/hotseat manual activation. 18 new Edit Mode cases; CI pending. Manual mentor/UI/save/growth acceptance remains open. Next: broaden paired-seed balance with recorded per-seat/rule diagnostics and compare ordinary versus final preview, followed by human acceptance before rollout; no transport complexity. See [lesson contract](MAGNATE_ECONOMY_LESSONS.md).


### Stage 10 — expanded paired economy balance

#316 head 598c7856c54eb833644870345fdf898fb8148cca passed all six applicable workflows. Prepared and scheduled dedicated CI on the experiment PR: 4 difficulties × 4 company counts × 2 rule sets × 64 shared seeds = 2048 games, four serial Unity shards, full independent validator and paired descriptive intervals. New opening-order/start-hub and infrastructure diagnostics, four ordinary regression cases and 16 Node contract cases. See [fixed plan](MAGNATE_EXPANDED_BALANCE.md). No gameplay or default tuning changes. Results pending; inspect validated artifacts before choosing changes. Human preview acceptance remains open.


### Stage 10 — verified expanded balance and order follow-up

#317 head 1e3e6bc9eb052e9a70f98730b22d68ea3c9f735c passed all seven applicable workflows, full 2048-game artifact verified against four raw SHA-256 hashes. Deliveries +17.5%, jam stops -74.8%, actual/intended traversal 82.55% -> 94.45%; all 16 stratum delivery and jam-stop intervals favor preview. Second opening rank has elevated descriptive shared win rates for 3/5 players in both rule sets. Keep economy rules unchanged; investigate score-based catch-up versus pure rotation with subsidy unchanged on 512 held-out games (16100–16131) across four difficulties. Lab-only option, three ordinary NUnit cases and 11 synthetic contract checks. Results pending, no gameplay default change. See [verified analysis](MAGNATE_EXPANDED_BALANCE.md). Manual UI/save/growth/mentor acceptance still open; proceed to Stage 11 once follow-up is evaluated and preview scope agreed.


### Stage 10 decision / Stage 11 — baseline terminal audit

#318 six ordinary workflows passed; held-out experiment workflow 48803894912 failed at optional diagnostics upload, not simulation. Four required shards recovered and independently checked: 512 completed games. Rotation changes second-rank share 48.05% -> 35.16% (3 companies), 28.91% -> 22.66% (5), but raises score spread in seven of eight strata and lowers five-company delivery counts. Retain catch-up ordering and economy preview; no repeat of simulation required solely for lost duplicate diagnostics. Manual preview acceptance/merge remain pending. See [held-out analysis](MAGNATE_EXPANDED_BALANCE.md).

Begin Stage 11: authoritative mission evaluation and terminal debrief (victory plus actual/target), 12 full actual campaign mission playthrough tests with replay parity and six additional Berlin/Paris co-op terminal tests across all difficulties. No changed targets, rewards, seeds or save format. CI pending; inspect logs for per-mission outcomes, then work on briefing, objective visibility and retry UX. See [Stage 11 baseline](STAGE11_COOP_CAMPAIGN.md).


### Stage 11 — campaign chapter selection and briefings

#319 head 73767055f4e026a856a4558579e5347ee6fe0de8 passed all six applicable workflows; Edit Mode 2534 passed / 0 failed / 7 ignored. All 12 missions legally ended, 8 passed objectives (4 competitive, 4 cooperative); all six Berlin/Paris difficulty samples won. Keep targets and difficulty unchanged. New package: chapter groups, progress bar and mission status, all 12 bilingual briefings with authoritative goals/start conditions, locked inspection without launch, revalidated active owner and slot, explicit confirmed recovery/discard even with unreadable primary or backup-only save. 17 new Edit Mode cases; CI pending. Manual layout/Deck and recovery acceptance required. Next live goal display and retry/next-mission navigation; optional medals and cooperative roles later. See [Stage 11](STAGE11_COOP_CAMPAIGN.md).

### Stage 11 — live campaign goals and result navigation

PR #320 at c103fe0 failed both Unity compiles before any tests ran due to a ProgressBar name collision. Explicit UI Toolkit type, live RU/EN victory requirement and mission counters, retry/next through guarded briefings, no replay while a win awaits saving. Eight result action cases and live/terminal comparisons in all 12 mission audits. No changes to scoring, objectives, unlock rules or save format. Pending CI and manual checks for narrow HUD, gamepad focus, recovery and chapter transitions.

### Integration of outstanding branches

#320 includes #306–307, #309–312 and #314–319. Conflict resolutions for the remaining five branches:
- #177: enable the local M02 V14 face trial under V13 via a toggle so the Scenario V2 asset indices stay stable.
- #214: keep the current expanded bank selector and existing two-motion batch exporter. Add saved Idle/Walk loading and hair/glasses preset without reverting newer wardrobe banks.
- #245: merge painted crosswalk diagnostics into the current navigation lifecycle. Traffic cancels the preview. No automatic replanning for a crossing.
- #308: retain #309's single truck type and no individual upgrades. Do not activate retired fleet experiments.
- #313: retain the subsequent #314 district growth implementation and tests. Do not stack two mesh modifications.

### Stage 11 — mixed teams and checkpoint acceptance

PR #322 at e9f9401 passed Edit Mode (2608 passed, 10 skipped), Play Mode (21 passed) and Interface Editor. Mixed-team comparison and recovery tests added in the next revision. Keep production presets unchanged. See [Stage 11](STAGE11_COOP_CAMPAIGN.md) for seed ranges, results and remaining manual acceptance. Network and cloud acceptance remains in Stage 12.

### Stage 12 — client recovery in a running session

Stage 11 baseline #322 at bc66d76 passed Edit Mode (2615 passed, 12 skipped), Play Mode (21 passed) and Interface Editor.

- Bound the wait for a lobby assignment to 15 seconds after hello. Check the assigned seat before joining. A joined client may wait in the lobby indefinitely.
- Verify overlapping commands and the accepted history prefix before continuing play. Keep the current game while requesting a consistent snapshot. Never resubmit the pending move automatically.
- NetSessionTests exercise loopback recovery. For transport acceptance, delay the host response, reconnect during a turn and compare both peers' histories after the next move. Repeat on LAN and Steam.
- Still pending — recovery after process restart and cloud acceptance.

### Stage 12 — rejoin after restarting the Windows client

PR #323 passed Edit Mode (2624 passed, 12 skipped) and Play Mode (21 passed).
On Windows the client remembers the key only after accepting the game start. Windows Credential Manager session persistence limits recovery to the same Windows logon. The target hashes the stable profile ID, active platform account and exact destination. Keys stay out of profile JSON, cloud data and saves. Missing owner IDs, unsupported platforms and denied writes retain in-process recovery only.

Manual acceptance on Windows with a second machine hosting:

1. Join a game, complete one turn and close the client. Keep the host running and let the bot take a turn.
2. Restart the client without Windows sign-out. Join with the same profile, account and address or lobby identifier. Check the original seat, bot removal and matching histories after one more move.
3. Repeat with a different profile and identical nickname. Verify that it cannot reclaim the seat. Repeat after Windows sign-out to check session expiry.
4. Repeat on Steam and UGS. A lobby code and a lobby ID are distinct destinations. Host restart, automatic discovery and cloud recovery are separate work.

### Stage 12 — cloud action acknowledgements

PR #324 passed Edit Mode (2629 passed, 12 skipped), Play Mode (21 passed) and Interface Editor. Cross-process Windows rejoin still needs manual acceptance.

- Send up to 500 distinct positive action IDs per request. Clear only explicitly acknowledged IDs from this batch that are absent from outstanding actions. A missing acknowledgement on a legacy server retains local receipts until the function is updated.
- Deploy player-sync before rolling out the updated client. No schema migration. Database errors while checking player status, recording receipts or retrieving actions must fail the request. Retry after a lost response must preserve the wallet and inventory.
- Run the player-sync Node tests with mocked storage. Staging acceptance still needs a real Steam ticket, an interrupted sync and a check of the next successful upload. This protocol does not resolve concurrent profile edits on different devices.

### Stage 12 — local replay records by rules

PR #325 passed Edit Mode (2633 passed, 12 skipped), Play Mode (21 passed) and social validation. No live function deployment.

- The local records list, ghost selection and replay retention now group by author, mode, exact map resource path, scenario and cooperative difficulty. Classic ignores the cooperative tier. The shared storage cap remains 60. Ties use date then replay ID.
- Upgrade older index entries from the replay start config, ignoring translated titles. Unreadable or mismatched legacy files cannot claim a standard score. The replay file format stays unchanged.
- Verify on the same map with standard and winter games, then switch cooperative tiers and restart the game. Check the local club rows, new game banner and replay opening.
- Cloud records still lack scenario metadata. Offer cloud ghosts only for the standard scenario and normal cooperative difficulty. Existing cloud scores may mix scenarios. Server-side record keys, official map eligibility, and concurrent cloud profile conflicts remain pending.

### Stage 12 — cloud replay records by rules

PR #326 passed Edit Mode (2638 passed, 12 skipped), Play Mode (21 passed) and social validation.

- Deploy the social function before releasing the updated client. New Classic and Co-op uploads use report_rules on the wire, so an older function cannot silently write them to the shared leaderboard. The persisted queue still uses report. Magnate is unchanged.
- Storage only — use rules1:<code>:<resource path> in the existing atomic record RPC. Code is 1 + 3 × scenario + cooperative tier (zero tier for Classic). The API returns the original resource path and ruleCode. Existing rows remain accessible by ID with code 0, labelled as legacy and excluded from automatic ghost matching. No data rewrite or schema migration.
- Five official resource paths, six scenarios, three cooperative tiers. Non-normal cooperative games have separate scores without weekly credit. This validates replay metadata, not the complete simulation. Update the server allowlist and tests when adding official maps.
- Staging acceptance — submit the same map on two tiers, retry, inspect friend and club titles, download both replays, check the selected banner and confirm legacy playback. No live deployment in this PR. Concurrent profile edits still need conflict handling.

### Stage 12 — prevent stale cloud profile uploads

PR #327 at 80bc744 passed Edit Mode (2641 passed, 12 skipped), Play Mode (21 passed) and social validation.

- The client persists a pending write ID before sending a Steam profile. The server conditionally updates the JSONB profile by its previous revision, or inserts a new row under the unique player ID. Concurrent writers get HTTP 409. A lost response can be retried with the same ID. Idle uploads retain the previous revision.
- A divergent unversioned save also enters conflict. Keep both copies, notify the player and pause automatic uploads for this account. No automatic wallet or inventory merge. Manual choice and recovery UI are pending, so do not roll this out to production yet.
- Coordinate function and client rollout. Older clients without write IDs receive 426. An old function cannot enforce conditional writes. No schema migration or live deployment in this PR.
- Before release, test the JSONB predicate against staging PostgreSQL with two devices, a dropped response, an existing legacy profile, and account switching. The mock handler tests do not establish database isolation.

### Stage 12 — profile conflict choice

PR #328 passed Edit Mode (2641 passed, 12 skipped), Play Mode (21 passed) and social validation.
The profile overview compares games, wins, influence and achievements. Both choices require confirmation. Before applying either choice the client writes a JSON backup of both profiles under persistentDataPath/profile-backups. Backups contain personal data and stay local. Keep the local Steam display identity, avatar path, campaign ID, onboarding and moderation state. No wallet addition or inventory merge.

Only verified Steam sessions may receive the matching verified remote profile. Legacy records without revisions receive a conditional revision stamp. Local replacement is fenced by the reviewed snapshot. Upload uses the reviewed cloud revision and returns to conflict if another writer wins. Cancel leaves sync paused.

Staging acceptance before rollout — exercise both choices and cancel, switch accounts during review, simulate disk failure and concurrent update, inspect backups and verify the next sync. No live deployment or schema changes.

### Stage 12 — comparing the outcomes of a profile choice

The Modes tab shows both exercises and the training match for each mode. The cloud choice keeps completed steps from this device. The device choice keeps its own progress. Check the warning before replacing cloud-only access or partially completed exercises. The existing per-mode prerequisites still apply.

The Mastery tab pairs changed roles in the same order on both sides. Compare games, wins, role metrics and goals, including different unlocks with identical totals. Unknown identifiers are counted without displaying their raw values. Reviewing or cancelling does not create character progress or award items.

The client reads the local backup of both versions back before replacing the active profile. An unreadable, incomplete or different copy stops the choice. Staging acceptance still requires two devices with the same Steam account, a changed cloud revision during review and a follow-up sync after each choice. Check cancellation, storage failure, English and Russian, narrow screens and controller navigation. No server schema or protocol changes.

### Stage 12 — comparing replay records within one board

Compare the best available result per player on the current device, friends or club tab. Require the exact resource path, mode, scenario and cooperative tier. A comparison needs two distinct players. Use cloud player IDs for identity, local author names for device records and plain text for display. Exclude unknown maps and missing rules. Paris and Berlin remain separate archives with no raid action.

Equal scores share a place. The gap to the leader and the next distinct score uses the full set available on that tab before search, local ownership filters or pagination. Wins only recomputes that set. The client makes no extra requests and never starts a replay or changes a score when comparing.

Check both languages, narrow screens, controller navigation, duplicate display names, a later page and a return to the selected record. Live acceptance still needs two Steam accounts and a refresh after switching accounts. No server or storage changes.

### Stage 12 — choosing a rival from the comparison

The comparison keeps the original result visible as a reference. Pick any other row, including players outside the current search or page. The shortcut chooses the next higher distinct score, a joint leader or the runner-up. The selected card shows the signed gap in words, match outcome, date and available seat count. Table navigation keeps the card in place.

Only a deliberate watch or raid action reads a replay. Both actions reuse the existing record screen, session checks and mode access. Archived maps stay watch-only. Replacing or closing a rival invalidates outstanding actions on that card. Late successes and failures must leave the new selection alone.

For live acceptance, test two Steam accounts with matching display names, a slow replay download, a change of rival before completion and a session switch. Verify that returning from playback preserves the search and restores focus when the originating card still exists. No backend changes.

### Stage 12 — keeping comparisons during a records refresh

Keep expanded comparisons, the standings page and the chosen rival in memory for each tab. Bind fresh records by cloud account or local author and exact board rules. Recalculate both ranks and the gap, show earlier values when they change and use the latest replay for the next deliberate action. A missing rival clears the selection. Automatic restoration never requests a replay or starts a raid.

Manual changes to search or filters clear the comparison for that tab. A different profile or Steam generation clears all comparisons. Membership changes clear the club view. No new profile data is stored.

Live acceptance still needs two Steam accounts. Improve a record while another player has the comparison open, then refresh during playback, check focus on return and verify a membership change clears old controls. Test identical display names and a delayed response for the superseded replay.

### Stage 12 — wallet history and cloud conflict validation

When a verified Steam profile differs from this device, the wallet tab compares both balances, lifetime earnings and the saved transaction histories. Entries match one for one by time, source, signed amount and note. Show only unmatched entries, newest first. Show localized sources and validated dates without exposing raw notes. Each history covers at most 400 recent entries, so the comparison cannot reconstruct the balance. Confirming a choice keeps that copy's wallet and history.

The client checks the conflict envelope, required counters, receipts and nested lists before offering either choice. Values supplied by the server must survive a round trip through the profile serializer. Unknown fields or incompatible data stop the replacement to avoid losing progress. Older optional fields may be absent. There is no change to the server or save format.

For staging, create a conflict on two devices with the same Steam account, equal balances and different purchases. Check both choices, the warning and cancellation. Verify the backup and the next sync. Confirm that a partial conflict response leaves the device copy intact.

### Stage 12 — recheck a cloud conflict before choosing a copy

The profile comparison can request an up-to-date snapshot while automatic upload is paused. The client sends a Steam ticket and claimed account with the review action. It sends no profile, revision or admin receipts. Checking dismisses any unconfirmed choice and prevents applying either version during the request. The player can still browse the comparison.

Only a verified owner can read a matching verified profile with a committed revision. The read path never stamps legacy records, updates last seen, processes actions or writes to storage. The client validates the snapshot, rejects inconsistent data with the same revision and uses the existing timeout and session guards. A changed snapshot reopens the selected comparison tab with fresh data. Failure leaves the previous comparison available. A subsequent write still uses the normal revision check.

Deploy the updated player-sync function before rolling out this control. A pre-review server returning 426 leaves the old comparison in place. No schema change or live deployment in this batch.

For staging, create a conflict on two devices with the same account. Select a comparison tab and open confirmation. Save on the second device, recheck on the first and confirm that the old choice is gone. Check an unchanged revision, ticket timeout, account switch during HTTP and another save before final upload. Verify that only an explicit final choice makes a backup and that a newer revision still causes a conflict.

### Stage 12 — validate uploads and confirm stored actions

The player-sync function checks the Steam owner, progress counters, inventory lists, action IDs, wallet entries and character records before writing. A missing balance cannot become an implicit zero. A valid zero is still accepted.

Unity checks the same character records, cosmetic lists and history on both conflict and review reads. Missing optional fields in older saves remain valid. Signed wallet entries and character metrics are preserved.

A repeated revision can include local changes that never reached the server. Confirm only requested action IDs in the committed profile. The client keeps outstanding receipts, skips rewards it has already applied and uploads the newer state under a fresh revision.

Deploy the updated player-sync function to staging alongside the client. No schema change or live deployment in this batch. With two Steam clients, interrupt a reply after the server saves a profile, retry with a new receipt and verify the wallet changes once. Check rejection of partial saves, account switching and a concurrent save from the second device.

### Stage 12 — Russian hosting and operator console

Prepare a separate Russian staging deployment of self-hosted Supabase and a matching test client. The offline packager, runbook, demo console and SQL rehearsal are in [Server/operations](../Server/operations/README.md). Production endpoint and saved data stay unchanged.

The operator console covers synced profiles, queued adjustments, bans, messages and per-player match submissions across all three modes. Enable MATCH_JOURNAL only after migrating. Preserve original scores, record administrator decisions separately and require reasons. This journal starts at activation and cannot reconstruct unreported local games.

Next gates: provision the isolated Russian host, test backup restoration and Steam sign-in, exercise two-device conflicts and admin delivery, restrict legacy write paths, and define retention. Verify replay-backed moderation and weekly goal changes with real clients. Rehearse a write freeze, data parity checks and rollback before any cutover.

### Stage 12 — live Steam tables on the isolated deployment

The staging package enables a separate client observer and LIVE_SEATS on the social function. The default game build does not send presence. The admin console groups visible participants by match in Classic and Coop. Clients send seat metadata every 30 seconds. The server hides silent connections after 90 seconds, ignores stale sequence numbers and separates reconnects. Presence does not establish a result or authorize rewards.

Run the read-only database preflight after migration. Acceptance still needs a Russian host and two real Steam clients. Confirm reconnect, account changes, abrupt host shutdown and eventual cleanup. Decide player notice, retention and scheduled removal before a wider rollout.

### Stage 12 — reversible moderation of recorded results

The sixth migration adds a private pool of validated replays for journal-enabled Classic and Coop boards. A separate confirmation after exclusion or appeal recalculates the best eligible replay and reverses or restores the original club contribution, including the weekly completion threshold. The server verifies the preview again in the transaction and records both states. Manually entered scores cannot stand in for replay data. Magnate only has club reconciliation. Existing cosmetics, player statistics and balances stay intact.

Staging gates include replay playback after fallback, retained receipts on retries, disk budgeting and retention for the private pool, and preventing old ingestion paths from bypassing decisions during rollback. Local SQL and browser tests do not replace these checks.

### Stage 12 — rehearse database recovery

The staging kit includes a read-only snapshot and an offline comparison in the operator console and CLI. CI restores a synthetic PostgreSQL dump into a second database, repeats the permissions check, compares 13 durable tables and two identity sequences, then changes a balance and a sequence to verify rejection. Temporary seats are discarded. Auth, provider configuration, external storage and production traffic are outside this rehearsal.

Before cutover, measure restore time and temporary disk usage on a representative anonymized copy. Verify Auth mapping, login, pending actions, accepted and excluded replays in Unity, and a rollback drill with writes paused. Do not switch clients on a comparison alone.

### Stage 12 — delivery status and legacy operator access

Migration seven closes direct client edits to profiles and the delivery queue. The console lists pending, saved and acknowledged assignments across players and links them to the audit trail. The 24-hour filter is advisory. Before confirming an assignment the database checks its numeric receipt in the current player's saved profile. A receipt records protocol progress, not the validity of game rewards.

The restore drill exercises a pending assignment and rolls the fixture back before comparing the restored snapshot again. Unity tests cover a local restart and a failed confirmation save for all five assignment kinds. On the isolated host, verify the existing sync endpoint with the narrowed database grants, two Steam clients, interrupted connectivity, pending deliveries after restore and operator access before retiring the legacy console.

### Stage 12 — two-device delivery conflicts

Migration eight and SYNC_FINISH=1 enable a final revision check on the isolated player-sync endpoint. After the conditional upload, a single transaction locks the player, compares the committed revision, confirms matching receipts and returns a bounded queue. If another device has already written a new version, the client gets a comparison instead of a stale delivery. Failed finalization can be retried under the existing revision.

The Unity comparison shows receipts unique to each version on Progress and Wallet. A choice that omits receipts carries a warning. A missing receipt alone does not establish a lost reward. No receipt sets, inventories or balances are merged.

The restore suite validates both commit and rollback with two concurrent PostgreSQL sessions. The remaining staging gates include two actual Steam clients, interrupted sync, failover timing and a rollback drill on an isolated Russian host. See the [operator checklist](../Server/operations/README.md).

### Stage 12 — write pause, cutover and return rehearsal

Migration nine installs owner-only pause and resume tools. A pause puts statement triggers on 13 durable tables and transient seats. Restoring the complete dump copies the pause to the target. The operator console and CLI distinguish a data comparison, a cutover with a shared pause, and a return after the new server has been paused again. They never enable writes. Existing v1 reports remain usable for data comparison.

The disposable drill checks blocked writes, wrong database and stale resume IDs, a return without changes and recovery after a new wallet adjustment. Live gates remain host and route verification, external services, sequence and background job controls, a timed drill on representative anonymized data and testing two Steam clients. Follow the [operator checklist](../Server/operations/README.md) before any deployment.

### Stage 12 — staging diagnostics and operator write checks

The tenth migration adds an administrator-only status read. The console checks the pause before sending a change or applying a match review. A pause or an unknown state stops submission. Database triggers remain authoritative. The new status page links active players, pending deliveries and deliveries waiting at least 24 hours to their respective lists.

The prepared console and the Node checker probe both game routes with a public kit marker. They detect routing and configuration mismatches without sending operator credentials or starting a game. The marker cannot verify the deployed code, actual Steam login, database connectivity of either function or hosting location. The remaining gates include an isolated Russian host, two Steam clients and a timed failover drill. See the [operator checklist](../Server/operations/README.md).

### Stage 12 — ViaTopia and isolated staging clients

ViaTopia uses the selected pixel wordmark on the home screen and HUD. The Unity project, Windows executable, depot validation and operator console use the new title. Preserve the existing company, resource paths, Steam identity, save names and reconnect scope for regular players. Confirm an upgrade with a real Windows profile, an interrupted match and Steam Cloud before publishing. Update the Steamworks display name and launch path separately.

Both Unity overlays contain the public kit marker. A staging client requires matching markers and its own company and product settings before startup. A production depot must exclude legacy and staging binaries. Follow the [operator checklist](../Server/operations/README.md) for a two-device test on the isolated Russian host. Host provisioning, timed failover and live cutover remain pending.

### Stage 12 — timed database drills

The disposable PostgreSQL workflow now measures cutover, a direct return without writes and recovery after a wallet change. The direct return actually resumes the original writer under its own pause while the target remains frozen. The workflow saves only phase timings and dump sizes with the report metadata in the viatopia-drill artifact.

Open the [operator stopwatch](../Server/operations/drill.html) from Transfer to inspect the fixture report or time a manual rehearsal offline. When reconciliation rules out a direct return, the operator can move to recovery without restarting the clock. See the [operator checklist](../Server/operations/README.md). Local fixture timings do not establish production downtime. Pending acceptance includes the isolated Russian host with representative anonymized data, two real Steam clients, route changes and end-to-end availability during recovery.

### Stage 12 — verify the staging database behind each route

Migration eleven adds an owner-managed database binding and two read-only RPCs. The packaged console checks its own binding before opening profiles and before edits. Both edge functions validate the kit header, required settings and their database marker before handling a staging player's request. Ordinary builds omit the header. Steam verification still applies.

The offline kit includes the binding script and shared edge dependency. The disposable drill checks stale rotations, role restrictions, session overrides and a separate binding after restoring each database. Follow the [operator instructions](../Server/operations/README.md) to deploy the same kit versions together. A marker is public and does not identify a physical host or fence writes. Live checks still require an isolated Russian host, representative data, two real Steam clients and timed route changes.

### Stage 12 — local players without Steam

Migration twelve and GUEST_PROFILES=1 allow the primary local profile to opt into a small, read-only snapshot in the operator console. The public guest ID comes from a random device credential. It does not depend on the nickname, the Steam ID or the local statistics ID. Guest summaries intentionally have no inventory, cloud restore, social privileges or administrative delivery queue. The regular Steam authentication flow remains separate.

The disposable database drill includes guest rows across restore, pause, cutover and recovery. Verify consent, name collisions, guest search, offline retry and revocation of future updates on two real devices. Configure gateway rate limits, disable body logging and define retention before exposing the service. See the [operator guide](../Server/operations/README.md).

### Stage 12 — standalone Windows dispatcher

The [x64 desktop app](../Server/operations/desktop/README.md) hosts the same embedded console and stopwatch in separate WebView2 windows. The Windows build workflow publishes only the offline demo. Build a separate copy for each prepared kit and check its login, gateway CORS and data on the isolated deployment. Signed distribution is still pending.

### Stage 12 — Guest summary recovery

- Schema 13 adds conditional guest updates and an accepted revision counter. After the first versioned upload, older clients cannot overwrite that guest.
- Unity retains pending requests across restarts, retries lost acknowledgements and pauses on a conflict until the player confirms a replacement. This only publishes the optional guest summary.
- Before a replacement, a read-only comparison shows the nickname, influence, matches and wins on each side. Confirmation is bound to the reviewed revision. A second change pauses uploads again.
- The dispatcher distinguishes upgraded guests from those still using unversioned uploads. See Server/operations/README.md for rollout and recovery checks.
- Pending on the target Russian staging environment: deploy the matching kit and verify recovery on two devices, including a second conflict during confirmation.

### Stage 12 — Guest diagnostics and rehearsal

- The dispatcher and packaged CLI check the guest comparison route with a fresh random credential after verifying the player service binding. The support report contains only check codes, format, demo flag and timestamp.
- The explicit staging drill creates one synthetic QA ViaTopia profile per run. It exercises retries and conflicting updates by two logical clients on one credential. It never uses an existing player key.
- The disposable database job runs this drill through the game handlers and a local PostgreSQL adapter. Real gateway, WebView2 sign-in, two Unity devices and Russian hosting acceptance remain pending. See [the operator guide](../Server/operations/README.md).

### Stage 12 — Repeatable staging updates

- New kits still isolate the guest identity. For the same deployment, an explicit update keeps the existing origin and stage ID across public key rotation. Legacy kits from PR #501 have a separate import path.
- Offline verification rebuilds the expected files from the checkout. The desktop packager enforces it. The comparison command lists affected components and flags changed migration history without disclosing connection details.
- The dispatcher and CLI compare each packaged function's build label, including its local dependencies. On a mismatched player route, the guest read probe is skipped. These labels detect deployment mistakes and cannot attest to the running code.
- Pending on the Russian staging environment: compare the previous and updated kits, verify both routes through the gateway, then confirm continuity of an opted-in guest and a paused conflict on two Unity devices.

### Stage 12 — Compare Unity and dispatcher diagnostics

- Both Unity overlays now carry a common build stamp and the two expected route versions. A mixed pair prevents startup, including updates that keep the same stage ID. The offline --verify-unity command checks six source files in a separate Unity checkout.
- The staging account page can check both services on demand without sending profile data. The dispatcher compares a short build and status code locally and identifies differences for each route. Retail builds do not show the card.
- Pending on the target Russian deployment: check both clients through the actual gateway, compare codes, then confirm the same guest and conflict state across a kit update. This diagnostic does not test the live write path.

### Stage 12 — Read-only guest verification and dispatcher snapshots

- Unity keeps the last acknowledged revision and payload fingerprint per guest. Unchanged saves, restarts and periodic checks use guest_review. Account also offers manual verification. Pending retries take priority and newer local progress remains queued.
- The dispatcher can pin a guest in memory, reload by exact ID and highlight changes or an unexpected counter reset. The last write is distinct from a successful read. Kit comparisons now cover the required Unity runtime sources outside the overlay.
- The local handler/PostgreSQL rehearsal checks that periodic and restart reads preserve the stored row. Still pending on the target Russian staging environment — compare matching builds, verify two real Unity clients, offline progress, concurrent edits and recovery using a disposable guest.

### Stage 14 experiment — daily match v1

PR #329 passed Edit Mode (2644 passed, 12 skipped), Play Mode (21 passed), interface and server checks. Stage 12 still needs device and staging acceptance.

The campaign page offers a daily competitive practice match. UTC date selects one of five official maps, a fixed deal and two seeded Smart bots. Retries from the result screen retain the launch date. No checkpoint, ordinary profile rewards, campaign medals, club credit or cloud leaderboard. The local best is kept per owner and UTC date, including negative scores. This is separate from the existing reward task.

Check the campaign card, result and retry on desktop and Deck. Keep an existing ordinary save and campaign checkpoint, finish a daily match, restart and verify both saves plus the daily best. The local clock and score are unverified. Any future online leaderboard needs independent server verification.
