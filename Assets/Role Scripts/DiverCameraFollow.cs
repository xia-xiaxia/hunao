using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class DiverCameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField, Min(0)] private float smoothTime = 0.15f;
    private Vector2 velocity;

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
        velocity = Vector2.zero;
    }

    private void LateUpdate()
    {
        if (target == null) return;
        Vector3 cameraPosition = transform.position;
        Vector2 next = smoothTime > 0f
            ? Vector2.SmoothDamp(cameraPosition, target.position, ref velocity, smoothTime)
            : (Vector2)target.position;
        transform.position = new Vector3(next.x, next.y, cameraPosition.z);
    }
}
