// Keep the existing atomic (player, mode, map_path) RPC. The scoped path is
// private to storage; Unity and replay fingerprints always use the resource path.
const cities = ["moscow", "amsterdam", "chongqing", "paris", "berlin"];
const maps = new Set(cities.map(city => "CityHighways/Maps/" + city));
const prefix = "rules1:";
const valid = (mode, code) => Number.isInteger(code) && code >= 1 && code <= 18 &&
  (mode === "coop" || (mode === "classic" && (code - 1) % 3 === 0));

export function recordScope(replay) {
  const config = replay?.start?.config;
  if (!maps.has(replay?.mapPath) || !config || typeof config !== "object" || Array.isArray(config))
    throw new Error("invalid replay report: official map or rules");
  const scenario = config.Scenario;
  const tier = replay.mode === "coop" ? config.CoopDifficulty : 0;
  if (!Number.isInteger(scenario) || scenario < 0 || scenario > 5 ||
      !Number.isInteger(tier) || tier < 0 || tier > 2)
    throw new Error("invalid replay report: scenario or difficulty");
  const ruleCode = 1 + scenario * 3 + tier;
  if (!valid(replay.mode, ruleCode)) throw new Error("invalid replay report: mode");
  return { path: prefix + ruleCode + ":" + replay.mapPath, tier };
}

export function recordMetadata(mode, path) {
  if (typeof path === "string" && path.startsWith(prefix)) {
    const [, code, map, extra] = path.split(":");
    if (extra === undefined && maps.has(map) && String(Number(code)) === code && valid(mode, Number(code)))
      return { mapPath: map, ruleCode: Number(code) };
  }
  return { mapPath: path, ruleCode: 0 };
}

export function recordPaths(map, mode) {
  const paths = [map];
  if (maps.has(map)) {
    for (let code = 1; code <= 18; code++)
      if (valid(mode || "coop", code)) paths.push(prefix + code + ":" + map);
  }
  return paths;
}
