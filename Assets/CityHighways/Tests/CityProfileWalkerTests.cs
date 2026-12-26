using NUnit.Framework;
using UnityEngine;
using CityHighways.Presentation;
using Object = UnityEngine.Object;

namespace CityHighways.Tests
{
    public sealed class CityProfileWalkerTests
    {
        [Test]
        public void InspectionPausesStrideAndReverseKeepsStrideForward()
        {
            var walk = new CityWalkPlayback();
            walk.Start(10f);
            walk.Advance(11f);
            walk.Paused = true;
            walk.Advance(18f);
            Assert.AreEqual(1f, walk.MovingSeconds);
            walk.Paused = false;
            walk.Reversed = true;
            walk.Advance(19f);
            Assert.AreEqual(0f, walk.Elapsed);
            Assert.AreEqual(2f, walk.MovingSeconds);
            walk.Start(20f);
            Assert.AreEqual(0f, walk.MovingSeconds);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InspectionTurnsFromDisplayedPoseEvenWhenInterrupted(bool interrupted)
        {
            var walk = new CityWalkPlayback();
            walk.Start(0f);
            var road = Quaternion.identity;
            var machine = Quaternion.Euler(0f, 90f, 0f);
            walk.Facing(road, 0f, false, false);
            Assert.AreEqual(road, walk.Facing(machine, 1f, true, false));
            var pose = walk.Facing(machine, 1.12f, true, false);
            Assert.That(Quaternion.Angle(road, pose), Is.EqualTo(45f).Within(.1f));
            if (!interrupted) pose = walk.Facing(machine, 1.3f, true, false);
            var returning = walk.Facing(road, 1.31f, false, false);
            Assert.That(Quaternion.Angle(pose, returning), Is.LessThan(.1f));
            Assert.AreEqual(road, walk.Facing(road, 1.6f, false, false));
        }

        [Test]
        public void ReducedMotionAndNewRouteBypassPreviousTurn()
        {
            var walk = new CityWalkPlayback();
            var road = Quaternion.identity;
            var machine = Quaternion.Euler(0f, 90f, 0f);
            walk.Start(0f);
            walk.Facing(road, 0f, false, false);
            Assert.AreEqual(machine, walk.Facing(machine, 1f, true, true));
            walk.Facing(machine, 2f, true, false);
            walk.Start(3f);
            Assert.AreEqual(road, walk.Facing(road, 3f, false, false));
        }

        [TestCase(ProfileAvatarDetail.Near, .05)]
        [TestCase(ProfileAvatarDetail.Far, .125)]
        public void MotionBudgetSkipsIntermediateSamplesAndNeverCatchesUp(ProfileAvatarDetail detail, double interval)
        {
            var budget = new ProfileCityMotionBudget();
            Assert.IsTrue(budget.ShouldSample(0.0, detail));
            Assert.IsFalse(budget.ShouldSample(interval * .5, detail));
            Assert.IsTrue(budget.ShouldSample(interval, detail));
            Assert.IsTrue(budget.ShouldSample(10.0, detail));
            Assert.IsFalse(budget.ShouldSample(10.0, detail));
            Assert.IsFalse(budget.ShouldSample(10.0 + interval * .5, detail));
        }

        [Test]
        public void MotionBudgetFullDetailAndTransitionsAlwaysSample()
        {
            var budget = new ProfileCityMotionBudget();
            Assert.IsTrue(budget.ShouldSample(1.0, ProfileAvatarDetail.Far));
            Assert.IsFalse(budget.ShouldSample(1.001, ProfileAvatarDetail.Far));
            Assert.IsTrue(budget.ShouldSample(1.001, ProfileAvatarDetail.Near));
            Assert.IsFalse(budget.ShouldSample(1.002, ProfileAvatarDetail.Near));
            Assert.IsTrue(budget.ShouldSample(1.002, ProfileAvatarDetail.Full));
            Assert.IsTrue(budget.ShouldSample(1.002, ProfileAvatarDetail.Full));
            Assert.IsTrue(budget.ShouldSample(1.003, ProfileAvatarDetail.Far));
        }

        [Test]
        public void MotionBudgetResetAndClockRollbackForceFreshPose()
        {
            var budget = new ProfileCityMotionBudget();
            Assert.IsTrue(budget.ShouldSample(5.0, ProfileAvatarDetail.Far));
            Assert.IsFalse(budget.ShouldSample(5.001, ProfileAvatarDetail.Far));
            budget.Reset();
            Assert.IsTrue(budget.ShouldSample(5.001, ProfileAvatarDetail.Far));
            Assert.IsTrue(budget.ShouldSample(2.0, ProfileAvatarDetail.Far));
            Assert.IsFalse(budget.ShouldSample(2.001, ProfileAvatarDetail.Far));
        }

        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(double.NegativeInfinity)]
        public void NonfiniteClockDoesNotLeaveMotionThrottled(double invalid)
        {
            var budget = new ProfileCityMotionBudget();
            Assert.IsTrue(budget.ShouldSample(1.0, ProfileAvatarDetail.Far));
            Assert.IsTrue(budget.ShouldSample(invalid, ProfileAvatarDetail.Far));
            Assert.IsTrue(budget.ShouldSample(1.001, ProfileAvatarDetail.Far));
        }

