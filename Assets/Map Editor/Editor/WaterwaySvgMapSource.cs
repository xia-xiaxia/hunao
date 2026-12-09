using System;
using System.Globalization;
using System.IO;
using System.Xml;
using Unity.VectorGraphics;
using UnityEngine;

namespace MapEditor
{
    /// <summary>将 SVG 的纯色形状采样为地图导入器使用的像素。</summary>
    internal sealed class WaterwaySvgMapSource
    {
        private readonly SVGParser.SceneInfo scene;
        private readonly Rect viewport;
        private readonly float maxShapeScale;
        private readonly float rootOpacity;

        public int Width { get; }
        public int Height { get; }

        private WaterwaySvgMapSource(SVGParser.SceneInfo scene)
        {
            this.scene = scene;
            viewport = scene.SceneViewport;
            if (!IsPositiveFinite(viewport.width) || !IsPositiveFinite(viewport.height))
                throw new InvalidDataException("SVG 画布的宽和高必须为有效的正数。");

            // 裁剪框使用固定的预览坐标。实际导入时，按目标采样尺寸重新细分和渲染。
            float longSide = Mathf.Max(viewport.width, viewport.height);
            float baseSize = Mathf.Clamp(longSide, 512f, WaterwayMapData.MaximumSize / 2f);
            Width = Mathf.Max(1, Mathf.RoundToInt(viewport.width / longSide * baseSize));
            Height = Mathf.Max(1, Mathf.RoundToInt(viewport.height / longSide * baseSize));

            // Unity 在细分时使用形状的局部单位。把组缩放也纳入误差估计。
            maxShapeScale = 1f;
            foreach (var node in VectorUtils.WorldTransformedSceneNodes(scene.Scene.Root, null))
            {
                var transform = node.WorldTransform;
                float scale = Mathf.Sqrt(transform.GetColumn(0).sqrMagnitude + transform.GetColumn(1).sqrMagnitude);
                maxShapeScale = Mathf.Max(maxShapeScale, scale);
            }
            rootOpacity = scene.NodeOpacity.TryGetValue(scene.Scene.Root, out float opacity) ? opacity : 1f;
        }

        public static WaterwaySvgMapSource Load(string path)
        {
            var document = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(path, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                XmlResolver = null
            }))
                document.Load(reader);

            XmlElement root = document.DocumentElement;
            if (root == null || root.Name != "svg")
                throw new InvalidDataException("文件缺少 SVG 根元素。");

