using UnityEditor;
using Unity.AutoLOD;
using UnityEngine;

namespace Unity.AutoLOD
{
    [CustomEditor(typeof(LODData))]
    [CanEditMultipleObjects]
    public class LODDataEditor : Editor
    {
        static AutoLODSettingsData autoLODSettingsData => AutoLODSettingsData.Instance;
        
        SerializedProperty m_OverrideDefaults;
        SerializedProperty m_ImportSettings;
        SerializedProperty[] m_LODs = new SerializedProperty[LODData.MaxLOD + 1];

        void OnEnable()
        {
            m_OverrideDefaults = serializedObject.FindProperty("overrideDefaults");
            m_ImportSettings = serializedObject.FindProperty("importSettings");
            for (int i = 0; i < m_LODs.Length; i++)
            {
                m_LODs[i] = serializedObject.FindProperty("lod" + i);
            }
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUI.BeginChangeCheck();
            // Mixed overrides are ambiguous: do not overwrite already-authored settings
            // on some targets while initializing the others. Edit those individually.
            var mixedOverrides = m_OverrideDefaults.hasMultipleDifferentValues;
            var wasOverridden = m_OverrideDefaults.boolValue;
            EditorGUI.BeginDisabledGroup(mixedOverrides);
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(m_OverrideDefaults, new GUIContent("Override Defaults"));
            var overrideChanged = EditorGUI.EndChangeCheck();
            EditorGUI.EndDisabledGroup();
            var settingsOverridden = !mixedOverrides && m_OverrideDefaults.boolValue;
            if (mixedOverrides)
                EditorGUILayout.HelpBox("Selected models have different override states. Edit individually.", MessageType.Info);
            if (overrideChanged && !wasOverridden && settingsOverridden)
            {
                m_ImportSettings.FindPropertyRelative("generateOnImport").boolValue = autoLODSettingsData.GenerateOnImport;
                m_ImportSettings.FindPropertyRelative("meshSimplifier").stringValue = autoLODSettingsData.MeshSimplifierType?.AssemblyQualifiedName ?? string.Empty;
                m_ImportSettings.FindPropertyRelative("batcher").stringValue = autoLODSettingsData.BatcherType?.AssemblyQualifiedName ?? string.Empty;
                m_ImportSettings.FindPropertyRelative("maxLODGenerated").intValue = autoLODSettingsData.MaxLOD;
                m_ImportSettings.FindPropertyRelative("initialLODMaxPolyCount").intValue = autoLODSettingsData.InitialLODMaxPolyCount;
                m_ImportSettings.FindPropertyRelative("hierarchyType").enumValueIndex = (int)autoLODSettingsData.HierarchyType;
                m_ImportSettings.FindPropertyRelative("parentName").stringValue = autoLODSettingsData.ParentName;
                m_ImportSettings.FindPropertyRelative("fadeMode").enumValueIndex = (int)autoLODSettingsData.FadeMode;
                m_ImportSettings.FindPropertyRelative("animateCrossFading").boolValue = autoLODSettingsData.AnimateCrossFading;
            }

            if (settingsOverridden)
            {
                EditorGUILayout.PropertyField(m_ImportSettings, new GUIContent("Import Settings"), true);
            }

            EditorGUI.BeginDisabledGroup(!settingsOverridden || m_ImportSettings.FindPropertyRelative("generateOnImport").boolValue);
            for (int i = 0; i < m_LODs.Length; i++)
            {
                var lod = m_LODs[i];
                if (lod.arraySize > 0)
                {
                    EditorGUI.BeginDisabledGroup(i == 0);
                    EditorGUILayout.PropertyField(lod, new GUIContent("LOD" + i), true);
                    EditorGUI.EndDisabledGroup();
                }
                else
                {
                    if (settingsOverridden)
                    {
                        EditorGUILayout.BeginHorizontal();
                        EditorGUI.BeginDisabledGroup(i == 1);
                        if (GUILayout.Button("Remove LOD"))
                            m_LODs[i - 1].ClearArray();
                        EditorGUI.EndDisabledGroup();
                        if (GUILayout.Button("Add LOD"))
                            lod.InsertArrayElementAtIndex(0);
                        EditorGUILayout.EndHorizontal();
                    }
                    break;
                }
            }
            EditorGUI.EndDisabledGroup();

            
            if (EditorGUI.EndChangeCheck())
                serializedObject.ApplyModifiedProperties();
        }
    }
}
