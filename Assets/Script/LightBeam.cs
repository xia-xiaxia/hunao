using UnityEngine;

/// <summary>
/// 在 LightController 下生成一个扇形（锥形）光束 Mesh。
/// 光束沿本地 +X 方向展开，扇形的中心线与 +X 对齐。
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class LightBeam : MonoBehaviour
{
    [Header("光束形状")]
    [Tooltip("光束长度（世界单位），建议与 LightController 的射线长度一致")]
    [SerializeField, Min(0.1f)] private float distance = 8f;

    [Tooltip("光束总张角（度）")]
    [SerializeField, Range(1f, 170f)] private float angle = 45f;

    [Tooltip("圆弧分段数，越大越平滑")]
    [SerializeField, Range(3, 200)] private int segments = 40;

    [Header("透明度")]
    [Tooltip("光源处的顶点透明度")]
    [SerializeField, Range(0f, 1f)] private float sourceAlpha = 1f;

    [Tooltip("光束末端的顶点透明度，设为 0 可让末端自然消失")]
    [SerializeField, Range(0f, 1f)] private float tipAlpha = 0.02f;

    [Header("渲染排序")]
    [Tooltip("Sorting Layer 名称；留空则使用 Default")]
    [SerializeField] private string sortingLayerName = "Default";

    [Tooltip("Order in Layer，建议放在菜单物体下方（更小的值）")]
    [SerializeField] private int sortingOrder = -5;

    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private Mesh runtimeMesh;

    public float Distance => distance;
    public float Angle => angle;
    public int Segments => segments;

    private void Awake()
    {
        CacheComponents();
        RebuildMesh();
        ApplySorting();
    }

    private void OnValidate()
    {
        // 编辑模式下不自动生成，避免把运行时 Mesh 写进场景；
        // 运行中调整参数时立即重建，方便实时调试。
        if (!Application.isPlaying)
            return;

        if (meshFilter == null)
            CacheComponents();

        if (meshFilter != null)
            RebuildMesh();

        ApplySorting();
    }

    private void OnDestroy()
    {
        if (runtimeMesh == null)
            return;

        if (meshFilter != null && meshFilter.sharedMesh == runtimeMesh)
            meshFilter.sharedMesh = null;

        if (Application.isPlaying)
            Destroy(runtimeMesh);
        else
            DestroyImmediate(runtimeMesh);

        runtimeMesh = null;
    }

    private void CacheComponents()
    {
        if (meshFilter == null)
            meshFilter = GetComponent<MeshFilter>();

        if (meshRenderer == null)
            meshRenderer = GetComponent<MeshRenderer>();
    }

    /// <summary>重新生成扇形 Mesh。运行时会自动调用，也可以在编辑器中手动调用。</summary>
    public void RebuildMesh()
    {
        CacheComponents();
        if (meshFilter == null)
            return;

        if (runtimeMesh != null)
        {
            if (Application.isPlaying)
                Destroy(runtimeMesh);
            else
                DestroyImmediate(runtimeMesh);
        }

        int vertexCount = segments + 2;
        var vertices = new Vector3[vertexCount];
        var uvs = new Vector2[vertexCount];
        var colors = new Color[vertexCount];

        // 0 号顶点是扇形圆心（光源位置）
        vertices[0] = Vector3.zero;
        uvs[0] = new Vector2(0.5f, 0f);
        colors[0] = new Color(1f, 1f, 1f, sourceAlpha);

        // 沿圆弧均匀生成 segments + 1 个顶点。
        // U 沿角度方向铺开，正好对应 Light.png 左右两端的透明度渐变；
        // V 沿半径方向，末尾顶点透明，避免光束末端出现硬切边。
        float halfAngle = angle * 0.5f * Mathf.Deg2Rad;
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            float a = Mathf.Lerp(-halfAngle, halfAngle, t);

            vertices[i + 1] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * distance;
            uvs[i + 1] = new Vector2(t, 1f);
            colors[i + 1] = new Color(1f, 1f, 1f, tipAlpha);
        }

        var triangles = new int[segments * 3];
        for (int i = 0; i < segments; i++)
        {
            int start = i * 3;
            triangles[start] = 0;
            triangles[start + 1] = i + 1;
            triangles[start + 2] = i + 2;
        }

        runtimeMesh = new Mesh
        {
            name = "LightBeam (Runtime)",
            hideFlags = HideFlags.DontSave
        };

        runtimeMesh.SetVertices(vertices);
        runtimeMesh.SetUVs(0, uvs);
        runtimeMesh.SetColors(colors);
        runtimeMesh.SetTriangles(triangles, 0);
        runtimeMesh.RecalculateBounds();

        meshFilter.sharedMesh = runtimeMesh;
    }

    /// <summary>应用 Sorting Layer / Order in Layer。</summary>
    public void ApplySorting()
    {
        CacheComponents();
        if (meshRenderer == null)
            return;

        if (!string.IsNullOrEmpty(sortingLayerName))
        {
            int layerId = SortingLayer.NameToID(sortingLayerName);
            if (layerId != 0 || sortingLayerName == "Default")
                meshRenderer.sortingLayerID = layerId;
        }

        meshRenderer.sortingOrder = sortingOrder;
    }

    /// <summary>运行时改变光束长度并立即重建。</summary>
    public void SetDistance(float value)
    {
        distance = Mathf.Max(0.1f, value);
        RebuildMesh();
    }

    /// <summary>运行时改变光束张角并立即重建。</summary>
    public void SetAngle(float value)
    {
        angle = Mathf.Clamp(value, 1f, 170f);
        RebuildMesh();
    }
}
