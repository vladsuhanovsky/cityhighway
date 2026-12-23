using NUnit.Framework;
using UnityEngine;
using CityHighways.Core;
using CityHighways.Presentation;
using Object = UnityEngine.Object;

namespace CityHighways.Tests
{
    public sealed class ConstructionFleetTests
    {
        [Test]
        public void ParkedTruckCanChangeOwnerWithoutRepaintingCargo()
        {
            var paint = new City3DScene.TruckPaint();
            Assert.IsTrue(paint.CompanyChanged(Color.red));
            Assert.IsTrue(paint.CargoChanged(Color.yellow));
            Assert.IsFalse(paint.CompanyChanged(Color.red));
            Assert.IsTrue(paint.CompanyChanged(Color.blue));
            Assert.IsFalse(paint.CargoChanged(Color.yellow));
            Assert.IsTrue(paint.CargoChanged(null));
            Assert.IsFalse(paint.CargoChanged(null));
            Assert.IsFalse(paint.CompanyChanged(Color.blue));
        }

        [Test]
        public void ParkedTruckSkipsUnchangedPoseButTurnsInPlace()
        {
            var pose = new City3DScene.TruckPose();
            Assert.IsTrue(pose.Update(Vector3.zero, Vector3.zero));
            Assert.IsFalse(pose.Update(Vector3.zero, Vector3.up));
            Assert.IsFalse(pose.Update(Vector3.zero, Vector3.forward));
            Assert.IsTrue(pose.Update(Vector3.zero, Vector3.right));
            Assert.Less(Vector3.Distance(pose.Rotation * Vector3.forward, Vector3.right), .00001f);
            Assert.IsFalse(pose.Update(Vector3.zero, Vector3.right + Vector3.up));
        }

        [Test]
        public void TruckKeepsRotationOnSmallMovesAndReinitializesAfterRespawn()
        {
            var pose = new City3DScene.TruckPose();
            var heading = new Vector3(3f, 9f, -4f);
            pose.Update(Vector3.zero, heading);
            var rotation = pose.Rotation;
            var step = new Vector3(.000001f, 0f, 0f);
            Assert.IsTrue(pose.Update(step, heading));
            Assert.AreEqual(rotation, pose.Rotation);
            Assert.IsFalse(pose.Update(step, heading));
            var replacement = new City3DScene.TruckPose();
            Assert.IsTrue(replacement.Update(step, heading));
        }

        [TestCase(3f, 4f, .6f, .8f)]
        [TestCase(-3f, -4f, -.6f, -.8f)]
        [TestCase(0f, 0f, 0f, 1f)]
        [TestCase(-5f, 0f, -1f, 0f)]
        public void SiteOrientationUsesHorizontalEndpoints(float dx, float dz, float x, float z)
        {
            var start = new Vector3(12f, 4f, -2f);
            var forward = RoadConstructionPlayer.PlanDirection(start, start + new Vector3(dx, 9f, dz));
            Assert.AreEqual(x, forward.x, .00001f);
            Assert.AreEqual(0f, forward.y);
            Assert.AreEqual(z, forward.z, .00001f);
        }

        [Test]
        public void StationaryFleetSkipsRepeatedResetsAndResumesImmediately()
        {
            var cache = new RoadConstructionPlayer.FleetPoseCache();
            Assert.IsTrue(cache.NeedsUpdate(0f, 0f, false));
            for (int frame = 1; frame < 600; frame++)
                Assert.IsFalse(cache.NeedsUpdate(0f, frame / 60f, false));
            Assert.IsTrue(cache.NeedsUpdate(0f, 10f, true));
            Assert.IsFalse(cache.NeedsUpdate(0f, 10f, true));
            Assert.IsTrue(cache.NeedsUpdate(0f, 10.1f, true));
            Assert.IsTrue(cache.NeedsUpdate(0f, 10.2f, false));
        }

        [Test]
        public void FleetPoseTracksWheelDistanceAndStartsFreshForEachSite()
        {
            var cache = new RoadConstructionPlayer.FleetPoseCache();
            Assert.IsTrue(cache.NeedsUpdate(1f, 0f, false));
            Assert.IsTrue(cache.NeedsUpdate(2f, 0f, false));
            Assert.IsFalse(cache.NeedsUpdate(2f, 1f, false));
            cache = new RoadConstructionPlayer.FleetPoseCache();
            Assert.IsTrue(cache.NeedsUpdate(2f, 1f, false));
        }

