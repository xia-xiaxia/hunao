using UnityEngine;

namespace MapEditor
{
    /// <summary>随地图 Prefab 一起保存的水土标记及运行时查询接口。</summary>
    [DisallowMultipleComponent]
    public sealed class WaterwayMapRuntimeData : MonoBehaviour
    {
        [SerializeField, HideInInspector] private WaterwayMapData map;
        public WaterwayMapData EmbeddedMap => map;

        private static readonly int CaveSurface = Shader.PropertyToID("_CaveSurface");

        private MeshRenderer soilRenderer;
        private MeshRenderer specialWallRenderer;

        private void Awake()
        {
            // 地图导出器用固定名称保存四种渲染层。只给岩壁层设置表面光照。
            var properties = new MaterialPropertyBlock();
            soilRenderer = SetRockLighting("Soil", properties);
            specialWallRenderer = SetRockLighting("Special Walls", properties);
        }

        private MeshRenderer SetRockLighting(string layerName, MaterialPropertyBlock properties)
        {
            var layer = transform.Find(layerName);
            if (layer == null || !layer.TryGetComponent(out MeshRenderer renderer))
                return null;

            renderer.GetPropertyBlock(properties);
            properties.SetFloat(CaveSurface, 1f);
            renderer.SetPropertyBlock(properties);
            return renderer;
        }

        internal Color GetWallReflectionColor(Collider2D wall)
        {
            MeshRenderer renderer = wall.transform == transform || specialWallRenderer == null
                ? soilRenderer : specialWallRenderer;
            Material material = renderer != null ? renderer.sharedMaterial : null;
            return material != null && material.HasProperty("_Color")
                ? material.color : new Color(0.65f, 0.57f, 0.48f);
        }

        /// <summary>查询世界坐标对应的区域类型。</summary>
        public WaterwayRegionKind GetRegion(Vector2 worldPosition)
        {
            if (map == null)
                return WaterwayRegionKind.OutsideMap;

            Vector2 local = transform.InverseTransformPoint(worldPosition);
            int x = Mathf.FloorToInt(local.x / map.SampleSize);
            int y = Mathf.FloorToInt(local.y / map.SampleSizeY);
            if (x < 0 || x >= map.Width || y < 0 || y >= map.Height)
                return WaterwayRegionKind.OutsideMap;

            if (map.IsWater(x, y))
                return map.IsSpecialWater(x, y)
                    ? WaterwayRegionKind.SpecialWater : WaterwayRegionKind.Water;
            return map.IsSpecialWall(x, y)
                ? WaterwayRegionKind.SpecialWall : WaterwayRegionKind.Soil;
        }

        /// <summary>向角色当前位置发出区域进入事件；只有区域类型变化时才通知。</summary>
        public void ReportPosition(Vector2 worldPosition)
        {
            WaterwayRegionKind current = GetRegion(worldPosition);
            if (current == lastRegion)
                return;

            WaterwayRegionKind previous = lastRegion;
            lastRegion = current;
            RegionChanged?.Invoke(previous, current);
        }

        /// <summary>地图内采样区域变化时触发，可用于环境效果和关卡事件。</summary>
        public event System.Action<WaterwayRegionKind, WaterwayRegionKind> RegionChanged;
        private WaterwayRegionKind lastRegion = WaterwayRegionKind.OutsideMap;

        /// <summary>供编辑器导出 Prefab 时嵌入地图数据。</summary>
        public void SetEmbeddedMapForEditor(WaterwayMapData value) => map = value;
    }

    /// <summary>地图采样点对应的地形或特殊区域类型。</summary>
    public enum WaterwayRegionKind
    {
        OutsideMap,
        Soil,
        Water,
        SpecialWall,
        SpecialWater
    }
}
