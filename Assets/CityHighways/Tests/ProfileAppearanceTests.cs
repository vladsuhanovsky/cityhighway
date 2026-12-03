using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CityHighways.Tests
{
    public sealed class ProfileAppearanceTests
    {
        [TestCase(0f, 0f)]
        [TestCase(90f, 90f)]
        [TestCase(180f, 180f)]
        [TestCase(270f, 270f)]
        [TestCase(360f, 0f)]
        [TestCase(-90f, 270f)]
        [TestCase(810f, 90f)]
        public void AbsolutePreviewAngleIsBounded(float input, float expected)
        {
            Assert.IsTrue(ProfileAvatarPreviewStage.TryNormalizeViewAngle(input, out float angle));
            Assert.AreEqual(expected, angle);
        }

        [Test]
        public void PreviewAngleRejectsNonFiniteInput()
        {
            Assert.IsFalse(ProfileAvatarPreviewStage.TryNormalizeViewAngle(float.NaN, out _));
            Assert.IsFalse(ProfileAvatarPreviewStage.TryNormalizeViewAngle(float.PositiveInfinity, out _));
            Assert.IsFalse(ProfileAvatarPreviewStage.TryNormalizeViewAngle(float.NegativeInfinity, out _));
        }

        [TestCase("m")]
        [TestCase("f")]
        public void AllCatalogItemsRoundTripThroughCosmeticSnapshot(string gender)
        {
            foreach (string slot in CharacterCatalog.Slots)
                foreach (var item in CharacterCatalog.ItemsIn(slot, gender))
                {
                    var outfit = Outfit.DefaultFor(gender).With(slot, item.id);
                    var appearance = ProfileAppearance.FromOutfit(outfit);
                    Assert.AreEqual(outfit.Serialize(), appearance.Serialized);
                    Assert.AreEqual(gender, appearance.Gender);
                    Assert.AreEqual(item.id, appearance.ToOutfit().Get(slot));
                    Assert.AreEqual(outfit.HiddenBy(slot) == null ? item.id : "", appearance.VisibleId(slot));
                }
        }

        [Test]
        public void ExtendedSlotsAppendWithoutChangingLegacySerializationOrder()
        {
            CollectionAssert.AreEqual(new[] {"body", "hair", "hat", "top", "bottom", "shoes", "accessory"},
                CharacterCatalog.Slots.Take(7).ToArray());
            CollectionAssert.AreEqual(new[] {"beard", "moustache", "glasses", "gloves", "outer"},
                CharacterCatalog.Slots.Skip(7).ToArray());
            Assert.AreEqual(CharacterCatalog.Slots.Length, CharacterCatalog.Slots.Distinct().Count());
            Assert.IsFalse(CharacterCatalog.IsKnownSlot(null));
            Assert.IsFalse(CharacterCatalog.IsKnownSlot("unknown"));
        }

        [TestCase("beard")]
        [TestCase("moustache")]
        [TestCase("glasses")]
        [TestCase("gloves")]
        [TestCase("outer")]
        public void ExtendedSlotIsOptionalAndHasNoImplicitLegacyDefault(string slot)
        {
            Assert.IsTrue(CharacterCatalog.IsKnownSlot(slot));
            Assert.IsTrue(CharacterCatalog.IsExtendedSlot(slot));
            Assert.IsFalse(CharacterCatalog.IsRequired(slot));
            Assert.IsEmpty(CharacterCatalog.DefaultFor(slot, CharacterCatalog.Male));
            Assert.IsEmpty(CharacterCatalog.DefaultFor(slot, CharacterCatalog.Female));
        }

        [TestCase("m")]
        [TestCase("f")]
        public void LegacyOutfitRemainsStableWithEmptyExtensionSlots(string gender)
        {
            var original = Outfit.DefaultFor(gender);
            var serialized = original.Serialize();
            var restored = Outfit.Parse(serialized);
            Assert.AreEqual(serialized, restored.Serialize());
            foreach (var slot in CharacterCatalog.Slots.Where(CharacterCatalog.IsExtendedSlot))
            {
                Assert.IsEmpty(restored.Get(slot));
                Assert.AreEqual(serialized, restored.With(slot, "").Serialize());
                Assert.AreEqual(serialized, restored.With(slot, "missing_scenario_id").Serialize());
                if (!CharacterCatalog.ItemsIn(slot, gender).Any())
                    Assert.IsFalse(CharacterCatalog.AvailableSlots(gender).Contains(slot));
            }
            Assert.AreEqual(serialized, restored.With(null, "body_light").Serialize());
            Assert.AreEqual(serialized, restored.With("unknown", "body_light").Serialize());
        }

        [Test]
        public void ExtendedDrawOrderPreservesLegacyRelativeOrderAndAddsEachLayerOnce()
        {
            var old = new[] {"body", "bottom", "shoes", "top", "hair", "accessory", "hat"};
            var order = CharacterCatalog.CompleteDrawOrder(old);
            CollectionAssert.AreEqual(old, order.Where(s => !CharacterCatalog.IsExtendedSlot(s)).ToArray());
            CollectionAssert.AreEquivalent(CharacterCatalog.Slots, order);
            Assert.Less(Array.IndexOf(order, "top"), Array.IndexOf(order, "outer"));
            Assert.Less(Array.IndexOf(order, "outer"), Array.IndexOf(order, "hair"));
            Assert.Less(Array.IndexOf(order, "beard"), Array.IndexOf(order, "hat"));
            Assert.Less(Array.IndexOf(order, "moustache"), Array.IndexOf(order, "hat"));
            Assert.Less(Array.IndexOf(order, "glasses"), Array.IndexOf(order, "hat"));
            Assert.Less(Array.IndexOf(order, "gloves"), Array.IndexOf(order, "accessory"));
            CollectionAssert.AreEqual(order, CharacterCatalog.CompleteDrawOrder(order));
        }

        [TestCase("beard", CharacterLayers.Socket.Head, ProfileCharacterSocket.Head)]
        [TestCase("moustache", CharacterLayers.Socket.Head, ProfileCharacterSocket.Head)]
        [TestCase("glasses", CharacterLayers.Socket.Head, ProfileCharacterSocket.Head)]
        [TestCase("gloves", CharacterLayers.Socket.Hand, ProfileCharacterSocket.Hand)]
        [TestCase("outer", CharacterLayers.Socket.Chest, ProfileCharacterSocket.Chest)]
        public void ExtendedSlotsUseCompatibleLegacyAnchors(string slot, CharacterLayers.Socket layer,
            ProfileCharacterSocket anchor)
        {
            Assert.AreEqual(layer, CharacterLayers.SocketOf(slot));
            Assert.AreEqual(anchor, ProfileCharacterLibrary.SocketFor(slot));
        }

        [Test]
        public void WearRejectsWrongSlotAndUnknownSlotWithoutMutatingProfile()
        {
            var profile = new PlayerProfile { outfit = Outfit.Default.Serialize(), wallet = 10 };
            string before = profile.outfit;
            Profiles.Wear(profile, "top", "body_light");
            Profiles.Wear(profile, "unknown", "");
            Profiles.Wear(profile, "beard", "B01-v2");
            Assert.AreEqual(before, profile.outfit);
            Assert.AreEqual(10, profile.wallet);
        }

        [Test]
        public void HiddenTieRemainsEquippedButNotVisible()
        {
            var outfit = Outfit.Default.With("accessory", "acc_tie").With("top", "top_sweater");
            var snapshot = ProfileAppearance.FromOutfit(outfit);
            Assert.AreEqual("acc_tie", snapshot.ToOutfit().Get("accessory"));
            Assert.AreEqual("", snapshot.VisibleId("accessory"));
            Assert.AreEqual("acc_tie", ProfileAppearance.FromOutfit(snapshot.ToOutfit().With("top", "top_shirt")).VisibleId("accessory"));
        }

        [Test]
        public void LegacySweaterWithoutHidesMetadataStillHidesOnlyTie()
        {
            var sweater = new CharacterItem { id = "top_sweater", slot = "top" };
            var tie = new CharacterItem { id = "acc_tie", slot = "accessory" };
            var radio = new CharacterItem { id = "acc_radio", slot = "accessory" };
            Assert.IsTrue(sweater.Hides(tie));
            Assert.IsFalse(sweater.Hides(radio));
            sweater.hides = Array.Empty<string>();
            Assert.IsTrue(sweater.Hides(tie));
            sweater.hides = new[] { "acc_radio" };
            Assert.IsFalse(sweater.Hides(tie));
            Assert.IsTrue(sweater.Hides(radio));
            sweater.hides = new[] { "accessory" };
            Assert.IsTrue(sweater.Hides(tie));
            Assert.IsTrue(sweater.Hides(radio));
            Assert.IsFalse(new CharacterItem { id = "top_shirt", slot = "top" }.Hides(tie));
        }

        [TestCase("body=unknown;top=../../secret;hat=unknown")]
        [TestCase("body=body_f_light;hat=hat_hardhat")]
        public void UnknownAndIncompatibleIdsNeverBecomeVisualReferences(string raw)
        {
            var look = new PlayerLook("", "", "", raw);
            var snapshot = ProfileAppearance.FromLook(look);
            foreach (var slot in CharacterCatalog.Slots)
            {
                var id = snapshot.VisibleId(slot);
                if (string.IsNullOrEmpty(id)) continue;
                var item = CharacterCatalog.Item(id);
                Assert.IsNotNull(item);
                Assert.AreEqual(slot, item.slot);
                Assert.IsTrue(item.Fits(snapshot.Gender));
            }
            Assert.AreEqual("", snapshot.VisibleId("hat"));
        }

        [Test]
        public void OversizedAppearanceFallsBackToDefault()
        {
            Assert.AreEqual(Outfit.Default.Serialize(),
                ProfileAppearance.FromSerialized(new string('x', ProfileAppearance.MaxSerializedLength + 1)).Serialized);
        }

        [TestCase("m")]
        [TestCase("f")]
        public void RigAppliesOneVariantPerVisibleSlotWithoutChangingProfile(string gender)
        {
            var owner = new GameObject("Test rig");
            try
            {
                var rig = owner.AddComponent<ProfileAvatarRig>();
                var items = CharacterCatalog.Slots.SelectMany(s => CharacterCatalog.ItemsIn(s, gender)).ToArray();
                var visuals = Configure(rig, gender, items.Select(i => i.id).ToArray());
                Assert.IsTrue(rig.TryValidate(out var error), error);
                Assert.IsEmpty(rig.MissingCatalogIds());
                var outfit = Outfit.DefaultFor(gender);
                var appearance = ProfileAppearance.FromOutfit(outfit);
                Assert.IsTrue(rig.TryApply(appearance, out error), error);
                foreach (var item in items)
                    Assert.AreEqual(appearance.VisibleId(item.slot) == item.id, visuals[item.id].activeSelf, item.id);
                var hat = CharacterCatalog.ItemsIn("hat", gender).First();
                var next = ProfileAppearance.FromOutfit(outfit.With("hat", hat.id));
                Assert.IsTrue(rig.TryApply(next, out error), error);
                Assert.IsTrue(visuals[hat.id].activeSelf);
                Assert.AreEqual("", outfit.Get("hat"));
                Assert.IsTrue(rig.TryApply(appearance, out error), error);
                Assert.IsFalse(visuals[hat.id].activeSelf);
            }
            finally { Object.DestroyImmediate(owner); }
        }

        [Test]
        public void IncompleteRigDoesNotApplyPartialOutfit()
        {
            var owner = new GameObject("Incomplete rig");
            try
            {
                var rig = owner.AddComponent<ProfileAvatarRig>();
                var visuals = Configure(rig, "m", new[] { "body_light", "hat_hardhat" });
                visuals["body_light"].SetActive(false);
                visuals["hat_hardhat"].SetActive(true);
                Assert.IsFalse(rig.TryApply(ProfileAppearance.FromOutfit(Outfit.Default), out var error));
                StringAssert.Contains("Missing visual binding", error);
                Assert.IsFalse(visuals["body_light"].activeSelf);
                Assert.IsTrue(visuals["hat_hardhat"].activeSelf);
                Assert.Contains("hair_short", rig.MissingCatalogIds());
            }
            finally { Object.DestroyImmediate(owner); }
        }

        [TestCase("duplicate")]
        [TestCase("nested")]
        [TestCase("wrong-gender")]
        [TestCase("external")]
        public void RigRejectsInvalidBindings(string kind)
        {
            var owner = new GameObject("Invalid rig");
            var outside = new GameObject("External");
            try
            {
                var rig = owner.AddComponent<ProfileAvatarRig>();
                var ids = kind == "wrong-gender" ? new[] { "body_f_light", "hat_hardhat" } : new[] { "body_light", "hat_hardhat" };
                var visuals = Configure(rig, "m", ids);
                var data = new SerializedObject(rig);
                var bindings = data.FindProperty("bindings");
                var second = bindings.GetArrayElementAtIndex(1);
                if (kind == "duplicate") second.FindPropertyRelative("itemId").stringValue = ids[0];
                if (kind == "external") second.FindPropertyRelative("visual").objectReferenceValue = outside;
                data.ApplyModifiedPropertiesWithoutUndo();
                if (kind == "nested") visuals[ids[1]].transform.SetParent(visuals[ids[0]].transform);
                Assert.IsFalse(rig.TryValidate(out var error));
                Assert.IsNotEmpty(error);
            }
            finally { Object.DestroyImmediate(owner); Object.DestroyImmediate(outside); }
        }

        [TestCase("m")]
        [TestCase("f")]
        public void BodyCoverageCombinesVisibleItemsAndRestoresRegions(string gender)
        {
            var owner = new GameObject("Segmented body rig");
            var mesh = new Mesh();
            try
            {
                var rig = owner.AddComponent<ProfileAvatarRig>();
                var ids = CharacterCatalog.Slots.SelectMany(s => CharacterCatalog.ItemsIn(s, gender)).Select(i => i.id).ToArray();
                var visuals = Configure(rig, gender, ids);
                var bone = new GameObject("Persistent bone").transform;
                bone.SetParent(owner.transform, false);
                mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
                mesh.triangles = new[] {0, 1, 2};
                mesh.bindposes = new[] { Matrix4x4.identity };
                var regions = new List<ProfileBodyCoverage.RegionBinding>();
                foreach (var item in CharacterCatalog.ItemsIn("body", gender))
                    foreach (var region in new[] { ProfileBodyRegion.Torso, ProfileBodyRegion.Pelvis, ProfileBodyRegion.Feet })
                    {
                        var obj = new GameObject(region.ToString());
                        obj.transform.SetParent(visuals[item.id].transform, false);
                        var renderer = obj.AddComponent<SkinnedMeshRenderer>();
                        renderer.sharedMesh = mesh; renderer.bones = new[] { bone }; renderer.rootBone = bone;
                        regions.Add(new ProfileBodyCoverage.RegionBinding { bodyId = item.id, region = region, renderer = renderer });
                    }
                string vest = gender == "m" ? "top_vest" : "top_f_vest";
                string trousers = CharacterCatalog.DefaultFor("bottom", gender);
                var coverage = owner.AddComponent<ProfileBodyCoverage>();
                ConfigureCoverage(coverage, regions.ToArray(), new[] {
                    new ProfileBodyCoverage.ItemCoverage {itemId = vest, hides = ProfileBodyRegion.Torso | ProfileBodyRegion.Pelvis},
                    new ProfileBodyCoverage.ItemCoverage {itemId = trousers, hides = ProfileBodyRegion.Pelvis}
                });
                var outfit = Outfit.DefaultFor(gender).With("top", vest);
                var look = ProfileAppearance.FromOutfit(outfit);
                Assert.IsTrue(rig.TryApply(look, out var error), error);
                foreach (var region in regions)
                    Assert.AreEqual(region.region == ProfileBodyRegion.Feet, region.renderer.enabled);
                Assert.IsTrue(rig.TryApply(ProfileAppearance.FromOutfit(outfit.With("top", CharacterCatalog.DefaultFor("top", gender))), out error), error);
                foreach (var region in regions)
                    Assert.AreEqual(region.region != ProfileBodyRegion.Pelvis, region.renderer.enabled);
                Assert.IsTrue(bone.gameObject.activeSelf);
                Assert.AreEqual(vest, look.EquippedId("top"));

                // Invalid mask targets must not mutate any previously applied outfit.
                var previous = visuals.ToDictionary(pair => pair.Key, pair => pair.Value.activeSelf);
                regions[0].region = ProfileBodyRegion.Torso | ProfileBodyRegion.Feet;
                ConfigureCoverage(coverage, regions.ToArray(), new[] {
                    new ProfileBodyCoverage.ItemCoverage {itemId = vest, hides = ProfileBodyRegion.Torso}
                });
                Assert.IsFalse(rig.TryApply(look, out error));
                foreach (var pair in previous) Assert.AreEqual(pair.Value, visuals[pair.Key].activeSelf);
                foreach (var region in regions.Skip(1))
                    Assert.AreEqual(region.region != ProfileBodyRegion.Pelvis, region.renderer.enabled);
            }
            finally { Object.DestroyImmediate(owner); Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void HiddenAccessoryDoesNotContributeCoverage()
        {
            var owner = new GameObject("Coverage rig");
            var mesh = new Mesh();
            try
            {
                var rig = owner.AddComponent<ProfileAvatarRig>();
                var ids = CharacterCatalog.Slots.SelectMany(s => CharacterCatalog.ItemsIn(s, "m")).Select(i => i.id).ToArray();
                var visuals = Configure(rig, "m", ids);
                var bone = new GameObject("Bone").transform;
                bone.SetParent(owner.transform, false);
                mesh.bindposes = new[] { Matrix4x4.identity };
                var regions = CharacterCatalog.ItemsIn("body", "m").Select(item =>
                {
                    var renderer = visuals[item.id].AddComponent<SkinnedMeshRenderer>();
                    renderer.sharedMesh = mesh; renderer.bones = new[] {bone}; renderer.rootBone = bone;
                    return new ProfileBodyCoverage.RegionBinding { bodyId = item.id, region = ProfileBodyRegion.Torso, renderer = renderer };
                }).ToArray();
                var coverage = owner.AddComponent<ProfileBodyCoverage>();
                ConfigureCoverage(coverage, regions, new[] {
                    new ProfileBodyCoverage.ItemCoverage { itemId = "acc_tie", hides = ProfileBodyRegion.Torso }
                });
                var outfit = Outfit.Default.With("top", "top_shirt").With("accessory", "acc_tie");
                Assert.IsTrue(rig.TryApply(ProfileAppearance.FromOutfit(outfit), out var error), error);
                Assert.IsTrue(regions.All(x => !x.renderer.enabled));
                var hidden = ProfileAppearance.FromOutfit(outfit.With("top", "top_sweater"));
                Assert.IsTrue(rig.TryApply(hidden, out error), error);
                Assert.IsTrue(regions.All(x => x.renderer.enabled));
                Assert.AreEqual("acc_tie", hidden.EquippedId("accessory"));
            }
            finally { Object.DestroyImmediate(owner); Object.DestroyImmediate(mesh); }
        }

        static void ConfigureCoverage(ProfileBodyCoverage coverage, ProfileBodyCoverage.RegionBinding[] regions,
            ProfileBodyCoverage.ItemCoverage[] items)
        {
            var data = new SerializedObject(coverage);
            var r = data.FindProperty("regions"); r.arraySize = regions.Length;
            for (int i = 0; i < regions.Length; i++)
            {
                var entry = r.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("bodyId").stringValue = regions[i].bodyId;
                entry.FindPropertyRelative("region").intValue = (int)regions[i].region;
                entry.FindPropertyRelative("renderer").objectReferenceValue = regions[i].renderer;
            }
            var rules = data.FindProperty("items"); rules.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++)
            {
                var entry = rules.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("itemId").stringValue = items[i].itemId;
                entry.FindPropertyRelative("hides").intValue = (int)items[i].hides;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        static Dictionary<string, GameObject> Configure(ProfileAvatarRig rig, string gender, string[] ids)
        {
            var visuals = new Dictionary<string, GameObject>();
            var data = new SerializedObject(rig);
            data.FindProperty("gender").stringValue = gender;
            var entries = data.FindProperty("bindings");
            entries.arraySize = ids.Length;
            for (int i = 0; i < ids.Length; i++)
            {
                var visual = new GameObject(ids[i]);
                visual.transform.SetParent(rig.transform, false);
                visuals.Add(ids[i], visual);
                var entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("itemId").stringValue = ids[i];
                entry.FindPropertyRelative("visual").objectReferenceValue = visual;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            return visuals;
        }

        [TestCase("m")]
        [TestCase("f")]
        public void CompatibilityAdapterUsesCanonicalSnapshotForEveryCatalogItem(string gender)
        {
            foreach (var slot in CharacterCatalog.Slots)
                foreach (var item in CharacterCatalog.ItemsIn(slot, gender))
                {
                    var outfit = Outfit.DefaultFor(gender).With(slot, item.id);
                    var canonical = ProfileAppearance.FromOutfit(outfit);
                    var adapter = ProfileCharacterAppearance.FromLook(outfit.Serialize());
                    Assert.AreEqual(canonical.Serialized, adapter.Serialized);
                    Assert.AreEqual(item.id, canonical.EquippedId(slot));
                    foreach (var s in CharacterCatalog.Slots)
                    {
                        Assert.AreEqual(canonical.EquippedId(s), adapter.Equipped(s));
                        Assert.AreEqual(canonical.VisibleId(s), adapter.Visible(s));
                    }
                }
        }

        [Test]
        public void CanonicalProfileSnapshotSeparatesTryOnAndOwnership()
        {
            var paid = CharacterCatalog.ItemsIn("hat", "m").First(i => i.price > 0);
            var profile = new PlayerProfile { outfit = Outfit.Default.With("hat", paid.id).Serialize(), wallet = 25 };
            Assert.AreEqual(paid.id, ProfileAppearance.FromSerialized(profile.outfit).EquippedId("hat"));
            Assert.AreEqual("", ProfileAppearance.FromProfile(profile).EquippedId("hat"));
            profile.owned.Add(paid.id);
            var snapshot = ProfileAppearance.FromProfile(profile);
            Assert.AreEqual(paid.id, snapshot.EquippedId("hat"));
            Assert.AreEqual(snapshot.Serialized, ProfileCharacterAppearance.FromProfile(profile).Serialized);
            profile.owned.Clear();
            Assert.AreEqual(paid.id, snapshot.EquippedId("hat"));
            Assert.AreEqual(25, profile.wallet);
            Assert.IsEmpty(profile.history);
        }

        [Test]
        public void CanonicalSnapshotHandlesNullAndUnknownSlots()
        {
            var snapshot = ProfileAppearance.FromProfile(null);
            Assert.AreEqual(Outfit.Default.Serialize(), snapshot.Serialized);
            Assert.AreEqual("", snapshot.EquippedId(null));
            Assert.AreEqual("", snapshot.VisibleId("unknown"));
            Assert.AreEqual("", snapshot.EquippedId("unknown"));
        }

        [TestCase("m", ProfileAvatarPreviewStage.MaleResource)]
        [TestCase("f", ProfileAvatarPreviewStage.FemaleResource)]
        [TestCase("unknown", null)]
        [TestCase(null, null)]
        public void RuntimePreviewUsesOnlyFixedAuthoredResources(string gender, string expected)
        {
            Assert.AreEqual(expected, ProfileAvatarPreviewStage.ResourceFor(gender));
        }

        [Test]
        public void DetachedPreviewKeepsFallbackAndDoesNotAllocateOrLoad()
        {
            var fallback = new UnityEngine.UIElements.VisualElement();
            int loads = 0;
            var stage = new ProfileAvatarPreviewStage(fallback, _ => { loads++; return null; });
            stage.Show(ProfileAppearance.FromOutfit(Outfit.Default));
            Assert.AreSame(stage, fallback.parent);
            Assert.IsFalse(stage.IsShowing3D);
            stage.SetDebugFallback(true);
            stage.SetDebugFallback(false);
            stage.Release();
            stage.Release();
            Assert.AreEqual(0, loads);
            Assert.IsFalse(stage.IsShowing3D);
            Assert.AreEqual(1f, fallback.style.opacity.value);
        }

        [TestCase("m")]
        [TestCase("f")]
        public void ProceduralPrototypeCoversAllCatalogItemsWithVisibleGeometry(string gender)
        {
            var root = ProfileAvatarPrototype.Build(gender, _ => null);
            try
            {
                var rig = root.GetComponent<ProfileAvatarRig>();
                Assert.IsTrue(rig.TryValidate(out var error), error);
                Assert.IsEmpty(rig.MissingCatalogIds());
                Assert.IsEmpty(root.GetComponentsInChildren<Collider>(true));
                foreach (var slot in CharacterCatalog.Slots)
                    foreach (var item in CharacterCatalog.ItemsIn(slot, gender))
                    {
                        var variant = root.transform.Find(item.id);
                        Assert.IsNotNull(variant, item.id);
                        Assert.IsNotEmpty(variant.GetComponentsInChildren<MeshRenderer>(true), item.id);
                        var snapshot = ProfileAppearance.FromOutfit(Outfit.DefaultFor(gender).With(slot, item.id));
                        Assert.IsTrue(rig.TryApply(snapshot, out error), error);
                        foreach (var s in CharacterCatalog.Slots)
                            foreach (var other in CharacterCatalog.ItemsIn(s, gender))
                                Assert.AreEqual(snapshot.VisibleId(s) == other.id,
                                    root.transform.Find(other.id).gameObject.activeSelf, other.id);
                    }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase("m", ProfileAvatarPreviewStage.MaleArtResource)]
        [TestCase("f", ProfileAvatarPreviewStage.FemaleArtResource)]
        public void DetailedArtRetainsEveryWardrobeBindingAndArticulatedDetails(string gender, string path)
        {
            var root = ProfileAvatarPrototype.Build(gender, _ => null, true);
            try
            {
                var rig = root.GetComponent<ProfileAvatarRig>();
                var motion = root.GetComponent<ProfileAvatarMotion>();
                Assert.AreEqual(path, ProfileAvatarPreviewStage.ArtResourceFor(gender));
                Assert.IsTrue(rig.TryValidate(out var error), error);
                Assert.IsEmpty(rig.MissingCatalogIds());
                Assert.IsTrue(motion.IsValid());
                Assert.IsEmpty(root.GetComponentsInChildren<Collider>(true));
                foreach (var slot in CharacterCatalog.Slots)
                    foreach (var item in CharacterCatalog.ItemsIn(slot, gender))
                    {
                        var variant = root.transform.Find(item.id);
                        Assert.IsNotNull(variant, item.id);
                        Assert.IsNotEmpty(variant.GetComponentsInChildren<MeshRenderer>(true), item.id);
                        Assert.IsTrue(rig.TryApply(ProfileAppearance.FromOutfit(
                            Outfit.DefaultFor(gender).With(slot,item.id)), out error),error);
                    }
                var outfit = Outfit.DefaultFor(gender);
                var body = root.transform.Find(outfit.Get("body"));
                Assert.IsNotNull(body.Find("Joint_Head/Jaw"));
                Assert.IsNotNull(body.Find("Joint_LeftArm/Thumb"));
                var vest = CharacterCatalog.ItemsIn("top",gender).First(i=>i.id.Contains("vest"));
                var top = root.transform.Find(vest.id);
                Assert.IsNotNull(top.Find("Utility pocket"));
                Assert.IsNotNull(top.Find("Joint_LeftArm/Sleeve hem"));
                Assert.IsTrue(motion.TrySample(ProfileAvatarMotionMode.Walk,.25f));
                Assert.IsTrue(motion.TrySample(ProfileAvatarMotionMode.Still,0f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void PreferredArtSelectionFallsBackToCompatibleLegacyAndUsesOnlyFixedPaths()
        {
            var art = ProfileAvatarPrototype.Build("m",_=>null,true);
            var old = ProfileAvatarPrototype.Build("m",_=>null);
            var wrong = ProfileAvatarPrototype.Build("f",_=>null,true);
            try
            {
                var detailed = art.GetComponent<ProfileAvatarRig>();
                var legacy = old.GetComponent<ProfileAvatarRig>();
                var other = wrong.GetComponent<ProfileAvatarRig>();
                var calls = new System.Collections.Generic.List<string>();
                Assert.AreSame(detailed,ProfileAvatarPreviewStage.SelectPreviewRig("m",path=>
                {
                    calls.Add(path);
                    return detailed;
                }));
                CollectionAssert.AreEqual(new[]{ProfileAvatarPreviewStage.MaleHumanoidResource, ProfileAvatarPreviewStage.MaleArtResource},calls);
                calls.Clear();
                Assert.AreSame(legacy,ProfileAvatarPreviewStage.SelectPreviewRig("m",path=>
                {
                    calls.Add(path);
                    return path == ProfileAvatarPreviewStage.MaleArtResource ? other : legacy;
                }));
                CollectionAssert.AreEqual(new[]{ProfileAvatarPreviewStage.MaleHumanoidResource, ProfileAvatarPreviewStage.MaleArtResource,
                    ProfileAvatarPreviewStage.MaleResource},calls);
                Assert.IsNull(ProfileAvatarPreviewStage.SelectPreviewRig("m",_=>null));
                Assert.IsNull(ProfileAvatarPreviewStage.SelectPreviewRig("unknown",
                    _=>throw new InvalidOperationException("Unexpected load")));
            }
            finally { Object.DestroyImmediate(art); Object.DestroyImmediate(old); Object.DestroyImmediate(wrong); }
        }

        [TestCase("m", ProfileAvatarPreviewStage.MaleHumanoidResource)]
        [TestCase("f", ProfileAvatarPreviewStage.FemaleHumanoidResource)]
        public void InvalidHumanoidContractCannotOverrideProceduralFallback(string gender, string path)
        {
            var invalid = ProfileAvatarPrototype.Build(gender,_=>null);
            var fallback = ProfileAvatarPrototype.Build(gender,_=>null,true);
            try
            {
                var art = invalid.AddComponent<ProfileHumanoidArt>();
                Assert.IsFalse(art.TryValidate(out var error));
                Assert.IsNotEmpty(error);
                Assert.AreEqual(path,ProfileAvatarPreviewStage.HumanoidResourceFor(gender));
                var selected = ProfileAvatarPreviewStage.SelectPreviewRig(gender,p=>
                    p==path?invalid.GetComponent<ProfileAvatarRig>():fallback.GetComponent<ProfileAvatarRig>());
                Assert.AreSame(fallback.GetComponent<ProfileAvatarRig>(),selected);
                var rig = invalid.GetComponent<ProfileAvatarRig>();
                Assert.IsTrue(rig.IsStableSkeletonTransform(invalid.transform));
                Assert.IsFalse(rig.IsStableSkeletonTransform(invalid.transform.Find(Outfit.DefaultFor(gender).Get("body"))));
                Assert.IsFalse(rig.IsStableSkeletonTransform(null));
            }
            finally { Object.DestroyImmediate(invalid); Object.DestroyImmediate(fallback); }
        }

        [Test]
        public void DetailedArtPairPersistsWithoutOverwritingExistingOutput()
        {
            string folder = "Assets/CharacterArtTest_" + Guid.NewGuid().ToString("N");
            try
            {
                ProfileAvatarPrototypeAssets.GeneratePair(folder,true);
                foreach (var gender in new[]{"m","f"})
                {
                    var path = folder + (gender=="m"?"/Male.prefab":"/Female.prefab");
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    Assert.IsNotNull(prefab);
                    Assert.DoesNotThrow(()=>ProfileAvatarPrototypeAssets.ValidatePrefab(prefab,gender));
                    var body = prefab.transform.Find(Outfit.DefaultFor(gender).Get("body"));
                    Assert.IsNotNull(body.Find("Joint_Head/Jaw"));
                }
                Assert.Throws<InvalidOperationException>(()=>ProfileAvatarPrototypeAssets.GeneratePair(folder,true));
            }
            finally { if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder); }
        }

        [Test]
        public void ProceduralPrototypeRejectsUnsupportedGenderAndMissingMaterialResolver()
        {
            Assert.Throws<ArgumentException>(() => ProfileAvatarPrototype.Build("unknown", _ => null));
            Assert.Throws<ArgumentNullException>(() => ProfileAvatarPrototype.Build("m", null));
        }

        [Test]
        public void GeneratedPrototypePairRoundTripsThroughPrefabAssets()
        {
            string folder = "Assets/AvatarPrototypeTest_" + Guid.NewGuid().ToString("N");
            try
            {
                ProfileAvatarPrototypeAssets.GeneratePair(folder);
                Assert.IsTrue(ProfileAvatarPrototypeAssets.OutputExists(folder));
                foreach (string gender in new[] { "m", "f" })
                {
                    string path = folder + (gender == "m" ? "/Male.prefab" : "/Female.prefab");
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    Assert.IsNotNull(prefab);
                    Assert.DoesNotThrow(() => ProfileAvatarPrototypeAssets.ValidatePrefab(prefab, gender));
                    var clone = Object.Instantiate(prefab);
                    try
                    {
                        var rig = clone.GetComponent<ProfileAvatarRig>();
                        var motion = clone.GetComponent<ProfileAvatarMotion>();
                        Assert.IsNotNull(motion);
                        Assert.IsTrue(motion.TrySample(ProfileAvatarMotionMode.Walk, .25f));
                        Assert.IsTrue(motion.TrySample(ProfileAvatarMotionMode.Still, 0f));
                        var hat = CharacterCatalog.ItemsIn("hat", gender).First();
                        var look = ProfileAppearance.FromOutfit(Outfit.DefaultFor(gender).With("hat", hat.id));
                        Assert.IsTrue(rig.TryApply(look, out var error), error);
                        Assert.IsTrue(clone.transform.Find(hat.id).gameObject.activeSelf);
                        Assert.IsFalse(prefab.transform.Find(hat.id).gameObject.activeSelf);
                        foreach (var renderer in clone.GetComponentsInChildren<MeshRenderer>())
                            Assert.IsNotNull(renderer.sharedMaterial);
                    }
                    finally { Object.DestroyImmediate(clone); }
                }
                string malePath = folder + "/Male.prefab";
                string guid = AssetDatabase.AssetPathToGUID(malePath);
                Assert.Throws<InvalidOperationException>(() => ProfileAvatarPrototypeAssets.GeneratePair(folder));
                Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(malePath));
                Assert.DoesNotThrow(() => ProfileAvatarPrototypeAssets.ValidatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(malePath), "m"));
            }
            finally
            {
                if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void PrototypeGenerationRefusesOccupiedOutputWithoutTouchingIt()
        {
            string name = "AvatarPrototypeOccupied_" + Guid.NewGuid().ToString("N");
            string folder = "Assets/" + name;
            try
            {
                Assert.IsNotEmpty(AssetDatabase.CreateFolder("Assets", name));
                Assert.IsNotEmpty(AssetDatabase.CreateFolder(folder, "PrototypeMaterials"));
                Assert.Throws<InvalidOperationException>(() => ProfileAvatarPrototypeAssets.GeneratePair(folder));
                Assert.IsTrue(AssetDatabase.IsValidFolder(folder + "/PrototypeMaterials"));
                Assert.IsNull(AssetDatabase.LoadMainAssetAtPath(folder + "/Male.prefab"));
                Assert.IsNull(AssetDatabase.LoadMainAssetAtPath(folder + "/Female.prefab"));
            }
            finally
            {
                if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void PrototypePersistenceRejectsInvalidInputs()
        {
            Assert.Throws<ArgumentException>(() => ProfileAvatarPrototypeAssets.GeneratePair(null));
            Assert.Throws<ArgumentException>(() => ProfileAvatarPrototypeAssets.GeneratePair("Assets/../Other"));
            Assert.Throws<InvalidOperationException>(() => ProfileAvatarPrototypeAssets.ValidatePrefab(null, "m"));
            var root = new GameObject("Invalid prototype");
            try { Assert.Throws<InvalidOperationException>(() => ProfileAvatarPrototypeAssets.ValidatePrefab(root, "m")); }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase("m")]
        [TestCase("f")]
        public void PrototypeMotionKeepsClothingAndLimbsInSyncAndRestoresRestPose(string gender)
        {
            var root = ProfileAvatarPrototype.Build(gender, _ => null);
            try
            {
                var motion = root.GetComponent<ProfileAvatarMotion>();
                Assert.IsTrue(motion.IsValid());
                var outfit = Outfit.DefaultFor(gender);
                Transform Joint(string slot, string name) => root.transform.Find(outfit.Get(slot) + "/Joint_" + name);
                var arm = Joint("body", "LeftArm");
                var sleeve = Joint("top", "LeftArm");
                var leg = Joint("bottom", "LeftLeg");
                var shoe = Joint("shoes", "LeftLeg");
                var rightLeg = Joint("bottom", "RightLeg");
                var head = Joint("body", "Head");
                var hair = Joint("hair", "Head");
                foreach (var t in new[] {arm,sleeve,leg,shoe,rightLeg,head,hair}) Assert.IsNotNull(t);
                Assert.IsTrue(motion.TrySample(ProfileAvatarMotionMode.Walk, .25f));
                Assert.Greater(Quaternion.Angle(Quaternion.identity, arm.localRotation), 10f);
                Assert.Greater(Quaternion.Angle(leg.localRotation, rightLeg.localRotation), 30f);
                Assert.Less(Quaternion.Angle(arm.localRotation, sleeve.localRotation), .01f);
                Assert.Less(Quaternion.Angle(leg.localRotation, shoe.localRotation), .01f);
                Assert.Less(Quaternion.Angle(head.localRotation, hair.localRotation), .01f);
                var before = leg.localRotation;
                Assert.IsFalse(motion.TrySample(ProfileAvatarMotionMode.Walk, float.NaN));
                Assert.AreEqual(before, leg.localRotation);
                Assert.IsTrue(motion.TrySample(ProfileAvatarMotionMode.Idle, .25f));
                Assert.Less(Quaternion.Angle(Quaternion.identity, leg.localRotation), .01f);
                Assert.IsTrue(motion.TrySample(ProfileAvatarMotionMode.Still, .5f));
                foreach (var t in new[] {arm,sleeve,leg,shoe,rightLeg,head,hair})
                    Assert.Less(Quaternion.Angle(Quaternion.identity, t.localRotation), .01f);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void EmptyMotionContractRejectsSampling()
        {
            var root = new GameObject("Invalid motion");
            try
            {
                var motion = root.AddComponent<ProfileAvatarMotion>();
                Assert.IsFalse(motion.IsValid());
                Assert.IsFalse(motion.TrySample(ProfileAvatarMotionMode.Idle, 0f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ItemCropClampsAndFallsBackForInvalidBounds()
        {
            var item = new CharacterItem { bounds = new[] { -16, 76, 272, 384 } };
            var rect = WardrobeItemPreview.Crop(item);
            Assert.AreEqual(0f, rect.xMin);
            Assert.AreEqual(0.5f, rect.xMax, 0.0001f);
            Assert.AreEqual(0.5f, rect.height, 0.0001f);
            item.bounds = new[] { 700, 0, 20, 20 };
            Assert.AreEqual(new Rect(0, 0, 1, 1), WardrobeItemPreview.Crop(item));
            Assert.AreEqual(new Rect(0, 0, 1, 1), WardrobeItemPreview.Crop(null));
        }
    }
}