        [TestCase(0, 0, .08f, 0f, true)]
        [TestCase(1, 0, .08f, 0f, false)]
        [TestCase(-1, -1, .08f, 0f, false)]
        [TestCase(0, 0, .01f, 0f, false)]
        [TestCase(0, 0, .16f, 0f, false)]
        [TestCase(0, 0, .08f, .03f, false)]
        [TestCase(0, 0, -.10f, -.01f, true)]
        public void ConstructionInspectionRequiresSameSeatAndBoundedDistance(int walker, int owner,
            float x, float y, bool expected)
        {
            var machine = new Vector3(x, y, 0f);
            Assert.AreEqual(expected, ConstructionFleetPolicy.TryInspectionHeading(walker, owner,
                Vector3.zero, machine, out var heading, out var squared));
            if (expected)
            {
                Assert.That(squared, Is.EqualTo(x*x).Within(.000001f));
                Assert.That(Vector3.Dot(heading * Vector3.forward, new Vector3(Mathf.Sign(x), 0f, 0f)), Is.GreaterThan(.999f));
            }
            else Assert.IsTrue(float.IsPositiveInfinity(squared));
        }

        [TestCase(.16f, true)]
        [TestCase(.19f, false)]
        [TestCase(.01f, false)]
        public void ApproachExtendsRangeButNotMinimumDistance(float distance, bool expected)
        {
            var machine = Vector3.right * distance;
            Assert.IsFalse(ConstructionFleetPolicy.TryInspectionHeading(0, 0, Vector3.zero, machine, out _, out _));
            Assert.AreEqual(expected, ConstructionFleetPolicy.TryInspectionHeading(0, 0, Vector3.zero,
                machine, out _, out _, true));
            Assert.IsFalse(ConstructionFleetPolicy.TryInspectionHeading(0, 1, Vector3.zero, machine, out _, out _, true));
        }

        [TestCase(.17f, false)]
        [TestCase(-.17f, true)]
        public void ApproachChoosesCloserLaneDirection(float machineX, bool expectedReversed)
        {
            Assert.IsTrue(ConstructionFleetPolicy.TryApproachDirection(Vector3.zero, Vector3.right * .003f,
                Vector3.left * .003f, Vector3.right * machineX, !expectedReversed, out var reversed));
            Assert.AreEqual(expectedReversed, reversed);
        }

