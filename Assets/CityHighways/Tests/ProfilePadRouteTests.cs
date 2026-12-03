using NUnit.Framework;
using UnityEngine;
using CityHighways.Presentation;

namespace CityHighways.Tests
{
    public sealed class ProfilePadRouteTests
    {
        static readonly Vector3 A = new Vector3(0f,.0035f,0f);
        static readonly Vector3 B = A + Vector3.right * .09f;
        static readonly Vector3 C = A + Vector3.forward * .008f;
        static readonly Vector3 D = B + Vector3.forward * .008f;

        [TestCase(0f, 0f, 1f)]
        [TestCase(.09f, -1f, 0f)]
        [TestCase(-.004f, 0f, 1f)]
        public void ReversedPadWalkFacesTheOutgoingEdge(float distance, float x, float z)
        {
            var route = ProfilePadRoute.TryCreate(A, B, C, D);
            Assert.IsTrue(route.TrySample(distance, out var forwardPoint, out _));
            Assert.IsTrue(route.TrySample(distance, out var reversedPoint, out var heading, true));
            Assert.That(Vector3.Distance(forwardPoint, reversedPoint), Is.LessThan(.00001f));
            Assert.That(Vector3.Dot(heading * Vector3.forward, new Vector3(x, 0f, z)), Is.GreaterThan(.999f));
        }

        [Test]
        public void WalkCommandsPreservePositionThroughPauseReverseAndAutomaticReturn()
        {
            var walk = new CityWalkPlayback();
            walk.Start(10f);
            walk.Advance(13f);
            walk.Paused = true;
            walk.Advance(19f);
            walk.Reversed = true;
            walk.Advance(22f);
            Assert.AreEqual(3f, walk.Elapsed);
            walk.Paused = false;
            walk.Advance(27f);
            Assert.AreEqual(-2f, walk.Elapsed);
            walk.ResumeForward();
            walk.Advance(28f);
            Assert.AreEqual(-1f, walk.Elapsed);
            walk.Start(40f);
            Assert.AreEqual(0f, walk.Elapsed);
            Assert.IsFalse(walk.Reversed);
            Assert.IsFalse(walk.Paused);
        }

        [Test]
        public void AutomaticInspectionIsOptInAndScansAtBoundedCadence()
        {
            var schedule = new CityInspectionSchedule();
            Assert.IsFalse(schedule.ShouldScan(0f));
            Assert.IsFalse(schedule.TryAccept(1, 0f));
            Assert.IsTrue(schedule.Enable(10f));
            Assert.IsTrue(schedule.ShouldScan(10f));
            Assert.IsFalse(schedule.ShouldScan(10.49f));
            Assert.IsTrue(schedule.ShouldScan(10.5f));
            Assert.IsTrue(schedule.ShouldScan(20f));
            Assert.IsFalse(schedule.ShouldScan(20f));
            schedule.Disable();
            Assert.IsFalse(schedule.ShouldScan(30f));
        }

        [Test]
        public void AutomaticInspectionRejectsRepeatedSiteAndWaitsAfterCompletion()
        {
            var schedule = new CityInspectionSchedule();
            Assert.IsTrue(schedule.Enable(1f));
            Assert.IsTrue(schedule.ShouldScan(1f));
            Assert.IsFalse(schedule.TryAccept(0, 1f));
            Assert.IsTrue(schedule.TryAccept(4, 1f));
            schedule.Finished(2f);
            Assert.IsFalse(schedule.ShouldScan(4.99f));
            Assert.IsTrue(schedule.ShouldScan(5f));
            Assert.IsFalse(schedule.TryAccept(4, 5f));
            Assert.IsTrue(schedule.TryAccept(5, 5f));
            schedule.Disable();
            Assert.IsTrue(schedule.Enable(6f));
            Assert.IsTrue(schedule.TryAccept(5, 6f));
        }

