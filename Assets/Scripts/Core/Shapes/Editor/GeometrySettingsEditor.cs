using UnityEditor;
using UnityEngine;

namespace Core.Shapes.Editor
{
    [CustomEditor(typeof(GeometrySettings))]
    public sealed class GeometrySettingsEditor : UnityEditor.Editor
    {
        private bool baking = true, diagnostics = true;
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var options = serializedObject.FindProperty("options");
            void Field(string name, string label)
            {
                EditorGUILayout.PropertyField(options.FindPropertyRelative(name), new GUIContent(label));
            }

            EditorGUILayout.HelpBox("Settings are read when the chunk workers start. Reports use the active session.", MessageType.Info);
            baking = EditorGUILayout.Foldout(baking, "Geometry Baking Settings", true);
            if (baking)
            {
                Field("enableStaticBaking", "Enable Static Baking");
                Field("enableAdaptiveCaching", "Enable Adaptive Caching");
                Field("enableGreedyTemplates", "Enable Greedy Templates");
                Field("maximumAdaptiveMiB", "Max Adaptive Memory (MiB)");
                Field("adaptiveCacheThreshold", "Adaptive Cache Threshold");
                Field("maximumCachedTemplates", "Maximum Cached Templates");
                Field("maximumTrackedCandidates", "Maximum Tracked Candidates");
                Field("cacheCleanupSeconds", "Cache Cleanup Interval (s)");
            }
            diagnostics = EditorGUILayout.Foldout(diagnostics, "Geometry Diagnostics", true);
            if (diagnostics)
            {
                Field("enableDiagnostics", "Enable Diagnostics");
                Field("trackShapeUsage", "Track Shape Usage");
                Field("trackGreedyDimensions", "Track Greedy Dimensions");
                Field("trackPerformance", "Track Performance");
                Field("trackUnusedTemplates", "Track Unused Templates");
                Field("generateCodeSuggestions", "Generate Code Suggestions");
                Field("separateStatisticsPerLOD", "Separate Statistics Per LOD");
                Field("unusedWarningThreshold", "Unused Warning Threshold");
                Field("unusedCriticalThreshold", "Unused Critical Threshold");
                var session = ShapeRegistry.Current;
                using (new EditorGUI.DisabledScope(session == null))
                {
                    if (GUILayout.Button("Generate Report")) Debug.Log(session.GenerateReport());
                    if (GUILayout.Button("Export Report")) session.ExportReport();
                    if (GUILayout.Button("Reset Statistics")) session.ResetStatistics();
                }
            }
            serializedObject.ApplyModifiedProperties();
        }
    }
}