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

        [TestCase(PedestrianConnectorIssue.Road)]
        [TestCase(PedestrianConnectorIssue.Water)]
        public void ConnectorRejectsCrossingAndNearParallelCorridors(PedestrianConnectorIssue issue)
        {
            var a = Vector3.zero; var b = Vector3.right*.5f;
            var cross = CityPedestrianConnectorAudit.Obstacle.Corridor(new Vector2(.25f,-.2f),
                new Vector2(.25f,.2f),.025f,issue);
            var parallel = CityPedestrianConnectorAudit.Obstacle.Corridor(new Vector2(0f,.035f),
                new Vector2(.5f,.035f),.025f,issue);
            var far = CityPedestrianConnectorAudit.Obstacle.Corridor(new Vector2(0f,.05f),
                new Vector2(.5f,.05f),.025f,issue);
            Assert.AreEqual(issue,CityPedestrianConnectorAudit.Evaluate(a,b,new[]{cross},(_,__)=>0f));
            Assert.AreEqual(issue,CityPedestrianConnectorAudit.Evaluate(a,b,new[]{parallel},(_,__)=>0f));
            Assert.AreEqual(PedestrianConnectorIssue.None,CityPedestrianConnectorAudit.Evaluate(a,b,new[]{far},(_,__)=>0f));
        }

        [Test]
        public void ConnectorUsesRotatedFootprintAndRejectsPointObstacles()
        {
            var building = CityPedestrianConnectorAudit.Obstacle.Footprint(new Vector2(.25f,.07f),
                new Vector2(.02f,.10f),0f,PedestrianConnectorIssue.Building);
            var rotated = CityPedestrianConnectorAudit.Obstacle.Footprint(new Vector2(.25f,.07f),
                new Vector2(.02f,.10f),90f,PedestrianConnectorIssue.Building);
            var junction = CityPedestrianConnectorAudit.Obstacle.Corridor(new Vector2(.4f,.02f),
                new Vector2(.4f,.02f),.015f,PedestrianConnectorIssue.Road);
            var a = Vector3.zero; var b = Vector3.right*.5f;
            Assert.AreEqual(PedestrianConnectorIssue.Building,CityPedestrianConnectorAudit.Evaluate(a,b,new[]{building},(_,__)=>0f));
            Assert.AreEqual(PedestrianConnectorIssue.None,CityPedestrianConnectorAudit.Evaluate(a,b,new[]{rotated},(_,__)=>0f));
            Assert.AreEqual(PedestrianConnectorIssue.Road,CityPedestrianConnectorAudit.Evaluate(a,b,new[]{junction},(_,__)=>0f));
        }

        [Test]
        public void ConnectorChecksIntermediateTerrainAndMissingGeometry()
        {
            var a = Vector3.zero; var b = Vector3.right*.5f;
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.AreEqual(PedestrianConnectorIssue.None,CityPedestrianConnectorAudit.Evaluate(a,b,empty,(_,__)=>0f));
            Assert.AreEqual(PedestrianConnectorIssue.Terrain,CityPedestrianConnectorAudit.Evaluate(a,b,empty,
                (x,z)=>Mathf.Abs(x-.25f)<.02f ? .04f : 0f));
            Assert.AreEqual(PedestrianConnectorIssue.InvalidGeometry,CityPedestrianConnectorAudit.Evaluate(a,b,null,(_,__)=>0f));
            Assert.AreEqual(PedestrianConnectorIssue.InvalidGeometry,CityPedestrianConnectorAudit.Evaluate(a,b,empty,(_,__)=>float.NaN));
            Assert.AreEqual(PedestrianConnectorIssue.InvalidGeometry,CityPedestrianConnectorAudit.Evaluate(a,Vector3.right,empty,(_,__)=>0f));
        }

        [Test]
        public void ConnectorAuditReportsCandidatesWithoutConnectingGraph()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("a",Vector3.zero,Vector3.right*.05f,out int a,out _));
            Assert.IsTrue(graph.TryAddLane("b",Vector3.right*.25f,Vector3.right*.3f,out _,out int b));
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.IsTrue(CityPedestrianConnectorAudit.TryBuild(graph,empty,(_,__)=>0f,out var report));
            Assert.AreEqual(4,report.Candidates.Count);
            Assert.AreEqual(4,report.ClearCount);
            Assert.IsFalse(report.Truncated);
            Assert.AreEqual(2,graph.EdgeCount);
            Assert.IsFalse(graph.TryFindPath(a,b,null,null,out _));
            var barrier = CityPedestrianConnectorAudit.Obstacle.Corridor(new Vector2(.15f,-.1f),new Vector2(.15f,.1f),
                .01f,PedestrianConnectorIssue.Water);
            Assert.IsTrue(CityPedestrianConnectorAudit.TryBuild(graph,new[]{barrier},(_,__)=>0f,out report));
            Assert.AreEqual(0,report.ClearCount);
            foreach(var candidate in report.Candidates) Assert.AreEqual(PedestrianConnectorIssue.Water,candidate.Issues);
        }

        [Test]
        public void ConnectorAuditCapsEvaluationsAndRejectsInvalidObstacle()
        {
            var graph = new CityPedestrianGraph();
            for(int i=0;i<24;i++)
                Assert.IsTrue(graph.TryAddLane("location"+i,Vector3.forward*(i*.004f),
                    Vector3.forward*(i*.004f)+Vector3.right*.05f,out _,out _));
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.IsTrue(CityPedestrianConnectorAudit.TryBuild(graph,empty,(_,__)=>0f,out var report));
            Assert.IsTrue(report.Truncated);
            Assert.AreEqual(CityPedestrianConnectorAudit.MaxCandidates,report.Candidates.Count);
            Assert.AreEqual(24,graph.EdgeCount);
            var invalid = CityPedestrianConnectorAudit.Obstacle.Footprint(Vector2.zero,Vector2.zero,0f,PedestrianConnectorIssue.Building);
            Assert.IsFalse(CityPedestrianConnectorAudit.TryBuild(graph,new[]{invalid},(_,__)=>0f,out _));
        }

        [Test]
        public void ConnectorUsesActualTransformedPrefabBoundsIncludingInactiveChildren()
        {
            var root = new GameObject("Prefab test");
            var child = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                child.transform.SetParent(root.transform,false);
                child.transform.localPosition = new Vector3(.25f,.2f,.07f);
                child.transform.localScale = new Vector3(.04f,.04f,.16f);
                var obstacles = new System.Collections.Generic.List<CityPedestrianConnectorAudit.Obstacle>();
                Assert.IsTrue(CityPedestrianConnectorAudit.TryAppendPrefabBounds(new[]{root},obstacles,out int count));
                Assert.AreEqual(1,count);
                Assert.AreEqual(PedestrianConnectorIssue.PrefabBounds,CityPedestrianConnectorAudit.Evaluate(
                    Vector3.zero,Vector3.right*.5f,obstacles,(_,__)=>0f));
                child.transform.localRotation = Quaternion.Euler(0f,90f,0f);
                obstacles.Clear();
                Assert.IsTrue(CityPedestrianConnectorAudit.TryAppendPrefabBounds(new[]{root},obstacles,out count));
                Assert.AreEqual(1,count);
                Assert.AreEqual(PedestrianConnectorIssue.None,CityPedestrianConnectorAudit.Evaluate(
                    Vector3.zero,Vector3.right*.5f,obstacles,(_,__)=>0f));
                child.SetActive(false);
                obstacles.Clear();
                Assert.IsTrue(CityPedestrianConnectorAudit.TryAppendPrefabBounds(new[]{root},obstacles,out count));
                Assert.AreEqual(1,count);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ConnectorRejectsUnknownPrefabGeometryWithoutPartialAppend()
        {
            var valid = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var empty = new GameObject("Empty prefab");
            try
            {
                var obstacles = new System.Collections.Generic.List<CityPedestrianConnectorAudit.Obstacle>();
                Assert.IsFalse(CityPedestrianConnectorAudit.TryAppendPrefabBounds(new[]{valid,empty},obstacles,out var count));
                Assert.AreEqual(0,count);
                Assert.IsEmpty(obstacles);
                Assert.IsFalse(CityPedestrianConnectorAudit.TryAppendPrefabBounds(new GameObject[]{null},obstacles,out _));
                Assert.IsFalse(CityPedestrianConnectorAudit.TryAppendPrefabBounds(
                    new GameObject[CityPedestrianConnectorAudit.MaxPrefabRoots+1],obstacles,out _));
                Assert.IsTrue(CityPedestrianConnectorAudit.TryAppendPrefabBounds(System.Array.Empty<GameObject>(),obstacles,out count));
                Assert.AreEqual(0,count);
            }
            finally { Object.DestroyImmediate(valid); Object.DestroyImmediate(empty); }
        }

        [Test]
        public void PrefabBoundsAuditReportsBlockersWithoutChangingPlanOrGraph()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                cube.transform.position = new Vector3(.15f,.03f,0f);
                cube.transform.localScale = Vector3.one*.04f;
                var graph = new CityPedestrianGraph();
                Assert.IsTrue(graph.TryAddLane("a",Vector3.zero,Vector3.right*.05f,out int a,out _));
                Assert.IsTrue(graph.TryAddLane("b",Vector3.right*.25f,Vector3.right*.3f,out _,out int b));
                var planned = new System.Collections.Generic.List<CityPedestrianConnectorAudit.Obstacle>();
                Assert.IsTrue(CityPedestrianConnectorAudit.TryBuildWithPrefabBounds(graph,planned,new[]{cube},(_,__)=>0f,out var report));
                Assert.AreEqual(1,report.PrefabRendererCount);
                Assert.AreEqual(4,report.Candidates.Count);
                Assert.AreEqual(0,report.ClearCount);
                foreach(var candidate in report.Candidates) Assert.AreEqual(PedestrianConnectorIssue.PrefabBounds,candidate.Issues);
                Assert.IsEmpty(planned);
                Assert.IsFalse(graph.TryFindPath(a,b,null,null,out _));
            }
            finally { Object.DestroyImmediate(cube); }
        }

        [Test]
        public void DetourKeepsDirectClearConnectorAndReturnsOwnedPath()
        {
            var a = Vector3.zero; var b = Vector3.right*.5f;
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.IsTrue(CityPedestrianDetourPlanner.TryPlan(a,b,empty,(_,__)=>0f,out var path));
            CollectionAssert.AreEqual(new[]{a,b},path);
            path[0] = Vector3.up;
            Assert.IsTrue(CityPedestrianDetourPlanner.TryPlan(a,b,empty,(_,__)=>0f,out path));
            CollectionAssert.AreEqual(new[]{a,b},path);
        }

        [TestCase(PedestrianConnectorIssue.Building)]
        [TestCase(PedestrianConnectorIssue.PrefabBounds)]
        [TestCase(PedestrianConnectorIssue.Water)]
        public void DetourFindsValidatedAlternativeAndIsDeterministic(PedestrianConnectorIssue issue)
        {
            var a = Vector3.zero; var b = Vector3.right*.5f;
            var obstacle = CityPedestrianConnectorAudit.Obstacle.Footprint(new Vector2(.25f,0f),
                new Vector2(.045f,.055f),0f,issue);
            var obstacles = new[]{obstacle};
            Assert.AreEqual(issue,CityPedestrianConnectorAudit.Evaluate(a,b,obstacles,(_,__)=>0f));
            Assert.IsTrue(CityPedestrianDetourPlanner.TryPlan(a,b,obstacles,(_,__)=>0f,out var path));
            Assert.That(path.Length,Is.InRange(3,4));
            Assert.AreEqual(a,path[0]);
            Assert.AreEqual(b,path[path.Length-1]);
            for(int i=1;i<path.Length;i++)
                Assert.AreEqual(PedestrianConnectorIssue.None,
                    CityPedestrianConnectorAudit.Evaluate(path[i-1],path[i],obstacles,(_,__)=>0f));
            Assert.IsTrue(CityPedestrianDetourPlanner.TryPlan(a,b,obstacles,(_,__)=>0f,out var repeated));
            CollectionAssert.AreEqual(path,repeated);
        }

        [Test]
        public void DetourRejectsLongBarrierAndBlockedEndpoint()
        {
            var a = Vector3.zero; var b = Vector3.right*.5f;
            var barrier = CityPedestrianConnectorAudit.Obstacle.Corridor(new Vector2(.25f,-.5f),
                new Vector2(.25f,.5f),.03f,PedestrianConnectorIssue.Road);
            Assert.IsFalse(CityPedestrianDetourPlanner.TryPlan(a,b,new[]{barrier},(_,__)=>0f,out var path));
            Assert.IsEmpty(path);
            var endpoint = CityPedestrianConnectorAudit.Obstacle.Corridor(Vector2.zero,Vector2.zero,.025f,PedestrianConnectorIssue.Hub);
            Assert.IsFalse(CityPedestrianDetourPlanner.TryPlan(a,b,new[]{endpoint},(_,__)=>0f,out path));
            Assert.IsEmpty(path);
        }

        [Test]
        public void DetourRejectsInvalidInputsAndExcessiveTerrainGrade()
        {
            var a = Vector3.zero; var b = Vector3.right*.5f;
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.IsFalse(CityPedestrianDetourPlanner.TryPlan(a,b,null,(_,__)=>0f,out _));
            Assert.IsFalse(CityPedestrianDetourPlanner.TryPlan(a,b,empty,(_,__)=>float.NaN,out _));
            Assert.IsFalse(CityPedestrianDetourPlanner.TryPlan(a,Vector3.right,empty,(_,__)=>0f,out _));
            Assert.IsFalse(CityPedestrianDetourPlanner.TryPlan(a,new Vector3(float.NaN,0f,0f),empty,(_,__)=>0f,out _));
            Assert.IsFalse(CityPedestrianDetourPlanner.TryPlan(a,b,empty,
                (x,z)=>Mathf.Abs(x-.25f)<.03f ? .1f : 0f,out _));
            Assert.IsFalse(CityPedestrianDetourPlanner.TryPlan(new Vector3(8f,0f,0f),
                new Vector3(8.5f,0f,0f),empty,(_,__)=>0f,out _));
        }

        [Test]
        public void DetourAvoidsBlockedSideRatherThanCrossingIt()
        {
            var a = Vector3.zero; var b = Vector3.right*.5f;
            var obstacles = new[]{
                CityPedestrianConnectorAudit.Obstacle.Footprint(new Vector2(.25f,0f),
                    new Vector2(.045f,.055f),0f,PedestrianConnectorIssue.Building),
                CityPedestrianConnectorAudit.Obstacle.Corridor(new Vector2(0f,.035f),
                    new Vector2(.5f,.035f),.005f,PedestrianConnectorIssue.Road)
            };
            Assert.IsTrue(CityPedestrianDetourPlanner.TryPlan(a,b,obstacles,(_,__)=>0f,out var path));
            Assert.Less(path[1].z,0f);
            for(int i=1;i<path.Length;i++)
                Assert.AreEqual(PedestrianConnectorIssue.None,
                    CityPedestrianConnectorAudit.Evaluate(path[i-1],path[i],obstacles,(_,__)=>0f));
        }

        [Test]
        public void PedestrianNetworkJoinsSeveralLocationsWithoutMutatingOriginal()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("a",Vector3.zero,Vector3.right*.05f,out int a,out _));
            Assert.IsTrue(graph.TryAddLane("b",Vector3.right*.5f,Vector3.right*.55f,out _,out _));
            Assert.IsTrue(graph.TryAddLane("c",Vector3.right,Vector3.right*1.05f,out _,out int c));
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.IsTrue(CityPedestrianNetwork.TryBuild(graph,empty,(_,__)=>0f,out var network));
            Assert.AreEqual(6,network.OriginalNodeCount);
            Assert.AreEqual(6,network.NodeCount);
            Assert.AreEqual(8,network.DirectCount);
            Assert.AreEqual(0,network.DetourCount);
            Assert.IsFalse(network.Truncated);
            Assert.IsTrue(network.TryFindRoute(a,c,null,out var route));
            Assert.That(route.Length,Is.GreaterThanOrEqualTo(3));
            Assert.AreEqual(Vector3.zero,route[0]);
            Assert.AreEqual(Vector3.right*1.05f,route[route.Length-1]);
            Assert.IsFalse(network.TryFindRoute(a,c,id=>id!="b",out var closed));
            Assert.IsEmpty(closed);
            Assert.AreEqual(3,graph.EdgeCount);
            Assert.IsFalse(graph.TryFindPath(a,c,null,null,out _));
        }

        [Test]
        public void PedestrianNetworkPreservesDetourGeometryAndClosedEndpoints()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("a",Vector3.zero,Vector3.left*.02f,out int a,out _));
            Assert.IsTrue(graph.TryAddLane("b",Vector3.right*.5f,Vector3.right*.52f,out int b,out _));
            var obstacle = CityPedestrianConnectorAudit.Obstacle.Footprint(new Vector2(.25f,0f),
                new Vector2(.045f,.055f),0f,PedestrianConnectorIssue.Building);
            var obstacles = new[]{obstacle};
            Assert.IsTrue(CityPedestrianNetwork.TryBuild(graph,obstacles,(_,__)=>0f,out var network));
            Assert.AreEqual(0,network.DirectCount);
            Assert.Greater(network.DetourCount,0);
            Assert.Greater(network.NodeCount,network.OriginalNodeCount);
            Assert.IsTrue(network.TryFindRoute(a,b,null,out var route));
            Assert.Greater(route.Length,2);
            for (int i=1;i<route.Length;i++)
                Assert.AreEqual(PedestrianConnectorIssue.None,CityPedestrianConnectorAudit.Evaluate(
                    route[i-1],route[i],obstacles,(_,__)=>0f));
            Assert.IsFalse(network.TryFindRoute(a,b,id=>id!="b",out _));
            Assert.IsFalse(network.TryFindRoute(a,network.OriginalNodeCount,null,out _));
            Assert.IsTrue(network.TryFindRoute(b,a,null,out var reverse));
            System.Array.Reverse(reverse);
            CollectionAssert.AreEqual(route,reverse);
        }

        [Test]
        public void PedestrianNetworkKeepsBlockedLocationsDisconnected()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("a",Vector3.zero,Vector3.left*.02f,out int a,out _));
            Assert.IsTrue(graph.TryAddLane("b",Vector3.right*.5f,Vector3.right*.52f,out int b,out _));
            var barrier = CityPedestrianConnectorAudit.Obstacle.Corridor(new Vector2(.25f,-.5f),
                new Vector2(.25f,.5f),.03f,PedestrianConnectorIssue.Water);
            Assert.IsTrue(CityPedestrianNetwork.TryBuild(graph,new[]{barrier},(_,__)=>0f,out var network));
            Assert.AreEqual(4,network.DetourAttempts);
            Assert.AreEqual(0,network.DetourCount);
            Assert.AreEqual(0,network.DirectCount);
            Assert.IsFalse(network.TryFindRoute(a,b,null,out var route));
            Assert.IsEmpty(route);
            Assert.IsFalse(CityPedestrianNetwork.TryBuild(graph,null,(_,__)=>0f,out _));
        }

        [Test]
        public void PedestrianNetworkReportsTruncatedConnectorBudget()
        {
            var graph = new CityPedestrianGraph();
            for(int i=0;i<24;i++)
                Assert.IsTrue(graph.TryAddLane("location"+i,Vector3.forward*(i*.004f),
                    Vector3.forward*(i*.004f)+Vector3.right*.05f,out _,out _));
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.IsTrue(CityPedestrianNetwork.TryBuild(graph,empty,(_,__)=>0f,out var network));
            Assert.IsTrue(network.Truncated);
            Assert.AreEqual(CityPedestrianNetwork.MaxConnectors,network.DirectCount);
            Assert.AreEqual(24+network.DirectCount,network.EdgeCount);
            Assert.AreEqual(24,graph.EdgeCount);
        }

        [Test]
        public void RoutePlaybackFollowsBendsAndStopsAtDestination()
        {
            var a = Vector3.zero; var b = Vector3.right*.02f; var c = b+Vector3.forward*.02f;
            Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{a,b,c},.04f,0f,out var walk));
            Assert.IsTrue(walk.Moving);
            walk.Advance(.25f,true);
            walk.Sample(out var p,out var q);
            Assert.That(Vector3.Distance(p,Vector3.right*.01f),Is.LessThan(.000001f));
            Assert.That(Vector3.Dot(q*Vector3.forward,Vector3.right),Is.GreaterThan(.999f));
            walk.Advance(.5f,true);
            walk.Sample(out p,out q);
            Assert.That(Vector3.Distance(p,b),Is.LessThan(.000001f));
            Assert.That(Vector3.Dot(q*Vector3.forward,Vector3.forward),Is.GreaterThan(.999f));
            walk.Advance(.75f,true);
            walk.Advance(1f,true);
            walk.Sample(out p,out _);
            Assert.That(Vector3.Distance(p,c),Is.LessThan(.000001f));
            Assert.IsTrue(walk.Arrived);
            Assert.IsFalse(walk.Moving);
            walk.Advance(2f,true);
            Assert.AreEqual(walk.Length,walk.Distance);
        }

        [Test]
        public void RoutePlaybackPauseReverseAndClockRollbackDoNotJump()
        {
            Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{Vector3.zero,Vector3.right*.08f},
                .04f,0f,out var walk));
            walk.Advance(.25f,true);
            float before = walk.Distance;
            walk.SetPaused(true);
            walk.Advance(50f,true);
            Assert.AreEqual(before,walk.Distance);
            walk.SetPaused(false);
            walk.Advance(50.125f,true);
            Assert.That(walk.Distance,Is.EqualTo(before+.005f).Within(.000001f));
            walk.Reverse();
            walk.Sample(out var p,out var q);
            Assert.That(Vector3.Dot(q*Vector3.forward,Vector3.left),Is.GreaterThan(.999f));
            walk.Advance(10f,true);
            walk.Advance(float.NaN,true);
            walk.Sample(out var after,out _);
            Assert.AreEqual(p,after);
            walk.Advance(10.125f,true);
            Assert.That(walk.Distance,Is.EqualTo(before).Within(.000001f));
            walk.Advance(100f,true);
            Assert.IsTrue(walk.Arrived);
            Assert.AreEqual(0f,walk.Distance);
        }

        [Test]
        public void RoutePlaybackCancellationFreezesWithoutResuming()
        {
            Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{Vector3.zero,Vector3.right*.1f},
                .04f,0f,out var walk));
            walk.Advance(.25f,true);
            walk.Sample(out var before,out var heading);
            walk.Advance(.5f,false);
            walk.SetPaused(false);
            walk.Reverse();
            walk.Advance(1f,true);
            walk.Sample(out var after,out var afterHeading);
            Assert.IsTrue(walk.Cancelled);
            Assert.IsFalse(walk.Arrived);
            Assert.IsFalse(walk.Moving);
            Assert.AreEqual(before,after);
            Assert.AreEqual(heading,afterHeading);
        }

        [Test]
        public void RoutePlaybackCapsStallAndUsesThreeDimensionalDistance()
        {
            var end = new Vector3(.04f,.03f,0f);
            Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{Vector3.zero,end},.04f,0f,out var walk));
            Assert.That(walk.Length,Is.EqualTo(.05f).Within(.000001f));
            walk.Advance(1000f,true);
            Assert.That(walk.Distance,Is.EqualTo(.01f).Within(.000001f));
            walk.Sample(out var p,out var q);
            Assert.That(Vector3.Distance(p,end*.2f),Is.LessThan(.000001f));
            Assert.That(Vector3.Dot(q*Vector3.forward,Vector3.right),Is.GreaterThan(.999f));
        }

        [Test]
        public void RoutePlaybackRejectsInvalidInputAndOwnsItsPoints()
        {
            var points = new[]{Vector3.zero,Vector3.right*.1f};
            Assert.IsFalse(CityPedestrianRoutePlayback.TryCreate(null,.01f,0f,out _));
            Assert.IsFalse(CityPedestrianRoutePlayback.TryCreate(new[]{Vector3.zero},.01f,0f,out _));
            Assert.IsFalse(CityPedestrianRoutePlayback.TryCreate(new[]{Vector3.zero,Vector3.up},.01f,0f,out _));
            Assert.IsFalse(CityPedestrianRoutePlayback.TryCreate(new[]{Vector3.zero,new Vector3(float.NaN,0f,0f)},.01f,0f,out _));
            Assert.IsFalse(CityPedestrianRoutePlayback.TryCreate(points,0f,0f,out _));
            Assert.IsFalse(CityPedestrianRoutePlayback.TryCreate(points,.1f,0f,out _));
            Assert.IsFalse(CityPedestrianRoutePlayback.TryCreate(points,.01f,float.PositiveInfinity,out _));
            Assert.IsFalse(CityPedestrianRoutePlayback.TryCreate(new[]{Vector3.zero,Vector3.right*8f},.01f,0f,out _));
            Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(points,.04f,0f,out var walk));
            points[0] = Vector3.up;
            walk.Sample(out var p,out _);
            Assert.AreEqual(Vector3.zero,p);
        }

        [Test]
        public void NetworkCreatesIndependentPlaybackOnlyForAvailableRoute()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("a",Vector3.zero,Vector3.right*.05f,out int a,out _));
            Assert.IsTrue(graph.TryAddLane("b",Vector3.right*.25f,Vector3.right*.3f,out _,out int b));
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.IsTrue(CityPedestrianNetwork.TryBuild(graph,empty,(_,__)=>0f,out var network));
            Assert.IsFalse(network.TryCreatePlayback(a,b,id=>id!="b",.04f,0f,out _));
            Assert.IsFalse(network.TryCreatePlayback(a,a,null,.04f,0f,out _));
            Assert.IsTrue(network.TryCreatePlayback(a,b,null,.04f,0f,out var first));
            Assert.IsTrue(network.TryCreatePlayback(a,b,null,.04f,0f,out var second));
            first.Advance(.25f,true);
            Assert.Greater(first.Distance,0f);
            Assert.AreEqual(0f,second.Distance);
        }

        [Test]
        public void PaintedCrosswalkFollowsExactMarkedStripAndUniqueRoad()
        {
            var crossing=CityPedestrianCrosswalk.TryCreate("a","b",Vector2.zero,Vector2.right,
                .05f,.114f,.136f,.0066f);
            Assert.IsNotNull(crossing);
            Assert.IsTrue(crossing.MatchesRoad("a","b"));
            Assert.IsTrue(crossing.MatchesRoad("b","a"));
            Assert.IsFalse(crossing.MatchesRoad("a","c"));
            Assert.That(crossing.A.x,Is.EqualTo(.125f).Within(.000001f));
            Assert.That(crossing.B.x,Is.EqualTo(.125f).Within(.000001f));
            Assert.That(Vector2.Distance(crossing.A,crossing.B),Is.EqualTo(.1f).Within(.000001f));
            Assert.IsTrue(crossing.TryPlan(System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>(),(_,__)=>0f,out var path));
            Assert.AreEqual(2,path.Length);
            Assert.That(path[0].y,Is.EqualTo(.0066f).Within(.000001f));
            Assert.That(path[1].z,Is.EqualTo(.05f).Within(.000001f));
        }

        [TestCase(PedestrianConnectorIssue.Road)]
        [TestCase(PedestrianConnectorIssue.Water)]
        [TestCase(PedestrianConnectorIssue.Building)]
        [TestCase(PedestrianConnectorIssue.PrefabBounds)]
        public void PaintedCrosswalkCannotIgnoreOtherObstacles(PedestrianConnectorIssue issue)
        {
            var crossing=CityPedestrianCrosswalk.TryCreate("a","b",Vector2.zero,Vector2.right,
                .05f,.114f,.136f,.0066f);
            var blocker=CityPedestrianConnectorAudit.Obstacle.Corridor(new Vector2(.125f,0f),
                new Vector2(.125f,0f),.01f,issue);
            Assert.IsFalse(crossing.TryPlan(new[]{blocker},(_,__)=>0f,out var path));
            Assert.IsEmpty(path);
        }

        [Test]
        public void PaintedCrosswalkRejectsAmbiguousArmAndInvalidGeometry()
        {
            var empty=System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            var ambiguous=CityPedestrianCrosswalk.TryCreate("a",null,Vector2.zero,Vector2.right,
                .05f,.114f,.136f,.0066f);
            Assert.IsNotNull(ambiguous);
            Assert.IsFalse(ambiguous.HasUniqueRoad);
            Assert.IsFalse(ambiguous.TryPlan(empty,(_,__)=>0f,out _));
            Assert.IsNull(CityPedestrianCrosswalk.TryCreate("a","b",Vector2.zero,Vector2.zero,.05f,.114f,.136f,0f));
            Assert.IsNull(CityPedestrianCrosswalk.TryCreate("a","b",Vector2.zero,Vector2.right,.05f,.136f,.114f,0f));
            var valid=CityPedestrianCrosswalk.TryCreate("a","b",Vector2.zero,Vector2.right,.05f,.114f,.136f,.0066f);
            Assert.IsFalse(valid.TryPlan(empty,(_,__)=>float.NaN,out _));
            Assert.IsFalse(valid.TryPlan(empty,(x,z)=>Mathf.Abs(z)<.015f?.05f:0f,out _));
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
