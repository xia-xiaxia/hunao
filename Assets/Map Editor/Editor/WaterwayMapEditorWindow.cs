using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MapEditor
{
    public sealed class WaterwayMapEditorWindow : EditorWindow
    {
        private const int MaxHistory = 64;

        [SerializeField] private WaterwayMapData source;
        [SerializeField] private WaterwayMapData map;
        [SerializeField] private float brushRadius = 8f;
        [SerializeField] private bool fillSoil;

        private Texture2D preview;
        private Color32[] previewPixels;
        private bool previewDirty = true;
        private bool drawing;
        private bool strokeChanged;
        private Vector2 previousPoint;
        private byte[] beforeStroke;
        private readonly List<byte[]> undoHistory = new List<byte[]>();
        private readonly List<byte[]> redoHistory = new List<byte[]>();

        [MenuItem("Tools/Map Editor/水道地图编辑器")]
        private static void Open()
        {
            var window = GetWindow<WaterwayMapEditorWindow>("水道地图");
            window.minSize = new Vector2(500f, 350f);
            window.Show();
        }

        private void OnEnable()
        {
            wantsMouseMove = true;
            saveChangesMessage = "水道地图有未保存的改动。";
            if (map == null)
                LoadMap(source);
        }

        private void OnDisable()
        {
            if (preview != null)
                DestroyImmediate(preview);
        }

        private void OnDestroy()
        {
            if (map != null)
                DestroyImmediate(map);
        }

        public override void SaveChanges()
        {
            if (SaveMap())
                base.SaveChanges();
        }

        private void OnGUI()
        {
            DrawToolbar();
            Rect area = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            DrawCanvas(area);
            EditorGUILayout.LabelField(
                drawing ? "正在绘制…" : "按住左键拖动", EditorStyles.centeredGreyMiniLabel);
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("新建", EditorStyles.toolbarButton) && ConfirmMapChange())
                    LoadMap(null);

                var selected = (WaterwayMapData)EditorGUILayout.ObjectField(
                    source, typeof(WaterwayMapData), false, GUILayout.MinWidth(96f));
                if (selected != null && selected != source && ConfirmMapChange())
                    LoadMap(selected);

                if (GUILayout.Button("保存地图", EditorStyles.toolbarButton))
                    SaveMap();
                if (GUILayout.Button("导出 Prefab…", EditorStyles.toolbarButton))
                    ExportPrefab();
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                fillSoil = GUILayout.Toolbar(fillSoil ? 1 : 0, new[] { "挖水道", "填土" },
                    EditorStyles.toolbarButton, GUILayout.Width(98f)) == 1;
                GUILayout.Label($"笔刷 {brushRadius * 2f * map.SampleSize:0.##} 米", GUILayout.Width(82f));
                brushRadius = GUILayout.HorizontalSlider(brushRadius, 2f, 40f, GUILayout.MinWidth(24f));
                using (new EditorGUI.DisabledScope(undoHistory.Count == 0 || drawing))
                    if (GUILayout.Button("撤销", EditorStyles.toolbarButton))
                        RestoreStroke(undoHistory, redoHistory);
                using (new EditorGUI.DisabledScope(redoHistory.Count == 0 || drawing))
                    if (GUILayout.Button("重做", EditorStyles.toolbarButton))
                        RestoreStroke(redoHistory, undoHistory);

                float previousLabelWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 70f;
                EditorGUI.BeginChangeCheck();
                float width = EditorGUILayout.DelayedFloatField(
                    "图宽（米）", map.Width * map.SampleSize, GUILayout.Width(119f));
                if (EditorGUI.EndChangeCheck() && !float.IsNaN(width))
                {
                    map.SampleSize = width / map.Width;
                    hasUnsavedChanges = true;
                }
                EditorGUIUtility.labelWidth = previousLabelWidth;
            }
        }

        private void DrawCanvas(Rect area)
        {
            float scale = Mathf.Min((area.width - 24f) / map.Width, (area.height - 16f) / map.Height);
            if (scale <= 0)
                return;

            Vector2 size = new Vector2(map.Width, map.Height) * scale;
            var bounds = new Rect(area.center - size * 0.5f, size);
            int control = GUIUtility.GetControlID("WaterwayCanvas".GetHashCode(), FocusType.Passive, bounds);
            Event current = Event.current;
            HandleDrawing(current, control, bounds);
            if (current.type == EventType.Repaint)
            {
                GUI.DrawTexture(bounds, GetPreview(), ScaleMode.StretchToFill, false);
                if (bounds.Contains(current.mousePosition))
                {
                    Handles.BeginGUI();
                    Color previous = Handles.color;
                    Handles.color = Color.white;
                    Handles.DrawWireDisc(current.mousePosition, Vector3.forward, brushRadius * scale);
                    Handles.color = previous;
                    Handles.EndGUI();
                }
            }
        }

        private void HandleDrawing(Event current, int control, Rect bounds)
        {
            Vector2 point = new Vector2(
                (current.mousePosition.x - bounds.xMin) / bounds.width * map.Width,
                (bounds.yMax - current.mousePosition.y) / bounds.height * map.Height);

            switch (current.GetTypeForControl(control))
            {
                case EventType.MouseDown when current.button == 0 && bounds.Contains(current.mousePosition):
                    GUIUtility.hotControl = control;
                    drawing = true;
                    previousPoint = point;
                    Paint(point);
                    current.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == control && drawing:
                    Paint(point);
                    current.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == control && drawing && current.button == 0:
                    Paint(point);
                    FinishStroke();
                    current.Use();
                    break;
                case EventType.Ignore when GUIUtility.hotControl == control && drawing:
                    FinishStroke();
                    break;
                case EventType.MouseMove:
                    Repaint();
                    break;
            }
        }

        private void Paint(Vector2 point)
        {
            beforeStroke ??= map.CopyWaterMask();
            if (map.Paint(previousPoint, point, brushRadius, !fillSoil))
            {
                strokeChanged = true;
                previewDirty = true;
                hasUnsavedChanges = true;
            }
            previousPoint = point;
            Repaint();
        }

        private void FinishStroke()
        {
            drawing = false;
            GUIUtility.hotControl = 0;
            if (strokeChanged)
            {
                undoHistory.Add(beforeStroke);
                if (undoHistory.Count > MaxHistory)
                    undoHistory.RemoveAt(0);
                redoHistory.Clear();
            }
            strokeChanged = false;
            beforeStroke = null;
            Repaint();
        }

        private Texture2D GetPreview()
        {
            if (preview == null || preview.width != map.Width || preview.height != map.Height)
            {
                if (preview != null)
                    DestroyImmediate(preview);
                preview = new Texture2D(map.Width, map.Height, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                previewPixels = new Color32[map.Width * map.Height];
                previewDirty = true;
            }
            if (previewDirty)
            {
                for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    previewPixels[y * map.Width + x] = map.IsWater(x, y)
                        ? WaterwayPrefabExporter.WaterColor : WaterwayPrefabExporter.SoilColor;
                }
                preview.SetPixels32(previewPixels);
                preview.Apply(false);
                previewDirty = false;
            }
            return preview;
        }

        private void RestoreStroke(List<byte[]> from, List<byte[]> to)
        {
            to.Add(map.CopyWaterMask());
            int last = from.Count - 1;
            map.RestoreWaterMask(from[last]);
            from.RemoveAt(last);
            hasUnsavedChanges = true;
            previewDirty = true;
        }

        private bool ConfirmMapChange()
        {
            if (!hasUnsavedChanges)
                return true;
            int choice = EditorUtility.DisplayDialogComplex(
                "保存水道地图", saveChangesMessage, "保存", "取消", "放弃改动");
            return choice == 2 || (choice == 0 && SaveMap());
        }

        private void LoadMap(WaterwayMapData asset)
        {
            if (map != null)
                DestroyImmediate(map);
            source = asset;
            map = source != null ? Instantiate(source) : CreateInstance<WaterwayMapData>();
            map.hideFlags = HideFlags.HideAndDontSave;
            hasUnsavedChanges = false;
            undoHistory.Clear();
            redoHistory.Clear();
            previewDirty = true;
        }

        private bool SaveMap()
        {
            if (source == null)
            {
                string path = EditorUtility.SaveFilePanelInProject(
                    "保存水道地图", "WaterwayMap", "asset", "选择地图数据资产的保存位置。");
                if (string.IsNullOrEmpty(path))
                    return false;
                if (AssetDatabase.LoadMainAssetAtPath(path) != null)
                {
                    EditorUtility.DisplayDialog("保存水道地图", "该位置已有资产，请选用不同文件名。", "确定");
                    return false;
                }
                source = Instantiate(map);
                source.name = Path.GetFileNameWithoutExtension(path);
                source.hideFlags = HideFlags.None;
                AssetDatabase.CreateAsset(source, path);
            }
            else
            {
                string name = source.name;
                EditorUtility.CopySerializedIfDifferent(map, source);
                source.hideFlags = HideFlags.None;
                source.name = name;
            }
            EditorUtility.SetDirty(source);
            AssetDatabase.SaveAssetIfDirty(source);
            hasUnsavedChanges = false;
            return true;
        }

        private void ExportPrefab()
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "导出水道地图", source != null ? source.name : "WaterwayMap", "prefab",
                "选择 Prefab 的保存位置。");
            if (string.IsNullOrEmpty(path))
                return;

            try
            {
                EditorGUIUtility.PingObject(WaterwayPrefabExporter.Save(map, path));
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorUtility.DisplayDialog("导出失败", error.Message, "确定");
            }
        }
    }
}
