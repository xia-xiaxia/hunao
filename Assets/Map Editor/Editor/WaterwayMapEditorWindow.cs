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

        // source 是磁盘上的地图资产，map 是窗口里正在编辑的临时副本。
        [SerializeField] private WaterwayMapData source;
        [SerializeField] private WaterwayMapData map;
        [SerializeField] private float brushRadius = 8f;
        [SerializeField] private int targetSampleWidth;
        [SerializeField] private int targetSampleHeight;
        [SerializeField] private WaterwayMapData.PaintMode paintMode = WaterwayMapData.PaintMode.Dig;
        [SerializeField] private bool lockAspect = true;

        private Texture2D preview;
        private bool previewDirty = true;
        private bool drawing;
        private bool strokeChanged;
        private Vector2 previousPoint;
        private WaterwayMapData.Snapshot beforeStroke;
        private readonly List<WaterwayMapData.Snapshot> undoHistory = new List<WaterwayMapData.Snapshot>();
        private readonly List<WaterwayMapData.Snapshot> redoHistory = new List<WaterwayMapData.Snapshot>();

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
            DrawSizeControls();
            DrawSamplingControls();
            DrawSmoothingControls();
            if (Mathf.Max(map.Width, map.Height) > WaterwayEdgeSmoothing.EditorPreviewMaximumSize)
                EditorGUILayout.LabelField("高分辨率地图的编辑预览会缩小显示，导出的地图仍保留完整采样精度。",
                    EditorStyles.centeredGreyMiniLabel);
            Rect area = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            DrawCanvas(area);
            EditorGUILayout.LabelField(drawing ? "正在绘制…" : previewDirty
                ? "地图已修改，点击顶部按钮扫描并更新预览。"
                : "按住左键拖动", EditorStyles.centeredGreyMiniLabel);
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
                using (new EditorGUI.DisabledScope(drawing || !previewDirty))
                    if (GUILayout.Button("扫描并更新预览", EditorStyles.toolbarButton))
                        ScanAndUpdatePreview();
                if (GUILayout.Button("导入色图…", EditorStyles.toolbarButton))
                    WaterwayColorMapImportWindow.Open(map, OnColorMapImported);
                if (GUILayout.Button("导出 Prefab…", EditorStyles.toolbarButton))
                    ExportPrefab();
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                string[] tools = { "挖水道", "填土", "特殊墙", "特殊水域", "擦除标记" };
                paintMode = (WaterwayMapData.PaintMode)GUILayout.Toolbar(
                    (int)paintMode, tools, EditorStyles.toolbarButton, GUILayout.MinWidth(220f));
                GUILayout.Label("笔刷大小", GUILayout.Width(55f));
                brushRadius = GUILayout.HorizontalSlider(brushRadius, 2f, 40f, GUILayout.MinWidth(24f));
                using (new EditorGUI.DisabledScope(undoHistory.Count == 0 || drawing))
                    if (GUILayout.Button("撤销", EditorStyles.toolbarButton))
                        RestoreStroke(undoHistory, redoHistory);
                using (new EditorGUI.DisabledScope(redoHistory.Count == 0 || drawing))
                    if (GUILayout.Button("重做", EditorStyles.toolbarButton))
                        RestoreStroke(redoHistory, undoHistory);
            }
        }

        private void DrawSizeControls()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            using (new EditorGUI.DisabledScope(drawing))
            {
                float previousLabelWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 53f;
                DrawSizeField("宽（米）", true);
                DrawSizeField("高（米）", false);
                EditorGUIUtility.labelWidth = previousLabelWidth;
                lockAspect = GUILayout.Toggle(lockAspect, new GUIContent("锁定比例",
                    "调整一个方向时等比缩放。关闭后可以单独拉伸宽或高。"), GUILayout.Width(85f));
                GUILayout.FlexibleSpace();
                GUILayout.Label($"采样 {map.Width} × {map.Height}", EditorStyles.miniLabel);
            }
        }

        private void DrawSizeField(string label, bool horizontal)
        {
            Vector2 size = map.WorldSize;
            EditorGUI.BeginChangeCheck();
            float length = EditorGUILayout.DelayedFloatField(new GUIContent(label, "地图在场景中的尺寸，按回车提交。"),
                horizontal ? size.x : size.y, GUILayout.Width(112f));
            if (!EditorGUI.EndChangeCheck() || length <= 0f || float.IsNaN(length) || float.IsInfinity(length))
                return;

            var before = map.CaptureSnapshot();
            if (map.ResizeWorld(length, horizontal, lockAspect))
            {
                // 尺寸变化只影响画布显示比例，已有的采样纹理可以继续使用。
                RecordChange(before);
            }
        }

        private void DrawSmoothingControls()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            using (new EditorGUI.DisabledScope(drawing))
            {
                EditorGUI.BeginChangeCheck();
                bool enabled = GUILayout.Toggle(map.SmoothEdges, new GUIContent("自动平滑边缘",
                    "只平滑水土交界及特殊标记的画面。"), EditorStyles.toolbarButton, GUILayout.Width(100f));
                int strength = Mathf.RoundToInt(map.EdgeSmoothing * 100f);
                using (new EditorGUI.DisabledScope(!enabled))
                {
                    GUILayout.Label("平滑强度", GUILayout.Width(58f));
                    strength = Mathf.Clamp(EditorGUILayout.DelayedIntField(strength, GUILayout.Width(42f)), 0, 100);
                    GUILayout.Label("%", GUILayout.Width(16f));
                }
                if (EditorGUI.EndChangeCheck())
                {
                    var before = map.CaptureSnapshot();
                    map.SmoothEdges = enabled;
                    map.EdgeSmoothing = strength / 100f;
                    previewDirty = true;
                    RecordChange(before);
                }
                GUILayout.FlexibleSpace();
            }
        }

        private void DrawSamplingControls()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            using (new EditorGUI.DisabledScope(drawing))
            {
                GUILayout.Label("采样精度", GUILayout.Width(58f));
                if (targetSampleWidth <= 0) targetSampleWidth = map.Width;
                if (targetSampleHeight <= 0) targetSampleHeight = map.Height;
                targetSampleWidth = Mathf.Clamp(EditorGUILayout.DelayedIntField(
                    targetSampleWidth, GUILayout.Width(64f)), WaterwayMapData.MinimumSize, WaterwayMapData.MaximumSize);
                GUILayout.Label("×", GUILayout.Width(14f));
                targetSampleHeight = Mathf.Clamp(EditorGUILayout.DelayedIntField(
                    targetSampleHeight, GUILayout.Width(64f)), WaterwayMapData.MinimumSize, WaterwayMapData.MaximumSize);
                GUILayout.Label("格", GUILayout.Width(18f));
                using (new EditorGUI.DisabledScope(targetSampleWidth == map.Width && targetSampleHeight == map.Height))
                {
                    if (GUILayout.Button("应用并保持外观尺寸", EditorStyles.toolbarButton, GUILayout.Width(150f)))
                    {
                        var before = map.CaptureSnapshot();
                        if (map.ResizeSampling(targetSampleWidth, targetSampleHeight))
                        {
                            previewDirty = true;
                            RecordChange(before);
                        }
                    }
                }
                GUILayout.FlexibleSpace();
            }
        }

        private void DrawCanvas(Rect area)
        {
            Vector2 worldSize = map.WorldSize;
            float scale = Mathf.Min((area.width - 24f) / worldSize.x, (area.height - 16f) / worldSize.y);
            if (scale <= 0)
                return;

            Vector2 size = worldSize * scale;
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
                    Matrix4x4 previousMatrix = Handles.matrix;
                    // 拉伸地图后，采样坐标中的圆形笔刷在画布上显示为椭圆。
                    Vector3 radius = new Vector3(bounds.width / map.Width, bounds.height / map.Height) * brushRadius;
                    radius.z = 1f;
                    Handles.matrix = Matrix4x4.TRS(current.mousePosition, Quaternion.identity, radius);
                    Handles.color = Color.white;
                    Handles.DrawWireDisc(Vector3.zero, Vector3.forward, 1f);
                    Handles.color = previous;
                    Handles.matrix = previousMatrix;
                    Handles.EndGUI();
                }
            }
        }

        private void HandleDrawing(Event current, int control, Rect bounds)
        {
            // 窗口坐标的 Y 轴向下，地图采样坐标的 Y 轴向上。
            Vector2 point = new Vector2(
                (current.mousePosition.x - bounds.xMin) / bounds.width * map.Width,
                (bounds.yMax - current.mousePosition.y) / bounds.height * map.Height);

            switch (current.GetTypeForControl(control))
            {
                case EventType.MouseDown when current.button == 0 && bounds.Contains(current.mousePosition):
                    // 画布捕获鼠标，拖出画布后也能收到松开事件。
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
            // 一笔只保留一份起始快照，按下到松开将作为一次撤销操作。
            beforeStroke ??= map.CaptureSnapshot();
            if (map.Paint(previousPoint, point, brushRadius, paintMode))
            {
                strokeChanged = true;
                // 绘制过程中只改地图掩码，手动点击扫描按钮后再更新整张预览。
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
                previewDirty = true;
                RecordChange(beforeStroke);
            }
            strokeChanged = false;
            beforeStroke = null;
            Repaint();
        }

        private void RecordChange(WaterwayMapData.Snapshot before)
        {
            undoHistory.Add(before);
            if (undoHistory.Count > MaxHistory)
                undoHistory.RemoveAt(0);
            redoHistory.Clear();
            hasUnsavedChanges = true;
            Repaint();
        }

        private Texture2D GetPreview()
        {
            GetPreviewSize(out int previewWidth, out int previewHeight);
            if (preview == null || preview.width != previewWidth || preview.height != previewHeight)
            {
                if (preview != null)
                    DestroyImmediate(preview);
                preview = new Texture2D(previewWidth, previewHeight, TextureFormat.RGBA32, false, true)
                {
                    name = "Waterway Editor Preview",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                var emptyPixels = new Color32[previewWidth * previewHeight];
                for (int i = 0; i < emptyPixels.Length; i++)
                    emptyPixels[i] = WaterwayPrefabExporter.WaterColor;
                preview.SetPixels32(emptyPixels);
                preview.Apply(false);
                preview.hideFlags = HideFlags.HideAndDontSave;
                previewDirty = true;
            }
            return preview;
        }

        private void ScanAndUpdatePreview()
        {
            GetPreviewSize(out int previewWidth, out int previewHeight);
            if (preview == null || preview.width != previewWidth || preview.height != previewHeight)
            {
                if (preview != null)
                    DestroyImmediate(preview);
                preview = new Texture2D(previewWidth, previewHeight, TextureFormat.RGBA32, false, true)
                {
                    name = "Waterway Editor Preview",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            WaterwayEdgeSmoothing.UpdatePreviewTexture(map, preview);
            previewDirty = false;
            Repaint();
        }

        private void GetPreviewSize(out int previewWidth, out int previewHeight)
        {
            int divisor = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(map.Width, map.Height) /
                (float)WaterwayEdgeSmoothing.EditorPreviewMaximumSize));
            previewWidth = Mathf.Max(1, Mathf.CeilToInt(map.Width / (float)divisor));
            previewHeight = Mathf.Max(1, Mathf.CeilToInt(map.Height / (float)divisor));
        }

        private void RestoreStroke(
            List<WaterwayMapData.Snapshot> from,
            List<WaterwayMapData.Snapshot> to)
        {
            to.Add(map.CaptureSnapshot());
            int last = from.Count - 1;
            map.RestoreSnapshot(from[last]);
            from.RemoveAt(last);
            targetSampleWidth = map.Width;
            targetSampleHeight = map.Height;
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
            targetSampleWidth = map.Width;
            targetSampleHeight = map.Height;
            previewDirty = true;
            // 初次打开或切换地图时建立有效底图，避免显示新建纹理的未初始化像素。
            ScanAndUpdatePreview();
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
                source.CopyContentsFrom(map);
                source.hideFlags = HideFlags.None;
                source.name = name;
            }
            EditorUtility.SetDirty(source);
            AssetDatabase.SaveAssetIfDirty(source);
            hasUnsavedChanges = false;

            // 地图数据资产与导出的 Prefab 是分开的；同目录同名时保存地图后同步重建烘焙网格和碰撞。
            string sourcePath = AssetDatabase.GetAssetPath(source);
            string prefabPath = Path.ChangeExtension(sourcePath, ".prefab");
            if (!string.IsNullOrEmpty(sourcePath) && AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
            {
                try
                {
                    WaterwayPrefabExporter.Save(map, prefabPath);
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    EditorUtility.DisplayDialog(
                        "地图已保存，Prefab 更新失败",
                        $"地图数据已保存，但同名 Prefab 未能更新。请使用“导出 Prefab…”重新导出。\n\n{error.Message}",
                        "确定");
                    return false;
                }
            }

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
                // 导出读取当前画布，所以尚未保存到地图资产的笔迹也会进入 Prefab。
                EditorGUIUtility.PingObject(WaterwayPrefabExporter.Save(map, path));
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorUtility.DisplayDialog("导出失败", error.Message, "确定");
            }
        }

        private void OnColorMapImported(int width, int height, byte[] water, byte[] walls, byte[] specialWater)
        {
            var before = map.CaptureSnapshot();
            map.ImportColorMap(width, height, water, walls, specialWater);
            targetSampleWidth = map.Width;
            targetSampleHeight = map.Height;
            previewDirty = true;
            RecordChange(before);
        }
    }
}
