using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(CaveLightingProfile))]
[CanEditMultipleObjects]
public sealed class CaveLightingProfileEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        EditorGUILayout.LabelField("环境光", EditorStyles.boldLabel);
        DrawSetting("ambientColor", "环境光颜色");
        DrawSetting("entranceBrightness", "洞口亮度");
        DrawSetting("deepAmbientBrightness", "深处最低亮度");
        DrawSetting("depthHalfDistance", "下潜半衰距离");
        DrawSetting("entranceHalfDistance", "沿洞道半衰距离");

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("头灯与岩壁反射", EditorStyles.boldLabel);
        DrawSetting("headlampIntensity", "头灯亮度");
        DrawSetting("headlampRange", "头灯最大照射距离");
        DrawSetting("headlampAttenuation", "头灯光线衰减");
        DrawSetting("wallReflectivity", "岩壁反射率");
        DrawSetting("reflectionRange", "反射光最大距离");

        serializedObject.ApplyModifiedProperties();
    }

    private void DrawSetting(string propertyName, string label)
    {
        SerializedProperty property = serializedObject.FindProperty(propertyName);
        string description = property.tooltip;
        EditorGUILayout.PropertyField(property, new GUIContent(label, description));
        EditorGUILayout.LabelField(description, EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(3f);
    }
}
