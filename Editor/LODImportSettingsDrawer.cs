using System;
using System.Linq;
using Unity.AutoLOD.Utilities;
using UnityEditor;
using UnityEngine;

namespace Unity.AutoLOD
{
    [CustomPropertyDrawer(typeof(LODImportSettings))]
    public class LODImportSettingsDrawer : PropertyDrawer
    {
        // Draw the property inside the given rect
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            // Using BeginProperty / EndProperty on the parent property means that
            // prefab override logic works on the entire property.
            EditorGUI.BeginProperty(position, label, property);

            // Draw label
            EditorGUILayout.PrefixLabel(label);

            // Draw fields - passs GUIContent.none to each so they are drawn without labels
            var generateOnImportProperty = property.FindPropertyRelative("generateOnImport");
            EditorGUILayout.PropertyField(generateOnImportProperty, new GUIContent("Generate on Import"));

            if (generateOnImportProperty.boolValue)
            {
                PropertyTypeField<IMeshSimplifier>(property.FindPropertyRelative("meshSimplifier"));
                PropertyTypeField<IBatcher>(property.FindPropertyRelative("batcher"));

                var maxLODProperty = property.FindPropertyRelative("maxLODGenerated");
                var maxLODValues = Enumerable.Range(0, LODData.MaxLOD + 1).ToArray();
                EditorGUI.BeginChangeCheck();
                int maxLODGenerated = EditorGUILayout.IntPopup("Maximum LOD Generated", maxLODProperty.intValue, maxLODValues.Select(v => v.ToString()).ToArray(), maxLODValues);
                if (EditorGUI.EndChangeCheck())
                    maxLODProperty.intValue = maxLODGenerated;

                var initialLODMaxPolyCountProperty = property.FindPropertyRelative("initialLODMaxPolyCount");
                EditorGUI.BeginChangeCheck();
                var maxPolyCount = EditorGUILayout.IntField("Initial LOD Max Poly Count", initialLODMaxPolyCountProperty.intValue);
                if (EditorGUI.EndChangeCheck())
                    initialLODMaxPolyCountProperty.intValue = maxPolyCount;
                
                var hierarchyTypeProperty = property.FindPropertyRelative("hierarchyType");
                EditorGUI.BeginChangeCheck();
                var hierarchyType = (LODHierarchyType)EditorGUILayout.EnumPopup("Hierarchy Type", (LODHierarchyType)hierarchyTypeProperty.enumValueIndex);
                if (EditorGUI.EndChangeCheck())
                    hierarchyTypeProperty.enumValueIndex = (int)hierarchyType;
                
                var rootNameProperty = property.FindPropertyRelative("parentName");
                EditorGUI.BeginChangeCheck();
                var rootName = EditorGUILayout.TextField("Parent Name", rootNameProperty.stringValue);
                if (EditorGUI.EndChangeCheck())
                    rootNameProperty.stringValue = rootName;

                var fadeModeProperty = property.FindPropertyRelative("fadeMode");
                EditorGUILayout.PropertyField(fadeModeProperty, new GUIContent("LOD Fade Mode",
                    "Choose hard cuts, CrossFade blending, or SpeedTree LOD transitions."));

                if (fadeModeProperty.hasMultipleDifferentValues ||
                    (LODFadeMode)fadeModeProperty.enumValueIndex != LODFadeMode.None)
                {
                    EditorGUI.indentLevel++;
                    EditorGUILayout.PropertyField(property.FindPropertyRelative("animateCrossFading"),
                        new GUIContent("Animate Cross-Fading",
                            "Animate the blend over time. Non-animated CrossFade uses a spatial transition band."));
                    EditorGUI.indentLevel--;
                }
                
            }

            EditorGUILayout.Space();
            EditorGUILayout.Space();
            EditorGUILayout.Space();

            EditorGUI.EndProperty();
        }

        void PropertyTypeField<T>(SerializedProperty property)
        {
            var implementations = ObjectUtils.GetImplementationsOfInterface(typeof(T))
                .Where(t => t != null && !string.IsNullOrEmpty(t.AssemblyQualifiedName)).ToList();
            var type = string.IsNullOrEmpty(property.stringValue) ? null : Type.GetType(property.stringValue);
            if (type == null && implementations.Count > 0)
                type = implementations[0]; // Display fallback only; never persist without an explicit selection.

            var index = type == null ? -1 : implementations.IndexOf(type);
            if (implementations.Count == 0 || index < 0)
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.TextField(property.displayName, "No available provider");
                return;
            }

            var displayedOptions = implementations.Select(t => t.Name).ToArray();
            var previousMixed = EditorGUI.showMixedValue;
            EditorGUI.showMixedValue = property.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            var selected = EditorGUILayout.Popup(property.displayName, index, displayedOptions);
            var changed = EditorGUI.EndChangeCheck();
            EditorGUI.showMixedValue = previousMixed;
            if (changed && selected >= 0 && selected < implementations.Count)
                property.stringValue = implementations[selected].AssemblyQualifiedName;
        }
    }
}