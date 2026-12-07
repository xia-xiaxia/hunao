using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MapEditor
{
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
        private readonly float sampleSize;

        internal List<Vector2[]> Paths { get; }

        internal WaterwayGeometry(WaterwayMapData map, float sampleSize)
        {
            this.sampleSize = sampleSize;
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

            // Marching squares. At a diagonal ambiguity the two soil corners
            // stay connected, so touching water corners do not form a passage.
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

            for (int i = 0; i < count; i++)
            {
                var edge = (polygon[i], polygon[(i + 1) % count]);
                if (!soilEdges.Remove((edge.Item2, edge.Item1)))
                    soilEdges.Add(edge);
            }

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
            // The extra samples sit on the map border. Integer coordinates
            // make neighboring marching squares share exactly the same edges.
            return Mathf.Clamp(index * 4 - 2, 0, size * 4);
        }

        private int GetVertexIndex(Vector2Int position)
        {
            if (!vertexIndices.TryGetValue(position, out int index))
            {
                index = vertices.Count;
                vertexIndices.Add(position, index);
                vertices.Add((Vector2)position * (sampleSize * 0.25f));
            }
            return index;
        }

        private List<Vector2[]> TracePaths()
        {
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

                var path = new List<Vector2>();
                for (int i = 0; i < loop.Count; i++)
                {
                    Vector2Int previous = loop[i] - loop[(i + loop.Count - 1) % loop.Count];
                    Vector2Int next = loop[(i + 1) % loop.Count] - loop[i];
                    if (previous.x * next.y != previous.y * next.x)
                        path.Add((Vector2)loop[i] * (sampleSize * 0.25f));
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

        internal Mesh CreateWaterMesh(WaterwayMapData map)
        {
            float width = map.Width * sampleSize;
            float height = map.Height * sampleSize;
            return new Mesh
            {
                name = "Water Mesh",
                vertices = new[]
                {
                    Vector3.zero, new Vector3(0f, height), new Vector3(width, height), new Vector3(width, 0f)
                },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
        }
    }
}