        [Test]
        public void ScenarioCityPreflightRejectsOrdinarySceneWithoutCreatingWalker()
        {
            var parent = new GameObject("Preflight guard");
            try
            {
                var look = ProfileAppearance.FromOutfit(Outfit.DefaultFor("m"));
                Assert.IsFalse(CityProfileWalker.TryCheckLocalScenarioTrial(look,parent.transform,out var diagnostic));
                StringAssert.Contains("preview scene",diagnostic);
                Assert.AreEqual(0,parent.transform.childCount);
                Assert.IsFalse(CityProfileWalker.TryCheckLocalScenarioTrial(look,null,out _));
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [Test]
        public void ScenarioCityPreflightReportsMissingBindingWithoutFallback()
        {
            const string key = ProfileScenarioBindingPlan.LocalPreferenceKey;
            bool hadKey = UnityEditor.EditorPrefs.HasKey(key);
            string original = UnityEditor.EditorPrefs.GetString(key,"");
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            GameObject parent = null;
            try
            {
                UnityEditor.EditorPrefs.SetString(key,"{}");
                parent = new GameObject("Preflight test");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(parent,scene);
                var look = ProfileAppearance.FromOutfit(Outfit.DefaultFor("m"));
                Assert.IsFalse(CityProfileWalker.TryCheckLocalScenarioTrial(look,parent.transform,out var diagnostic));
                Assert.IsNotEmpty(diagnostic);
                StringAssert.DoesNotContain("Technical preflight passed",diagnostic);
                Assert.AreEqual(0,parent.transform.childCount);
                Assert.AreEqual("{}",UnityEditor.EditorPrefs.GetString(key,""));
            }
            finally
            {
                if (parent != null) Object.DestroyImmediate(parent);
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
                if (hadKey) UnityEditor.EditorPrefs.SetString(key,original);
                else UnityEditor.EditorPrefs.DeleteKey(key);
            }
        }

        [TestCase(1, 1, true)]
        [TestCase(48, 80000, true)]
        [TestCase(49, 80000, false)]
        [TestCase(48, 80001, false)]
        [TestCase(0, 100, false)]
        [TestCase(1, 0, false)]
        [TestCase(-1, 100, false)]
        [TestCase(1, -1, false)]
        public void LocalHumanoidTrialHasExplicitGeometryLimits(int renderers, long triangles, bool expected)
        {
            Assert.AreEqual(expected, ProfileScenarioCityTrial.WithinBudget(renderers, triangles));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InteriorHandoffKeepsExactPositionAndAuditsOriginalEdge(bool blocked)
        {
            var graph = new CityPedestrianGraph();
            var a = Vector3.zero;
            var b = Vector3.right*.2f;
            var position = Vector3.right*.07f;
            Assert.IsTrue(graph.TryAddLane("lane",a,b,out var first,out _));
            Assert.IsTrue(graph.TryFindUniqueInteriorEdge(position,"lane",out var edgeA,out var edgeB));
            Assert.AreEqual(a,edgeA);
            Assert.AreEqual(b,edgeB);
            var obstacles = blocked ? new[]{CityPedestrianConnectorAudit.Obstacle.Footprint(
                new Vector2(.13f,0f),new Vector2(.01f,.01f),0f,PedestrianConnectorIssue.Building)}
                : System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            var result = graph.FindClearRecoveryPath(position,edgeA,edgeB,graph.NodeCount,
                _=>true,obstacles,(_,__)=>0f,out var path,out var locations,out int destination);
            Assert.AreEqual(blocked ? CityPedestrianGraph.ClearanceRouteStatus.NoRoute :
                CityPedestrianGraph.ClearanceRouteStatus.Found,result);
            if (blocked) Assert.IsEmpty(path);
            else
            {
                CollectionAssert.AreEqual(new[]{position,a},path);
                CollectionAssert.AreEqual(new[]{"lane"},locations);
                Assert.AreEqual(first,destination);
            }
            Assert.AreEqual(2,graph.NodeCount);
            Assert.AreEqual(1,graph.EdgeCount);
        }

        [Test]
        public void InteriorHandoffRejectsOffEdgeWrongLocationAndEndpoint()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("lane",Vector3.zero,Vector3.right*.2f,out _,out _));
            Assert.IsFalse(graph.TryFindUniqueInteriorEdge(Vector3.right*.1f+Vector3.up*.002f,
                "lane",out _,out _));
            Assert.IsFalse(graph.TryFindUniqueInteriorEdge(Vector3.right*.1f,"other",out _,out _));
            Assert.IsFalse(graph.TryFindUniqueInteriorEdge(Vector3.zero,"lane",out _,out _));
            Assert.IsFalse(graph.TryFindUniqueInteriorEdge(Vector3.right*.00001f,"lane",out _,out _));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InteriorHandoffRejectsCrossingEdgesAndDuplicateEndpoints(bool duplicateEndpoint)
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("lane",Vector3.zero,Vector3.right*.2f,out _,out _));
            var position = Vector3.right*.1f;
            if (duplicateEndpoint)
                Assert.IsTrue(graph.TryAddLane("other",Vector3.zero,Vector3.back*.2f,out _,out _));
            else
                Assert.IsTrue(graph.TryAddLane("other",position+Vector3.back*.1f,
                    position+Vector3.forward*.1f,out _,out _));
            Assert.IsFalse(graph.TryFindUniqueInteriorEdge(position,"lane",out _,out _));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReturnedLanePhaseMatchesOriginalSampler(bool reverse)
        {
            var a = Vector3.zero;
            var b = Vector3.right*.25f;
            var position = Vector3.right*.0625f;
            var heading = Quaternion.LookRotation(reverse ? Vector3.left : Vector3.right);
            Assert.IsTrue(CityPedestrianAvatarPreview.TryResolveLanePhase(a,b,position,heading,null,out var run));
            Assert.AreEqual(reverse ? 1.75f : .25f,run);
            Assert.AreEqual(position,Vector3.Lerp(a,b,Mathf.PingPong(run,1f)));
            Assert.IsFalse(CityPedestrianAvatarPreview.TryResolveLanePhase(a,b,position+Vector3.up*.001f,
                heading,null,out _));
            Assert.IsTrue(CityPedestrianAvatarPreview.TryResolveLanePhase(a,b,position+Vector3.up*.001f,
                heading,(_,__)=>.001f,out _));
            Assert.IsFalse(CityPedestrianAvatarPreview.TryResolveLanePhase(a,b,position+Vector3.forward*.001f,
                heading,null,out _));
        }

        [Test]
        public void QueuedReturnIsBoundedToThreeArrivalsAndCanBeCancelled()
        {
            var parent = new GameObject("Queued return test");
            var prefab = ProfileAvatarPrototype.Build("m",_=>null);
            CityProfileWalker walker = null;
            CityPedestrianAvatarPreview preview = null;
            try
            {
                var a = Vector3.zero;
                var b = Vector3.right*.001f;
                walker = CityProfileWalker.TryCreate(ProfileAppearance.FromOutfit(Outfit.DefaultFor("m")),
                    parent.transform,_=>prefab.GetComponent<ProfileAvatarRig>());
                Assert.IsNotNull(walker);
                Assert.IsTrue(walker.SetPose(a,Quaternion.identity,0f));
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{a,b},
                    CityPedestrianRoutePlayback.DefaultSpeed,0f,out var route));
                Assert.IsTrue(CityPedestrianAvatarPreview.TryAdopt(walker,route,0f,out preview));
                Assert.IsTrue(preview.RequestReturnAtArrival());
                Assert.IsFalse(preview.RequestReturnAtArrival());
                Assert.IsFalse(preview.TryConsumeReturnAtArrival());
                preview.CancelQueuedReturn();
                Assert.AreEqual(0,preview.QueuedReturnAttemptsRemaining);
                Assert.IsTrue(preview.RequestReturnAtArrival());
                float time = 0f;
                for (int i = 0; i < CityPedestrianAvatarPreview.MaxQueuedReturnAttempts; i++)
                {
                    time += .25f;
                    Assert.IsTrue(preview.Tick(time,true,null));
                    Assert.IsTrue(preview.Arrived);
                    preview.SetPaused(true);
                    Assert.IsFalse(preview.TryConsumeReturnAtArrival());
                    preview.SetPaused(false);
                    Assert.IsTrue(preview.TryConsumeReturnAtArrival());
                    Assert.IsFalse(preview.TryConsumeReturnAtArrival());
                    Assert.AreEqual(CityPedestrianAvatarPreview.MaxQueuedReturnAttempts-i-1,
                        preview.QueuedReturnAttemptsRemaining);
                    var current = preview.Root.transform.position;
                    var next = current.Equals(a) ? b : a;
                    Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{current,next},
                        CityPedestrianRoutePlayback.DefaultSpeed,time,out var leg));
                    preview.Block();
                    Assert.IsFalse(preview.TryConsumeReturnAtArrival());
                    Assert.IsTrue(preview.TryReplaceRoute(leg,time));
                }
                Assert.IsTrue(preview.Tick(time+.25f,true,null));
                Assert.IsTrue(preview.Arrived);
                Assert.IsFalse(preview.TryConsumeReturnAtArrival());
                Assert.IsTrue(preview.RequestReturnAtArrival());
                preview.Dispose();
                Assert.AreEqual(0,preview.QueuedReturnAttemptsRemaining);
                Assert.IsFalse(preview.RequestReturnAtArrival());
            }
            finally
            {
                if (preview != null) preview.Dispose(); else walker?.Release();
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(prefab);
            }
        }

        [Test]
        public void DetachingAdoptedWalkerKeepsModelAndCancelsOnlyRoute()
        {
            var parent = new GameObject("Return handoff test");
            var prefab = ProfileAvatarPrototype.Build("m",_=>null);
            CityProfileWalker walker = null;
            CityPedestrianAvatarPreview preview = null;
            try
            {
                var a = Vector3.right*.0625f;
                var heading = Quaternion.Euler(0f,75f,0f);
                walker = CityProfileWalker.TryCreate(ProfileAppearance.FromOutfit(Outfit.DefaultFor("m")),
                    parent.transform,_=>prefab.GetComponent<ProfileAvatarRig>());
                Assert.IsNotNull(walker);
                Assert.IsTrue(walker.SetPose(a,heading,0f));
                var root = walker.Root;
                var rotation = root.transform.rotation;
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{a,a+Vector3.right*.125f},
                    CityPedestrianRoutePlayback.DefaultSpeed,0f,out var route));
                Assert.IsTrue(CityPedestrianAvatarPreview.TryAdopt(walker,route,0f,out preview));
                Assert.IsFalse(preview.TryDetachAdoptedWalker(a+Vector3.up*.001f,out _));
                Assert.IsFalse(route.Cancelled);
                Assert.AreSame(root,preview.Root);
                Assert.IsTrue(preview.TryDetachAdoptedWalker(a,out var returned));
                Assert.AreSame(walker,returned);
                Assert.IsTrue(route.Cancelled);
                Assert.IsNull(preview.Root);
                Assert.IsFalse(preview.TryDetachAdoptedWalker(a,out _));
                preview.Dispose();
                Assert.IsTrue(root.activeInHierarchy);
                Assert.AreEqual(a,root.transform.position);
                Assert.AreEqual(rotation,root.transform.rotation);
                Assert.IsTrue(returned.SetPose(a+Vector3.right*.001f,heading,0f));
                Assert.AreEqual(1,parent.transform.childCount);
            }
            finally
            {
                preview?.Dispose();
                walker?.Release();
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(prefab);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExactAvatarAdoptionPreservesRootPoseAndTransfersOwnership(bool mismatchedOrigin)
        {
            var parent = new GameObject("Avatar handoff test");
            var prefab = ProfileAvatarPrototype.Build("m",_=>null);
            CityProfileWalker walker = null;
            CityPedestrianAvatarPreview preview = null;
            try
            {
                var a = new Vector3(.0123f,0f,.0234f);
                var b = a+Vector3.right*.02f;
                var heading = Quaternion.Euler(0f,75f,0f);
                walker = CityProfileWalker.TryCreate(ProfileAppearance.FromOutfit(Outfit.DefaultFor("m")),
                    parent.transform,_=>prefab.GetComponent<ProfileAvatarRig>());
                Assert.IsNotNull(walker);
                var root = walker.Root;
                Assert.IsTrue(walker.SetPose(a,heading,0f));
                var beforeRotation = root.transform.rotation;
                var start = mismatchedOrigin ? a+Vector3.forward*.001f : a;
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{start,b},
                    CityPedestrianRoutePlayback.DefaultSpeed,0f,out var route));
                Assert.AreEqual(!mismatchedOrigin,CityPedestrianAvatarPreview.TryAdopt(walker,route,0f,out preview));
                Assert.AreEqual(a,root.transform.position);
                Assert.AreEqual(beforeRotation,root.transform.rotation);
                Assert.AreEqual(1,parent.transform.childCount);
                Assert.IsTrue(root.activeInHierarchy);
                if (mismatchedOrigin)
                {
                    Assert.IsNull(preview);
                    Assert.IsFalse(route.Cancelled);
                    Assert.IsTrue(walker.SetPose(b,heading,0f));
                }
                else
                {
                    Assert.AreSame(root,preview.Root);
                    Assert.IsTrue(preview.Tick(.25f,true,null));
                    Assert.Greater(preview.Distance,0f);
                    Assert.AreSame(root,preview.Root);
                    preview.Dispose();
                    Assert.IsTrue(route.Cancelled);
                    Assert.IsNull(preview.Root);
                    Assert.IsFalse(walker.SetPose(a,heading,0f));
                }
            }
            finally
            {
                if (preview != null) preview.Dispose(); else walker?.Release();
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(prefab);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ContinuousPreviewWaitsAtArrivalAndKeepsSameAvatar(bool pauseAtArrival)
        {
            var parent = new GameObject("Continuous journey test");
            var prefab = ProfileAvatarPrototype.Build("m",_=>null);
            CityPedestrianAvatarPreview preview = null;
            try
            {
                var a = new Vector3(.0123f,0f,.0234f);
                var b = a+Vector3.right*.001f;
                var c = b+Vector3.forward*.001f;
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{a,b},
                    CityPedestrianRoutePlayback.DefaultSpeed,0f,out var first));
                Assert.IsTrue(CityPedestrianAvatarPreview.TryCreate(
                    ProfileAppearance.FromOutfit(Outfit.DefaultFor("m")),parent.transform,first,0f,null,
                    out preview,_=>prefab.GetComponent<ProfileAvatarRig>()));
                var root = preview.Root;
                Assert.IsTrue(preview.Tick(.25f,true,null));
                Assert.IsTrue(preview.Arrived);
                Assert.AreEqual(b,root.transform.position);
                Assert.AreEqual(0f,preview.ArrivalWait);
                if (pauseAtArrival)
                {
                    preview.SetPaused(true);
                    Assert.IsTrue(preview.Tick(10f,true,null));
                    Assert.AreEqual(0f,preview.ArrivalWait);
                    Assert.IsFalse(preview.ReadyForNextDestination);
                    preview.SetPaused(false);
                }
                float time = pauseAtArrival ? 10f : .25f;
                // A long rendering stall counts only one bounded step.
                time += 10f;
                Assert.IsTrue(preview.Tick(time,true,null));
                Assert.AreEqual(.25f,preview.ArrivalWait);
                for (int i=0;i<6;i++) Assert.IsTrue(preview.Tick(time+=.25f,true,null));
                Assert.IsFalse(preview.ReadyForNextDestination);
                Assert.IsTrue(preview.Tick(time+=.25f,true,null));
                Assert.IsTrue(preview.ReadyForNextDestination);
                preview.Block();
                Assert.IsFalse(preview.ReadyForNextDestination);
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{b,c},
                    CityPedestrianRoutePlayback.DefaultSpeed,time,out var next));
                Assert.IsTrue(preview.TryReplaceRoute(next,time));
                Assert.AreSame(root,preview.Root);
                Assert.AreEqual(b,root.transform.position);
                Assert.AreEqual(0f,preview.ArrivalWait);
                Assert.AreEqual(1,preview.RouteVersion);
                Assert.IsTrue(preview.Tick(time+.25f,true,null));
                Assert.AreEqual(c,root.transform.position);
                Assert.IsTrue(preview.Arrived);
                Assert.IsFalse(preview.ReadyForNextDestination);
            }
            finally { preview?.Dispose(); Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }

        [Test]
        public void ReversingAnArrivedPreviewResetsArrivalDwell()
        {
            var parent = new GameObject("Reverse dwell test");
            var prefab = ProfileAvatarPrototype.Build("m",_=>null);
            CityPedestrianAvatarPreview preview = null;
            try
            {
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{Vector3.zero,Vector3.right*.001f},
                    CityPedestrianRoutePlayback.DefaultSpeed,0f,out var playback));
                Assert.IsTrue(CityPedestrianAvatarPreview.TryCreate(
                    ProfileAppearance.FromOutfit(Outfit.DefaultFor("m")),parent.transform,playback,0f,null,
                    out preview,_=>prefab.GetComponent<ProfileAvatarRig>()));
                Assert.IsTrue(preview.Tick(.25f,true,null));
                Assert.IsTrue(preview.Arrived);
                Assert.IsTrue(preview.Tick(.5f,true,null));
                Assert.AreEqual(.25f,preview.ArrivalWait);
                preview.Reverse();
                Assert.AreEqual(0f,preview.ArrivalWait);
                Assert.IsFalse(preview.ReadyForNextDestination);
                Assert.IsTrue(preview.Tick(.75f,true,null));
                Assert.AreEqual(Vector3.zero,preview.Root.transform.position);
                Assert.AreEqual(0f,preview.ArrivalWait);
            }
            finally { preview?.Dispose(); Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }

        [TestCase(.025f,false)]
        [TestCase(.175f,true)]
        public void InteriorRecoveryUsesNearestReachableEndpointWithoutGraphMutation(float x,bool nearEnd)
        {
            var graph = new CityPedestrianGraph();
            var a = Vector3.zero;
            var b = Vector3.right*.2f;
            var position = Vector3.right*x;
            Assert.IsTrue(graph.TryAddLane("lane",a,b,out var first,out var last));
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.Found,
                graph.FindClearRecoveryPath(position,a,b,graph.NodeCount,null,empty,(_,__)=>0f,
                    out var path,out var locations,out var destination));
            CollectionAssert.AreEqual(new[]{position,nearEnd ? b : a},path);
            CollectionAssert.AreEqual(new[]{"lane"},locations);
            Assert.AreEqual(nearEnd ? last : first,destination);
            Assert.AreEqual(2,graph.NodeCount);
            Assert.AreEqual(1,graph.EdgeCount);
        }

        [Test]
        public void InteriorRecoveryRejectsRemovedOrBlockedEdgeAndOffEdgeOrigin()
        {
            var graph = new CityPedestrianGraph();
            var a = Vector3.zero;
            var b = Vector3.right*.2f;
            var position = Vector3.right*.1f;
            Assert.IsTrue(graph.TryAddLane("one",a,Vector3.back*.05f,out var first,out _));
            Assert.IsTrue(graph.TryAddLane("two",b,b+Vector3.forward*.05f,out var last,out _));
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.InvalidInput,
                graph.FindClearRecoveryPath(position,a,b,graph.NodeCount,null,empty,(_,__)=>0f,
                    out var removed,out _,out _));
            Assert.IsEmpty(removed);
            Assert.IsTrue(graph.TryConnect(first,last));
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.InvalidInput,
                graph.FindClearRecoveryPath(position+Vector3.forward*.01f,a,b,graph.NodeCount,null,empty,
                    (_,__)=>0f,out var offEdge,out _,out _));
            Assert.IsEmpty(offEdge);
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.NoRoute,
                graph.FindClearRecoveryPath(position,a,b,graph.NodeCount,l=>l!="two",empty,(_,__)=>0f,
                    out var closed,out _,out _));
            Assert.IsEmpty(closed);
            var obstacles = new[]{CityPedestrianConnectorAudit.Obstacle.Footprint(
                new Vector2(.1f,0f),new Vector2(.01f,.01f),0f,PedestrianConnectorIssue.Building)};
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.NoRoute,
                graph.FindClearRecoveryPath(position,a,b,graph.NodeCount,null,obstacles,(_,__)=>0f,
                    out var blocked,out _,out _));
            Assert.IsEmpty(blocked);
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.Found,
                graph.FindClearRecoveryPath(position,a,b,graph.NodeCount,null,empty,(_,__)=>0f,
                    out var recovered,out var required,out _));
            Assert.AreEqual(position,recovered[0]);
            CollectionAssert.AreEquivalent(new[]{"one","two"},required);
        }

        [Test]
        public void InteriorRecoveryPlaybackPreservesActualPositionAndAvatar()
        {
            var parent = new GameObject("Interior recovery test");
            var prefab = ProfileAvatarPrototype.Build("m",_=>null);
            CityPedestrianAvatarPreview preview = null;
            try
            {
                var a = Vector3.zero;
                var b = Vector3.right*.1f;
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{a,b},
                    CityPedestrianRoutePlayback.DefaultSpeed,0f,out var original));
                Assert.IsTrue(CityPedestrianAvatarPreview.TryCreate(
                    ProfileAppearance.FromOutfit(Outfit.DefaultFor("m")),parent.transform,original,0f,null,
                    out preview,_=>prefab.GetComponent<ProfileAvatarRig>()));
                Assert.IsTrue(preview.Tick(.25f,true,null));
                var root = preview.Root;
                var position = root.transform.position;
                Assert.Greater(position.x,0f);
                preview.Block();
                Assert.IsTrue(preview.TryGetRecoverySegment(out var edgeA,out var edgeB));
                Assert.AreEqual(a,edgeA);
                Assert.AreEqual(b,edgeB);
                var graph = new CityPedestrianGraph();
                Assert.IsTrue(graph.TryAddLane("lane",a,b,out _,out _));
                Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.Found,
                    graph.FindClearRecoveryPath(position,edgeA,edgeB,graph.NodeCount,null,
                        System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>(),(_,__)=>0f,
                        out var path,out _,out _));
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(path,
                    CityPedestrianRoutePlayback.DefaultSpeed,.25f,out var next));
                Assert.IsTrue(preview.TryReplaceRoute(next,.25f));
                Assert.AreSame(root,preview.Root);
                Assert.AreEqual(position,root.transform.position);
                Assert.IsTrue(preview.Tick(.375f,true,null));
                Assert.Less(root.transform.position.x,position.x);
            }
            finally { preview?.Dispose(); Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }

        [Test]
        public void ReplanOriginRequiresExactUniqueEndpoint()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("one",Vector3.zero,Vector3.right*.2f,out var a,out _));
            Assert.IsTrue(graph.TryFindUniqueEndpoint(Vector3.zero,out var origin));
            Assert.AreEqual(a,origin);
            Assert.IsFalse(graph.TryFindUniqueEndpoint(Vector3.right*.1f,out var mid));
            Assert.AreEqual(-1,mid);
            Assert.IsFalse(graph.TryFindUniqueEndpoint(new Vector3(float.NaN,0f,0f),out _));
            Assert.IsTrue(graph.TryAddLane("two",Vector3.zero,Vector3.forward*.2f,out _,out _));
            Assert.IsFalse(graph.TryFindUniqueEndpoint(Vector3.zero,out var ambiguous));
            Assert.AreEqual(-1,ambiguous);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BlockedPreviewReplansWithoutReplacingAvatarOrLosingPause(bool paused)
        {
            var parent = new GameObject("Replan test");
            var prefab = ProfileAvatarPrototype.Build("m",_=>null);
            CityPedestrianAvatarPreview preview = null;
            try
            {
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{Vector3.zero,Vector3.right*.1f},
                    CityPedestrianRoutePlayback.DefaultSpeed,0f,out var original));
                Assert.IsTrue(CityPedestrianAvatarPreview.TryCreate(
                    ProfileAppearance.FromOutfit(Outfit.DefaultFor("m")),parent.transform,original,0f,null,
                    out preview,_=>prefab.GetComponent<ProfileAvatarRig>()));
                var root = preview.Root;
                preview.SetPaused(paused);
                preview.Block();
                preview.Block();
                preview.SetPaused(false);
                preview.Reverse();
                Assert.IsTrue(preview.Blocked);
                Assert.IsTrue(preview.Tick(1f,true,null));
                Assert.AreEqual(Vector3.zero,root.transform.position);
                Assert.IsFalse(preview.Reversed);
                Assert.IsFalse(preview.TryReplaceRoute(original,1f));
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{Vector3.right*.01f,Vector3.right*.1f},
                    CityPedestrianRoutePlayback.DefaultSpeed,1f,out var wrong));
                Assert.IsFalse(preview.TryReplaceRoute(wrong,1f));
                Assert.AreEqual(0,preview.RouteVersion);
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{Vector3.zero,Vector3.forward*.1f},
                    CityPedestrianRoutePlayback.DefaultSpeed,1f,out var next));
                Assert.IsTrue(preview.TryReplaceRoute(next,1f));
                Assert.AreSame(root,preview.Root);
                Assert.AreEqual(Vector3.zero,root.transform.position);
                Assert.AreEqual(1,preview.RouteVersion);
                Assert.IsFalse(preview.Blocked);
                Assert.AreEqual(paused,preview.Paused);
                Assert.IsTrue(original.Cancelled);
                CollectionAssert.AreEqual(new[]{Vector3.zero,Vector3.forward*.1f},preview.CopyRoutePoints());
                Assert.IsTrue(preview.Tick(1.25f,true,null));
                if (paused) Assert.AreEqual(Vector3.zero,root.transform.position);
                else Assert.Greater(root.transform.position.z,0f);
            }
            finally { preview?.Dispose(); Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }

        [TestCase(false,false)]
        [TestCase(true,false)]
        [TestCase(false,true)]
        [TestCase(true,true)]
        public void AutomaticDestinationChoosesNearestReachableOtherLocation(bool blockNear,bool closeNear)
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("start",Vector3.zero,Vector3.back*.05f,out var a,out _));
            Assert.IsTrue(graph.TryAddLane("near",Vector3.right*.1f,Vector3.right*.15f,out var near,out _));
            Assert.IsTrue(graph.TryAddLane("far",Vector3.forward*.2f,Vector3.forward*.25f,out var far,out _));
            Assert.IsTrue(graph.TryConnect(a,near));
            Assert.IsTrue(graph.TryConnect(a,far));
            var obstacles = blockNear ? new[]{CityPedestrianConnectorAudit.Obstacle.Footprint(
                new Vector2(.05f,0f),new Vector2(.01f,.01f),0f,PedestrianConnectorIssue.Building)}
                : System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.Found,
                graph.FindClearDestination(a,graph.NodeCount,l=>!closeNear || l!="near",
                    obstacles,(_,__)=>0f,out var path));
            CollectionAssert.AreEqual(new[]{a,blockNear || closeNear ? far : near},path);
            Assert.AreEqual(5,graph.EdgeCount);
        }

        [TestCase(false,false)]
        [TestCase(true,false)]
        [TestCase(false,true)]
        public void RecentDestinationPreferenceKeepsTransitAndFallback(bool closeFar,bool blockFar)
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("start",Vector3.zero,Vector3.back*.05f,out var a,out _));
            Assert.IsTrue(graph.TryAddLane("recent",Vector3.right*.1f,Vector3.right*.15f,out var near,out _));
            Assert.IsTrue(graph.TryAddLane("fresh",Vector3.right*.3f,Vector3.right*.35f,out var far,out _));
            Assert.IsTrue(graph.TryConnect(a,near));
            Assert.IsTrue(graph.TryConnect(near,far));
            var obstacles = blockFar ? new[]{CityPedestrianConnectorAudit.Obstacle.Footprint(
                new Vector2(.2f,0f),new Vector2(.01f,.01f),0f,PedestrianConnectorIssue.Building)}
                : System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.Found,
                graph.FindClearDestination(a,graph.NodeCount,l=>!closeFar || l!="fresh",
                    obstacles,(_,__)=>0f,new[]{"recent"},out var path));
            CollectionAssert.AreEqual(closeFar || blockFar ? new[]{a,near} : new[]{a,near,far},path);
            Assert.AreEqual(5,graph.EdgeCount);
        }

        [Test]
        public void RecentDestinationPreferenceRejectsOversizedHistoryAndKeepsClosedOriginsBlocked()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("start",Vector3.zero,Vector3.back*.05f,out var a,out _));
            Assert.IsTrue(graph.TryAddLane("recent",Vector3.right*.1f,Vector3.right*.15f,out var near,out _));
            Assert.IsTrue(graph.TryConnect(a,near));
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.InvalidInput,
                graph.FindClearDestination(a,graph.NodeCount,null,empty,(_,__)=>0f,
                    new[]{"a","b","c","d"},out var invalid));
            Assert.IsEmpty(invalid);
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.NoRoute,
                graph.FindClearDestination(a,graph.NodeCount,l=>l!="start",empty,(_,__)=>0f,
                    new[]{"recent"},out var closed));
            Assert.IsEmpty(closed);
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.Found,
                graph.FindClearDestination(a,graph.NodeCount,null,empty,(_,__)=>0f,
                    new[]{"recent"},out var fallback));
            CollectionAssert.AreEqual(new[]{a,near},fallback);
        }

        [Test]
        public void AutomaticDestinationExcludesPrivateNodesAndSameLocation()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("start",Vector3.zero,Vector3.back*.05f,out var a,out _));
            Assert.IsTrue(graph.TryAddLane("real",Vector3.forward*.2f,Vector3.forward*.25f,out var real,out _));
            int original = graph.NodeCount;
            Assert.IsTrue(graph.TryAddLane("private",Vector3.right*.05f,Vector3.right*.1f,out var hidden,out _));
            Assert.IsTrue(graph.TryConnect(a,hidden));
            Assert.IsTrue(graph.TryConnect(hidden,real));
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.Found,
                graph.FindClearDestination(a,original,null,empty,(_,__)=>0f,out var path));
            CollectionAssert.AreEqual(new[]{a,hidden,real},path);
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.NoRoute,
                graph.FindClearDestination(a,original,l=>l!="real",empty,(_,__)=>0f,out var closed));
            Assert.IsEmpty(closed);
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.InvalidInput,
                graph.FindClearDestination(hidden,original,null,empty,(_,__)=>0f,out var invalid));
            Assert.IsEmpty(invalid);
        }

        [Test]
        public void AutomaticDestinationHasStableTieAndRejectsClosedStart()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("start",Vector3.zero,Vector3.back*.05f,out var a,out _));
            Assert.IsTrue(graph.TryAddLane("first",Vector3.right*.2f,Vector3.right*.25f,out var first,out _));
            Assert.IsTrue(graph.TryAddLane("second",Vector3.left*.2f,Vector3.left*.25f,out var second,out _));
            Assert.IsTrue(graph.TryConnect(a,second));
            Assert.IsTrue(graph.TryConnect(a,first));
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.Found,
                graph.FindClearDestination(a,graph.NodeCount,null,empty,(_,__)=>0f,out var path));
            CollectionAssert.AreEqual(new[]{a,first},path);
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.NoRoute,
                graph.FindClearDestination(a,graph.NodeCount,l=>l!="start",empty,(_,__)=>0f,out var closed));
            Assert.IsEmpty(closed);
        }

        [TestCase(PedestrianConnectorIssue.Road)]
        [TestCase(PedestrianConnectorIssue.Water)]
        [TestCase(PedestrianConnectorIssue.Building)]
        public void FilteredPathUsesLongerClearAlternativeWithoutChangingGraph(PedestrianConnectorIssue issue)
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("main",Vector3.zero,Vector3.right*.2f,out var a,out var b));
            Assert.IsTrue(graph.TryAddLane("alternative",Vector3.forward*.2f,new Vector3(.2f,0f,.2f),
                out var c,out var d));
            Assert.IsTrue(graph.TryConnect(a,c));
            Assert.IsTrue(graph.TryConnect(d,b));
            var obstacles = new[]{CityPedestrianConnectorAudit.Obstacle.Footprint(
                new Vector2(.1f,0f),new Vector2(.02f,.02f),0f,issue)};
            Assert.IsTrue(graph.TryFindPath(a,b,null,null,out var original));
            CollectionAssert.AreEqual(new[]{a,b},original);
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.Found,
                graph.FindClearPath(a,b,null,obstacles,(_,__)=>0f,out var alternate));
            CollectionAssert.AreEqual(new[]{a,c,d,b},alternate);
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.Found,
                graph.FindClearPath(b,a,null,obstacles,(_,__)=>0f,out var reversed));
            CollectionAssert.AreEqual(new[]{b,d,c,a},reversed);
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.NoRoute,
                graph.FindClearPath(a,b,l=>l!="alternative",obstacles,(_,__)=>0f,out var closed));
            Assert.IsEmpty(closed);
            Assert.AreEqual(4,graph.EdgeCount);
            Assert.IsTrue(graph.TryFindPath(a,b,null,null,out var unchanged));
            CollectionAssert.AreEqual(original,unchanged);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NetworkDirectConnectorsDoNotRepeatTerrainAudit(bool includeObstacle)
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("one",Vector3.zero,Vector3.back*.05f,out var a,out _));
            Assert.IsTrue(graph.TryAddLane("two",Vector3.right*.2f,new Vector3(.2f,0f,-.05f),out var b,out _));
            var obstacles = includeObstacle ? new[]{CityPedestrianConnectorAudit.Obstacle.Footprint(
                new Vector2(.1f,.2f),new Vector2(.01f,.01f),25f,PedestrianConnectorIssue.Building)}
                : System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            int auditSamples = 0, buildSamples = 0;
            Assert.IsTrue(CityPedestrianConnectorAudit.TryBuild(graph,obstacles,
                (_,__)=> { auditSamples++; return 0f; },out var audit));
            Assert.AreEqual(4,audit.ClearCount);
            Assert.Greater(auditSamples,0);
            Assert.IsTrue(CityPedestrianNetwork.TryBuild(graph,obstacles,
                (_,__)=> { buildSamples++; return 0f; },out var network));
            Assert.AreEqual(auditSamples,buildSamples);
            Assert.AreEqual(4,network.DirectCount);
            Assert.AreEqual(0,network.DetourAttempts);
            Assert.AreEqual(2,graph.EdgeCount);
            Assert.IsTrue(network.TryFindRoute(a,b,null,out var path));
            CollectionAssert.AreEqual(new[]{Vector3.zero,Vector3.right*.2f},path);
            // A new build must inspect new geometry instead of caching the old verdict.
            Assert.IsTrue(CityPedestrianNetwork.TryBuild(graph,obstacles,(_,__)=>float.NaN,out var invalid));
            Assert.AreEqual(0,invalid.DirectCount);
            Assert.IsFalse(invalid.TryFindRoute(a,b,null,out _));
        }

        [Test]
        public void NetworkRejectsInvalidObstacleAndDetourStillAuditsEverySegment()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("one",Vector3.zero,Vector3.left*.05f,out var a,out _));
            Assert.IsTrue(graph.TryAddLane("two",Vector3.right*.2f,Vector3.right*.25f,out var b,out _));
            var invalid = new[]{default(CityPedestrianConnectorAudit.Obstacle)};
            Assert.IsFalse(CityPedestrianNetwork.TryBuild(graph,invalid,(_,__)=>0f,out _));
            Assert.IsFalse(CityPedestrianDetourPlanner.TryPlan(Vector3.zero,Vector3.right*.2f,
                invalid,(_,__)=>0f,out _));
            var obstacles = new[]{CityPedestrianConnectorAudit.Obstacle.Footprint(
                new Vector2(.1f,0f),new Vector2(.015f,.015f),0f,PedestrianConnectorIssue.Building)};
            Assert.IsTrue(CityPedestrianNetwork.TryBuild(graph,obstacles,(_,__)=>0f,out var network));
            Assert.AreEqual(0,network.DirectCount);
            Assert.Greater(network.DetourCount,0);
            Assert.IsTrue(network.TryFindRoute(a,b,null,out var path));
            Assert.Greater(path.Length,2);
            Assert.IsTrue(CityPedestrianConnectorAudit.TryAuditRoute(path,obstacles,(_,__)=>0f,out var issues));
            foreach (var issue in issues) Assert.AreEqual(PedestrianConnectorIssue.None,issue);
        }

        [Test]
        public void FilteredPathRejectsTerrainAndNeverFallsBack()
        {
            var graph = new CityPedestrianGraph();
            Assert.IsTrue(graph.TryAddLane("lane",Vector3.zero,Vector3.right*.2f,out var a,out var b));
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.NoRoute,
                graph.FindClearPath(a,b,null,empty,(_,__)=>.03f,out var blocked));
            Assert.IsEmpty(blocked);
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.Found,
                graph.FindClearPath(a,b,null,empty,(_,__)=>0f,out var clear));
            CollectionAssert.AreEqual(new[]{a,b},clear);
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.InvalidInput,
                graph.FindClearPath(a,a,null,empty,(_,__)=>0f,out var invalid));
            Assert.IsEmpty(invalid);
        }

        [Test]
        public void FilteredPathRejectsExcessiveWorkBeforeSamplingTerrain()
        {
            var graph = new CityPedestrianGraph();
            for (int i = 0; i < 41; i++)
                Assert.IsTrue(graph.TryAddLane("lane",Vector3.zero,Vector3.right*.2f,out _,out _));
            var obstacles = new CityPedestrianConnectorAudit.Obstacle[50000];
            var obstacle = CityPedestrianConnectorAudit.Obstacle.Footprint(
                Vector2.one,Vector2.one,0f,PedestrianConnectorIssue.Building);
            for (int i = 0; i < obstacles.Length; i++) obstacles[i] = obstacle;
            Assert.AreEqual(CityPedestrianGraph.ClearanceRouteStatus.BudgetExceeded,
                graph.FindClearPath(0,1,null,obstacles,
                    (_,__)=>throw new System.InvalidOperationException("Unexpected terrain evaluation"),out var path));
            Assert.IsEmpty(path);
        }

        [TestCase(PedestrianConnectorIssue.Road)]
        [TestCase(PedestrianConnectorIssue.Water)]
        [TestCase(PedestrianConnectorIssue.Building)]
        [TestCase(PedestrianConnectorIssue.PrefabBounds)]
        public void ExactRouteAuditFlagsOnlyIntersectingSegment(PedestrianConnectorIssue issue)
        {
            var points = new[]{Vector3.zero,Vector3.right*.2f,new Vector3(.2f,0f,.2f)};
            var obstacles = new[]{CityPedestrianConnectorAudit.Obstacle.Footprint(
                new Vector2(.1f,0f),new Vector2(.02f,.02f),0f,issue)};
            Assert.IsTrue(CityPedestrianConnectorAudit.TryAuditRoute(points,obstacles,(_,__)=>0f,out var result));
            CollectionAssert.AreEqual(new[]{issue,PedestrianConnectorIssue.None},result);
            Assert.AreEqual(Vector3.zero,points[0]);
        }

        [Test]
        public void ExactRouteAuditCombinesTerrainAndObstacleFlags()
        {
            var points = new[]{Vector3.zero,Vector3.right*.2f};
            var obstacles = new[]{CityPedestrianConnectorAudit.Obstacle.Corridor(
                new Vector2(.1f,-.1f),new Vector2(.1f,.1f),.01f,PedestrianConnectorIssue.Road)};
            Assert.IsTrue(CityPedestrianConnectorAudit.TryAuditRoute(points,obstacles,(_,__)=>.03f,out var result));
            CollectionAssert.AreEqual(new[]{PedestrianConnectorIssue.Road | PedestrianConnectorIssue.Terrain},result);
        }

        [Test]
        public void ExactRouteAuditDistinguishesUnavailableAndInvalidSegment()
        {
            var empty = System.Array.Empty<CityPedestrianConnectorAudit.Obstacle>();
            Assert.IsFalse(CityPedestrianConnectorAudit.TryAuditRoute(null,empty,(_,__)=>0f,out var missing));
            Assert.IsEmpty(missing);
            Assert.IsTrue(CityPedestrianConnectorAudit.TryAuditRoute(
                new[]{Vector3.zero,Vector3.zero},empty,(_,__)=>0f,out var invalid));
            CollectionAssert.AreEqual(new[]{PedestrianConnectorIssue.InvalidGeometry},invalid);
            Assert.IsFalse(CityPedestrianConnectorAudit.TryAuditRoute(
                new[]{Vector3.zero,Vector3.right*.1f},new[]{default(CityPedestrianConnectorAudit.Obstacle)},
                (_,__)=>0f,out var badObstacle));
            Assert.IsEmpty(badObstacle);
        }

        [Test]
        public void ExactRouteAuditRejectsExcessiveWorkBeforeEvaluatingTerrain()
        {
            var points = new Vector3[CityPedestrianGraph.MaxNodes];
            var obstacles = new CityPedestrianConnectorAudit.Obstacle[1000];
            Assert.IsFalse(CityPedestrianConnectorAudit.TryAuditRoute(points,obstacles,
                (_,__)=>throw new System.InvalidOperationException("Unexpected terrain evaluation"),out var result));
            Assert.IsEmpty(result);
        }

