using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 挂在每个可交互菜单物体上。负责选中时的平滑缩放、颜色高亮，以及点击事件分发。
/// 点击行为在 Inspector 的 On Click 列表里配置，不写死在代码中。
/// </summary>
[DisallowMultipleComponent]
public class MenuItem : MonoBehaviour
{
    [Header("选中时的缩放")]
    [Tooltip("相对于物体原始缩放的倍率，1.2 表示放大到原来的 1.2 倍")]
    [SerializeField, Min(1f)] private float highlightScale = 1.2f;

    [Tooltip("缩放/颜色的过渡速度，数值越大越快")]
    [SerializeField, Min(0.01f)] private float smoothSpeed = 10f;

    [Header("高亮颜色")]
    [SerializeField] private bool tintSprite = true;

    [Tooltip("高亮时乘到 SpriteRenderer 原始颜色上的颜色")]
    [SerializeField] private Color highlightTint = new Color(1.15f, 1.05f, 0.72f, 1f);

    [Header("点击事件")]
    [Tooltip("鼠标左键命中该物体时由 LightController 调用；在 Inspector 里配置各自的行为")]
    public UnityEvent onClick = new UnityEvent();

    private SpriteRenderer[] spriteRenderers;
    private Color[] originalColors;
    private Vector3 originalScale;
    private bool highlighted;
    private bool initialized;

    public bool IsHighlighted => highlighted;

    private void Awake()
    {
        Initialize();
    }

    private void Initialize()
    {
        if (initialized)
            return;

        initialized = true;

        // 记录策划原本设置的缩放和颜色，高亮结束后原样恢复。
        originalScale = transform.localScale;

        spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        originalColors = new Color[spriteRenderers.Length];
        for (int i = 0; i < spriteRenderers.Length; i++)
            originalColors[i] = spriteRenderers[i].color;
    }

    private void Update()
    {
        if (!initialized)
            Initialize();

        // 用指数平滑，过渡速度不受帧率影响。
        float t = 1f - Mathf.Exp(-smoothSpeed * Time.deltaTime);

        Vector3 targetScale = originalScale * (highlighted ? highlightScale : 1f);
        transform.localScale = Vector3.Lerp(transform.localScale, targetScale, t);

        if (!tintSprite || spriteRenderers == null)
            return;

        for (int i = 0; i < spriteRenderers.Length; i++)
        {
            if (spriteRenderers[i] == null)
                continue;

            Color targetColor = highlighted ? originalColors[i] * highlightTint : originalColors[i];
            spriteRenderers[i].color = Color.Lerp(spriteRenderers[i].color, targetColor, t);
        }
    }

    /// <summary>由 LightController 调用：进入/退出选中状态。</summary>
    public void SetHighlighted(bool value)
    {
        Initialize();
        highlighted = value;
    }

    /// <summary>由 LightController 在鼠标左键按下时调用。</summary>
    public void Click()
    {
        onClick?.Invoke();
    }

    private void OnDisable()
    {
        highlighted = false;
    }
}
