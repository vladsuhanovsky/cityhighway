using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using Obstacle = CityHighways.Presentation.CityPedestrianConnectorAudit.Obstacle;

namespace CityHighways.Tests
{
    public sealed class CityPedestrianObstacleSnapshotTests
    {
        [TestCase(0f)]
        [TestCase(37f)]
        [TestCase(-90f)]
        [TestCase(179f)]
        public void RotatedFootprintIncludesClearance(float yaw)
        {
            var center = new Vector2(.31f, -.15f);
            var box = Obstacle.Footprint(center, new Vector2(.2f, .03f), yaw, PedestrianConnectorIssue.Building);
            Vector2 World(float x, float y)
            {
                float t = yaw * Mathf.Deg2Rad;
                return center + new Vector2(x * Mathf.Cos(t) + y * Mathf.Sin(t),
                    -x * Mathf.Sin(t) + y * Mathf.Cos(t));
            }
            float edge = .03f + CityPedestrianConnectorAudit.Clearance;
            Assert.IsTrue(box.Blocks(World(-.3f, edge - .001f), World(.3f, edge - .001f)));
            Assert.IsFalse(box.Blocks(World(.3f, edge + .001f), World(-.3f, edge + .001f)));
            Assert.IsTrue(box.Blocks(World(0f, -.5f), World(0f, .5f)));
        }

        [Test]
        public void ReplacingRoadUpdatesNextRouteAudit()
        {
            var obstacles = new[] {
                Obstacle.Corridor(Vector2.down, Vector2.up, .02f, PedestrianConnectorIssue.Road)
            };
            PedestrianConnectorIssue Check() => CityPedestrianConnectorAudit.Evaluate(
                Vector3.left * .2f, Vector3.right * .2f, obstacles, (x, z) => 0f);
            Assert.AreEqual(PedestrianConnectorIssue.Road, Check());
            obstacles[0] = Obstacle.Corridor(Vector2.one, Vector2.right, .02f, PedestrianConnectorIssue.Road);
            Assert.AreEqual(PedestrianConnectorIssue.None, Check());
            obstacles[0] = default;
            Assert.AreEqual(PedestrianConnectorIssue.InvalidGeometry, Check());
        }

        [Test]
        public void InvalidGeometryStillBlocksDistantRoutes()
        {
            var invalid = Obstacle.Footprint(Vector2.one, Vector2.one, float.NaN, PedestrianConnectorIssue.Hub);
            Assert.IsFalse(invalid.IsValid);
            Assert.IsTrue(invalid.Blocks(Vector2.left * 10f, Vector2.left * 11f));
        }
    }
}
