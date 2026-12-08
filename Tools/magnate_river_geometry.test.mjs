import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";

const source = p => readFileSync(new URL("../" + p, import.meta.url), "utf8");
const policy = source("Assets/CityHighways/Core/CityRiverPolyline.cs");
const generator = source("Assets/CityHighways/Core/Logistics/CityGenerator.cs");
const scene = source("Assets/CityHighways/Presentation/City3D/City3DScene.cs");
const hubs = source("Assets/CityHighways/Presentation/City3D/HubPlacement.cs");
const relief = source("Assets/CityHighways/Presentation/City3D/Relief.cs");
const planner = source("Assets/CityHighways/Presentation/City3D/CityPlanner.cs");
const policyTests = source("Assets/CityHighways/Tests/CityRiverPolylineTests.cs");
const alignmentTests = source("Assets/CityHighways/Tests/Magnate3DRiverAlignmentTests.cs");
const formerTests = source("Assets/CityHighways/Tests/MagnateGeneratorTests.cs");
const workflow = source(".github/workflows/magnate-river-validation.yml");

test("Плотность точек русла проверяется в масштабе поля 1400 × 780", () => {
  assert.match(policy, /MapWidth = 1400f/);
  assert.match(policy, /MapHeight = 780f/);
  assert.match(policy, /DenseMaxStepPixels = 45f/);
  assert.match(policy, /DenseMinimumPoints = 20/);
  assert.match(policy, /public static bool IsAlreadySmoothed\(IReadOnlyList<MapPoint> river\)/);
});

test("Редкое, разорванное или некорректное русло требует обработки", () => {
  assert.match(policy, /river\.Count < DenseMinimumPoints/);
  assert.match(policy, /squared > maxStep2/);
  assert.match(policy, /float\.IsNaN\(a\.X\)/);
  assert.match(policy, /float\.IsInfinity\(b\.Y\)/);
  assert.match(policyTests, /DenseCountCannotMaskAnUnexpectedLongGap/);
  assert.match(policyTests, /DegenerateOrMalformedPathIsNotSafeToClassifyAsPreSmoothed/);
});

test("Генератор сохраняет в карте все точки сглаженного русла", () => {
  assert.match(generator, /var lines = rivers\.Select\(r => Smooth\(r\)\)\.ToList\(\)/);
  assert.match(generator, /map\.SetExtras\(lines\.Select/);
});

test("Проверка воды использует сохранённое сглаженное русло", () => {
  const check = generator.slice(generator.indexOf("public static List<string> CheckWater("),
    generator.indexOf("// ================================================================== Геометрия"));
  assert.match(check, /CityRiverPolyline\.IsAlreadySmoothed\(r\) \? points : Smooth\(points\)/);
  assert.match(check, /foreach \(var location in map\.Locations\)/);
  assert.match(check, /if \(d < WaterHalfWidth \+ 10f\)/);
});

test("В 3D вода следует сохранённому сглаженному руслу", () => {
  const prepare = scene.slice(scene.indexOf("void PrepareRiverLines()"),
    scene.indexOf("const float JoinDepth"));
  assert.match(prepare, /bool preSmoothed = CityRiverPolyline\.IsAlreadySmoothed\(line\)/);
  assert.match(prepare, /var smooth = preSmoothed \? raw : Smooth\(raw, 5\)/);
  assert.match(prepare, /minStep = preSmoothed \? 0\.00001f : MinRiverStep/);
});

test("Реки с редкими точками на ручных картах сглаживаются как прежде", () => {
  assert.match(scene, /const float MinRiverStep = 0\.15f/);
  assert.match(scene, /var smooth = preSmoothed \? raw : Smooth\(raw, 5\)/);
  assert.match(policyTests, /SparseAuthoredMapMustKeepLegacySmoothing/);
  assert.match(policyTests, /ExistingSparseCityRiversAreStillIdentifiedAsHandAuthored/);
});

test("Русло продолжается за краем карты после подготовки линии", () => {
  const prepare = scene.slice(scene.indexOf("void PrepareRiverLines()"),
    scene.indexOf("const float JoinDepth"));
  const smoothing = prepare.indexOf("var smooth = preSmoothed ? raw : Smooth(raw, 5)");
  const extension = prepare.indexOf("smooth.Insert(0,");
  assert.ok(smoothing >= 0 && extension > smoothing);
  assert.match(prepare, /startAtEdge \? 30f : half \* 0\.6f/);
});

test("Расстановка хабов и проверка отступов используют одно русло", () => {
  assert.match(hubs, /foreach \(var line in map\.Rivers\)/);
  assert.match(hubs, /river\.Add\(\(World\(line\[i\]\.X, line\[i\]\.Y\), World\(line\[i \+ 1\]\.X, line\[i \+ 1\]\.Y\)\)\)/);
  assert.match(scene, /HubPlacement\.Plan\(_map, _hubSites, RiverWidth \/ 2f \+ BankWidth, _riverLines\)/);
  assert.match(hubs, /preparedRivers \?\? City3DScene\.PreparedRiverLines\(map\)/);
});

test("Планировщик размещает здания с отступом от реки", () => {
  assert.match(planner, /Nearest\(p, river\) < 24f/);
  assert.match(planner, /NearHub\(p\)/);
});

test("Рельеф строит речную долину по итоговой линии воды в 3D", () => {
  assert.match(scene, /new ReliefField\(_map, _riverLines,/);
  assert.match(relief, /foreach \(var line in riverLines\)/);
});

test("Регрессионные тесты охватывают вокзалы, хабы и несколько seed", () => {
  assert.match(policyTests, /MagnateRiversAreAlreadyDenseAndPassWaterChecks/);
  assert.match(alignmentTests, /GeneratedHubSitesRemainOutsideSavedRiverFootprint/);
  assert.match(alignmentTests, /StationMarkersAreDryOnSaved3DWorldLine/);
  assert.match(formerTests, /WaterCheck_FindsStationInRiver/);
});

test("CI запускает проверку при изменениях генератора, воды в 3D и правил сглаживания", () => {
  for (const file of ["CityRiverPolyline.cs", "CityGenerator.cs",
      "City3DScene.cs", "Magnate3DRiverAlignmentTests.cs",
      "CityRiverPolylineTests.cs", "magnate_river_geometry.test.mjs"]) {
    assert.ok(workflow.split(file).length - 1 >= 2, file);
  }
});

test("При расстановке хабов приоритет получают площадки целиком на суше", () => {
  assert.match(hubs, /bool bestIsDry = false/);
  assert.match(hubs, /bool dry = riverGap >= 0\.015f/);
  assert.match(hubs, /if \(bestIsDry && !dry\) continue/);
  assert.match(hubs, /if \(dry && !bestIsDry\)/);
  assert.match(hubs, /float gap = SegmentDistance\(site, a, b\) - riverHalf/);
  assert.match(hubs, /riverGap = Mathf\.Min\(riverGap, gap\)/);
});
