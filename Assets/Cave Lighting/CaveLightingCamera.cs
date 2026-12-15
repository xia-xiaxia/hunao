using MapEditor;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class CaveLightingCamera : MonoBehaviour
{
    [SerializeField, Tooltip("策划使用的光照配置。可在 Project 窗口中选择并编辑。")]
    private CaveLightingProfile lightingProfile;
    [SerializeField, Tooltip("光照缓冲使用的着色器。")]
    private Shader lightBufferShader;
    [SerializeField, HideInInspector]
    private Color ambientColor = new Color(0.54f, 0.71f, 0.84f);
    [SerializeField, HideInInspector]
    private float ambientIntensity = 0.16f;
    [SerializeField, HideInInspector]
    private float minimumAmbientIntensity;
    [SerializeField, Tooltip("水面的世界坐标 Y。低于这个高度才计算水深。")]
    private float waterSurfaceY;
    [SerializeField, HideInInspector]
    private float depthHalfDistance;
    [SerializeField, Tooltip("洞口的世界坐标。放在洞口水域内。")]
    private Vector2 entrancePosition;
    [SerializeField, HideInInspector]
    private float entranceHalfDistance;
    [SerializeField, Tooltip("用于计算沿水道距离的地图。留空时按到洞口的直线距离衰减。")]
    private WaterwayMapRuntimeData ambientMap;
    [SerializeField, Range(0.25f, 1f), Tooltip("光照缓冲相对于相机的分辨率。")]
    private float resolutionScale = 0.75f;
    [SerializeField, Min(0f), Tooltip("水体散射亮度。")]
    private float scatteringStrength = 0.75f;
    [SerializeField, Min(0f), Tooltip("岩壁表面受光亮度。")]
    private float wallStrength = 2.4f;

    private static readonly int Enabled = Shader.PropertyToID("_CaveLightingEnabled");
    private static readonly int Projection = Shader.PropertyToID("_CaveLightViewProjection");
    private static readonly int WaterBuffer = Shader.PropertyToID("_CaveWaterLight");
    private static readonly int WallBuffer = Shader.PropertyToID("_CaveWallLight");
    private static readonly int Ambient = Shader.PropertyToID("_CaveAmbient");
    private static readonly int AmbientFalloff = Shader.PropertyToID("_CaveAmbientFalloff");
    private static readonly int AmbientEntrance = Shader.PropertyToID("_CaveAmbientEntrance");
    private static readonly int EntranceRoute = Shader.PropertyToID("_CaveEntranceRoute");
    private static readonly int WorldToRouteUV = Shader.PropertyToID("_CaveWorldToRouteUV");
    private static readonly int Response = Shader.PropertyToID("_CaveLightResponse");

    private readonly List<CaveLightSource> visibleLights = new List<CaveLightSource>();
    private Camera targetCamera;
    private Material bufferMaterial;
    private RenderTexture waterBuffer;
    private RenderTexture wallBuffer;
    private Texture2D entranceRoute;
    private WaterwayMapData routeMap;
    private Vector2 routeEntrance;
    private Vector2 routeWorldSize;
    private float routeMaxDistance;

    private void OnEnable()
    {
        targetCamera = GetComponent<Camera>();
        RenderPipelineManager.beginCameraRendering += RenderLighting;
        RenderPipelineManager.endCameraRendering += ResetLighting;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= RenderLighting;
        RenderPipelineManager.endCameraRendering -= ResetLighting;
        Shader.SetGlobalFloat(Enabled, 0f);
        ReleaseBuffers();
        ReleaseAmbientRoute();
        if (bufferMaterial != null)
            Destroy(bufferMaterial);
        bufferMaterial = null;
    }

    private void RenderLighting(ScriptableRenderContext context, Camera camera)
    {
        if (camera != targetCamera || lightBufferShader == null || !lightBufferShader.isSupported)
            return;

        if (bufferMaterial == null)
            bufferMaterial = new Material(lightBufferShader) { hideFlags = HideFlags.HideAndDontSave };

        int width = Mathf.Max(1, Mathf.RoundToInt(camera.pixelWidth * resolutionScale));
        int height = Mathf.Max(1, Mathf.RoundToInt(camera.pixelHeight * resolutionScale));
        if (waterBuffer == null || waterBuffer.width != width || waterBuffer.height != height)
        {
            ReleaseBuffers();
            waterBuffer = CreateBuffer("Cave Water Light", width, height);
            wallBuffer = CreateBuffer("Cave Wall Light", width, height);
        }

        // 在跟随相机完成更新后，用同一相机投影绘制和采样光照缓冲。
        Matrix4x4 viewProjection = GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) *
            camera.worldToCameraMatrix;
        visibleLights.Clear();
        foreach (CaveLightSource light in CaveLightSource.Active)
        {
            if (light.Build())
                visibleLights.Add(light);
        }

        CommandBuffer commands = CommandBufferPool.Get("Cave Lighting");
        commands.SetGlobalMatrix(Projection, viewProjection);
        RenderBuffer(commands, waterBuffer, 0);
        RenderBuffer(commands, wallBuffer, 1);
        commands.SetGlobalTexture(WaterBuffer, waterBuffer);
        commands.SetGlobalTexture(WallBuffer, wallBuffer);
        SetAmbientLight(commands);
        commands.SetGlobalVector(Response, new Vector4(scatteringStrength, wallStrength));
        commands.SetGlobalFloat(Enabled, 1f);
        context.ExecuteCommandBuffer(commands);
        CommandBufferPool.Release(commands);
    }

    private void SetAmbientLight(CommandBuffer commands)
    {
        float depthHalf = lightingProfile != null ? lightingProfile.DepthHalfDistance : depthHalfDistance;
        float entranceHalf = lightingProfile != null ? lightingProfile.EntranceHalfDistance : entranceHalfDistance;
        float depthFalloff = depthHalf > 0f ? 1f / depthHalf : 0f;
        float entranceFalloff = entranceHalf > 0f ? 1f / entranceHalf : 0f;
        var map = entranceFalloff > 0f && ambientMap != null ? ambientMap.EmbeddedMap : null;
        if (map == null)
        {
            ReleaseAmbientRoute();
        }
        else
        {
            Transform mapTransform = ambientMap.transform;
            Vector2 entrance = mapTransform.InverseTransformPoint(entrancePosition);
            Vector2 localSize = map.WorldSize;
            var worldSize = new Vector2(mapTransform.TransformVector(Vector3.right * localSize.x).magnitude,
                mapTransform.TransformVector(Vector3.up * localSize.y).magnitude);
            if (worldSize.x <= 0f || worldSize.y <= 0f)
            {
                ReleaseAmbientRoute();
            }
            else
            {
                if (routeMap != map || routeEntrance != entrance || routeWorldSize != worldSize)
                {
                    ReleaseAmbientRoute();
                    routeMap = map;
                    routeEntrance = entrance;
                    routeWorldSize = worldSize;
                    entranceRoute = CaveAmbientRoute.Build(map, entrance, worldSize, out routeMaxDistance);
                }

                if (entranceRoute != null)
                {
                    var uvScale = new Vector3(1f / localSize.x, 1f / localSize.y, 1f);
                    commands.SetGlobalMatrix(WorldToRouteUV, Matrix4x4.Scale(uvScale) * mapTransform.worldToLocalMatrix);
                    commands.SetGlobalTexture(EntranceRoute, entranceRoute);
                }
            }
        }

        float entranceBrightness = lightingProfile != null ? lightingProfile.EntranceBrightness : ambientIntensity;
        float deepBrightness = lightingProfile != null ? lightingProfile.DeepAmbientBrightness : minimumAmbientIntensity;
        Color ambient = lightingProfile != null ? lightingProfile.AmbientColor : ambientColor;
        if (QualitySettings.activeColorSpace == ColorSpace.Linear)
            ambient = ambient.linear;

        float floor = Mathf.Min(deepBrightness, entranceBrightness);
        // 配置中的亮度以洞口为基准，即使洞口在水面下也能对照这个值调节。
        float entranceDepth = lightingProfile != null ? Mathf.Max(0f, waterSurfaceY - entrancePosition.y) : 0f;
        commands.SetGlobalVector(Ambient, new Vector4(ambient.r, ambient.g, ambient.b, entranceBrightness - floor));
        commands.SetGlobalVector(AmbientFalloff, new Vector4(waterSurfaceY, depthFalloff, entranceFalloff, floor));
        commands.SetGlobalVector(AmbientEntrance, new Vector4(entrancePosition.x, entrancePosition.y,
            entranceRoute != null ? routeMaxDistance : 0f, entranceDepth));
    }

    private void ReleaseAmbientRoute()
    {
        if (entranceRoute != null)
            Destroy(entranceRoute);
        entranceRoute = null;
        routeMap = null;
    }

    private void RenderBuffer(CommandBuffer commands, RenderTexture buffer, int subMesh)
    {
        commands.SetRenderTarget(buffer);
        commands.ClearRenderTarget(false, true, Color.clear);
        foreach (CaveLightSource light in visibleLights)
            light.Draw(commands, bufferMaterial, subMesh);
    }

    private void ResetLighting(ScriptableRenderContext context, Camera camera)
    {
        if (camera == targetCamera)
            Shader.SetGlobalFloat(Enabled, 0f);
    }

    private static RenderTexture CreateBuffer(string name, int width, int height)
    {
        RenderTextureFormat format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
            ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
        return new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear)
        {
            name = name,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
    }

    private void ReleaseBuffers()
    {
        if (waterBuffer == null)
            return;

        waterBuffer.Release();
        wallBuffer.Release();
        Destroy(waterBuffer);
        Destroy(wallBuffer);
        waterBuffer = null;
        wallBuffer = null;
    }
}