            ValidateElements(document, root);
            // 仅有 viewBox 时，用它的宽高作为画布尺寸，保留留白和非零原点。
            int defaultWidth = 300;
            int defaultHeight = 150;
            string viewBox = root.GetAttribute("viewBox");
            if (!string.IsNullOrWhiteSpace(viewBox))
            {
                string[] values = viewBox.Split(new[] { ' ', ',', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                if (values.Length != 4 || !TryParseSize(values[2], out float width) || !TryParseSize(values[3], out float height))
                    throw new InvalidDataException("SVG 的 viewBox 宽高无效。");

                root.SetAttribute("viewBox", string.Join(" ", values));
                if (!root.HasAttribute("width"))
                    root.SetAttribute("width", values[2]);
                if (!root.HasAttribute("height"))
                    root.SetAttribute("height", values[3]);
                defaultWidth = Mathf.CeilToInt(Mathf.Clamp(width, 1f, 1000000f));
                defaultHeight = Mathf.CeilToInt(Mathf.Clamp(height, 1f, 1000000f));
            }

            using (var reader = new StringReader(document.OuterXml))
            {
                // 由栅格区域裁掉超出画布的部分，同时保留 Unity 对 viewBox 和 preserveAspectRatio 的处理。
                var scene = SVGParser.ImportSVG(reader, ViewportOptions.OnlyApplyRootViewBox, 96f,
                    windowWidth: defaultWidth, windowHeight: defaultHeight);
                return new WaterwaySvgMapSource(scene);
            }
        }

        private static void ValidateElements(XmlDocument document, XmlElement root)
        {
            foreach (XmlElement element in document.GetElementsByTagName("*"))
            {
                if (element.Prefix.Length != 0)
                    continue;

                switch (element.LocalName)
                {
                    case "pattern":
                    case "image":
                    case "filter":
                    case "mask":
                    case "foreignObject":
                        throw new InvalidDataException($"SVG 色图使用纯色矢量形状，请先转换 <{element.LocalName}>。");
                    case "svg" when element != root:
                        throw new InvalidDataException("请将嵌套的 SVG 展开为同一画布中的形状。");
                    case "use":
                        if (element.HasAttribute("href") && !element.HasAttribute("xlink:href"))
                        {
                            XmlAttribute reference = document.CreateAttribute("xlink", "href", "http://www.w3.org/1999/xlink");
                            reference.Value = element.GetAttribute("href");
                            element.Attributes.Append(reference);
                        }
                        if (!element.GetAttribute("xlink:href").StartsWith("#", StringComparison.Ordinal))
                            throw new InvalidDataException("SVG 的形状引用必须指向同一文件内的对象。");
                        break;
                }
            }
        }

        public Color32[] Rasterize(RectInt crop, int width, int height)
        {
            float sourceWidth = crop.width * (viewport.width / Width);
            float sourceHeight = crop.height * (viewport.height / Height);
            float scaleX = width / sourceWidth;
            float scaleY = height / sourceHeight;
            var options = new VectorUtils.TessellationOptions
            {
                StepDistance = float.MaxValue,
                MaxCordDeviation = 0.25f / (Mathf.Max(scaleX, scaleY) * maxShapeScale),
                MaxTanAngleDeviation = 0.12f,
                SamplingStepSize = 0.01f
            };

            var pixels = new Color32[width * height];
            var geometry = VectorUtils.TessellateScene(scene.Scene, options, scene.NodeOpacity);
            float cropLeft = viewport.xMin + crop.x * (viewport.width / Width);
            float cropBottom = viewport.yMin + (Height - crop.y) * (viewport.height / Height);
            foreach (var shape in geometry)
            {
                if (shape.Fill != null && !(shape.Fill is SolidFill))
                    throw new InvalidDataException("SVG 色图需要使用纯色填充和描边。");

                Color color = shape.Color;
                color.a *= rootOpacity;
                Color32 pixel = color;
                if (pixel.a == 0)
                    continue;

                var vertices = new Vector2[shape.Vertices.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector2 point = shape.WorldTransform * shape.Vertices[i];
                    // SVG 的 Y 向下，地图像素的 Y 向上。
                    vertices[i] = new Vector2((point.x - cropLeft) * scaleX, (cropBottom - point.y) * scaleY);
                }

                for (int i = 0; i < shape.Indices.Length; i += 3)
                    DrawTriangle(pixels, width, height, vertices[shape.Indices[i]],
                        vertices[shape.Indices[i + 1]], vertices[shape.Indices[i + 2]], pixel);
            }

            return pixels;
        }

        private static void DrawTriangle(Color32[] pixels, int width, int height,
            Vector2 a, Vector2 b, Vector2 c, Color32 color)
        {
            // 每格取中心点。扫描线使用半开区间，让相邻三角形的公共边只着色一次。
            int firstRow = Mathf.CeilToInt(Mathf.Clamp(Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - 0.5f, 0, height));
            int lastRow = Mathf.CeilToInt(Mathf.Clamp(Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - 0.5f, 0, height));
            for (int y = firstRow; y < lastRow; y++)
            {
                float left = float.PositiveInfinity;
                float right = float.NegativeInfinity;
                ExtendSpan(a, b, y + 0.5f, ref left, ref right);
                ExtendSpan(b, c, y + 0.5f, ref left, ref right);
                ExtendSpan(c, a, y + 0.5f, ref left, ref right);

                int first = y * width + Mathf.CeilToInt(Mathf.Clamp(left - 0.5f, 0, width));
                int last = y * width + Mathf.CeilToInt(Mathf.Clamp(right - 0.5f, 0, width));
                for (int i = first; i < last; i++)
                    pixels[i] = color.a == 255 ? color : Blend(color, pixels[i]);
            }
        }

        private static void ExtendSpan(Vector2 a, Vector2 b, float y, ref float left, ref float right)
        {
            if (a.y > b.y)
                (a, b) = (b, a);
            if (y < a.y || y >= b.y)
                return;

            float x = a.x + (b.x - a.x) * ((y - a.y) / (b.y - a.y));
            left = Mathf.Min(left, x);
            right = Mathf.Max(right, x);
        }

        private static Color32 Blend(Color32 foreground, Color32 background)
        {
            int front = foreground.a * 255;
            int back = background.a * (255 - foreground.a);
            int total = front + back;
            return new Color32(
                (byte)((foreground.r * front + background.r * back + total / 2) / total),
                (byte)((foreground.g * front + background.g * back + total / 2) / total),
                (byte)((foreground.b * front + background.b * back + total / 2) / total),
                (byte)((total + 127) / 255));
        }

        private static bool TryParseSize(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && IsPositiveFinite(value);

        private static bool IsPositiveFinite(float value) => value > 0f && !float.IsInfinity(value);
    }
}
