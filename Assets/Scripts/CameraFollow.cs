using UnityEngine;
using UnityEngine.InputSystem;

public class CameraFollow : MonoBehaviour
{
    public Transform target;
    public float distance = 8f;
    public float positionSmoothTime = 0.15f;
    public float lookSmoothSpeed = 8f;

    [Header("Mouse orbit (hold right mouse button and drag)")]
    public float pitch = 23f;
    public float minPitch = 5f;
    public float maxPitch = 80f;
    public float mouseSensitivity = 120f;

    [Header("Scroll wheel zoom")]
    public float zoomSpeed = 4f;
    public float minDistance = 3f;
    public float maxDistance = 30f;

    float yaw;
    bool initialized;

    Vector3 velocity;
    Vector3 currentLookDir;

    void Update()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;

        if (mouse.rightButton.isPressed)
        {
            Vector2 delta = mouse.delta.ReadValue();
            yaw += delta.x * mouseSensitivity * Time.deltaTime * 0.1f;
            pitch -= delta.y * mouseSensitivity * Time.deltaTime * 0.1f;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        float scroll = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) > 0.01f)
        {
            distance = Mathf.Clamp(distance - scroll * zoomSpeed * 0.01f, minDistance, maxDistance);
        }
    }

    void LateUpdate()
    {
        if (target == null) return;

        if (!initialized)
        {
            // Start out behind the target, matching the old fixed chase-cam framing.
            yaw = target.eulerAngles.y + 180f;
            initialized = true;
        }

        Quaternion orbitRotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 desiredPosition = target.position + orbitRotation * new Vector3(0f, 0f, -distance);
        transform.position = Vector3.SmoothDamp(transform.position, desiredPosition, ref velocity, positionSmoothTime);

        Vector3 targetLookDir = (target.position + Vector3.up * 0.5f) - transform.position;
        currentLookDir = Vector3.Slerp(currentLookDir.sqrMagnitude > 0.0001f ? currentLookDir : targetLookDir, targetLookDir, lookSmoothSpeed * Time.deltaTime);
        transform.rotation = Quaternion.LookRotation(currentLookDir, Vector3.up);
    }
}
