using UnityEngine;

namespace MapEditor
{
    /// <summary>
    /// 烘焙只供画面使用的有符号距离纹理。红、绿、蓝通道分别表示土壤、特殊墙和特殊水域。
    /// 碰撞和区域查询继续读取地图原始数据，平滑过程只在导出或刷新预览时执行。
    /// </summary>
    internal static class WaterwayEdgeSmoothing
    {
        internal const float DistanceRange = 4f;
        internal const int EditorPreviewMaximumSize = 512;
        private const float DiagonalStep = 1.41421356f;
        private const float MaxDistanceAdjustment = 0.45f;

        internal static Texture2D CreateTexture(WaterwayMapData map, bool bake = true)
        {
            var texture = new Texture2D(map.Width, map.Height, TextureFormat.RGBA32, false, true)
            {
                name = "Edge Distance",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            if (bake)
                UpdateTexture(map, texture, map.SmoothEdges);
            return texture;
        }

        internal static void UpdateTexture(WaterwayMapData map, Texture2D texture, bool calculateDistances)
        {
            var pixels = new Color32[map.Width * map.Height];
            for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                pixels[y * map.Width + x] = new Color32(
                    !map.IsWater(x, y) ? (byte)255 : (byte)0,
                    map.IsSpecialWall(x, y) ? (byte)255 : (byte)0,
                    map.IsSpecialWater(x, y) ? (byte)255 : (byte)0, 255);
            }

            // 拖动笔刷时直接显示掩码，松开后再计算距离，避免每次鼠标移动都扫描多遍大地图。
            if (calculateDistances)
            {
                var distances = new float[pixels.Length];
                for (int channel = 0; channel < 3; channel++)
                    BakeChannel(pixels, distances, map.Width, map.Height, channel, map.EdgeSmoothing);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        internal static void UpdateTextureRegion(WaterwayMapData map, Texture2D texture, RectInt region)
        {
            int previewLeft = Mathf.Min(texture.width,
                Mathf.FloorToInt((float)region.xMin * texture.width / map.Width));
            int previewBottom = Mathf.Min(texture.height,
                Mathf.FloorToInt((float)region.yMin * texture.height / map.Height));
            int previewRight = Mathf.Clamp(Mathf.CeilToInt((float)region.xMax * texture.width / map.Width),
                previewLeft, texture.width);
            int previewTop = Mathf.Clamp(Mathf.CeilToInt((float)region.yMax * texture.height / map.Height),
                previewBottom, texture.height);
            int regionWidth = previewRight - previewLeft;
            int regionHeight = previewTop - previewBottom;
            if (regionWidth <= 0 || regionHeight <= 0)
                return;

            var pixels = new Color32[regionWidth * regionHeight];
            for (int y = 0; y < regionHeight; y++)
            for (int x = 0; x < regionWidth; x++)
            {
                int previewX = previewLeft + x;
                int previewY = previewBottom + y;
                int mapX = Mathf.Min(map.Width - 1,
                    (int)((previewX + 0.5f) * map.Width / texture.width));
                int mapY = Mathf.Min(map.Height - 1,
                    (int)((previewY + 0.5f) * map.Height / texture.height));
                pixels[y * regionWidth + x] = GetMaskPixel(map, mapX, mapY);
            }

            texture.SetPixels32(previewLeft, previewBottom, regionWidth, regionHeight, pixels);
            texture.Apply(false);
        }

        internal static void UpdatePreviewTexture(WaterwayMapData map, Texture2D texture)
        {
            var pixels = new Color32[texture.width * texture.height];
            for (int y = 0; y < texture.height; y++)
            for (int x = 0; x < texture.width; x++)
            {
                int mapX = Mathf.Min(map.Width - 1, (int)((x + 0.5f) * map.Width / texture.width));
                int mapY = Mathf.Min(map.Height - 1, (int)((y + 0.5f) * map.Height / texture.height));
                pixels[y * texture.width + x] = GetPreviewColor(map, mapX, mapY);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        private static Color32 GetPreviewColor(WaterwayMapData map, int x, int y)
        {
            if (map.IsSpecialWall(x, y))
                return WaterwayPrefabExporter.SpecialWallColor;
            if (map.IsSpecialWater(x, y))
                return WaterwayPrefabExporter.SpecialWaterColor;
            return map.IsWater(x, y)
                ? WaterwayPrefabExporter.WaterColor
                : WaterwayPrefabExporter.SoilColor;
        }

        private static Color32 GetMaskPixel(WaterwayMapData map, int x, int y)
        {
            return new Color32(
                !map.IsWater(x, y) ? (byte)255 : (byte)0,
                map.IsSpecialWall(x, y) ? (byte)255 : (byte)0,
                map.IsSpecialWater(x, y) ? (byte)255 : (byte)0, 255);
        }

        private static void BakeChannel(Color32[] pixels, float[] distances, int width, int height,
            int channel, float strength)
        {
            bool hasInside = false;
            bool hasOutside = false;
            for (int i = 0; i < pixels.Length; i++)
            {
                bool inside = GetChannel(pixels[i], channel) != 0;
                distances[i] = inside ? DistanceRange : -DistanceRange;
                hasInside |= inside;
                hasOutside |= !inside;
            }

            if (!hasInside || !hasOutside)
                return;

            // 两次方向相反的扫描传播最近边界距离，只保留岸线附近四个采样点的范围。
            // 相邻格状态相反时，边界位于两者中点，因此距离从半个采样间距开始。
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                float value = distances[i];
                if (x > 0) value = Nearest(value, distances[i - 1], 1f);
                if (y > 0)
                {
                    value = Nearest(value, distances[i - width], 1f);
                    if (x > 0) value = Nearest(value, distances[i - width - 1], DiagonalStep);
                    if (x + 1 < width) value = Nearest(value, distances[i - width + 1], DiagonalStep);
                }
                distances[i] = value;
            }
            for (int y = height - 1; y >= 0; y--)
            for (int x = width - 1; x >= 0; x--)
            {
                int i = y * width + x;
                float value = distances[i];
                if (x + 1 < width) value = Nearest(value, distances[i + 1], 1f);
                if (y + 1 < height)
                {
                    value = Nearest(value, distances[i + width], 1f);
                    if (x > 0) value = Nearest(value, distances[i + width - 1], DiagonalStep);
                    if (x + 1 < width) value = Nearest(value, distances[i + width + 1], DiagonalStep);
                }
                distances[i] = value;
            }

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                float distance = distances[i];
                if (strength > 0f && Mathf.Abs(distance) < 1.5f)
                {
                    // 局部加权平均修圆台阶。限制距离变化，保留一格宽的水道和薄墙。
                    int left = x > 0 ? i - 1 : i;
                    int right = x + 1 < width ? i + 1 : i;
                    int down = y > 0 ? width : 0;
                    int up = y + 1 < height ? width : 0;
                    float average = (4f * distance
                        + 2f * (distances[left] + distances[right] + distances[i - down] + distances[i + up])
                        + distances[left - down] + distances[right - down]
                        + distances[left + up] + distances[right + up]) / 16f;
                    distance += Mathf.Clamp(average - distance, -MaxDistanceAdjustment, MaxDistanceAdjustment)
                        * strength;
                }
                byte encoded = (byte)Mathf.RoundToInt((0.5f + distance / (DistanceRange * 2f)) * 255f);
                Color32 pixel = pixels[i];
                switch (channel)
                {
                    case 0: pixel.r = encoded; break;
                    case 1: pixel.g = encoded; break;
                    case 2: pixel.b = encoded; break;
                }
                pixels[i] = pixel;
            }
        }

        private static byte GetChannel(Color32 pixel, int channel)
        {
            switch (channel)
            {
                case 0: return pixel.r;
                case 1: return pixel.g;
                default: return pixel.b;
            }
        }

        private static float Nearest(float current, float neighbour, float step)
        {
            float sign = current > 0f ? 1f : -1f;
            float distance = current * neighbour > 0f ? Mathf.Abs(neighbour) + step : step * 0.5f;
            return sign * Mathf.Min(Mathf.Abs(current), distance);
        }
    }
}
