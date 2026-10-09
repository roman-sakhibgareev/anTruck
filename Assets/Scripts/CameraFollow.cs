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
    [Header("Manual fire (T): over-the-shoulder view that looks along the aim")]
    public float minHeightAboveGround = 0.6f;
    public float manualMinPitch = -35f;
    public float manualPivotHeight = 2.4f;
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
    // While on, the camera circles the truck (driven by GarageView) instead of following it,
    // kept inside 'bounds' (the hangar hall) when given.
    public bool GarageOrbit { get; private set; }
    float garageYaw = 35f, garagePitch = 22f, garageDistance = 10f;
    Vector3 garageLook;
    Bounds? garageBounds;

    public void BeginGarageOrbit(Bounds? bounds = null)
    {
        GarageOrbit = true;
        garageBounds = bounds;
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
        if (TuningPanel.Visible) return false;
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
                bool aiming = TruckWeapons.ManualAim;
                float k = degreesPerPixel * (aiming ? GameSettings.MouseSensitivityManual : GameSettings.MouseSensitivity);
                yaw += delta.x * k;
                float dir = (aiming ? GameSettings.InvertVerticalManual : GameSettings.InvertVertical) ? 1f : -1f;
                pitch = pitch + dir * delta.y * k;
                idleTime = 0f;
            }
        }
        // Manual fire lets the view tilt up past the horizon, so the crosshair can reach above the ground.
        pitch = Mathf.Clamp(pitch, TruckWeapons.ManualAim ? manualMinPitch : minPitch, maxPitch);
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
            if (garageBounds.HasValue)
            {
                // Pull the camera in along its ray so it stays inside the hall.
                var b = garageBounds.Value;
                b.Expand(new Vector3(-1.2f, -1.6f, -1.2f));
                Vector3 dir = want - garageLook;
                float len = dir.magnitude;
                if (len > 0.01f && !b.Contains(want) && b.Contains(garageLook))
                {
                    var inside = new Ray(want, -dir / len);
                    if (b.IntersectRay(inside, out float enter)) want += -dir / len * enter;
                }
                want.y = Mathf.Max(want.y, 0.6f);
            }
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

        // Manual fire: orbit around a point above the roof and look along the view direction itself
        // (the crosshair is the screen centre), instead of looking down at the truck.
        bool manual = TruckWeapons.ManualAim;
        Quaternion orbitRotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 orbitPivot = target.position + (manual ? Vector3.up * manualPivotHeight : Vector3.zero);
        Vector3 desiredPosition = orbitPivot + orbitRotation * new Vector3(0f, 0f, -distance);
        smoothedPosition = Vector3.SmoothDamp(smoothedPosition, desiredPosition, ref velocity, positionSmoothTime);
        shake = Mathf.MoveTowards(shake, 0f, shakeDecay * Time.unscaledDeltaTime);
        Vector3 camPos = smoothedPosition + Random.insideUnitSphere * (shake * shake * shakeAmplitude);
        // Never below the terrain (the aim view swings low behind hills).
        var antManager = AntManager.Instance;
        if (antManager != null) camPos.y = Mathf.Max(camPos.y, antManager.GroundHeight(camPos) + minHeightAboveGround);
        transform.position = camPos;

        Vector3 targetLookDir = manual ? orbitRotation * Vector3.forward : (target.position + Vector3.up * 0.5f) - smoothedPosition;
        currentLookDir = Vector3.Slerp(currentLookDir.sqrMagnitude > 0.0001f ? currentLookDir : targetLookDir, targetLookDir, lookSmoothSpeed * Time.deltaTime);
        transform.rotation = Quaternion.LookRotation(currentLookDir, Vector3.up);
    }
}