        [Test]
        public void AutomaticInspectionHandlesClockRollbackAndInvalidTimes()
        {
            var schedule = new CityInspectionSchedule();
            Assert.IsFalse(schedule.Enable(float.NaN));
            Assert.IsTrue(schedule.Enable(20f));
            Assert.IsTrue(schedule.ShouldScan(20f));
            Assert.IsFalse(schedule.ShouldScan(float.PositiveInfinity));
            Assert.IsFalse(schedule.TryAccept(1, float.NaN));
            Assert.IsFalse(schedule.ShouldScan(1f));
            Assert.IsFalse(schedule.ShouldScan(3.99f));
            Assert.IsTrue(schedule.ShouldScan(4f));
        }

        [TestCase("b", "c")]
        [TestCase("c", "a")]
        [TestCase("a", "b")]
        public void WalkLocationsCycleDistinctIdsIndependentOfLaneOrder(string current, string expected)
        {
            string first = null, after = null;
            foreach (string candidate in new[] { "c", "a", "b", "b", null, "", current })
                CityWalkLocations.Consider(current, candidate, ref first, ref after);
            Assert.AreEqual(expected, after ?? first);
        }

        [Test]
        public void WalkLocationsDoNotOfferSameOrInvalidLocation()
        {
            string first = null, after = null;
            foreach (string candidate in new[] { "a", "a", null, "" })
                CityWalkLocations.Consider("a", candidate, ref first, ref after);
            Assert.IsNull(first);
            Assert.IsNull(after);
            CityWalkLocations.Consider(null, "b", ref first, ref after);
            Assert.IsNull(first);
        }

        [Test]
        public void WalkClockSurvivesInvalidTimesAndRebasesOnClockRollback()
        {
            var walk = new CityWalkPlayback();
            walk.Start(20f);
            walk.Advance(float.NaN);
            walk.Advance(float.PositiveInfinity);
            walk.Advance(21f);
            walk.Advance(1f);
            Assert.AreEqual(1f, walk.Elapsed);
            walk.Advance(2f);
            Assert.AreEqual(2f, walk.Elapsed);
        }

