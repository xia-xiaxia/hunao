using System.Collections.Generic;
using MapEditor;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public sealed class CaveLightSource : MonoBehaviour
{
    internal static readonly List<CaveLightSource> Active = new List<CaveLightSource>();

    [SerializeField, Tooltip("策划使用的光照配置。可在 Project 窗口中选择并编辑。")]
    private CaveLightingProfile lightingProfile;
    [SerializeField, Tooltip("灯的位置偏移，沿角色本地 Y 轴向前。")]
    private Vector2 localOffset = new Vector2(0f, 0.15f);
    [SerializeField, Tooltip("开关灯的按键。设为 None 时可由其他组件控制。")]
    private KeyCode toggleKey = KeyCode.None;
    [SerializeField, Tooltip("进入场景时是否亮灯。")]
    private bool startsOn = true;
    [SerializeField, ColorUsage(false), Tooltip("光束颜色。")]
    private Color lightColor = new Color(0.82f, 0.95f, 1f);
    [SerializeField, HideInInspector]
    private float intensity = 1.05f;
    [SerializeField, HideInInspector]
    private float range = 8f;
    [SerializeField, Range(5f, 175f), Tooltip("外围泛光的完整角度。")]
    private float outerAngle = 82f;
    [SerializeField, Range(1f, 170f), Tooltip("中心聚光的完整角度。")]
    private float hotspotAngle = 28f;
    [SerializeField, HideInInspector]
    private float attenuation = 0.29f;
    [SerializeField, Range(8, 256), Tooltip("扇形的基础采样数，遮挡边缘会追加采样。")]
    private int rayCount = 96;
    [SerializeField, Min(0f), Tooltip("岩壁受光从碰撞轮廓向内扩展的宽度。")]
    private float wallLightWidth = 0.45f;
    [SerializeField, HideInInspector]
    private float wallReflectivity = 0.24f;
    [SerializeField, HideInInspector]
    private float reflectionRange = 3.5f;

    private const int ReflectionSamples = 6;
    private const int ReflectionRayCount = 20;
    private const float ReflectionOriginOffset = 0.02f;

    private static readonly int BeamOrigin = Shader.PropertyToID("_BeamOrigin");
    private static readonly int BeamDirection = Shader.PropertyToID("_BeamDirection");
    private static readonly int BeamParameters = Shader.PropertyToID("_BeamParameters");
    private static readonly int BeamColor = Shader.PropertyToID("_BeamColor");

    private readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(8);
    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Vector2> weights = new List<Vector2>();
    private readonly List<int> waterIndices = new List<int>();
    private readonly List<int> wallIndices = new List<int>();
    private readonly Sample[] directSamples = new Sample[256];
    private readonly float[] reflectedEnergy = new float[256];
    private readonly List<BeamBatch> batches = new List<BeamBatch>(ReflectionSamples + 1);
    private int batchCount;
    private Vector2 origin;
    private Vector2 forward;
    private float traceRange;
    private float planeZ;
    private bool isOn;

    private sealed class BeamBatch
    {
        public readonly Mesh Mesh = new Mesh { name = "Cave Light Visibility" };
        public readonly MaterialPropertyBlock Properties = new MaterialPropertyBlock();
        public bool HasWall;

        public BeamBatch() => Mesh.MarkDynamic();
    }

    private struct Sample
    {
        public float Angle;
        public Vector2 Direction;
        public float Distance;
        public RaycastHit2D Hit;
    }

    public bool IsOn => isOn;

    private float LampIntensity => lightingProfile != null ? lightingProfile.HeadlampIntensity : intensity;
    private float LampRange => lightingProfile != null ? lightingProfile.HeadlampRange : range;
    private float Attenuation => lightingProfile != null ? lightingProfile.HeadlampAttenuation : attenuation;
    private float Reflectivity => lightingProfile != null ? lightingProfile.WallReflectivity : wallReflectivity;
    private float ReflectionRange => lightingProfile != null ? lightingProfile.ReflectionRange : reflectionRange;

    private void Awake() => isOn = startsOn;
    private void OnEnable() => Active.Add(this);
    private void OnDisable() => Active.Remove(this);

    private void Update()
    {
        if (toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey))
            SetLightEnabled(!isOn);
    }

    public void SetLightEnabled(bool value) => isOn = value;

    internal bool Build()
    {
        batchCount = 0;
        if (!isOn || LampIntensity <= 0f)
            return false;

        Vector3 worldOrigin = transform.TransformPoint((Vector3)localOffset);
        origin = worldOrigin;
        planeZ = worldOrigin.z;
        forward = ((Vector2)transform.up).normalized;
        traceRange = LampRange;

        var filter = new ContactFilter2D { useTriggers = false };
        float halfAngle = outerAngle * 0.5f;
        float outerCos = Mathf.Cos(halfAngle * Mathf.Deg2Rad);
        float hotspotCos = Mathf.Cos(Mathf.Min(hotspotAngle, outerAngle - 1f) * 0.5f * Mathf.Deg2Rad);
        Color color = ToLightColor(lightColor) * LampIntensity;
        int segments = Mathf.Clamp(rayCount, 8, 256);
        BuildFan(halfAngle, segments, filter, directSamples, 3);
        UploadBeam(color, outerCos, hotspotCos, false);

        if (Reflectivity > 0f)
            BuildReflections(segments, outerCos, hotspotCos, color, filter);

        return true;
    }

    private void BuildFan(float halfAngle, int segments, ContactFilter2D filter, Sample[] samples, int refinements)
    {
        vertices.Clear();
        weights.Clear();
        waterIndices.Clear();
        wallIndices.Clear();

        Sample previous = Cast(-halfAngle, filter);
        for (int i = 0; i < segments; i++)
        {
            Sample next = Cast(Mathf.Lerp(-halfAngle, halfAngle, (i + 1f) / segments), filter);
            if (samples != null)
                samples[i] = previous;

            BuildWedge(previous, next, filter, refinements);
            previous = next;
        }
    }

    private void BuildReflections(int segments, float outerCos, float hotspotCos, Color color, ContactFilter2D filter)
    {
        for (int i = 0; i < segments; i++)
        {
            Sample sample = directSamples[i];
            reflectedEnergy[i] = sample.Hit.collider == null || sample.Distance <= ReflectionOriginOffset
                ? 0f : IncidentEnergy(sample, outerCos, hotspotCos);
        }

        // 每段扇形最多选一个代表性墙面命中点，并按该段获得的光量加权。
        for (int patch = 0; patch < ReflectionSamples; patch++)
        {
            int start = patch * segments / ReflectionSamples;
            int end = (patch + 1) * segments / ReflectionSamples;
            float energy = 0f;
            float weightedIndex = 0f;
            for (int i = start; i < end; i++)
            {
                energy += reflectedEnergy[i];
                weightedIndex += i * reflectedEnergy[i];
            }

            if (energy <= 0.0001f)
                continue;

            float center = weightedIndex / energy;
            int representative = start;
            float nearest = float.PositiveInfinity;
            for (int i = start; i < end; i++)
            {
                float offset = Mathf.Abs(i - center);
                if (reflectedEnergy[i] > 0f && offset < nearest)
                {
                    nearest = offset;
                    representative = i;
                }
            }

            Sample wall = directSamples[representative];
            var map = wall.Hit.collider.GetComponentInParent<WaterwayMapRuntimeData>();
            Color rock = ToLightColor(map.GetWallReflectionColor(wall.Hit.collider));
            float brightest = Mathf.Max(rock.r, Mathf.Max(rock.g, rock.b));
            if (brightest <= 0f)
                continue;

            // 颜色取自岩壁，反射比例由配置中的反射率控制。
            Color reflectedColor = color * (rock / brightest) * (Reflectivity * energy / segments);
            origin = wall.Hit.point - wall.Direction * ReflectionOriginOffset;
            forward = wall.Hit.normal;
            traceRange = ReflectionRange;
            BuildFan(90f, ReflectionRayCount, filter, null, 2);
            UploadBeam(reflectedColor, 0f, 1f, true);
        }
    }

    private float IncidentEnergy(Sample sample, float outerCos, float hotspotCos)
    {
        // 与直射缓冲中的距离、角度衰减一致，再乘上岩壁的入射角权重。
        float cosine = Mathf.Cos(sample.Angle * Mathf.Deg2Rad);
        float outer = SmoothStep(outerCos, hotspotCos, cosine);
        float hotspot = SmoothStep(hotspotCos, 1f, cosine);
        float falloff = Mathf.Exp(-Attenuation * sample.Distance) *
            (1f - SmoothStep(0.75f, 1f, sample.Distance / LampRange));
        return (0.5f * outer + 0.5f * hotspot) * falloff *
            Mathf.Clamp01(Vector2.Dot(sample.Hit.normal, -sample.Direction));
    }

    private static float SmoothStep(float from, float to, float value)
    {
        float t = Mathf.InverseLerp(from, to, value);
        return t * t * (3f - 2f * t);
    }

    private static Color ToLightColor(Color color) =>
        QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;

    private void UploadBeam(Color color, float outerCos, float hotspotCos, bool reflected)
    {
        if (batchCount == batches.Count)
            batches.Add(new BeamBatch());

        BeamBatch batch = batches[batchCount++];
        batch.Mesh.Clear();
        batch.Mesh.SetVertices(vertices);
        batch.Mesh.SetUVs(0, weights);
        batch.Mesh.subMeshCount = 2;
        batch.Mesh.SetTriangles(waterIndices, 0, false);
        batch.Mesh.SetTriangles(wallIndices, 1, false);
        batch.HasWall = wallIndices.Count > 0;

        batch.Properties.SetVector(BeamOrigin, new Vector4(origin.x, origin.y));
        batch.Properties.SetVector(BeamDirection, new Vector4(forward.x, forward.y, reflected ? 1f : 0f));
        batch.Properties.SetVector(BeamParameters, new Vector4(traceRange, Attenuation, outerCos, hotspotCos));
        batch.Properties.SetVector(BeamColor, (Vector4)color);
    }

    internal void Draw(CommandBuffer commands, Material material, int subMesh)
    {
        for (int i = 0; i < batchCount; i++)
        {
            BeamBatch batch = batches[i];
            if (subMesh == 0 || batch.HasWall)
                commands.DrawMesh(batch.Mesh, Matrix4x4.identity, material, subMesh, 0, batch.Properties);
        }
    }


    private Sample Cast(float angle, ContactFilter2D filter)
    {
        float radians = angle * Mathf.Deg2Rad;
        Vector2 right = new Vector2(forward.y, -forward.x);
        Vector2 direction = forward * Mathf.Cos(radians) + right * Mathf.Sin(radians);
        Physics2D.Raycast(origin, direction, filter, hits, traceRange);
        foreach (RaycastHit2D hit in hits)
        {
            // 地图根节点和特殊墙子节点都可能拥有岸线碰撞体。
            if (hit.collider is CustomCollider2D collider &&
                collider.GetComponentInParent<WaterwayMapRuntimeData>() != null)
                return new Sample { Angle = angle, Direction = direction, Distance = hit.distance, Hit = hit };
        }

        return new Sample { Angle = angle, Direction = direction, Distance = traceRange };
    }

    private void BuildWedge(Sample left, Sample right, ContactFilter2D filter, int refinements)
    {
        bool atWall = left.Hit.collider != null;
        bool continuous = atWall ? ShareWall(left, right) : right.Hit.collider == null;
        if (!continuous && refinements > 0)
        {
            Sample middle = Cast((left.Angle + right.Angle) * 0.5f, filter);
            BuildWedge(left, middle, filter, refinements - 1);
            BuildWedge(middle, right, filter, refinements - 1);
            return;
        }

        // 深度跳变处取较近距离，避免三角形跨过薄墙和洞口。
        float nearest = Mathf.Min(left.Distance, right.Distance);
        int start = vertices.Count;
        AddVertex(origin, 1f);
        AddVertex(origin + left.Direction * (continuous ? left.Distance : nearest), 1f);
        AddVertex(origin + right.Direction * (continuous ? right.Distance : nearest), 1f);
        AddTriangle(waterIndices, start, start + 1, start + 2);

        if (!atWall || !continuous || wallLightWidth <= 0f)
            return;

        start = vertices.Count;
        float leftFacing = 0.55f + 0.45f * Mathf.Clamp01(Vector2.Dot(left.Hit.normal, -left.Direction));
        float rightFacing = 0.55f + 0.45f * Mathf.Clamp01(Vector2.Dot(right.Hit.normal, -right.Direction));
        AddVertex(left.Hit.point, leftFacing);
        AddVertex(right.Hit.point, rightFacing);
        // 沿各自射线向内延伸，连续光带的相邻四边形共享边缘。
        AddVertex(left.Hit.point + left.Direction * wallLightWidth, 0f);
        AddVertex(right.Hit.point + right.Direction * wallLightWidth, 0f);
        AddTriangle(wallIndices, start, start + 1, start + 2);
        AddTriangle(wallIndices, start + 2, start + 1, start + 3);
    }

    private static bool ShareWall(Sample left, Sample right)
    {
        if (left.Hit.collider != right.Hit.collider)
            return false;

        Vector2 separation = right.Hit.point - left.Hit.point;
        if (separation.sqrMagnitude < 0.12f * 0.12f)
            return true;

        return Vector2.Dot(left.Hit.normal, right.Hit.normal) > 0.9f &&
            Mathf.Abs(Vector2.Dot(separation, left.Hit.normal)) < 0.05f &&
            Mathf.Abs(Vector2.Dot(separation, right.Hit.normal)) < 0.05f;
    }

    private void AddVertex(Vector2 point, float weight)
    {
        vertices.Add(new Vector3(point.x, point.y, planeZ));
        weights.Add(new Vector2(weight, 0f));
    }

    private static void AddTriangle(List<int> indices, int a, int b, int c)
    {
        indices.Add(a);
        indices.Add(b);
        indices.Add(c);
    }

    private void OnDestroy()
    {
        foreach (BeamBatch batch in batches)
            Destroy(batch.Mesh);
    }
}
