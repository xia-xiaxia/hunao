using UnityEngine;

/// <summary>
/// 挂在光束发射点。负责：鼠标跟随旋转、中心射线检测、当前目标切换、点击分发。
/// 具体的点击行为交给每个 MenuItem 的 UnityEvent，不在这里硬编码。
/// </summary>
[DisallowMultipleComponent]
public class LightController : MonoBehaviour
{
    [Header("引用")]
    [Tooltip("留空会自动使用 Camera.main")]
    [SerializeField] private Camera targetCamera;

    [Tooltip("留空会自动在本物体或子物体中查找 LightBeam")]
    [SerializeField] private LightBeam beam;

    [Header("中心射线检测")]
    [Tooltip("只检测这个 Layer 上的 Collider2D，通常设为 Interactable")]
    [SerializeField] private LayerMask interactableMask;

    [Tooltip("射线长度；勾选下面的选项时自动使用光束长度")]
    [SerializeField, Min(0.1f)] private float rayDistance = 8f;

    [Tooltip("勾选后射线长度自动跟随 LightBeam 的长度")]
    [SerializeField] private bool matchBeamDistance = true;

    [Header("鼠标旋转")]
    [Tooltip("0 = 立即朝向鼠标；大于 0 时平滑旋转，数值越大越快")]
    [SerializeField, Min(0f)] private float rotationSmoothSpeed = 0f;

    [Header("调试")]
    [Tooltip("在 Scene 视图中绘制中心射线，不会出现在游戏画面里")]
    [SerializeField] private bool drawDebugRay;

    private MenuItem currentTarget;
    private readonly RaycastHit2D[] hits = new RaycastHit2D[16];
    private float targetAngle;

    public MenuItem CurrentTarget => currentTarget;

    private void Awake()
    {
        if (targetCamera == null)
            targetCamera = Camera.main;

        if (beam == null)
            beam = GetComponentInChildren<LightBeam>(true);

        // 没有手动指定层时，尝试从同名 Layer 自动获取，避免忘记配置。
        if (interactableMask.value == 0)
        {
            int layer = LayerMask.NameToLayer("Interactable");
            if (layer >= 0)
                interactableMask = 1 << layer;
            else
                Debug.LogWarning("[LightController] 未设置 InteractableMask，且项目中不存在 Interactable Layer。", this);
        }

        if (matchBeamDistance && beam != null)
            rayDistance = beam.Distance;

        targetAngle = transform.eulerAngles.z;
    }

    private void Update()
    {
        UpdateRotation();
        UpdateTarget();
        HandleClick();
    }

    /// <summary>把鼠标屏幕坐标转换为世界坐标，并让控制器朝向它。</summary>
    private void UpdateRotation()
    {
        if (targetCamera == null)
            return;

        if (!TryGetMouseWorldPoint(out Vector3 mouseWorld))
            return;

        Vector2 direction = (Vector2)mouseWorld - (Vector2)transform.position;

        // 鼠标正好在光源上时方向为零向量，跳过，避免无意义的角度计算。
        if (direction.sqrMagnitude < 0.000001f)
            return;

        targetAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

        float z = rotationSmoothSpeed <= 0.01f
            ? targetAngle
            : Mathf.LerpAngle(transform.eulerAngles.z, targetAngle,
                1f - Mathf.Exp(-rotationSmoothSpeed * Time.deltaTime));

        transform.rotation = Quaternion.Euler(0f, 0f, z);
    }

    /// <summary>把鼠标射线投到光束所在的世界 Z 平面，正交/透视相机都适用。</summary>
    private bool TryGetMouseWorldPoint(out Vector3 point)
    {
        point = default;

        if (!Input.mousePresent)
            return false;

        Plane plane = new Plane(Vector3.forward, new Vector3(0f, 0f, transform.position.z));
        Ray ray = targetCamera.ScreenPointToRay(Input.mousePosition);

        if (!plane.Raycast(ray, out float enter))
            return false;

        point = ray.GetPoint(enter);
        return true;
    }

    /// <summary>每帧从光源沿中心线发射一条不可见射线，选出最近的有效 MenuItem。</summary>
    private void UpdateTarget()
    {
        if (interactableMask.value != 0)
        {
            int count = Physics2D.RaycastNonAlloc(transform.position, transform.right, hits, rayDistance, interactableMask);

            MenuItem nearest = null;
            float nearestDistance = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = hits[i];

                if (hit.collider == null || hit.distance >= nearestDistance)
                    continue;

                // Collider2D 可能在子物体上，所以用 GetComponentInParent。
                MenuItem item = hit.collider.GetComponentInParent<MenuItem>();
                if (item == null || !item.isActiveAndEnabled)
                    continue;

                nearest = item;
                nearestDistance = hit.distance;
            }

            SetTarget(nearest);
        }
        else
        {
            SetTarget(null);
        }

        if (drawDebugRay)
        {
            Debug.DrawRay(transform.position, transform.right * rayDistance,
                currentTarget != null ? Color.green : Color.yellow);
        }
    }

    /// <summary>切换当前目标；只有目标真正变化时才执行高亮/取消高亮。</summary>
    private void SetTarget(MenuItem next)
    {
        if (currentTarget == next)
            return;

        if (currentTarget != null)
            currentTarget.SetHighlighted(false);

        currentTarget = next;

        if (currentTarget != null)
            currentTarget.SetHighlighted(true);
    }

    /// <summary>只在鼠标左键按下的那一帧，把点击转发给当前有效目标。</summary>
    private void HandleClick()
    {
        if (Input.GetMouseButtonDown(0) && currentTarget != null)
            currentTarget.Click();
    }

    private void OnDisable()
    {
        SetTarget(null);
    }
}