#if UNITY_EDITOR
        [Test]
        public void NavigationPreviewOverlayKeepsEveryBendAndOwnsItsSnapshot()
        {
            var parent = new GameObject("Navigation overlay test");
            var prefab = ProfileAvatarPrototype.Build("m",_=>null);
            CityPedestrianAvatarPreview preview = null;
            try
            {
                var bend = new Vector3(.02f,.001f,0f);
                var end = new Vector3(.02f,.002f,.03f);
                var input = new[]{Vector3.zero,bend,end};
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(input,
                    CityPedestrianRoutePlayback.DefaultSpeed,0f,out var playback));
                input[1] = Vector3.one;
                Assert.IsTrue(CityPedestrianAvatarPreview.TryCreate(
                    ProfileAppearance.FromOutfit(Outfit.DefaultFor("m")),parent.transform,
                    playback,0f,null,out preview,_=>prefab.GetComponent<ProfileAvatarRig>()));
                var expected = new[]{Vector3.zero,bend,end};
                CollectionAssert.AreEqual(expected,preview.CopyRoutePoints());
                Assert.That(preview.Length,Is.EqualTo(Vector3.Distance(Vector3.zero,bend)+
                    Vector3.Distance(bend,end)).Within(.000001f));
                preview.CopyRoutePoints()[1] = Vector3.back;
                preview.Reverse();
                CollectionAssert.AreEqual(expected,preview.CopyRoutePoints());
                preview.Dispose();
                Assert.IsEmpty(preview.CopyRoutePoints());
                Assert.AreEqual(0,parent.transform.childCount);
            }
            finally { preview?.Dispose(); Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }

        [TestCase("m")]
        [TestCase("f")]
        public void NavigationPreviewMovesSeparateAvatarAndReleasesOnClosure(string gender)
        {
            var parent = new GameObject("Navigation preview test");
            var prefab = ProfileAvatarPrototype.Build(gender,_=>null);
            CityPedestrianAvatarPreview preview = null;
            try
            {
                var rig = prefab.GetComponent<ProfileAvatarRig>();
                var appearance = ProfileAppearance.FromOutfit(Outfit.DefaultFor(gender));
                var end = Vector3.right*.02f;
                Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(new[]{Vector3.zero,end},
                    CityPedestrianRoutePlayback.DefaultSpeed,0f,out var playback));
                Assert.IsTrue(CityPedestrianAvatarPreview.TryCreate(appearance,parent.transform,
                    playback,0f,null,out preview,_=>rig));
                Assert.IsNotNull(preview.Root);
                var route = preview.CopyRoutePoints();
                CollectionAssert.AreEqual(new[]{Vector3.zero,end},route);
                route[0] = Vector3.one;
                CollectionAssert.AreEqual(new[]{Vector3.zero,end},preview.CopyRoutePoints());
                Assert.That(preview.Length,Is.EqualTo(.02f).Within(.000001f));
                Assert.AreEqual(0f,preview.Distance);
                Assert.AreEqual(Vector3.zero,preview.Root.transform.position);
                Assert.IsTrue(preview.Tick(.25f,true,null));
                var moved = preview.Root.transform.position;
                Assert.Greater(moved.x,0f);
                Assert.That(preview.Distance,Is.EqualTo(moved.x).Within(.000001f));
                preview.SetPaused(true);
                Assert.IsTrue(preview.Tick(.5f,true,null));
                Assert.AreEqual(moved,preview.Root.transform.position);
                preview.SetPaused(false);
                preview.Reverse();
                Assert.IsTrue(preview.Reversed);
                CollectionAssert.AreEqual(new[]{Vector3.zero,end},preview.CopyRoutePoints());
                Assert.IsTrue(preview.Tick(.75f,true,null));
                Assert.That(preview.Root.transform.position.x,Is.LessThan(.000001f));
                Assert.IsTrue(preview.Arrived);
                Assert.IsFalse(preview.Tick(1f,false,null));
                Assert.IsNull(preview.Root);
                Assert.IsEmpty(preview.CopyRoutePoints());
                Assert.AreEqual(0,parent.transform.childCount);
                Assert.AreEqual(Vector3.zero,prefab.transform.position);
                preview.Dispose();
            }
            finally { preview?.Dispose(); Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }
