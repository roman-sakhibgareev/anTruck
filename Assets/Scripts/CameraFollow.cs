using UnityEngine;
using UnityEngine.InputSystem;

public class CameraFollow : MonoBehaviour
{
    public Transform target;
    public float distance = 8f;
    public float positionSmoothTime = 0.15f;
    public float lookSmoothSpeed = 8f;

    [Header("Mouse orbit (cursor is captured during play; hold Alt to free it)")]
    public float pitch = 23f;
    public float minPitch = 5f;
    public float maxPitch = 80f;
    // Degrees per pixel of mouse movement, times GameSettings.MouseSensitivity.
    public float degreesPerPixel = 0.4f;
    // Caps a single frame's mouse delta so hitches / cursor capture don't snap the camera around.
    public float maxDeltaPerFrame = 150f;

    [Header("Scroll wheel zoom")]
    // Distance per scroll unit, times GameSettings.ZoomSpeed.
    public float zoomPerScroll = 0.08f;
    public float minDistance = 3f;
    public float maxDistance = 30f;

    [Header("Follow mode (GameSettings.CameraFollow)")]
    // Seconds without mouse movement before the camera swings back behind the truck.
    public float followDelay = 10f;
    // Degrees per second the camera turns while following.
    public float followTurnSpeed = 90f;

    [Header("Shake (when the truck takes damage)")]
    public float shakeAmplitude = 0.6f;
    public float shakeDecay = 3f;

    float yaw;
    bool initialized;
    float idleTime;
    bool hadControl;

    Vector3 velocity;
    Vector3 currentLookDir;
    Vector3 smoothedPosition;
    float shake;
    DebugOverlay debugOverlay;

    // ---------- Garage orbit (3D mount view) ----------
    // While on, the camera circles the truck (driven by GarageMountView) instead of following it.
    public bool GarageOrbit { get; private set; }
    float garageYaw = 35f, garagePitch = 22f, garageDistance = 10f;
    Vector3 garageLook;

    public void BeginGarageOrbit()
    {
        GarageOrbit = true;
        garageYaw = target != null ? target.eulerAngles.y + 150f : 35f;
        garagePitch = 22f;
        garageDistance = 10f;
    }

    public void EndGarageOrbit() => GarageOrbit = false;

    public void OrbitGarage(Vector2 pixelDelta, float scroll)
    {
        garageYaw += pixelDelta.x * 0.35f;
        garagePitch = Mathf.Clamp(garagePitch - pixelDelta.y * 0.35f, -5f, 85f);
        garageDistance = Mathf.Clamp(garageDistance - scroll * 0.01f * 8f, 3.5f, 16f);
    }

    // strength 0..1, stacks up to 1.
    public void Shake(float strength)
    {
        shake = Mathf.Min(1f, shake + strength);
    }

    float TargetHeading => target.eulerAngles.y;

    // The mouse steers the camera only in live gameplay; menus, the garage and the debug panel need the cursor.
    bool HasMouseControl()
    {
        var game = GameManager.Instance;
        if (game == null || !game.IsStarted || game.IsPaused) return false;
        if (game.garage != null && game.garage.IsOpen) return false;
        if (debugOverlay == null) debugOverlay = FindAnyObjectByType<DebugOverlay>();
        if (debugOverlay != null && debugOverlay.IsVisible) return false;
        var kb = Keyboard.current;
        if (kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed)) return false;
        return Application.isFocused;
    }

    void Update()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;

        bool control = HasMouseControl();
        Cursor.lockState = control ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !control;

        // Skip the first frame after capturing: the warp to the screen centre shows up as a big delta.
        if (control && hadControl)
        {
            Vector2 delta = Vector2.ClampMagnitude(mouse.delta.ReadValue(), maxDeltaPerFrame);
            if (delta.sqrMagnitude > 0.25f)
            {
                float k = degreesPerPixel * GameSettings.MouseSensitivity;
                yaw += delta.x * k;
                pitch = Mathf.Clamp(pitch - delta.y * k, minPitch, maxPitch);
                idleTime = 0f;
            }
        }
        hadControl = control;

        if (control)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
                distance = Mathf.Clamp(distance - scroll * zoomPerScroll * GameSettings.ZoomSpeed, minDistance, maxDistance);
        }

        idleTime += Time.unscaledDeltaTime;
        if (target != null && initialized && GameSettings.CameraFollow && idleTime >= followDelay)
            yaw = Mathf.MoveTowardsAngle(yaw, TargetHeading, followTurnSpeed * Time.deltaTime);
    }

    void OnDisable()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void LateUpdate()
    {
        if (target == null) return;

        if (GarageOrbit)
        {
            Vector3 pivot = target.position + Vector3.up * 2.1f;
            garageLook = Vector3.Lerp(garageLook == Vector3.zero ? pivot : garageLook, pivot, 10f * Time.unscaledDeltaTime);
            Vector3 want = garageLook + Quaternion.Euler(garagePitch, garageYaw, 0f) * new Vector3(0f, 0f, -garageDistance);
            transform.position = Vector3.Lerp(transform.position, want, 12f * Time.unscaledDeltaTime);
            transform.rotation = Quaternion.LookRotation(garageLook - transform.position, Vector3.up);
            smoothedPosition = transform.position;
            velocity = Vector3.zero;
            currentLookDir = transform.forward;
            return;
        }

        if (!initialized)
        {
            yaw = TargetHeading;
            smoothedPosition = transform.position;
            initialized = true;
        }

        Quaternion orbitRotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 desiredPosition = target.position + orbitRotation * new Vector3(0f, 0f, -distance);
        smoothedPosition = Vector3.SmoothDamp(smoothedPosition, desiredPosition, ref velocity, positionSmoothTime);
        shake = Mathf.MoveTowards(shake, 0f, shakeDecay * Time.unscaledDeltaTime);
        transform.position = smoothedPosition + Random.insideUnitSphere * (shake * shake * shakeAmplitude);

        Vector3 targetLookDir = (target.position + Vector3.up * 0.5f) - smoothedPosition;
        currentLookDir = Vector3.Slerp(currentLookDir.sqrMagnitude > 0.0001f ? currentLookDir : targetLookDir, targetLookDir, lookSmoothSpeed * Time.deltaTime);
        transform.rotation = Quaternion.LookRotation(currentLookDir, Vector3.up);
    }
}
