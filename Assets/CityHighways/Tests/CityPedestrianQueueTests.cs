using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class CityPedestrianQueueTests
    {
        static CityPedestrianGraph Diamond()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("A", Vector3.zero, Vector3.right, out _, out _));
            Assert.IsTrue(graph.TryAddLane("B", Vector3.forward, Vector3.right + Vector3.forward, out _, out _));
            Assert.IsTrue(graph.TryConnect(0, 2));
            Assert.IsTrue(graph.TryConnect(1, 3));
            return graph;
        }

        [Test]
        public void EqualDistanceUsesLowerIndexEvenWhenDiscoveredLast()
        {
            var graph = Diamond();
            Assert.IsTrue(graph.TryFindPath(3, 0, null, null, out var path));
            CollectionAssert.AreEqual(new[] { 3, 1, 0 }, path);
        }

        [Test]
        public void ShorterRouteUpdatesQueuedNode()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("A", Vector3.zero, Vector3.right, out _, out _));
            Assert.IsTrue(graph.TryAddLane("B", Vector3.forward * 2, Vector3.forward * 3, out _, out _));
            Assert.IsTrue(graph.TryConnect(0, 2));
            Assert.IsTrue(graph.TryConnect(1, 3));
            Assert.IsTrue(graph.TryFindPath(0, 3, null, null, out var path));
            CollectionAssert.AreEqual(new[] { 0, 2, 3 }, path);
        }

        [Test]
        public void ClosuresAndGrowthDoNotChangeEarlierResult()
        {
            var graph = Diamond();
            Assert.IsTrue(graph.TryFindPath(0, 3, null, null, out var original));
            Assert.IsFalse(graph.TryFindPath(0, 3, id => id != "B", null, out var empty));
            Assert.IsEmpty(empty);
            Assert.IsTrue(graph.TryFindPath(0, 3, null, (a, b) => b != 1, out var detour));
            CollectionAssert.AreEqual(new[] { 0, 2, 3 }, detour);
            Assert.IsTrue(graph.TryAddLane("C", Vector3.right * 2, Vector3.right * 3, out int c, out int end));
            Assert.IsTrue(graph.TryConnect(1, c));
            Assert.IsTrue(graph.TryFindPath(0, end, null, null, out var longer));
            CollectionAssert.AreEqual(new[] { 0, 1, c, end }, longer);
            CollectionAssert.AreEqual(new[] { 0, 1, 3 }, original);
        }

        [Test]
        public void NestedQueryCannotOverwriteOuterFrontier()
        {
            var graph = Diamond();
            bool called = false;
            bool Open(int a, int b)
            {
                if (called || a != 1) return true;
                called = true;
                Assert.IsTrue(graph.TryFindPath(3, 2, null, null, out var nested));
                CollectionAssert.AreEqual(new[] { 3, 2 }, nested);
                return true;
            }
            Assert.IsTrue(graph.TryFindPath(0, 3, null, Open, out var path));
            Assert.IsTrue(called);
            CollectionAssert.AreEqual(new[] { 0, 1, 3 }, path);
        }
    }
}
