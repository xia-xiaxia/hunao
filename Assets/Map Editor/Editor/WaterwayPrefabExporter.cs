using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MapEditor
{
    internal static class WaterwayPrefabExporter
    {
        internal static readonly Color32 SoilColor = new Color32(110, 74, 48, 255);
        internal static readonly Color32 WaterColor = new Color32(52, 161, 190, 255);

        internal static GameObject Save(WaterwayMapData map, string prefabPath)
        {
            string resourcesPath = Path.ChangeExtension(prefabPath, ".geometry.asset");
            var existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existingPrefab != null &&
                AssetDatabase.GetAssetPath(FindMesh(existingPrefab, "Soil")) != resourcesPath)
                throw new InvalidOperationException("该位置已有其他 Prefab，请选用不同文件名。");
            if (existingPrefab == null && AssetDatabase.LoadMainAssetAtPath(resourcesPath) != null)
                throw new InvalidOperationException("同名地图几何资源已存在，请选用不同文件名。");

            Shader shader = Shader.Find("Map Editor/Waterway Color");
            if (shader == null)
                throw new InvalidOperationException("找不到地图使用的 WaterwayColor 着色器。");

            var geometry = new WaterwayGeometry(map, map.SampleSize);
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
                SceneManager.MoveGameObjectToScene(root, scene);
                foreach (Vector2[] path in geometry.Paths)
                    AddShoreline(root, path);

                Mesh soil = geometry.CreateSoilMesh();
                Mesh water = geometry.CreateWaterMesh(map);
                Material soilMaterial;
                Material waterMaterial;
                if (existingPrefab == null)
                {
                    soilMaterial = new Material(shader) { color = SoilColor, name = "Soil Material" };
                    waterMaterial = new Material(shader) { color = WaterColor, name = "Water Material" };
                    AssetDatabase.CreateAsset(soil, resourcesPath);
                    AssetDatabase.AddObjectToAsset(water, soil);
                    AssetDatabase.AddObjectToAsset(soilMaterial, soil);
                    AssetDatabase.AddObjectToAsset(waterMaterial, soil);
                }
                else
                {
                    var existingSoil = FindMesh(existingPrefab, "Soil");
                    var existingWater = FindMesh(existingPrefab, "Water");
                    soilMaterial = existingPrefab.transform.Find("Soil").GetComponent<MeshRenderer>().sharedMaterial;
                    waterMaterial = existingPrefab.transform.Find("Water").GetComponent<MeshRenderer>().sharedMaterial;
                    EditorUtility.CopySerialized(soil, existingSoil);
                    EditorUtility.CopySerialized(water, existingWater);
                    Object.DestroyImmediate(soil);
                    Object.DestroyImmediate(water);
                    soil = existingSoil;
                    water = existingWater;
                    EditorUtility.SetDirty(soil);
                    EditorUtility.SetDirty(water);
                }

                AddVisual(root, "Soil", soil, soilMaterial, -99);
                AddVisual(root, "Water", water, waterMaterial, -100);
                GameObject result = PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool success);
                if (!success)
                {
                    if (existingPrefab == null)
                        AssetDatabase.DeleteAsset(resourcesPath);
                    throw new InvalidOperationException("Unity 未能写入地图 Prefab。");
                }
                AssetDatabase.SaveAssetIfDirty(soil);
                return result;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static Mesh FindMesh(GameObject root, string name)
        {
            return root.transform.Find(name)?.GetComponent<MeshFilter>()?.sharedMesh;
        }

        private static void AddShoreline(GameObject root, Vector2[] path)
        {
            var points = new Vector2[path.Length + 1];
            Array.Copy(path, points, path.Length);
            points[path.Length] = path[0];

            var edge = root.AddComponent<EdgeCollider2D>();
            edge.points = points;
            // Treat the first and last segments as neighbors at the closed seam.
            edge.adjacentStartPoint = path[path.Length - 1];
            edge.adjacentEndPoint = path[1];
            edge.useAdjacentStartPoint = true;
            edge.useAdjacentEndPoint = true;
        }

        private static void AddVisual(GameObject root, string name, Mesh mesh, Material material, int order)
        {
            var visual = new GameObject(name);
            SceneManager.MoveGameObjectToScene(visual, root.scene);
            visual.transform.SetParent(root.transform, false);
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = order;
        }
    }
}