        [Test]
        public void ApproachRejectsNonImprovingAndInvalidSamplesAndKeepsDirectionOnTie()
        {
            Assert.IsFalse(ConstructionFleetPolicy.TryApproachDirection(Vector3.zero, Vector3.forward * .003f,
                Vector3.back * .003f, Vector3.right * .17f, false, out _));
            Assert.IsFalse(ConstructionFleetPolicy.TryApproachDirection(Vector3.zero, new Vector3(float.NaN, 0, 0),
                Vector3.back, Vector3.right * .17f, false, out _));
            Assert.IsTrue(ConstructionFleetPolicy.TryApproachDirection(Vector3.zero, Vector3.right * .003f,
                Vector3.right * .003f, Vector3.right * .17f, true, out var reversed));
            Assert.IsTrue(reversed);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ApproachSkipsCloserSideMachineRegardlessOfOrder(bool sideFirst)
        {
            var choice = new RoadConstructionPlayer.ApproachChoice(Vector3.right * .003f, Vector3.left * .003f, false);
            var side = Vector3.forward * .16f;
            var target = Vector3.left * .17f;
            if (sideFirst) choice.Consider(1, Vector3.zero, side, side.sqrMagnitude);
            choice.Consider(2, Vector3.zero, target, target.sqrMagnitude);
            if (!sideFirst) choice.Consider(1, Vector3.zero, side, side.sqrMagnitude);
            Assert.AreEqual(2L, choice.Id);
            Assert.IsTrue(choice.Reversed);
        }

        [Test]
        public void ApproachKeepsOriginalDirectionWhenNoRouteImprovesDistance()
        {
            var choice = new RoadConstructionPlayer.ApproachChoice(Vector3.right * .003f, Vector3.left * .003f, true);
            var side = Vector3.forward * .16f;
            choice.Consider(1, Vector3.zero, side, side.sqrMagnitude);
            Assert.AreEqual(0L, choice.Id);
            Assert.IsTrue(choice.Reversed);
        }

        [Test]
        public void ApproachPrefersNearestThenLowerIdAndUpdatesDirection()
        {
            var choice = new RoadConstructionPlayer.ApproachChoice(Vector3.right * .003f, Vector3.left * .003f, true);
            choice.Consider(1, Vector3.zero, Vector3.right * .18f, .18f * .18f);
            choice.Consider(3, Vector3.zero, Vector3.left * .16f, .16f * .16f);
            Assert.AreEqual(3L, choice.Id);
            Assert.IsTrue(choice.Reversed);
            choice.Consider(2, Vector3.zero, Vector3.right * .16f, .16f * .16f);
            Assert.AreEqual(2L, choice.Id);
            Assert.IsFalse(choice.Reversed);
        }

        [Test]
        public void InspectionRejectsInvalidCoordinates()
        {
            Assert.IsFalse(ConstructionFleetPolicy.TryInspectionHeading(0, 0,
                new Vector3(float.NaN, 0f, 0f), Vector3.right, out _, out _));
            Assert.IsFalse(ConstructionFleetPolicy.TryInspectionHeading(0, 0,
                Vector3.zero, new Vector3(0f, float.PositiveInfinity, 0f), out _, out _));
        }

        [TestCase(Resource.Asphalt, "paver")]
        [TestCase(Resource.Concrete, "mixer")]
        [TestCase(Resource.Gravel, "grader")]
        [TestCase(Resource.Steel, "crane")]
        [TestCase(null, "paver")]
        public void ResourceMapsToCosmeticVehicle(Resource? resource, string expected)
        {
            Assert.AreEqual(expected, ConstructionFleetPolicy.VehicleFor(resource));
        }

        [TestCase("Old", "Owner")]
        [TestCase("Owner", "Owner")]
        [TestCase("Old", "Guest")]
        public void CityUsesProgressSeatAfterRenameAndWithDuplicateNames(string localName, string guestName)
        {
            var book = new ProfileBook { active = "Owner" };
            var owner = new PlayerProfile { name = "Owner", pixelCitizen = "student", outfit = Outfit.DefaultFor("f").Serialize() };
            book.profiles.Add(owner);
            Profiles.SelectPrimary(book);
            CompanyIdentity.Store(book, owner, CompanyIdentity.Create(owner, "Owner Co", "", "blue", "steel"));
            FleetLivery.Store(book, owner, "mixer", "reverse", true);
            var setup = new GameSetup();
            setup.players.Clear();
            setup.players.Add(new PlayerSlot("Owner", true));
            setup.players.Add(new PlayerSlot(localName, false));
            setup.players.Add(new PlayerSlot(guestName, false));

            Assert.AreEqual(1, Profiles.ProgressSeat(setup));
            var walker = ConstructionFleetPolicy.ResolveWalker(book, setup, 1, localName, false, false);
            Assert.IsNotNull(walker);
            Assert.AreEqual(ProfileAppearance.FromProfile(owner).Serialized, walker.Serialized);
            Assert.AreEqual("student", walker.Citizen.Id);
            owner.pixelCitizen = "courier";
            Assert.AreEqual("student", walker.Citizen.Id);
            Assert.AreEqual("courier", ConstructionFleetPolicy.ResolveWalker(book, setup, 1, localName, false, false).Citizen.Id);
            var fleet = ConstructionFleetPolicy.Resolve(book, setup, 1, localName, false, Resource.Concrete);
            Assert.IsNotNull(fleet);
            Assert.AreEqual("Owner Co", fleet.CompanyName);
            Assert.IsTrue(fleet.HideEmblem);
            Assert.IsNotNull(ConstructionFleetPolicy.ResolveMagnate(book, setup, 1, localName, 3, false, Resource.Steel));
            Assert.IsNull(ConstructionFleetPolicy.ResolveWalker(book, setup, 2, guestName, false, false));
            Assert.IsNull(ConstructionFleetPolicy.Resolve(book, setup, 2, guestName, false, Resource.Concrete));
            Assert.IsNull(ConstructionFleetPolicy.ResolveMagnate(book, setup, 2, guestName, 3, false, Resource.Steel));
            Assert.IsNull(ConstructionFleetPolicy.ForLocalSeat(book, setup, 0, "Owner", false));
            Assert.IsNull(ConstructionFleetPolicy.ForLocalSeat(book, setup, 1, "Wrong", false));
            Assert.IsNull(ConstructionFleetPolicy.ForLocalSeat(book, setup, 1, localName, true));
        }

        [Test]
        public void ActualLocalSeatResolvesItsOwnFleetNotActiveProfile()
        {
            var book = new ProfileBook();
            var a = new PlayerProfile { name = "Alpha" };
            var b = new PlayerProfile { name = "Beta" };
            book.profiles.Add(a); book.profiles.Add(b); book.active = a.name;
            CompanyIdentity.Store(book, a, CompanyIdentity.Create(a, "Alpha Co", "", "green", "white"));
            CompanyIdentity.Store(book, b, CompanyIdentity.Create(b, "Beta Co", "", "blue", "steel"));
            FleetLivery.Store(book, b, "mixer", "reverse", true);
            var setup = new GameSetup();
            setup.players.Add(new PlayerSlot("Alpha", false));
            setup.players.Add(new PlayerSlot("Beta", false));
            var livery = ConstructionFleetPolicy.Resolve(book, setup, 1, "Beta", false, Resource.Concrete);
            Assert.IsNotNull(livery);
            Assert.AreEqual("Beta Co", livery.CompanyName);
            Assert.AreEqual("mixer", livery.Vehicle);
            Assert.AreEqual(CompanyIdentity.Paint("steel"), livery.Primary);
            Assert.IsTrue(livery.HideEmblem);
            Assert.IsNull(ConstructionFleetPolicy.Resolve(book, setup, 0, "Beta", false, Resource.Concrete));
            Assert.IsNull(ConstructionFleetPolicy.Resolve(book, setup, 2, "Beta", false, Resource.Concrete));
            Assert.IsNull(ConstructionFleetPolicy.Resolve(book, setup, 1, "Beta", true, Resource.Concrete));
            setup.players[1].isBot = true;
            Assert.IsNull(ConstructionFleetPolicy.Resolve(book, setup, 1, "Beta", false, Resource.Concrete));
            setup.players[1].isBot = false;
            setup.players[0].name = " BETA ";
            Assert.IsNull(ConstructionFleetPolicy.Resolve(book, setup, 1, "Beta", false, Resource.Concrete));
            setup.players[0].name = "Alpha";
            book.profiles.Add(new PlayerProfile { name = "beta" });
            Assert.IsNull(ConstructionFleetPolicy.Resolve(book, setup, 1, "Beta", false, Resource.Concrete));
        }

        [Test]
        public void PoolBoundsConcurrentVehiclesAndRepaintsReusedInstance()
        {
            var parent = new GameObject("Construction fleet test");
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Assert.IsNotNull(shader);
            var material = new Material(shader);
            var pool = new ConstructionFleetPool(parent.transform, material);
            try
            {
                var book = new ProfileBook();
                var a = new PlayerProfile { name = "Alpha" };
                CompanyIdentity.Store(book, a, CompanyIdentity.Create(a, "Alpha Co", "", "green", "white"));
                var value = FleetLivery.Read(book, a, "paver");
                var first = pool.Acquire(value);
                var second = pool.Acquire(value);
                Assert.IsNotNull(first); Assert.IsNotNull(second);
                Assert.AreNotSame(first, second);
                Assert.AreEqual(ConstructionFleetPool.MaxPerType, pool.ActiveCount);
                Assert.IsNull(pool.Acquire(value));
                pool.Release(first);
                pool.Release(first);
                Assert.IsFalse(first.Root.activeSelf);
                Assert.AreEqual(1, pool.ActiveCount);
                var next = pool.Acquire(FleetLivery.Preview(book, a, "paver", "reverse", false));
                Assert.AreSame(first, next);
                Assert.AreEqual(2, pool.Count);
                var block = new MaterialPropertyBlock();
                next.Root.transform.Find("Engine").GetComponent<Renderer>().GetPropertyBlock(block);
                var color = block.GetColor(Shader.PropertyToID(material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color"));
                Assert.That(color.r, Is.EqualTo(CompanyIdentity.Paint("white").r).Within(.0001f));
                Assert.That(color.g, Is.EqualTo(CompanyIdentity.Paint("white").g).Within(.0001f));
                Assert.That(color.b, Is.EqualTo(CompanyIdentity.Paint("white").b).Within(.0001f));
                Assert.IsNotNull(pool.Acquire(FleetLivery.Read(book, a, "mixer")));
                Assert.AreEqual(3, pool.ActiveCount);
                pool.Clear();
                Assert.AreEqual(0, pool.Count);
                Assert.AreEqual(0, pool.ActiveCount);
                Assert.AreEqual(0, parent.transform.childCount);
                Assert.IsNotNull(material);
            }
            finally
            {
                pool.Clear();
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void PolicyRejectsTutorialCampaignAndMissingProfile()
        {
            var book = new ProfileBook();
            var setup = new GameSetup();
            setup.players.Add(new PlayerSlot("Alpha", false));
            Assert.IsNull(ConstructionFleetPolicy.Resolve(book, setup, 0, "Alpha", false, null));
            book.profiles.Add(new PlayerProfile { name = "Alpha" });
            setup.practice = true;
            Assert.IsNull(ConstructionFleetPolicy.Resolve(book, setup, 0, "Alpha", false, null));
            setup.practice = false; setup.tutorial = true;
            Assert.IsNull(ConstructionFleetPolicy.Resolve(book, setup, 0, "Alpha", false, null));
            setup.tutorial = false; setup.campaignMission = "test";
            Assert.IsNull(ConstructionFleetPolicy.Resolve(book, setup, 0, "Alpha", false, null));
        }
    }
}
