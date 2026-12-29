# Archived boards — Paris and Berlin

New local and hosted games and daily challenges use Moscow, Amsterdam and Chongqing. Old preferences for either retired board now select Moscow. The 12 campaign missions already use only the three active boards. No mission IDs, unlocks or progress files changed.

Keep both original resource paths for saved games, replays, returning guests and reproducible balance experiments. The Paris pixel renderer and its map controls have been removed.

Two schematic, hand-named classic boards generated deterministically by Tools~/build_additional_cities.mjs. Not geographic maps. Париж: 42 locations, 79 roads (7 bridges), 48 contracts, 7 goals. Берлин: 42 locations, 79 roads (7 bridges), 48 contracts, 7 goals.

Generator checks road crossings, clearance from unrelated nodes, river crossings/material, dry nodes, open network and each independently opened expansion.

Regenerate with `node Assets/CityHighways/Tools~/build_additional_cities.mjs`; verify committed maps with the same command plus `--check`. Shared legacy place names keep existing translations.
