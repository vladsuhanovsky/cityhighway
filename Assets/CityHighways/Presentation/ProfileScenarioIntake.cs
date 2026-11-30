using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityHighways.Presentation
{
    // Intake IDs are deliberately distinct from live CharacterCatalog IDs.
    // These sources are not equipable until fitted, reviewed and explicitly mapped.
    public static class ProfileScenarioIntake
    {
        public const string Root = "Assets/CityHighwaysLicensedArt/ScenarioV2/";
        public enum Slot { Body, Hair, Beard, Moustache, Outer, Top, Bottom, Headwear, Footwear, Gloves, Glasses }
        public sealed class Entry
        {
            public string Id { get; }
            public Slot Kind { get; }
            public string Gender { get; }
            public string ScenarioId { get; }
            public string Extension { get; }
            public string LocalPath => Root + "Source/" + Id + "." + Extension;
            public string SourceUrl => "https://app.scenario.com/assets?openAssetId=" + ScenarioId;
            internal Entry(string id, Slot kind, string gender, string scenarioId, string extension = "glb")
            { Id = id; Kind = kind; Gender = gender; ScenarioId = scenarioId; Extension = extension; }
            public bool Fits(string gender) =>
                (gender == CharacterCatalog.Male || gender == CharacterCatalog.Female) &&
                (Gender.Length == 0 || Gender == gender);
        }

        public static IReadOnlyList<Entry> Entries { get; } = Array.AsReadOnly(new Entry[]
        {
            new Entry("M03-3", Slot.Body, "m", "asset_H91SWRqKc24N4PetHTdeVF8D", "fbx"),
            new Entry("F01-B3-v2", Slot.Body, "f", "asset_ji3kuqGaU78PUBpHteskJuKs", "fbx"),
            new Entry("MH01", Slot.Hair, "m", "asset_bMgmKRidBxhoSjp9FoMi6fVC"),
            new Entry("MH02", Slot.Hair, "m", "asset_ftBvb3aqmxbGwiJh34rqBZL4"),
            new Entry("MH03", Slot.Hair, "m", "asset_v5xukqefFj5FcbHjNxbFpjUq"),
            new Entry("MH04", Slot.Hair, "m", "asset_8gMbwkhoBaqm8KiVgWAy4y1F"),
            new Entry("MH05", Slot.Hair, "m", "asset_jMAew5HfdNFwxKxCcf6Cyt23"),
            new Entry("FH01", Slot.Hair, "f", "asset_bN5YXgvQfXaR1UKQqnR1tkzp"),
            new Entry("FH02", Slot.Hair, "f", "asset_NNfq8T1VM7nWet9pBYH4HTdj"),
            new Entry("FH03", Slot.Hair, "f", "asset_K5CayPD6fARbsSriSrit4rQU"),
            new Entry("FH04", Slot.Hair, "f", "asset_XjLQK6UdweHgtpe7FDUoJxAx"),
            new Entry("FH05", Slot.Hair, "f", "asset_uxzsTSVyqaMQa4trX6qn5V6b"),
            new Entry("B01-v2", Slot.Beard, "m", "asset_NmjYMox6FcSVdXm1nHMCguE9"),
            new Entry("B02", Slot.Beard, "m", "asset_6D4DApZi7m7Hq791P2ck7nSA"),
            new Entry("B03", Slot.Beard, "m", "asset_baHy8sZ9Ev88cjFy3eia6iY1"),
            new Entry("B04", Slot.Beard, "m", "asset_FMD4nTXMWxxG65LyK9m6WPhK"),
            new Entry("ST01", Slot.Moustache, "m", "asset_YQUtrbtWXdSQ6dQcgbjrrv57"),
            new Entry("ST02", Slot.Moustache, "m", "asset_MjmBRAAZwddRRXxCBT5vMzCg"),
            new Entry("RW01", Slot.Outer, "", "asset_VgdajybcsegKhjoxh3Zie8SK"),
            new Entry("RW02", Slot.Top, "", "asset_Sbn8qpULATQdXjYQVD22ua5m"),
            new Entry("RW03", Slot.Bottom, "", "asset_aTWkH2GpU5qqHERywGxiVGWY"),
            new Entry("RW04", Slot.Headwear, "", "asset_N6mxrF78YRSE9CM54MFyidau"),
            new Entry("RW05", Slot.Footwear, "", "asset_qFJhiuc3jQkVxjWnwD9d1WLT"),
            new Entry("RW06", Slot.Gloves, "", "asset_xZSBcsg3nqqfVPhtYxWmyozN"),
            new Entry("RW07", Slot.Glasses, "", "asset_8oDzaayKJx9HzDd5Q5UAXhKg"),
        });

        // GLB fitting archive: original rigged source plus separately calibrated local trials.
        public enum GlbTrial { Base, Hair, Hardhat, Trousers, Workwear, Boots, Gloves, Vest, Glasses }

        public static string GlbTrialPath(bool female, GlbTrial trial)
        {
            string body = female ? "F01-B3-v2" : "M03-3";
            switch (trial)
            {
                case GlbTrial.Base: return Root + "Source/" + body + ".glb";
                case GlbTrial.Hair: return Root + "FittedTrials/" + body + "_HairFit.glb";
                case GlbTrial.Hardhat: return Root + "FittedTrials/" + body + "_HardhatFit.glb";
                case GlbTrial.Trousers: return Root + "FittedTrials/" + body + "_TrousersTrial.glb";
                case GlbTrial.Workwear: return Root + "FittedTrials/" + body + "_WorkwearTrial.glb";
                case GlbTrial.Boots: return Root + "FittedTrials/" + body + "_BootsTrial.glb";
                case GlbTrial.Gloves: return Root + "FittedTrials/" + body + "_GlovesTrial.glb";
                case GlbTrial.Vest: return Root + "FittedTrials/" + body + "_VestTrial.glb";
                case GlbTrial.Glasses: return Root + "FittedTrials/" + body + "_GlassesTrial.glb";
                default: throw new ArgumentOutOfRangeException(nameof(trial));
            }
        }

        // Exact names of the authored workwear nodes; no substring matching on bones.
        public static string WorkwearGroup(string nodeName)
        {
            switch (nodeName)
            {
                case "RW01_VestExtractTrial": return "Vest / RW01";
                case "RW07_FitTrial": return "Glasses / RW07";
                case "RW02_SkinnedTrial": return "Jacket / RW02";
                case "RW03_SkinnedTrial": return "Trousers / RW03";
                case "RW05_Left_BootTrial":
                case "RW05_Right_BootTrial": return "Boots / RW05";
                case "RW06_Left_GloveTrial":
                case "RW06_Right_GloveTrial": return "Gloves / RW06";
                default: return null;
            }
        }

        public const string FeetCoverageNode = "Feet_CoverageTrial";
        public const string LeftBootNode = "RW05_Left_BootTrial";
        public const string RightBootNode = "RW05_Right_BootTrial";

        // A missing/hidden boot must never hide the underlying body surface.
        // Body visibility is still controlled independently by the isolated trial.
        public static bool ShowFeetCoverage(bool bodyVisible, bool leftBootVisible,
            bool rightBootVisible, bool maskEnabled) =>
            bodyVisible && !(maskEnabled && leftBootVisible && rightBootVisible);

        public static Entry Find(string id)
        {
            foreach (var e in Entries) if (e.Id == id) return e;
            return null;
        }

        // Long hair may require additional skinning later. Clothing must not be
        // attached as a rigid mesh merely to pass this trial.
        public static bool TryRigidBone(Slot slot, out HumanBodyBones bone)
        {
            bone = HumanBodyBones.Head;
            return slot == Slot.Hair || slot == Slot.Beard || slot == Slot.Moustache ||
                slot == Slot.Headwear || slot == Slot.Glasses;
        }

        public static IEnumerable<Entry> CompatibleRigidEntries(string gender)
        {
            foreach (var e in Entries)
                if (e.Fits(gender) && TryRigidBone(e.Kind, out _))
                    yield return e;
        }

        public static bool ValidHumanoidClip(AnimationClip clip) =>
            clip != null && !clip.legacy && clip.humanMotion && clip.length > .001f;

        // Allow a partial set so a single downloaded motion can be tested first.
        // Never silently accept a generic clip as a retargeted humanoid motion.
        public static bool TryMotionSet(AnimationClip idle, AnimationClip walk, AnimationClip run,
            out AnimationClip[] clips, out string error)
        {
            clips = Array.Empty<AnimationClip>();
            error = null;
            var input = new[] { idle, walk, run };
            var labels = new[] { "Idle", "Walk", "Run" };
            var selected = new List<AnimationClip>();
            for (int i = 0; i < input.Length; i++)
            {
                if (input[i] == null) continue;
                if (!ValidHumanoidClip(input[i]))
                { error = labels[i] + " must be a non-legacy Humanoid clip with positive duration."; return false; }
                if (selected.Contains(input[i]))
                { error = "Assign different clips to different motion slots."; return false; }
                selected.Add(input[i]);
            }
            if (selected.Count == 0)
            { error = "Assign at least one imported Humanoid clip."; return false; }
            clips = selected.ToArray();
            return true;
        }

        public static bool TryGetHead(Animator animator, out Transform head)
        {
            head = null;
            if (animator == null || animator.avatar == null || !animator.avatar.isValid ||
                !animator.avatar.isHuman) return false;
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            return head != null;
        }
    }
}
