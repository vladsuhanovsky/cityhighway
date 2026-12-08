using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    /// <summary>
    /// Shared 3D planner regression coverage for procedural Logistic Magnate cities.
    /// The 3D rendering optimizations must not depend on fixed map names or one seed.
    /// </summary>
    public sealed class Magnate3DCompatibilityTests
    {
        [TestCase(1)]
        [TestCase(42)]
        [TestCase(2026)]
        public void GeneratedMagnateCityBuilds3DPlanAtEveryQuality(int seed)
        {
            var city = CityGenerator.Generate(seed);
            Assert.IsNotNull(city.Map);
            Assert.IsNotEmpty(city.Map.Name);

            foreach (float density in new[] { 0.55f, 0.8f, 1f })
            {
                var plan = CityPlanner.Build(city.Map, density);
                Assert.IsNotNull(plan, "seed " + seed + ", density " + density);
                Assert.IsTrue(plan.Buildings.Count > 0,
                    "No 3D buildings for seed " + seed + ", density " + density);
                Assert.IsTrue(plan.Trees.Count > 0,
                    "No 3D trees for seed " + seed + ", density " + density);
                Assert.AreEqual(plan.Buildings.Count,
                    plan.Buildings.Select(CityProceduralReplacementResolver.BuildingId).Distinct().Count(),
                    "Duplicate building stable IDs for seed " + seed);
                Assert.AreEqual(plan.Trees.Count,
                    plan.Trees.Select(CityProceduralReplacementResolver.TreeId).Distinct().Count(),
                    "Duplicate tree stable IDs for seed " + seed);
            }
        }

        [Test]
        public void FlatVisualPlanningIsDeterministicAndDoesNotMutateDiagnostic()
        {
            var report = CitySeedDiagnostics.Run(42);
            Assert.IsTrue(report.Passed,string.Join("; ",report.issues));
            string before = CitySeedDiagnostics.LayoutJson(report);
            bool relief = Relief.Active;
            var baseline = CitySeedDiagnostics.BuildFlatVisualPlan(report);
            var repeat = CitySeedDiagnostics.BuildFlatVisualPlan(report);
            CollectionAssert.AreEqual(baseline.Buildings,repeat.Buildings);
            CollectionAssert.AreEqual(baseline.Footprints,repeat.Footprints);
            CollectionAssert.AreEqual(baseline.Trees,repeat.Trees);
            var sparse = CitySeedDiagnostics.BuildFlatVisualPlan(report,buildingDensity:.5f);
            Assert.Greater(sparse.Buildings.Count,0);
            Assert.Less(sparse.Buildings.Count,baseline.Buildings.Count);
            var ids = baseline.Buildings.Select(CityProceduralReplacementResolver.BuildingId).ToHashSet();
            Assert.IsTrue(sparse.Buildings.All(b=>ids.Contains(CityProceduralReplacementResolver.BuildingId(b))));
            // Outskirts villages are intentionally excluded from terrain shadow footprints.
            var districtBuildings = sparse.Buildings.Where(b=>b.District != null).ToArray();
            Assert.Greater(sparse.Buildings.Count,districtBuildings.Length);
            Assert.AreEqual(districtBuildings.Length,sparse.Footprints.Count);
            for (int i = 0; i < districtBuildings.Length; i++)
            {
                var b = districtBuildings[i];
                var footprint = sparse.Footprints[i];
                Assert.AreEqual(b.Center.x / CityPlanner.FieldW,footprint.x,1e-6f);
                Assert.AreEqual(b.Center.y / CityPlanner.FieldH,footprint.y,1e-6f);
                Assert.Greater(footprint.z,0f);
                Assert.Greater(footprint.w,0f);
            }
            Assert.AreEqual(before,CitySeedDiagnostics.LayoutJson(report));
            Assert.AreEqual(relief,Relief.Active);
        }

        [Test]
        public void HeightAndIndustrialDensityAffectOnlyIntendedBuildingGroups()
        {
            var report = CitySeedDiagnostics.Run(42);
            var original = CitySeedDiagnostics.BuildFlatVisualPlan(report);
            var changed = CitySeedDiagnostics.BuildFlatVisualPlan(report,centerHeight:1.25f,
                residentialHeight:.75f,industrialDensity:.5f);
            var before = original.Buildings.ToDictionary(CityProceduralReplacementResolver.BuildingId);
            int center = 0, regular = 0;
            foreach (var b in changed.Buildings)
            {
                if (!before.TryGetValue(CityProceduralReplacementResolver.BuildingId(b),out var a)) continue;
                float multiplier = a.District == "center" ? 1.25f :
                    a.District == null || a.District == "port" || a.District == "airports" ? 1f : .75f;
                Assert.AreEqual(a.Height*multiplier,b.Height,1e-6f);
                Assert.AreEqual(a.Center,b.Center);
                Assert.AreEqual(a.Width,b.Width);
                Assert.AreEqual(a.Depth,b.Depth);
                if (a.District == "center") center++;
                else if (multiplier == .75f) regular++;
            }
            Assert.Greater(center,0);
            Assert.Greater(regular,0);
            var originalOutskirts = original.Buildings.Where(b=>b.District == null).ToArray();
            Assert.IsNotEmpty(originalOutskirts);
            CollectionAssert.AreEqual(originalOutskirts,changed.Buildings.Where(b=>b.District == null));
            Assert.LessOrEqual(changed.Buildings.Count(b=>b.District=="port"),
                original.Buildings.Count(b=>b.District=="port"));
            CollectionAssert.AreEqual(original.Buildings.Where(b=>b.District=="airports"),
                changed.Buildings.Where(b=>b.District=="airports"));
        }

        [Test]
        public void MagnateTutorialCityBuildsShared3DPlan()
        {
            var tutorial = CityGenerator.GenerateTutorial();
            var plan = CityPlanner.Build(tutorial.Map, 0.8f);
            Assert.IsNotNull(plan);
            Assert.IsTrue(plan.Buildings.Count > 0);
            Assert.IsTrue(plan.Trees.Count > 0);
        }
    }
}
