using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MapEditor
{
    /// <summary>把策划绘制的颜色图转换成地图水域和特殊区域掩码。</summary>
    internal sealed class WaterwayColorMapImportWindow : EditorWindow
    {
        private enum RegionKind
        {
            Ignore,
            Soil,
            Water,
            SpecialWall,
            SpecialWater
        }

        private Action<int, int, byte[], byte[], byte[]> onImport;
        private Texture2D sourceTexture;
        private Texture2D previewTexture;
        private WaterwaySvgMapSource svgSource;
        private Color32[] svgSamples;
        private RectInt svgSampleCrop;
        private int svgSampleWidth;
        private int svgSampleHeight;
        private string sourcePath;
        private string previewError;
        private RectInt crop;
        private int tolerance = 35;
        private int sampleWidth;
        private int sampleHeight;
        private int sampleMultiplier = 2;
        private int unmatchedPixels;
        private bool previewDirty = true;
        private bool selectingCrop;
        private Vector2 scrollPosition;
        private Vector2 cropDragStart;
        private Rect cropDisplayRect;
        private readonly Color[] palette =
        {
            Color.white,
            new Color(0.5f, 0.5f, 0.5f),
            new Color(0.25f, 0.25f, 0.25f),
            Color.red,
            new Color(1f, 0.75f, 0f),
            new Color(0.2f, 0.65f, 1f)
        };
        private readonly string[] paletteNames = { "洞穴水域", "背景土壤", "普通墙壁", "特殊墙壁", "特殊水域", "天空水域" };
        private readonly RegionKind[] regionKinds =
        {
            RegionKind.Water,
            RegionKind.Soil,
            RegionKind.Soil,
            RegionKind.SpecialWall,
            RegionKind.SpecialWater,
            RegionKind.Ignore
        };

        internal static void Open(WaterwayMapData map, Action<int, int, byte[], byte[], byte[]> callback)
        {
            var window = CreateInstance<WaterwayColorMapImportWindow>();
            window.onImport = callback;
            window.titleContent = new GUIContent("导入色图");
            window.minSize = new Vector2(620f, 640f);
            window.ShowUtility();
        }

        private void OnDestroy()
        {
            if (previewTexture != null)
                DestroyImmediate(previewTexture);
            if (sourceTexture != null)
                DestroyImmediate(sourceTexture);
        }

        private void OnGUI()
        {
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
            EditorGUILayout.HelpBox("按图例颜色识别地图。洞穴和黄色区域会成为水域，红色只标记墙体，不会挖掉墙。", MessageType.Info);
            DrawImagePicker();
            if (sourceTexture == null)
            {
                EditorGUILayout.HelpBox("请选择 SVG、PNG 或 JPG 色图。", MessageType.Warning);
                EditorGUILayout.EndScrollView();
                return;
            }

            DrawCropSettings();
            DrawCropSelector();
            DrawPalette();
            DrawPreview();
            DrawActions();
            EditorGUILayout.EndScrollView();
        }

        private void DrawImagePicker()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(string.IsNullOrEmpty(sourcePath) ? "尚未选择图片" : Path.GetFileName(sourcePath));
                if (GUILayout.Button("选择色图…", GUILayout.Width(110f)))
                {
                    string selected = EditorUtility.OpenFilePanelWithFilters("选择地图色图", "",
                        new[] { "地图色图", "svg,png,jpg,jpeg,bmp", "SVG 矢量色图", "svg", "位图", "png,jpg,jpeg,bmp" });
                    if (!string.IsNullOrEmpty(selected))
                        LoadImage(selected);
                }
            }
        }

        private void DrawCropSettings()
        {
            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField(svgSource == null ? "地图范围（像素，原点在左下角）"
                : "地图范围（SVG 预览坐标，原点在左下角）", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            int x = EditorGUILayout.IntField("左下 X", crop.x);
            int y = EditorGUILayout.IntField("左下 Y", crop.y);
            int width = EditorGUILayout.IntField("范围宽", crop.width);
            int height = EditorGUILayout.IntField("范围高", crop.height);
            tolerance = EditorGUILayout.IntSlider("颜色容差", tolerance, 0, 180);
            if (EditorGUI.EndChangeCheck())
            {
                crop = ClampCrop(new RectInt(x, y, width, height));
                previewDirty = true;
            }
            int quality = EditorGUILayout.IntSlider("导入采样倍率", sampleMultiplier, 1, 4);
            if (quality != sampleMultiplier)
            {
                sampleMultiplier = quality;
                previewDirty = true;
            }
            CalculateSampleSize();
            EditorGUILayout.LabelField($"采样尺寸 {sampleWidth} × {sampleHeight}，上限 {WaterwayMapData.MaximumSize} 格。", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"共 {sampleWidth * (long)sampleHeight:N0} 个采样点，采样越高导出越耗时。", EditorStyles.miniLabel);
            if (svgSource != null)
                EditorGUILayout.LabelField("识别 SVG 的纯色填充和描边，跳过文字。透明处按土壤处理。", EditorStyles.miniLabel);
        }

        private void DrawPalette()
        {
            EditorGUILayout.LabelField("图例颜色", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            for (int i = 0; i < palette.Length; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(paletteNames[i], GUILayout.Width(100f));
                    palette[i] = EditorGUILayout.ColorField(palette[i], GUILayout.MinWidth(60f));
                    regionKinds[i] = (RegionKind)EditorGUILayout.EnumPopup(regionKinds[i], GUILayout.Width(110f));
                }
            }
            if (EditorGUI.EndChangeCheck())
                previewDirty = true;
        }

        private void DrawCropSelector()
        {
            EditorGUILayout.LabelField("在原图上拖动框选地图，排除右侧图例", EditorStyles.boldLabel);
            Rect area = GUILayoutUtility.GetRect(1f, 220f, GUILayout.ExpandWidth(true));
            float scale = Mathf.Min(area.width / sourceTexture.width, area.height / sourceTexture.height);
            Vector2 displaySize = new Vector2(sourceTexture.width, sourceTexture.height) * scale;
            cropDisplayRect = new Rect(area.center - displaySize * 0.5f, displaySize);
            if (svgSource != null)
                EditorGUI.DrawRect(cropDisplayRect, new Color(0.33f, 0.33f, 0.33f));
            GUI.DrawTexture(cropDisplayRect, sourceTexture, ScaleMode.StretchToFill, svgSource != null);

            Rect selection = CropToDisplayRect();
            EditorGUI.DrawRect(new Rect(cropDisplayRect.xMin, cropDisplayRect.yMin, cropDisplayRect.width, selection.yMin - cropDisplayRect.yMin), new Color(0f, 0f, 0f, 0.45f));
            EditorGUI.DrawRect(new Rect(cropDisplayRect.xMin, selection.yMax, cropDisplayRect.width, cropDisplayRect.yMax - selection.yMax), new Color(0f, 0f, 0f, 0.45f));
            EditorGUI.DrawRect(new Rect(cropDisplayRect.xMin, selection.yMin, selection.xMin - cropDisplayRect.xMin, selection.height), new Color(0f, 0f, 0f, 0.45f));
            EditorGUI.DrawRect(new Rect(selection.xMax, selection.yMin, cropDisplayRect.xMax - selection.xMax, selection.height), new Color(0f, 0f, 0f, 0.45f));
            Handles.color = Color.yellow;
            Handles.DrawAAPolyLine(2f,
                new Vector3(selection.xMin, selection.yMin), new Vector3(selection.xMax, selection.yMin),
                new Vector3(selection.xMax, selection.yMax), new Vector3(selection.xMin, selection.yMax),
                new Vector3(selection.xMin, selection.yMin));

            Event current = Event.current;
            if (current.type == EventType.MouseDown && current.button == 0 && cropDisplayRect.Contains(current.mousePosition))
            {
                selectingCrop = true;
                cropDragStart = current.mousePosition;
                SetCropFromDisplay(cropDragStart, current.mousePosition);
                current.Use();
            }
            else if (current.type == EventType.MouseDrag && selectingCrop)
            {
                SetCropFromDisplay(cropDragStart, current.mousePosition);
                current.Use();
            }
            else if (current.type == EventType.MouseUp && selectingCrop)
            {
                SetCropFromDisplay(cropDragStart, current.mousePosition);
                selectingCrop = false;
                current.Use();
            }
        }

        private Rect CropToDisplayRect()
        {
            float scaleX = cropDisplayRect.width / sourceTexture.width;
            float scaleY = cropDisplayRect.height / sourceTexture.height;
            return new Rect(
                cropDisplayRect.x + crop.x * scaleX,
                cropDisplayRect.y + (sourceTexture.height - crop.yMax) * scaleY,
                crop.width * scaleX,
                crop.height * scaleY);
        }

        private void SetCropFromDisplay(Vector2 first, Vector2 second)
        {
            Vector2 start = Vector2.Max(cropDisplayRect.min, Vector2.Min(first, second));
            Vector2 end = Vector2.Min(cropDisplayRect.max, Vector2.Max(first, second));
            int x = Mathf.FloorToInt((start.x - cropDisplayRect.x) / cropDisplayRect.width * sourceTexture.width);
            int right = Mathf.CeilToInt((end.x - cropDisplayRect.x) / cropDisplayRect.width * sourceTexture.width);
            int top = sourceTexture.height - Mathf.FloorToInt((start.y - cropDisplayRect.y) / cropDisplayRect.height * sourceTexture.height);
            int bottom = sourceTexture.height - Mathf.CeilToInt((end.y - cropDisplayRect.y) / cropDisplayRect.height * sourceTexture.height);
            crop = ClampCrop(new RectInt(x, bottom, right - x, top - bottom));
            previewDirty = true;
            Repaint();
        }

        private void DrawPreview()
        {
            EditorGUILayout.LabelField("识别预览", EditorStyles.boldLabel);
            Rect area = GUILayoutUtility.GetRect(1f, 240f, GUILayout.ExpandWidth(true));
            if (previewDirty && (svgSource == null || !selectingCrop))
                RebuildPreview();
            if (previewError != null)
                EditorGUILayout.HelpBox(previewError, MessageType.Error);
            else if (previewTexture != null)
            {
                GUI.DrawTexture(area, previewTexture, ScaleMode.ScaleToFit, false);
                EditorGUILayout.LabelField($"未匹配像素 {unmatchedPixels:N0}，预览中以洋红色显示，导入后按土壤处理。", EditorStyles.miniLabel);
            }
        }

        private void DrawActions()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("取消", GUILayout.Width(90f)))
                    Close();
                using (new EditorGUI.DisabledScope(previewDirty || previewError != null || previewTexture == null))
                {
                    if (GUILayout.Button("导入到当前地图", GUILayout.Width(140f)))
                    {
                        Classify(out byte[] water, out byte[] walls, out byte[] specialWater, out _);
                        onImport?.Invoke(sampleWidth, sampleHeight, water, walls, specialWater);
                        Close();
                    }
                }
            }
        }

        private void LoadImage(string path)
        {
            Texture2D texture = null;
            WaterwaySvgMapSource svg = null;
            try
            {
                if (string.Equals(Path.GetExtension(path), ".svg", StringComparison.OrdinalIgnoreCase))
                {
                    svg = WaterwaySvgMapSource.Load(path);
                    var fullCanvas = new RectInt(0, 0, svg.Width, svg.Height);
                    Color32[] pixels = svg.Rasterize(fullCanvas, svg.Width, svg.Height);
                    texture = new Texture2D(svg.Width, svg.Height, TextureFormat.RGBA32, false);
                    texture.SetPixels32(pixels);
                    texture.Apply(false);
                }
                else
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!texture.LoadImage(bytes))
                        throw new InvalidDataException("Unity 无法解码所选图片。");
                }
            }
            catch (Exception error)
            {
                if (texture != null)
                    DestroyImmediate(texture);
                EditorUtility.DisplayDialog("色图读取失败", error.Message, "确定");
                return;
            }

            texture.hideFlags = HideFlags.HideAndDontSave;
            if (sourceTexture != null)
                DestroyImmediate(sourceTexture);
            sourceTexture = texture;
            svgSource = svg;
            svgSamples = null;
            sourcePath = path;
            crop = new RectInt(0, 0, texture.width, texture.height);
            selectingCrop = false;
            previewError = null;
            previewDirty = true;
        }

        private RectInt ClampCrop(RectInt value)
        {
            int x = Mathf.Clamp(value.x, 0, sourceTexture.width - 1);
            int y = Mathf.Clamp(value.y, 0, sourceTexture.height - 1);
            int width = Mathf.Clamp(value.width, 1, sourceTexture.width - x);
            int height = Mathf.Clamp(value.height, 1, sourceTexture.height - y);
            return new RectInt(x, y, width, height);
        }

        private void RebuildPreview()
        {
            if (sourceTexture == null)
                return;

            CalculateSampleSize();
            if (previewTexture != null)
                DestroyImmediate(previewTexture);
            previewError = null;
            previewDirty = false;

            byte[] water, walls, specialWater, unmatched;
            try
            {
                Classify(out water, out walls, out specialWater, out unmatched);
            }
            catch (Exception error)
            {
                previewError = $"生成色图预览失败。{error.Message}";
                return;
            }

            int scale = Mathf.Max(1, 512 / Mathf.Max(sampleWidth, sampleHeight));
            int previewWidth = sampleWidth * scale;
            int previewHeight = sampleHeight * scale;
            var pixels = new Color32[previewWidth * previewHeight];
            for (int y = 0; y < previewHeight; y++)
            for (int x = 0; x < previewWidth; x++)
            {
                int sourceX = Mathf.Min(sampleWidth - 1, x / scale);
                int sourceY = Mathf.Min(sampleHeight - 1, y / scale);
                int index = sourceY * sampleWidth + sourceX;
                pixels[y * previewWidth + x] = unmatched[index] != 0
                    ? new Color32(255, 0, 255, 255)
                    : walls[index] != 0
                        ? new Color32(245, 20, 20, 255)
                        : specialWater[index] != 0
                            ? new Color32(255, 190, 0, 255)
                            : water[index] != 0
                                ? new Color32(52, 161, 190, 255)
                                : new Color32(110, 74, 48, 255);
            }
            previewTexture = new Texture2D(previewWidth, previewHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };
            previewTexture.SetPixels32(pixels);
            previewTexture.Apply(false);
        }

        private void CalculateSampleSize()
        {
            int maximumSourceSide = Mathf.Max(crop.width, crop.height);
            float sourceScale = Mathf.Min((float)WaterwayMapData.MaximumSize / maximumSourceSide, sampleMultiplier);
            sampleWidth = Mathf.Clamp(Mathf.RoundToInt(crop.width * sourceScale), WaterwayMapData.MinimumSize, WaterwayMapData.MaximumSize);
            sampleHeight = Mathf.Clamp(Mathf.RoundToInt(crop.height * sourceScale), WaterwayMapData.MinimumSize, WaterwayMapData.MaximumSize);
        }

        private void Classify(out byte[] water, out byte[] walls, out byte[] specialWater, out byte[] unmatched)
        {
            water = new byte[sampleWidth * sampleHeight];
            walls = new byte[water.Length];
            specialWater = new byte[water.Length];
            unmatched = new byte[water.Length];
            unmatchedPixels = 0;
            bool isSvg = svgSource != null;
            Color32[] sourcePixels = isSvg ? GetSvgSamples() : sourceTexture.GetPixels32();
            var palettePixels = new Color32[palette.Length];
            for (int color = 0; color < palette.Length; color++)
                palettePixels[color] = palette[color];
            int toleranceSquared = tolerance * tolerance * 3;
            for (int index = 0; index < water.Length; index++)
            {
                Color32 pixel;
                if (isSvg)
                {
                    pixel = sourcePixels[index];
                    if (pixel.a < 128)
                        continue;
                }
                else
                {
                    int x = index % sampleWidth;
                    int y = index / sampleWidth;
                    int imageX = crop.x + Mathf.Min(crop.width - 1, Mathf.FloorToInt((x + 0.5f) * crop.width / sampleWidth));
                    int imageY = crop.y + Mathf.Min(crop.height - 1, Mathf.FloorToInt((y + 0.5f) * crop.height / sampleHeight));
                    pixel = sourcePixels[imageY * sourceTexture.width + imageX];
                }
                int best = -1;
                int bestDistance = int.MaxValue;
                for (int color = 0; color < palette.Length; color++)
                {
                    Color32 sample = palettePixels[color];
                    int red = pixel.r - sample.r;
                    int green = pixel.g - sample.g;
                    int blue = pixel.b - sample.b;
                    int distance = red * red + green * green + blue * blue;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = color;
                    }
                }

                if (bestDistance > toleranceSquared)
                {
                    unmatchedPixels++;
                    unmatched[index] = 1;
                    continue;
                }

                switch (regionKinds[best])
                {
                    case RegionKind.Water:
                        water[index] = 1;
                        break;
                    case RegionKind.SpecialWall:
                        walls[index] = 1;
                        break;
                    case RegionKind.SpecialWater:
                        water[index] = 1;
                        specialWater[index] = 1;
                        break;
                }
            }
        }

        private Color32[] GetSvgSamples()
        {
            // 改图例或确认导入时复用采样。改裁剪或尺寸后才重新读取矢量几何。
            if (svgSamples == null || svgSampleCrop != crop || svgSampleWidth != sampleWidth || svgSampleHeight != sampleHeight)
            {
                svgSamples = svgSource.Rasterize(crop, sampleWidth, sampleHeight);
                svgSampleCrop = crop;
                svgSampleWidth = sampleWidth;
                svgSampleHeight = sampleHeight;
            }
            return svgSamples;
        }
    }
}
