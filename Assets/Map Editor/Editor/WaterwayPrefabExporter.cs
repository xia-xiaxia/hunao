using System;
using System.Collections.Generic;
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
        internal static readonly Color32 SpecialWallColor = new Color32(245, 166, 35, 255);
        internal static readonly Color32 SpecialWaterColor = new Color32(184, 110, 225, 255);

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

            Material soilMaterial = FindMaterial(existingPrefab, "Soil");
            Material waterMaterial = FindMaterial(existingPrefab, "Water");
            Material wallMaterial = FindMaterial(existingPrefab, "Special Walls");
            Material specialWaterMaterial = FindMaterial(existingPrefab, "Special Water");
            bool maskSoil = SupportsMask(soilMaterial, shader, resourcesPath);
            var geometry = new WaterwayGeometry(map, buildSoilMesh: !maskSoil);
            // 在临时预览场景中组装 Prefab，避免把导出用的物体留在当前关卡。
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
                SceneManager.MoveGameObjectToScene(root, scene);
                Mesh soil = maskSoil ? WaterwayGeometry.CreateMapQuad(map, "Soil Mesh") : geometry.CreateSoilMesh();
                Mesh water = WaterwayGeometry.CreateMapQuad(map, "Water Mesh");
                Mesh specialWalls = geometry.CreateSpecialMarkMesh(map, true);
                Mesh specialWater = geometry.CreateSpecialMarkMesh(map, false);
                Texture2D edgeDistance = null;
                if (existingPrefab == null)
                {
                    soilMaterial = new Material(shader) { color = SoilColor, name = "Soil Material" };
                    waterMaterial = new Material(shader) { color = WaterColor, name = "Water Material" };
                    wallMaterial = new Material(shader) { color = SpecialWallColor, name = "Special Wall Material" };
                    specialWaterMaterial = new Material(shader) { color = SpecialWaterColor, name = "Special Water Material" };
                    AssetDatabase.CreateAsset(soil, resourcesPath);
                    AssetDatabase.AddObjectToAsset(water, soil);
                    AssetDatabase.AddObjectToAsset(soilMaterial, soil);
                    AssetDatabase.AddObjectToAsset(waterMaterial, soil);
                    AssetDatabase.AddObjectToAsset(specialWalls, soil);
                    AssetDatabase.AddObjectToAsset(specialWater, soil);
                    AssetDatabase.AddObjectToAsset(wallMaterial, soil);
                    AssetDatabase.AddObjectToAsset(specialWaterMaterial, soil);
                }
                else
                {
                    // 在原有网格资产上更新几何数据，保留引用和已设置的材质。
                    var existingSoil = FindMesh(existingPrefab, "Soil");
                    var existingWater = FindMesh(existingPrefab, "Water");
                    var existingWalls = FindMesh(existingPrefab, "Special Walls");
                    var existingSpecialWater = FindMesh(existingPrefab, "Special Water");
                    if (existingWalls == null)
                    {
                        AssetDatabase.AddObjectToAsset(specialWalls, existingSoil);
                        existingWalls = specialWalls;
                    }
                    if (existingSpecialWater == null)
                    {
                        AssetDatabase.AddObjectToAsset(specialWater, existingSoil);
                        existingSpecialWater = specialWater;
                    }
                    if (soilMaterial == null)
                    {
                        soilMaterial = new Material(shader) { color = SoilColor, name = "Soil Material" };
                        AssetDatabase.AddObjectToAsset(soilMaterial, existingSoil);
                    }
                    if (waterMaterial == null)
                    {
                        waterMaterial = new Material(shader) { color = WaterColor, name = "Water Material" };
                        AssetDatabase.AddObjectToAsset(waterMaterial, existingSoil);
                    }
                    if (wallMaterial == null)
                    {
                        wallMaterial = new Material(shader) { color = SpecialWallColor, name = "Special Wall Material" };
                        AssetDatabase.AddObjectToAsset(wallMaterial, existingSoil);
                    }
                    if (specialWaterMaterial == null)
                    {
                        specialWaterMaterial = new Material(shader) { color = SpecialWaterColor, name = "Special Water Material" };
                        AssetDatabase.AddObjectToAsset(specialWaterMaterial, existingSoil);
                    }
                    // Mesh 是 Unity 原生对象，显式重写顶点和三角形，保证覆盖旧 Prefab 时网格几何确实更新。
                    CopyMeshGeometry(soil, existingSoil);
                    CopyMeshGeometry(water, existingWater);
                    CopyMeshGeometry(specialWalls, existingWalls);
                    CopyMeshGeometry(specialWater, existingSpecialWater);
                    if (!AssetDatabase.Contains(soil)) Object.DestroyImmediate(soil);
                    if (!AssetDatabase.Contains(water)) Object.DestroyImmediate(water);
                    if (!AssetDatabase.Contains(specialWalls)) Object.DestroyImmediate(specialWalls);
                    if (!AssetDatabase.Contains(specialWater)) Object.DestroyImmediate(specialWater);
                    soil = existingSoil;
                    water = existingWater;
                    specialWalls = existingWalls;
                    specialWater = existingSpecialWater;
                    EditorUtility.SetDirty(soil);
                    EditorUtility.SetDirty(water);
                    EditorUtility.SetDirty(specialWalls);
                    EditorUtility.SetDirty(specialWater);
                }

                if (maskSoil)
                    edgeDistance = BakeEdgeTexture(map, soil, resourcesPath);
                if (maskSoil) ConfigureMaterial(soilMaterial, edgeDistance, 0, map);
                if (wallMaterial != null && wallMaterial.shader == shader)
                    wallMaterial.SetFloat("_MaskChannel", -1f);
                if (specialWaterMaterial != null && specialWaterMaterial.shader == shader)
                    specialWaterMaterial.SetFloat("_MaskChannel", -1f);
                AddVisual(root, "Soil", soil, soilMaterial, -99);
                AddVisual(root, "Water", water, waterMaterial, -100);
                AddVisual(root, "Special Walls", specialWalls, wallMaterial, -98);
                AddVisual(root, "Special Water", specialWater, specialWaterMaterial, -97);
                AddShorelineColliders(root, map, geometry.Paths);
                var mapData = Object.Instantiate(map);
                mapData.name = "Map Data";
                mapData.hideFlags = HideFlags.None;
                var runtimeData = root.AddComponent<WaterwayMapRuntimeData>();
                WaterwayMapData existingMap = existingPrefab != null
                    ? existingPrefab.GetComponent<WaterwayMapRuntimeData>()?.EmbeddedMap
                    : null;
                if (existingMap != null)
                {
                    existingMap.CopyContentsFrom(mapData);
                    Object.DestroyImmediate(mapData);
                    runtimeData.SetEmbeddedMapForEditor(existingMap);
                    EditorUtility.SetDirty(existingMap);
                }
                else
                {
                    AssetDatabase.AddObjectToAsset(mapData, soil);
                    runtimeData.SetEmbeddedMapForEditor(mapData);
                }
                GameObject result = PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool success);
                if (!success)
                {
                    if (existingPrefab == null)
                        AssetDatabase.DeleteAsset(resourcesPath);
                    throw new InvalidOperationException("Unity 未能写入地图 Prefab。");
                }
                AssetDatabase.SaveAssetIfDirty(soil);
                AssetDatabase.SaveAssets();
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

        private static Material FindMaterial(GameObject root, string name)
        {
            return root == null ? null : root.transform.Find(name)?.GetComponent<MeshRenderer>()?.sharedMaterial;
        }

        private static bool SupportsMask(Material material, Shader shader, string resourcesPath)
        {
            // 自定义材质继续使用旧网格，避免给共享材质写入某张地图专用的遮罩参数。
            return material == null ||
                (material.shader == shader && AssetDatabase.GetAssetPath(material) == resourcesPath);
        }

        private static Texture2D BakeEdgeTexture(WaterwayMapData map, Mesh asset, string resourcesPath)
        {
            foreach (Object child in AssetDatabase.LoadAllAssetsAtPath(resourcesPath))
            {
                if (child is Texture2D texture && texture.name == "Edge Distance")
                {
                    // 覆盖导出时复用同一个子资产，材质引用和本地文件 ID 保持有效。
                    if ((texture.width != map.Width || texture.height != map.Height) &&
                        !texture.Reinitialize(map.Width, map.Height, TextureFormat.RGBA32, false))
                        throw new InvalidOperationException("Unity 未能调整地图边缘纹理的尺寸。");
                    WaterwayEdgeSmoothing.UpdateTexture(map, texture, map.SmoothEdges);
                    EditorUtility.SetDirty(texture);
                    return texture;
                }
            }
            Texture2D created = WaterwayEdgeSmoothing.CreateTexture(map);
            AssetDatabase.AddObjectToAsset(created, asset);
            return created;
        }

        private static void ConfigureMaterial(Material material, Texture2D edgeDistance, int channel,
            WaterwayMapData map)
        {
            material.SetTexture("_EdgeDistance", edgeDistance);
            material.SetFloat("_MaskChannel", channel);
            material.SetFloat("_SmoothEdges", map.SmoothEdges ? 1f : 0f);
            material.SetFloat("_DistanceMode", map.SmoothEdges ? 1f : 0f);
            material.SetVector("_MapSize", new Vector4(map.WorldSize.x, map.WorldSize.y, 0f, 0f));
            EditorUtility.SetDirty(material);
        }

        private static void CopyMeshGeometry(Mesh source, Mesh destination)
        {
            if (source == destination)
                return;

            destination.Clear();
            destination.indexFormat = source.indexFormat;
            destination.SetVertices(source.vertices);
            destination.uv = source.uv;
            destination.subMeshCount = source.subMeshCount;
            for (int subMesh = 0; subMesh < source.subMeshCount; subMesh++)
                destination.SetTriangles(source.GetTriangles(subMesh), subMesh, false);
            destination.RecalculateBounds();
            EditorUtility.SetDirty(destination);
        }

        internal static void AddShorelineColliders(GameObject root, WaterwayMapData map, List<Vector2[]> paths)
        {
            var normal = new PhysicsShapeGroup2D();
            var special = new PhysicsShapeGroup2D();
            var points = new List<Vector2>();
            var wallKinds = new List<bool>();
            var run = new List<Vector2>();
            foreach (Vector2[] path in paths)
            {
                if (path.Length < 3)
                    continue;

                points.Clear();
                wallKinds.Clear();
                for (int i = 0; i < path.Length; i++)
                {
                    Vector2 start = path[i];
                    Vector2 end = path[(i + 1) % path.Length];
                    // 用采样坐标计算检查步数，拉伸后仍能识别窄的特殊墙标记。
                    Vector2 delta = end - start;
                    var sampleDelta = new Vector2(delta.x / map.SampleSize, delta.y / map.SampleSizeY);
                    int segments = Mathf.Max(1, Mathf.CeilToInt(sampleDelta.magnitude));
                    bool previousKind = false;
                    for (int segment = 0; segment < segments; segment++)
                    {
                        Vector2 segmentStart = Vector2.Lerp(start, end, segment / (float)segments);
                        Vector2 segmentEnd = Vector2.Lerp(start, end, (segment + 1) / (float)segments);
                        bool kind = map.IsSpecialWallNear((segmentStart + segmentEnd) * 0.5f);
                        // 每小段只用于读取标记。实际碰撞只保留转角和墙体类型变化的位置。
                        if (segment == 0 || kind != previousKind)
                        {
                            points.Add(segmentStart);
                            wallKinds.Add(kind);
                        }
                        previousKind = kind;
                    }
                }

                int count = points.Count;
                int first = 0;
                while (first < count && wallKinds[first] == wallKinds[(first + count - 1) % count])
                    first++;
                if (first == count)
                    first = 0;

                int runStart = first;
                run.Clear();
                run.Add(points[first]);
                for (int step = 1; step <= count; step++)
                {
                    int end = (first + step) % count;
                    run.Add(points[end]);
                    if (step < count && wallKinds[end] == wallKinds[runStart])
                        continue;

                    var group = wallKinds[runStart] ? special : normal;
                    // 两类墙在同一顶点相接，邻接点用于保持接缝处的碰撞法线连续。
                    group.AddEdges(run, true, true, points[(runStart + count - 1) % count], points[(end + 1) % count]);
                    run.Clear();
                    run.Add(points[end]);
                    runStart = end;
                }
            }

            if (normal.shapeCount > 0)
                root.AddComponent<CustomCollider2D>().SetCustomShapes(normal);
            if (special.shapeCount > 0)
            {
                var child = new GameObject("特殊墙体");
                SceneManager.MoveGameObjectToScene(child, root.scene);
                child.transform.SetParent(root.transform, false);
                child.AddComponent<WaterwaySpecialWall>();
                child.AddComponent<CustomCollider2D>().SetCustomShapes(special);
            }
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