        [Test]
        public void PedestrianGraphRequiresExplicitConnectionsEvenForTouchingLanes()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("a", Vector3.zero, Vector3.right, out int a, out int b));
            Assert.IsTrue(graph.TryAddLane("b", Vector3.right, Vector3.right * 2f, out int c, out int d));
            Assert.IsFalse(graph.TryFindPath(a, d, null, null, out var disconnected));
            Assert.IsEmpty(disconnected);
            Assert.IsFalse(graph.TryConnect(b, c)); // zero-length connection is not a valid lane
            Assert.IsTrue(graph.TryFindPath(a, b, null, null, out var sameLane));
            CollectionAssert.AreEqual(new[] { a, b }, sameLane);
            Assert.AreEqual(2, graph.EdgeCount);
        }

        [Test]
        public void PedestrianGraphFindsShortestRouteAndHonorsClosures()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("start", Vector3.zero, Vector3.right, out int a, out int b));
            Assert.IsTrue(graph.TryAddLane("middle", Vector3.right * 2f + Vector3.forward, Vector3.right * 3f + Vector3.forward, out int c, out int d));
            Assert.IsTrue(graph.TryAddLane("end", Vector3.right * 4f, Vector3.right * 5f, out int e, out int f));
            Assert.IsTrue(graph.TryConnect(b, c));
            Assert.IsTrue(graph.TryConnect(d, e));
            Assert.IsTrue(graph.TryConnect(b, e));
            Assert.IsTrue(graph.TryFindPath(a, f, null, null, out var shortest));
            CollectionAssert.AreEqual(new[] { a, b, e, f }, shortest);
            bool Detour(int x, int y) => !(x == b && y == e) && !(x == e && y == b);
            Assert.IsTrue(graph.TryFindPath(a, f, null, Detour, out var longer));
            CollectionAssert.AreEqual(new[] { a, b, c, d, e, f }, longer);
            Assert.IsFalse(graph.TryFindPath(a, f, id => id != "middle", Detour, out _));
            Assert.IsFalse(graph.TryFindPath(a, f, id => id != "end", null, out _));
            Assert.IsTrue(graph.TryFindPath(f, a, null, Detour, out var reversed));
            CollectionAssert.AreEqual(new[] { f, e, d, c, b, a }, reversed);
        }

        [Test]
        public void PedestrianGraphRejectsInvalidInputWithoutPartialLane()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsFalse(graph.TryAddLane("", A, B, out _, out _));
            Assert.IsFalse(graph.TryAddLane("a", A, A + Vector3.up, out _, out _));
            Assert.IsFalse(graph.TryAddLane("a", new Vector3(float.NaN, 0, 0), B, out _, out _));
            Assert.AreEqual(0, graph.NodeCount);
            Assert.IsTrue(graph.TryAddLane("a", A, B, out int a, out int b));
            Assert.IsTrue(graph.TryConnect(b, a));
            Assert.AreEqual(1, graph.EdgeCount);
            Assert.IsFalse(graph.TryConnect(a, a));
            Assert.IsFalse(graph.TryConnect(a, -1));
            Assert.IsFalse(graph.TryGetNode(-1, out _, out _));
            Assert.IsTrue(graph.TryGetNode(b, out var point, out var location));
            Assert.AreEqual(B, point);
            Assert.AreEqual("a", location);
            Assert.IsFalse(graph.TryFindPath(-1, a, null, null, out _));
            Assert.IsTrue(graph.TryFindPath(a, a, null, null, out var same));
            CollectionAssert.AreEqual(new[] { a }, same);
        }

        [Test]
        public void PedestrianGraphLaneBudgetFailsWithoutPartialMutation()
        {
            var graph = new CityPedestrianGraph();
            for (int i = 0; i < CityPedestrianGraph.MaxNodes / 2; i++)
                Assert.IsTrue(graph.TryAddLane("a", A, B, out _, out _));
            Assert.IsFalse(graph.TryAddLane("a", A, B, out _, out _));
            Assert.AreEqual(CityPedestrianGraph.MaxNodes, graph.NodeCount);
            Assert.AreEqual(CityPedestrianGraph.MaxNodes / 2, graph.EdgeCount);
        }

        [Test]
        public void LoopUsesAllFourEdgesAtConstantDistanceAndWraps()
        {
            var route = ProfilePadRoute.TryCreate(A,B,C,D);
            Assert.IsNotNull(route);
            Assert.That(route.Length, Is.EqualTo(.196f).Within(.00001f));
            void Check(float distance, Vector3 expected, Vector3 direction)
            {
                Assert.IsTrue(route.TrySample(distance, out var point, out var heading));
                Assert.That(Vector3.Distance(expected,point), Is.LessThan(.00001f));
                Assert.That(Vector3.Dot(heading * Vector3.forward,direction), Is.GreaterThan(.999f));
            }
            Check(.045f,(A+B)*.5f,Vector3.right);
            Check(.094f,(B+D)*.5f,Vector3.forward);
            Check(.143f,(D+C)*.5f,Vector3.left);
            Check(.192f,(C+A)*.5f,Vector3.back);
            Check(route.Length+.045f,(A+B)*.5f,Vector3.right);
            Assert.IsFalse(route.TrySample(float.NaN,out _,out _));
        }

        [Test]
        public void RejectsDisconnectedSlopedReversedOrInvalidLanes()
        {
            Assert.IsNull(ProfilePadRoute.TryCreate(A,B,C+Vector3.up*.005f,D+Vector3.up*.005f));
            Assert.IsNull(ProfilePadRoute.TryCreate(A,B,C+Vector3.forward*.03f,D+Vector3.forward*.03f));
            Assert.IsNull(ProfilePadRoute.TryCreate(A,B,D,C));
            Assert.IsNull(ProfilePadRoute.TryCreate(A,A,C,D));
            Assert.IsNull(ProfilePadRoute.TryCreate(new Vector3(float.NaN,0,0),B,C,D));
            Assert.IsNull(ProfilePadRoute.TryCreate(A,B,A,B));
        }

        [TestCase(0f)]
        [TestCase(90f)]
        [TestCase(270f)]
        public void CloseupOrbitsFeetAndLooksAtAvatarCenter(float yaw)
        {
            var feet = new Vector3(1f,.2f,2f);
            Assert.IsTrue(City3DScene.TryCharacterCloseupPose(feet,yaw,1f,out var point,out var rotation));
            var target = feet + Vector3.up * CityProfileWalker.Height * .55f;
            Assert.That(Vector3.Dot(rotation * Vector3.forward,(target-point).normalized), Is.GreaterThan(.999f));
            Assert.That(point.y, Is.GreaterThan(target.y));
            Assert.IsTrue(City3DScene.TryCharacterCloseupPose(feet,yaw,100f,out var near,out _));
            Assert.IsTrue(City3DScene.TryCharacterCloseupPose(feet,yaw,1.4f,out var clamped,out _));
            Assert.That(Vector3.Distance(near,clamped),Is.LessThan(.00001f));
            Assert.That(Vector3.Distance(near,target),Is.LessThan(Vector3.Distance(point,target)));
        }

        [TestCase(CharacterCloseupFraming.Full, .55f, .042f)]
        [TestCase(CharacterCloseupFraming.UpperBody, .72f, .028f)]
        [TestCase(CharacterCloseupFraming.Head, .88f, .018f)]
        public void PortraitFramingTargetsExpectedHeightAndDistance(CharacterCloseupFraming framing, float height, float distance)
        {
            var feet = new Vector3(.1f, .02f, .3f);
            var target = feet + Vector3.up * CityProfileWalker.Height * height;
            Assert.IsTrue(City3DScene.TryCharacterCloseupPose(feet, 90f, 1f, framing, out var point, out var rotation));
            var offset = point - target;
            Assert.That(new Vector2(offset.x, offset.z).magnitude, Is.EqualTo(distance).Within(.00001f));
            Assert.That(offset.y, Is.EqualTo(distance * .25f).Within(.00001f));
            Assert.That(Vector3.Dot(rotation * Vector3.forward, -offset.normalized), Is.GreaterThan(.999f));
            Assert.IsTrue(City3DScene.TryCharacterCloseupPose(feet, 90f, 100f, framing, out var near, out _));
            Assert.That(Vector3.Distance(near, target), Is.LessThan(Vector3.Distance(point, target)));
        }

        [TestCase(-30f, .1f, 330f, .8f)]
        [TestCase(390f, 100f, 30f, 1.4f)]
        [TestCase(720f, 1f, 0f, 1f)]
        public void PortraitSettingsNormalizeAnglesAndClampZoom(float yaw, float zoom, float expectedAngle, float expectedZoom)
        {
            Assert.IsTrue(City3DScene.TryNormalizeCharacterCloseup(yaw, zoom, out var angle, out var scale));
            Assert.AreEqual(expectedAngle, angle);
            Assert.AreEqual(expectedZoom, scale);
        }

        [Test]
        public void PortraitFullFramingRetainsLegacyPoseAndRejectsUnknownMode()
        {
            Assert.IsTrue(City3DScene.TryCharacterCloseupPose(A, 35f, 1f, out var original, out var originalRotation));
            Assert.IsTrue(City3DScene.TryCharacterCloseupPose(A, 35f, 1f, CharacterCloseupFraming.Full, out var current, out var currentRotation));
            Assert.AreEqual(original, current);
            Assert.AreEqual(originalRotation, currentRotation);
            Assert.IsFalse(City3DScene.TryCharacterCloseupPose(A, 0f, 1f, (CharacterCloseupFraming)99, out _, out _));
            Assert.IsFalse(City3DScene.TryNormalizeCharacterCloseup(float.NaN, 1f, out _, out _));
            Assert.IsFalse(City3DScene.TryNormalizeCharacterCloseup(0f, float.PositiveInfinity, out _, out _));
        }

        [Test]
        public void CloseupRejectsNonFiniteInput()
        {
            Assert.IsFalse(City3DScene.TryCharacterCloseupPose(A,float.NaN,1f,out _,out _));
            Assert.IsFalse(City3DScene.TryCharacterCloseupPose(A,0f,float.PositiveInfinity,out _,out _));
            Assert.IsFalse(City3DScene.TryCharacterCloseupPose(new Vector3(0,float.NaN,0),0f,1f,out _,out _));
        }
    }
}
