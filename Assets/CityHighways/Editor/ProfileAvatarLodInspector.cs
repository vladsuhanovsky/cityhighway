using CityHighways.Presentation;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ProfileAvatarLod))]
public sealed class ProfileAvatarLodInspector : Editor
{
    string result;
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.HelpBox("Assign author-reviewed full, near and far meshes on the SAME renderer and skeleton. Keep material/submesh order and bind poses. Do not assign the experimental whole-character GLBs directly. This validation is structural, not animation/fit approval.", MessageType.Info);
        if (GUILayout.Button("Validate LOD bindings (read-only)"))
        {
            var lod = (ProfileAvatarLod)target;
            result = lod.TryValidate(out var error) ? "Structural checks passed. Visual and performance review still required." : error;
        }
        if (!string.IsNullOrEmpty(result)) EditorGUILayout.HelpBox(result, MessageType.None);
    }
}
