using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(DiverMovement))]
public sealed class DiverController : MonoBehaviour
{
    private DiverMovement movement;

    private void Awake()
    {
        movement = GetComponent<DiverMovement>();
    }

    private void Update()
    {
        // 移动组件被禁用时，跳过键鼠采样和鼠标坐标换算。
        if (!movement.isActiveAndEnabled) return;

        // 键盘输入给出移动方向，Shift 表示希望冲刺。
        var axes = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        bool sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        Vector2? pointer = null;
        if (Input.GetMouseButton(1))
        {
            var camera = Camera.main;
            if (camera != null)
            {
                // 鼠标给的是屏幕坐标，取相机射线与角色所在 XY 平面的交点。
                Ray ray = camera.ScreenPointToRay(Input.mousePosition);
                var swimPlane = new Plane(Vector3.forward, transform.position);
                if (swimPlane.Raycast(ray, out float distance))
                    pointer = ray.GetPoint(distance);
            }
        }

        // 有瞄准点时转向它，同时按住左键才朝该点游动。
        bool swimToPointer = pointer.HasValue && Input.GetMouseButton(0);
        movement.SetMoveInput(axes, sprint, pointer, swimToPointer);
    }

    private void OnDisable()
    {
        if (movement != null) movement.SetMoveInput(Vector2.zero, false);
    }
}
