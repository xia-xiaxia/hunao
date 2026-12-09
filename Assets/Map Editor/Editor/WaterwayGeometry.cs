using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MapEditor
{
    /// <summary>从同一组土壤多边形生成渲染网格和碰撞轮廓。</summary>
    internal sealed class WaterwayGeometry
    {
        private readonly Dictionary<Vector2Int, int> vertexIndices = new Dictionary<Vector2Int, int>();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> soilTriangles = new List<int>();
        private readonly HashSet<(Vector2Int start, Vector2Int end)> soilEdges =
            new HashSet<(Vector2Int start, Vector2Int end)>();
        private readonly Vector2Int[] cell = new Vector2Int[4];
        private readonly Vector2Int[] polygon = new Vector2Int[6];
        private readonly bool[] soil = new bool[4];
        private readonly Vector2 sampleSpacing;
        private readonly bool buildSoilMesh;

        internal List<Vector2[]> Paths { get; }

        internal WaterwayGeometry(WaterwayMapData map, bool buildSoilMesh = true)
        {
            this.buildSoilMesh = buildSoilMesh;
            sampleSpacing = new Vector2(map.SampleSize, map.SampleSizeY);
            for (int y = 0; y <= map.Height; y++)
            {
                for (int x = 0; x <= map.Width; x++)
                    AddCell(map, x, y);
            }
            Paths = TracePaths();
        }

        private void AddCell(WaterwayMapData map, int x, int y)
        {
            int left = SampleCoordinate(x, map.Width);
            int right = SampleCoordinate(x + 1, map.Width);
            int bottom = SampleCoordinate(y, map.Height);
            int top = SampleCoordinate(y + 1, map.Height);
            cell[0] = new Vector2Int(left, bottom);
            cell[1] = new Vector2Int(right, bottom);
            cell[2] = new Vector2Int(right, top);
            cell[3] = new Vector2Int(left, top);
            int a = Mathf.Max(0, x - 1);
            int b = Mathf.Min(x, map.Width - 1);
            int c = Mathf.Max(0, y - 1);
            int d = Mathf.Min(y, map.Height - 1);
            soil[0] = !map.IsWater(a, c);
            soil[1] = !map.IsWater(b, c);
            soil[2] = !map.IsWater(b, d);
            soil[3] = !map.IsWater(a, d);

            // Marching Squares 根据四角的水土状态生成土壤多边形，状态变化处取边的中点。
            // 水域只在对角相接时保留中间的土壤，防止出现零宽度的通道。
            int count = 0;
            for (int i = 0; i < cell.Length; i++)
            {
                int next = (i + 1) % cell.Length;
                if (soil[i])
                    polygon[count++] = cell[i];
                if (soil[i] != soil[next])
                    polygon[count++] = (cell[i] + cell[next]) / 2;
            }

            if (count < 3)
                return;

            // 相邻多边形的共享边方向相反，成对抵消后只剩土壤边界。
            for (int i = 0; i < count; i++)
            {
                var edge = (polygon[i], polygon[(i + 1) % count]);
                if (!soilEdges.Remove((edge.Item2, edge.Item1)))
                    soilEdges.Add(edge);
            }

            if (!buildSoilMesh)
                return;

            int first = GetVertexIndex(polygon[0]);
            for (int i = 1; i < count - 1; i++)
            {
                soilTriangles.Add(first);
                soilTriangles.Add(GetVertexIndex(polygon[i + 1]));
                soilTriangles.Add(GetVertexIndex(polygon[i]));
            }
        }

        private static int SampleCoordinate(int index, int size)
        {
            // 将最外侧采样位置压到地图边界。放大四倍后用整数表示坐标，
            // 这样取中点时仍能精确匹配相邻多边形的共享边。
            return Mathf.Clamp(index * 4 - 2, 0, size * 4);
        }

        private int GetVertexIndex(Vector2Int position)
        {
            if (!vertexIndices.TryGetValue(position, out int index))
            {
                index = vertices.Count;
                vertexIndices.Add(position, index);
                vertices.Add(ToLocalPosition(position));
            }
            return index;
        }

        private Vector2 ToLocalPosition(Vector2Int position)
        {
            return Vector2.Scale(position, sampleSpacing) * 0.25f;
        }

        private List<Vector2[]> TracePaths()
        {
            // 沿剩余有向边逐段追踪，闭合后得到一条独立的碰撞路径。
            var nextByStart = new Dictionary<Vector2Int, Vector2Int>();
            foreach (var edge in soilEdges)
                nextByStart.Add(edge.start, edge.end);

            var result = new List<Vector2[]>();
            var loop = new List<Vector2Int>();
            foreach (var edge in soilEdges)
            {
                if (!nextByStart.ContainsKey(edge.start))
                    continue;

                loop.Clear();
                Vector2Int point = edge.start;
                do
                {
                    loop.Add(point);
                    Vector2Int next = nextByStart[point];
                    nextByStart.Remove(point);
                    point = next;
                } while (point != edge.start);

                // 移除直线上的中间点，减少碰撞线段数量，同时保留轮廓形状。
                var path = new List<Vector2>();
                for (int i = 0; i < loop.Count; i++)
                {
                    Vector2Int previous = loop[i] - loop[(i + loop.Count - 1) % loop.Count];
                    Vector2Int next = loop[(i + 1) % loop.Count] - loop[i];
                    if (previous.x * next.y != previous.y * next.x)
                        path.Add(ToLocalPosition(loop[i]));
                }
                result.Add(path.ToArray());
            }

            return result;
        }

        internal Mesh CreateSoilMesh()
        {
            var mesh = new Mesh { name = "Soil Mesh" };
            if (vertices.Count > ushort.MaxValue)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(soilTriangles, 0);
            return mesh;
        }

        internal static Mesh CreateMapQuad(WaterwayMapData map, string name)
        {
            // 整幅四边形上的 UV 对应地图采样纹理，着色器控制每层的可见范围。
            Vector2 size = map.WorldSize;
            var mesh = new Mesh { name = name };
            mesh.vertices = new[]
            {
                new Vector3(0f, 0f), new Vector3(0f, size.y),
                new Vector3(size.x, size.y), new Vector3(size.x, 0f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(1f, 1f), new Vector2(1f, 0f)
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            return mesh;
        }

        internal Mesh CreateSpecialMarkMesh(WaterwayMapData map, bool wall)
        {
            var markedPositions = wall ? map.CopySpecialWallMask() : map.CopySpecialWaterMask();
            var points = new List<Vector3>();
            var triangles = new List<int>();
            float markerDepth = wall ? -0.01f : -0.02f;

            // 每个已标记采样点生成一个小方片，贴在对应的土壤或水面上。
            for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                if (markedPositions[y * map.Width + x] == 0)
                    continue;

                int first = points.Count;
                float left = x * sampleSpacing.x;
                float bottom = y * sampleSpacing.y;
                float right = (x + 1) * sampleSpacing.x;
                float top = (y + 1) * sampleSpacing.y;
                points.Add(new Vector3(left, bottom, markerDepth));
                points.Add(new Vector3(left, top, markerDepth));
                points.Add(new Vector3(right, top, markerDepth));
                points.Add(new Vector3(right, bottom, markerDepth));
                triangles.Add(first);
                triangles.Add(first + 1);
                triangles.Add(first + 2);
                triangles.Add(first);
                triangles.Add(first + 2);
                triangles.Add(first + 3);
            }

            var mesh = new Mesh { name = wall ? "Special Walls" : "Special Water" };
            if (points.Count > ushort.MaxValue)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(points);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }
    }
}
