using UnityEngine;

public class HandheldLightController : MonoBehaviour
{
    [Header("射线设置")]
    public float maxDistance = 20f;

    [Header("视觉表现绑定")]
    public Transform visualBeam;   // 把你的圆锥(Cylinder)拖进来！

    [Header("圆锥粗细")]
    public float beamWidth = 2f;    // 调节这个值可以改变光束底部的宽度（发散程度）

    private Camera mainCamera;

    void Start()
    {
        mainCamera = Camera.main;
    }

    void Update()
    {
        // 1. 获取鼠标位置并转换为世界坐标 (假设Z=0平面)
        Vector3 mousePos = Input.mousePosition;
        Ray cameraRay = mainCamera.ScreenPointToRay(mousePos);
        Plane groundPlane = new Plane(Vector3.forward, Vector3.zero);
        float rayLength;
        Vector3 targetPoint = transform.position + transform.forward * maxDistance;

        if (groundPlane.Raycast(cameraRay, out rayLength))
        {
            targetPoint = cameraRay.GetPoint(rayLength);
        }

        // 2. 计算方向和终点
        Vector3 direction = (targetPoint - transform.position).normalized;
        Vector3 finalPoint = targetPoint;

        // 3. 隐形射线检测
        RaycastHit hit;
        if (Physics.Raycast(transform.position, direction, out hit, maxDistance))
        {
            finalPoint = hit.point;
            Debug.DrawLine(transform.position, finalPoint, Color.red);
        }
        else
        {
            Debug.DrawRay(transform.position, direction * maxDistance, Color.green);
        }

        // 4. 更新圆锥光束
        UpdateVisualBeam(transform.position, finalPoint);
    }

    void UpdateVisualBeam(Vector3 startPos, Vector3 endPos)
    {
        if (visualBeam != null)
        {
            // 计算起点到终点的距离
            float distance = Vector3.Distance(startPos, endPos);

            // A. 位置：放在起点和终点的正中间
            visualBeam.position = (startPos + endPos) / 2f;

            // B. 朝向：圆锥的尖端指向终点
            if (distance > 0.01f)
            {
                visualBeam.LookAt(endPos);
            }

            // C. 缩放：因为圆柱原本高度是2，中心在中间，所以长度缩放是距离的一半
            // beamWidth 决定底面的粗细，不随距离变长而变得像牙签
            visualBeam.localScale = new Vector3(beamWidth, distance / 2f, beamWidth);
        }
    }
}