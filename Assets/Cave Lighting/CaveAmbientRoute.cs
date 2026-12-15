using MapEditor;
using UnityEngine;

internal static class CaveAmbientRoute
{
    private const int LongSide = 320;
    private const int Rock = -2;
    private const int Water = -1;

    public static Texture2D Build(WaterwayMapData map, Vector2 localEntrance, Vector2 worldSize,
        out float maxDistance)
    {
        float step = Mathf.Max(worldSize.x, worldSize.y) / LongSide;
        int width = Mathf.Max(1, Mathf.RoundToInt(worldSize.x / step));
        int height = Mathf.Max(1, Mathf.RoundToInt(worldSize.y / step));
        var distances = new int[width * height];
        var queue = new int[distances.Length];
        Vector2 entranceUv = localEntrance / map.WorldSize;
        int entranceCell = -1;
        float nearest = float.PositiveInfinity;

        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int index = y * width + x;
            var uv = new Vector2((x + 0.5f) / width, (y + 0.5f) / height);
            if (!map.IsWater((int)(uv.x * map.Width), (int)(uv.y * map.Height)))
            {
                distances[index] = Rock;
                continue;
            }

            distances[index] = Water;
            float delta = ((uv - entranceUv) * worldSize).sqrMagnitude;
            if (delta < nearest)
            {
                nearest = delta;
                entranceCell = index;
            }
        }

        maxDistance = step;
        if (entranceCell < 0)
            return null;

        int end = 1;
        int longest = 1;
        queue[0] = entranceCell;
        distances[entranceCell] = 0;
        for (int start = 0; start < end; start++)
        {
            int index = queue[start];
            int x = index % width;
            int y = index / width;
            int next = distances[index] + 1;
            longest = Mathf.Max(longest, distances[index]);
            if (x > 0) Visit(index - 1, next);
            if (x + 1 < width) Visit(index + 1, next);
            if (y > 0) Visit(index - width, next);
            if (y + 1 < height) Visit(index + width, next);
        }

        maxDistance = longest * step;
        var pixels = new Color32[distances.Length];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int index = y * width + x;
            int distance = distances[index];
            // 让紧邻水域的岩壁共享该处亮度。水路搜索只经过水域。
            if (distance == Rock)
            {
                int nearestWater = int.MaxValue;
                if (x > 0) Include(index - 1);
                if (x + 1 < width) Include(index + 1);
                if (y > 0) Include(index - width);
                if (y + 1 < height) Include(index + width);
                if (nearestWater != int.MaxValue)
                    distance = nearestWater;

                void Include(int neighbor)
                {
                    if (distances[neighbor] >= 0)
                        nearestWater = Mathf.Min(nearestWater, distances[neighbor]);
                }
            }

            // RG 把路程编码为两个字节，B 表示连通性，保证纹理过滤时仍可平滑插值。
            int encoded = distance < 0 ? 65535 : Mathf.RoundToInt(distance / (float)longest * 65535f);
            pixels[index] = new Color32((byte)(encoded >> 8), (byte)(encoded & 255),
                distance < 0 ? (byte)0 : (byte)255, 255);
        }

        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
        {
            name = "Cave Entrance Distance",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;

        void Visit(int index, int distance)
        {
            if (distances[index] != Water)
                return;

            distances[index] = distance;
            queue[end++] = index;
        }
    }
}