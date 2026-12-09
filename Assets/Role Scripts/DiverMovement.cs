using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(RoleBasicData), typeof(Rigidbody2D), typeof(DiverStateMachine))]
[DefaultExecutionOrder(-20)]
public sealed class DiverMovement : MonoBehaviour
{
    private RoleBasicData role;
    private DiverStateMachine states;
    private Rigidbody2D body;
    private Vector2 direction;
    private bool sprintHeld;
    private Vector2? aimPoint;
    private bool swimToPointer;

    // 当前角色贴图的头部朝本地 +Y。
    public Vector2 Facing { get; private set; } = Vector2.up;

    private void Awake()
    {
        role = GetComponent<RoleBasicData>();
        states = GetComponent<DiverStateMachine>();
        body = GetComponent<Rigidbody2D>();
        Facing = transform.up;
        body.gravityScale = 0f;
        body.freezeRotation = true;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
    }

    private void OnEnable() => states.StateChanged += OnStateChanged;

    private void OnStateChanged(DiverMotion previous, DiverMotion current)
    {
        if (current == DiverMotion.Dead)
            body.velocity = Vector2.zero;
    }

    public void SetMoveInput(Vector2 axes, bool sprint)
    {
        SetMoveInput(axes, sprint, null, false);
    }

    // aimPoint 为世界坐标。有瞄准点时 axes 表示角色的右向和前向输入。
    public void SetMoveInput(Vector2 axes, bool sprint, Vector2? aimPoint, bool swimToPointer)
    {
        direction = isActiveAndEnabled ? Vector2.ClampMagnitude(axes, 1f) : Vector2.zero;
        sprintHeld = sprint;
        this.aimPoint = isActiveAndEnabled ? aimPoint : null;
        this.swimToPointer = swimToPointer && this.aimPoint.HasValue;
    }

    private void FixedUpdate()
    {
        if (!role.IsReady || states.Current == DiverMotion.Dead)
        {
            body.velocity = Vector2.zero;
            return;
        }

        Vector2 offset = aimPoint.HasValue ? aimPoint.Value - body.position : Vector2.zero;
        // 鼠标与角色中心重合时保留朝向，避免在一个像素内反复掉头。
        if (offset.sqrMagnitude < 0.0004f) offset = Vector2.zero;
        Vector2 facing = aimPoint.HasValue ? offset : direction;
        if (facing != Vector2.zero)
        {
            Facing = facing.normalized;
            body.rotation = Vector2.SignedAngle(Vector2.up, Facing);
        }

        bool hasDirection = (swimToPointer ? offset : direction) != Vector2.zero;
        bool canMove = (sprintHeld ? role.Config.sprintSpeed : role.Config.swimSpeed) > 0f;
        states.UpdateLocomotion(hasDirection && canMove, sprintHeld);
        float speed;
        switch (states.Current)
        {
            case DiverMotion.Swimming: speed = role.Config.swimSpeed; break;
            case DiverMotion.Sprinting: speed = role.Config.sprintSpeed; break;
            default:
                body.velocity = Vector2.zero;
                return;
        }
        if (swimToPointer)
        {
            // 距离小于一个物理步的行程时，只游到目标点。
            body.velocity = Vector2.ClampMagnitude(offset / Time.fixedDeltaTime, speed);
            return;
        }

        Vector2 swimDirection = direction;
        if (aimPoint.HasValue)
        {
            // Facing 是角色的前方，顺时针旋转 90 度得到角色右方。
            Vector2 right = new Vector2(Facing.y, -Facing.x);
            swimDirection = right * direction.x + Facing * direction.y;
        }
        body.velocity = swimDirection * speed;
    }

    private void OnDisable()
    {
        SetMoveInput(Vector2.zero, false);
        if (body != null) body.velocity = Vector2.zero;
        if (states != null)
        {
            states.StateChanged -= OnStateChanged;
            states.UpdateLocomotion(false, false);
        }
    }
}