#endif

        [TestCase("m")]
        [TestCase("f")]
        public void ProceduralAvatarFitsCityScaleAndPreservesSource(string gender)
        {
            var parent = new GameObject("City pedestrian test") { layer = 12 };
            var prefab = ProfileAvatarPrototype.Build(gender, _ => null);
            try
            {
                var rig = prefab.GetComponent<ProfileAvatarRig>();
                var outfit = Outfit.DefaultFor(gender);
                var appearance = ProfileAppearance.FromOutfit(outfit);
                var walker = CityProfileWalker.TryCreate(appearance, parent.transform, path =>
                {
                    Assert.AreEqual(ProfileAvatarPreviewStage.ResourceFor(gender), path);
                    return rig;
                });
                Assert.IsNotNull(walker);
                Assert.IsFalse(walker.Root.activeSelf);
                var position = new Vector3(1f, .2f, 3f);
                walker.SetPose(position, Quaternion.identity, .25f);
                Assert.IsTrue(walker.Root.activeSelf);
                Assert.AreEqual(position, walker.Root.transform.position);
                bool hasBounds = false;
                Bounds bounds = default;
                foreach (var renderer in walker.Root.GetComponentsInChildren<Renderer>())
                {
                    Assert.AreEqual(12, renderer.gameObject.layer);
                    if (!hasBounds) { bounds = renderer.bounds; hasBounds = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
                Assert.IsTrue(hasBounds);
                Assert.That(bounds.size.y, Is.InRange(.010f, .018f));
                Assert.That(bounds.min.y, Is.InRange(position.y - .003f, position.y + .003f));
                Assert.AreEqual(Vector3.one, prefab.transform.localScale);
                Assert.AreEqual(Vector3.zero, prefab.transform.position);
                Assert.IsTrue(prefab.activeSelf);
                walker.Hide();
                Assert.IsFalse(walker.Root.activeSelf);
                walker.SetPose(position, Quaternion.Euler(0,90,0), .5f);
                Assert.IsTrue(walker.Root.activeSelf);
                walker.Release();
                walker.Release();
                Assert.IsFalse(walker.SetPose(position, Quaternion.identity, .5f));
                Assert.AreEqual(0, parent.transform.childCount);
                Assert.IsTrue(prefab != null);
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }

        [TestCase("m")]
        [TestCase("f")]
        public void DistantRigidWalkerMovesEveryTickAndRefreshesPendingPoseForPortrait(string gender)
        {
            var parent = new GameObject("Walker budget test");
            var camera = parent.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 2f;
            var prefab = ProfileAvatarPrototype.Build(gender, _ => null);
            try
            {
                var walker = CityProfileWalker.TryCreate(ProfileAppearance.FromOutfit(Outfit.DefaultFor(gender)),
                    parent.transform, _ => prefab.GetComponent<ProfileAvatarRig>());
                Assert.IsNotNull(walker);
                var first = Vector3.forward * 2f;
                var next = first + Vector3.right * .1f;
                void Pose(Vector3 p, float phase, double seconds, ProfileAvatarMotionMode mode)
                {
                    Assert.IsTrue(walker.SetPoseAt(p, Quaternion.identity, phase, camera, false, mode, seconds));
                }
                Pose(first, 0f, 1.0, ProfileAvatarMotionMode.Walk);
                var leg = System.Array.Find(walker.Root.GetComponentsInChildren<Transform>(),
                    node => node.name == "Joint_LeftLeg");
                Assert.IsNotNull(leg);
                var rest = leg.localRotation;
                Pose(next, .25f, 1.01, ProfileAvatarMotionMode.Walk);
                Assert.AreEqual(next, walker.Root.transform.position);
                Assert.That(Quaternion.Angle(rest, leg.localRotation), Is.LessThan(.01f));
                Assert.IsTrue(walker.RefreshMotionForCloseup());
                Assert.That(Quaternion.Angle(rest, leg.localRotation), Is.GreaterThan(20f));
                Pose(next, .25f, 1.02, ProfileAvatarMotionMode.Walk);
                Pose(next, .25f, 1.03, ProfileAvatarMotionMode.Idle);
                Assert.That(Quaternion.Angle(rest, leg.localRotation), Is.LessThan(.01f));
                Pose(next, .25f, 1.04, ProfileAvatarMotionMode.Walk);
                walker.Hide();
                Pose(first, 0f, 1.05, ProfileAvatarMotionMode.Walk);
                Assert.That(Quaternion.Angle(rest, leg.localRotation), Is.LessThan(.01f));
                walker.Release();
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }

        [TestCase("m")]
        [TestCase("f")]
        public void InspectionPoseKeepsFeetPlantedAndResetsWhenWalkingResumes(string gender)
        {
            var parent = new GameObject("Inspection pose test");
            var prefab = ProfileAvatarPrototype.Build(gender, _ => null);
            try
            {
                var walker = CityProfileWalker.TryCreate(ProfileAppearance.FromOutfit(Outfit.DefaultFor(gender)),
                    parent.transform, _ => prefab.GetComponent<ProfileAvatarRig>());
                Assert.IsNotNull(walker);
                var feet = new Vector3(.1f, .01f, .2f);
                var facing = Quaternion.Euler(0f, 60f, 0f);
                void Pose(ProfileAvatarMotionMode mode, float phase, double time)
                {
                    Assert.IsTrue(walker.SetPoseAt(feet, facing, phase, null, false, mode, time));
                    Assert.AreEqual(feet, walker.Root.transform.position);
                    Assert.That(Quaternion.Angle(facing, walker.Root.transform.rotation), Is.LessThan(.01f));
                }
                Pose(ProfileAvatarMotionMode.Still, 0f, 1d);
                var nodes = walker.Root.GetComponentsInChildren<Transform>();
                Transform head = System.Array.Find(nodes, node => node.name == "Joint_Head");
                Transform leg = System.Array.Find(nodes, node => node.name == "Joint_LeftLeg");
                Transform arm = System.Array.Find(nodes, node => node.name == "Joint_LeftArm");
                Assert.IsNotNull(head); Assert.IsNotNull(leg); Assert.IsNotNull(arm);
                var headRest = head.localRotation;
                var legRest = leg.localRotation;
                var armRest = arm.localRotation;
                Pose(ProfileAvatarMotionMode.Walk, .25f, 1.1d);
                Assert.That(Quaternion.Angle(legRest, leg.localRotation), Is.GreaterThan(20f));
                Pose(ProfileAvatarMotionMode.Inspect, .25f, 1.2d);
                Assert.That(Quaternion.Angle(legRest, leg.localRotation), Is.LessThan(.01f));
                Assert.That(Quaternion.Angle(headRest, head.localRotation), Is.GreaterThan(5f));
                Assert.That(Quaternion.Angle(armRest, arm.localRotation), Is.InRange(2.9f, 3.1f));
                var inspected = head.localRotation;
                Pose(ProfileAvatarMotionMode.Inspect, .25f, 1.3d);
                Assert.That(Quaternion.Angle(inspected, head.localRotation), Is.LessThan(.01f));
                Pose(ProfileAvatarMotionMode.Walk, .25f, 1.4d);
                Assert.That(Quaternion.Angle(legRest, leg.localRotation), Is.GreaterThan(20f));
                Pose(ProfileAvatarMotionMode.Still, 0f, 1.5d);
                Assert.That(Quaternion.Angle(headRest, head.localRotation), Is.LessThan(.01f));
                Assert.That(Quaternion.Angle(armRest, arm.localRotation), Is.LessThan(.01f));
                walker.Release();
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }

        [TestCase(ProfileAvatarMotionMode.Inspect, false, ProfileAvatarMotionMode.Idle)]
        [TestCase(ProfileAvatarMotionMode.Inspect, true, ProfileAvatarMotionMode.Inspect)]
        [TestCase(ProfileAvatarMotionMode.Walk, false, ProfileAvatarMotionMode.Walk)]
        [TestCase(ProfileAvatarMotionMode.Still, false, ProfileAvatarMotionMode.Still)]
        [TestCase(ProfileAvatarMotionMode.Idle, false, ProfileAvatarMotionMode.Idle)]
        public void InspectionMotionFallsBackForNonRigidRigs(ProfileAvatarMotionMode requested,
            bool rigid, ProfileAvatarMotionMode expected)
        {
            Assert.AreEqual(expected, CityProfileWalker.MotionForRig(requested, rigid));
        }

        [Test]
        public void MissingOrUnsafePrefabKeepsOrdinaryPedestrianFallback()
        {
            var parent = new GameObject("City pedestrian fallback test");
            var prefab = ProfileAvatarPrototype.Build("m", _ => null);
            try
            {
                var appearance = ProfileAppearance.FromOutfit(Outfit.DefaultFor("m"));
                var rig = prefab.GetComponent<ProfileAvatarRig>();
                Assert.IsNull(CityProfileWalker.TryCreate(appearance, parent.transform, _ => null));
                Assert.IsNull(CityProfileWalker.TryCreate(null, parent.transform, _ => rig));
                Assert.IsNull(CityProfileWalker.TryCreate(ProfileAppearance.FromOutfit(Outfit.DefaultFor("f")), parent.transform, _ => rig));
                var camera = prefab.AddComponent<Camera>();
                camera.enabled = false;
                Assert.IsNull(CityProfileWalker.TryCreate(appearance, parent.transform, _ => rig));
                Object.DestroyImmediate(camera);
                var collider = prefab.AddComponent<BoxCollider>();
                Assert.IsNull(CityProfileWalker.TryCreate(appearance, parent.transform, _ => rig));
                Object.DestroyImmediate(collider);
                Assert.AreEqual(0, parent.transform.childCount);
                Assert.IsTrue(prefab.activeSelf);
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }

        [TestCase(.19f, ProfileAvatarDetail.Full, false, ProfileAvatarDetail.Full)]
        [TestCase(.19f, ProfileAvatarDetail.Near, false, ProfileAvatarDetail.Near)]
        [TestCase(.23f, ProfileAvatarDetail.Near, false, ProfileAvatarDetail.Full)]
        [TestCase(.17f, ProfileAvatarDetail.Full, false, ProfileAvatarDetail.Near)]
        [TestCase(.06f, ProfileAvatarDetail.Near, false, ProfileAvatarDetail.Near)]
        [TestCase(.06f, ProfileAvatarDetail.Far, false, ProfileAvatarDetail.Far)]
        [TestCase(.07f, ProfileAvatarDetail.Far, false, ProfileAvatarDetail.Near)]
        [TestCase(.05f, ProfileAvatarDetail.Near, false, ProfileAvatarDetail.Far)]
        [TestCase(.01f, ProfileAvatarDetail.Far, true, ProfileAvatarDetail.Full)]
        [TestCase(float.NaN, ProfileAvatarDetail.Far, false, ProfileAvatarDetail.Full)]
        [TestCase(-1f, ProfileAvatarDetail.Near, false, ProfileAvatarDetail.Full)]
        public void CityDetailUsesHysteresisAndCloseupPriority(float height, ProfileAvatarDetail previous,
            bool closeup, ProfileAvatarDetail expected)
        {
            Assert.AreEqual(expected, ProfileAvatarLodPolicy.Select(height, previous, closeup));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ProjectionDistinguishesBehindCameraFromClippingAndInvalidInput(bool orthographic)
        {
            var owner = new GameObject("Проверка положения персонажа");
            try
            {
                var camera = owner.AddComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = orthographic;
                camera.nearClipPlane = .3f;
                Assert.AreEqual(-1f, ProfileAvatarLodPolicy.ScreenHeight(camera, Vector3.back, 1f, out var behind));
                Assert.IsTrue(behind);
                Assert.AreEqual(-1f, ProfileAvatarLodPolicy.ScreenHeight(camera, Vector3.forward * .1f, 1f, out behind));
                Assert.IsFalse(behind);
                Assert.Greater(ProfileAvatarLodPolicy.ScreenHeight(camera, Vector3.forward * 3f, 1f, out behind), 0f);
                Assert.IsFalse(behind);
                Assert.AreEqual(-1f, ProfileAvatarLodPolicy.ScreenHeight(null, Vector3.back, 1f, out behind));
                Assert.IsFalse(behind);
            }
            finally { Object.DestroyImmediate(owner); }
        }

        [Test]
        public void ProjectedHeightWorksForOrthographicCameraAndRejectsBehindCamera()
        {
            var owner = new GameObject("LOD projection");
            try
            {
                var camera = owner.AddComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true; camera.orthographicSize = 2f;
                Assert.AreEqual(.25f, ProfileAvatarLodPolicy.ScreenHeight(camera, new Vector3(0,0,5), 1f), .00001f);
                Assert.AreEqual(-1f, ProfileAvatarLodPolicy.ScreenHeight(camera, new Vector3(0,0,-5), 1f));
                Assert.AreEqual(-1f, ProfileAvatarLodPolicy.ScreenHeight(null, Vector3.zero, 1f));
            }
            finally { Object.DestroyImmediate(owner); }
        }

        [Test]
        public void AuthoredMeshLodPreservesVisibilityAndRejectsIncompatibleBindPose()
        {
            var prefab = ProfileAvatarPrototype.Build("m", _ => null);
            Mesh full = null, near = null, far = null;
            Mesh Make(int count)
            {
                var mesh = new Mesh();
                mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
                var indices = new int[count * 3];
                for (int i = 0; i < count; i++) { indices[i*3] = 0; indices[i*3+1] = 1; indices[i*3+2] = 2; }
                mesh.triangles = indices;
                mesh.bindposes = new[] { Matrix4x4.identity };
                mesh.boneWeights = new[] { new BoneWeight { weight0 = 1f }, new BoneWeight { weight0 = 1f },
                    new BoneWeight { weight0 = 1f } };
                return mesh;
            }
            try
            {
                var child = new GameObject("Authored mesh");
                child.transform.SetParent(prefab.transform, false);
                var renderer = child.AddComponent<SkinnedMeshRenderer>();
                full = Make(4); near = Make(2); far = Make(1);
                renderer.sharedMesh = full;
                renderer.sharedMaterials = new Material[1];
                renderer.bones = new[] { prefab.transform }; renderer.rootBone = prefab.transform;
                renderer.enabled = false;
                var lod = prefab.AddComponent<ProfileAvatarLod>();
                var serialized = new UnityEditor.SerializedObject(lod);
                var entries = serialized.FindProperty("bindings");
                entries.arraySize = 1;
                var entry = entries.GetArrayElementAtIndex(0);
                entry.FindPropertyRelative("renderer").objectReferenceValue = renderer;
                entry.FindPropertyRelative("full").objectReferenceValue = full;
                entry.FindPropertyRelative("near").objectReferenceValue = near;
                entry.FindPropertyRelative("far").objectReferenceValue = far;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.IsTrue(lod.TryApply(ProfileAvatarDetail.Near, out var error), error);
                Assert.AreSame(near, renderer.sharedMesh);
                Assert.IsFalse(renderer.enabled);
                Assert.AreEqual(ProfileAvatarDetail.Near, lod.Current);
                far.bindposes = new[] { Matrix4x4.Translate(Vector3.up) };
                Assert.IsFalse(lod.TryApply(ProfileAvatarDetail.Far, out error));
                Assert.AreSame(near, renderer.sharedMesh);
                Assert.AreEqual(ProfileAvatarDetail.Near, lod.Current);
                far.bindposes = new[] { Matrix4x4.identity };
                Assert.IsTrue(lod.TryApply(ProfileAvatarDetail.Full, out error), error);
                Assert.AreSame(full, renderer.sharedMesh);
                Assert.IsFalse(renderer.enabled);
            }
            finally
            {
                Object.DestroyImmediate(prefab);
                Object.DestroyImmediate(full); Object.DestroyImmediate(near); Object.DestroyImmediate(far);
            }
        }

        [TestCase(2)]
        [TestCase(10)]
        public void MissionAppearanceFollowsUniqueOwnerAfterRenameWithoutSharingFleet(int missionIndex)
        {
            var book = new ProfileBook();
            var owner = new PlayerProfile { name = "New name", pixelCitizen = "student",
                campaignId = "0123456789abcdef0123456789abcdef" };
            var other = new PlayerProfile { name = "Old name" };
            book.profiles.Add(other);
            book.profiles.Add(owner);
            book.active = other.name;
            var setup = CampaignCatalog.All[missionIndex].CreateSetup(other.name, CampaignStorage.Owner(owner), false);
            ProfileAppearance Look(int seat = 0, bool online = false) =>
                ConstructionFleetPolicy.ResolveWalker(book, setup, seat, other.name, online, false);
            Assert.AreEqual("student", Look().Citizen.Id);
            Assert.IsNull(ConstructionFleetPolicy.ForLocalSeat(book, setup, 0, other.name, false));
            Assert.IsNull(Look(1));
            Assert.IsNull(Look(0, true));
            Assert.IsTrue(string.IsNullOrEmpty(other.campaignId));
            other.campaignId = owner.campaignId;
            Assert.IsNull(Look());
            other.campaignId = null;
            book.profiles.Remove(owner);
            Assert.IsNull(Look());
        }

        [Test]
        public void WalkerUsesCommittedOwnedAppearanceOfVerifiedSeatOnly()
        {
            var book = new ProfileBook();
            var a = new PlayerProfile { name = "Alpha", outfit = Outfit.DefaultFor("m").Serialize() };
            var b = new PlayerProfile { name = "Beta", outfit = Outfit.DefaultFor("f").Serialize() };
            book.profiles.Add(a); book.profiles.Add(b); book.active = a.name;
            var setup = new GameSetup();
            setup.players.Add(new PlayerSlot("Alpha", false));
            setup.players.Add(new PlayerSlot("Beta", false));
            var appearance = ConstructionFleetPolicy.ResolveWalker(book, setup, 1, "Beta", false, false);
            Assert.IsNotNull(appearance);
            Assert.AreEqual(ProfileAppearance.FromProfile(b).Serialized, appearance.Serialized);
            Assert.AreEqual("f", appearance.Gender);
            Assert.IsNull(ConstructionFleetPolicy.ResolveWalker(book, setup, 1, "Beta", true, false));
            Assert.IsNull(ConstructionFleetPolicy.ResolveWalker(book, setup, 1, "Beta", false, true));
            Assert.IsNull(ConstructionFleetPolicy.ResolveWalker(book, setup, 0, "Beta", false, false));
            setup.magnateTutorialMap = true;
            Assert.IsNull(ConstructionFleetPolicy.ResolveWalker(book, setup, 1, "Beta", false, false));
        }
    }
}
