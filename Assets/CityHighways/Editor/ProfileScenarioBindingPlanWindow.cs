using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Presentation;
using UnityEditor;
using UnityEngine;

public sealed class ProfileScenarioBindingPlanWindow : EditorWindow
{
    const string Key = ProfileScenarioBindingPlan.LocalPreferenceKey;
    ProfileScenarioBindingPlan plan;
    ProfileAvatarRig rig;
    Vector2 scroll;
    string status = "";
    bool showMissing;

    [MenuItem("City Highways/Profile/Scenario V2 Catalog Binding Plan")]
    static void Open() => GetWindow<ProfileScenarioBindingPlanWindow>("V2 Binding Plan");

    void OnEnable() => Reload();

    void Reload()
    {
        try
        {
            plan = JsonUtility.FromJson<ProfileScenarioBindingPlan>(EditorPrefs.GetString(Key, "{}"))
                ?? new ProfileScenarioBindingPlan();
        }
        catch (Exception ex) { plan = new ProfileScenarioBindingPlan(); status = "Invalid local plan: " + ex.Message; }
        if (plan.rows == null) plan.rows = Array.Empty<ProfileScenarioBindingPlan.Row>();
    }

    void OnGUI()
    {
        if (plan == null) Reload();
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.HelpBox("Local mapping plan only. Select an existing catalog item that genuinely matches the source; a slot match does not establish visual equivalence. No catalog, price, prefab or player profile is changed.", MessageType.Info);
        var rows = plan.rows.ToList();
        int remove = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i] ?? (rows[i] = new ProfileScenarioBindingPlan.Row());
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Mapping " + (i + 1), EditorStyles.boldLabel);
                    if (GUILayout.Button("Remove", GUILayout.Width(75))) remove = i;
                }
                int gender = EditorGUILayout.Popup("Body", row.gender == CharacterCatalog.Female ? 1 : 0,
                    new[] { "M03-3", "F01-B3-v2" });
                string nextGender = gender == 0 ? CharacterCatalog.Male : CharacterCatalog.Female;
                if (row.gender != nextGender) { row.gender = nextGender; row.sourceId = ""; row.catalogId = ""; }
                var sources = ProfileScenarioIntake.Entries.Where(e => e.Fits(row.gender)).ToArray();
                var sourceIds = new[] { "" }.Concat(sources.Select(e => e.Id)).ToArray();
                int oldSource = Array.IndexOf(sourceIds, row.sourceId);
                int source = EditorGUILayout.Popup("Source", Mathf.Max(0, oldSource),
                    new[] { "(select)" }.Concat(sources.Select(e => e.Id + " / " + e.Kind)).ToArray());
                if (source != oldSource) { row.sourceId = sourceIds[source]; row.catalogId = ""; }
                var entry = ProfileScenarioIntake.Find(row.sourceId);
                var items = entry == null ? Array.Empty<CharacterItem>() :
                    CharacterCatalog.ItemsIn(ProfileScenarioIntake.CatalogSlot(entry.Kind), row.gender)
                        .Where(item => ProfileScenarioIntake.TryCheckCatalogCandidate(entry.Id, item, row.gender, out _)).ToArray();
                var ids = new[] { "" }.Concat(items.Select(item => item.id)).ToArray();
                int oldItem = Array.IndexOf(ids, row.catalogId);
                int itemIndex = EditorGUILayout.Popup("Catalog item", Mathf.Max(0, oldItem),
                    new[] { "(select)" }.Concat(items.Select(item => item.DisplayName + " [" + item.id + "]")).ToArray());
                if (itemIndex != oldItem) row.catalogId = ids[itemIndex];
                if (entry != null && items.Length == 0)
                    EditorGUILayout.HelpBox("No compatible existing catalog item. Do not assign an unrelated slot.", MessageType.Warning);
            }
        }
        if (remove >= 0) rows.RemoveAt(remove);
        if (GUILayout.Button("Add mapping")) rows.Add(new ProfileScenarioBindingPlan.Row());
        plan.rows = rows.ToArray();
        var report = plan.Inspect();
        EditorGUILayout.LabelField("Structurally valid rows", report.ValidRows.ToString());
        EditorGUILayout.LabelField("Missing male / female catalog IDs", report.MissingMale.Length + " / " + report.MissingFemale.Length);
        foreach (var issue in report.Issues) EditorGUILayout.HelpBox(issue, MessageType.Warning);
        showMissing = EditorGUILayout.Foldout(showMissing, "Show missing catalog IDs");
        if (showMissing)
        {
            EditorGUILayout.LabelField("Male", string.Join(", ", report.MissingMale), EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField("Female", string.Join(", ", report.MissingFemale), EditorStyles.wordWrappedLabel);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(!report.StructurallyValid))
                if (GUILayout.Button("Save local plan"))
                { EditorPrefs.SetString(Key, JsonUtility.ToJson(plan)); status = "Saved local draft; no art approval."; }
            if (GUILayout.Button("Reload saved plan")) Reload();
        }
        if (GUILayout.Button("Copy plan and missing-ID report"))
            EditorGUIUtility.systemCopyBuffer = JsonUtility.ToJson(plan, true) + "\n\nValid rows: " + report.ValidRows +
                "\nIssues:\n" + string.Join("\n", report.Issues) + "\nMissing male:\n" + string.Join("\n", report.MissingMale) +
                "\nMissing female:\n" + string.Join("\n", report.MissingFemale);

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Save the draft, then open the local Scenario V2 profile demo and choose Preview catalog mapping to inspect the actual selected outfit. Missing or incompatible mappings are rejected. This is not a purchase or visual approval.", MessageType.Info);
        EditorGUILayout.LabelField("Existing authored rig preflight", EditorStyles.boldLabel);
        rig = (ProfileAvatarRig)EditorGUILayout.ObjectField("Rig prefab", rig, typeof(ProfileAvatarRig), false);
        if (GUILayout.Button("Audit rig (read-only)"))
        {
            if (rig == null) status = "Select an authored ProfileAvatarRig prefab.";
            else if (!rig.TryValidate(out var error)) status = error;
            else
            {
                var missing = rig.MissingCatalogIds();
                var humanoid = rig.GetComponent<ProfileHumanoidArt>();
                string humanoidStatus = humanoid == null ? "No Humanoid art contract." :
                    humanoid.TryValidate(out var detail) ? "Humanoid structural contract passed." : detail;
                status = "Rig gender: " + rig.Gender + "\nMissing visual bindings: " + missing.Length +
                    "\n" + string.Join(", ", missing) + "\n" + humanoidStatus +
                    "\nThis does not verify that a visual corresponds to a source ID or is fitted correctly.";
            }
        }
        if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.Info);
        EditorGUILayout.EndScrollView();
    }
}
