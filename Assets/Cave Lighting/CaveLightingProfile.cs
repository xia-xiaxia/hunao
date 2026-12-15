using UnityEngine;

[CreateAssetMenu(menuName = "Cave Lighting/Lighting Profile", fileName = "Cave Lighting Profile")]
public sealed class CaveLightingProfile : ScriptableObject
{
    [SerializeField, ColorUsage(false), Tooltip("洞穴环境光颜色。")]
    private Color ambientColor = new Color(0.54f, 0.71f, 0.84f);
    [SerializeField, Range(0f, 1f), Tooltip("洞口附近的环境亮度。提高可拉开洞口与深处的亮度差。")]
    private float entranceBrightness = 0.7f;
    [SerializeField, Range(0f, 1f), Tooltip("深处保留的最低环境亮度。0 可让远处接近全黑。")]
    private float deepAmbientBrightness = 0.008f;
    [SerializeField, Min(0f), Tooltip("每下潜多少世界单位，超过底光的亮度减半。值越小变暗越快，0 表示关闭。")]
    private float depthHalfDistance = 28f;
    [SerializeField, Min(0f), Tooltip("沿连通水道远离洞口多少世界单位，超过底光的亮度减半。值越小变暗越快，0 表示关闭。")]
    private float entranceHalfDistance = 36f;

    [SerializeField, Min(0f), Tooltip("头灯光源亮度。")]
    private float headlampIntensity = 1.05f;
    [SerializeField, Min(0.1f), Tooltip("直射光的最远距离，单位为世界单位。")]
    private float headlampRange = 8f;
    [SerializeField, Min(0f), Tooltip("每个世界单位的光线衰减系数。值越大，直射光和反射光变暗越快。")]
    private float headlampAttenuation = 0.29f;
    [SerializeField, Range(0f, 1f), Tooltip("岩壁散射反光的比例。0 表示关闭反射。")]
    private float wallReflectivity = 0.24f;
    [SerializeField, Min(0.1f), Tooltip("反射光从墙面出发后能传播的最大距离。")]
    private float reflectionRange = 3.5f;

    public Color AmbientColor => ambientColor;
    public float EntranceBrightness => entranceBrightness;
    public float DeepAmbientBrightness => deepAmbientBrightness;
    public float DepthHalfDistance => depthHalfDistance;
    public float EntranceHalfDistance => entranceHalfDistance;
    public float HeadlampIntensity => headlampIntensity;
    public float HeadlampRange => headlampRange;
    public float HeadlampAttenuation => headlampAttenuation;
    public float WallReflectivity => wallReflectivity;
    public float ReflectionRange => reflectionRange;
}
