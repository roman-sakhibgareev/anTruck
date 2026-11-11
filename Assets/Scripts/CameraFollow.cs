using UnityEngine;
using UnityEngine.InputSystem;

public class CameraFollow : MonoBehaviour
{
    public Transform target;
    public float distance = 8f;     // orbit camera (the last zoom is remembered)
    public float positionSmoothTime = 0.15f;
    public float lookSmoothSpeed = 8f;

    [Header("Mouse orbit (cursor is captured during play; hold Alt to free it)")]
    public float pitch = 23f;
    public float minPitch = 5f;
    public float maxPitch = 80f;
    [Header("Manual fire (T): over-the-shoulder view that looks along the aim")]
    public float manualDistance = 0f;   // aim camera sits on top of the turret; the wheel can pull it back (remembered)
    public float manualMinDistance = 0f, manualMaxDistance = 12f;
    [Header("Scope (right mouse button in manual mode)")]
    public float scopeFov = 22f;
    public float minScopeFov = 8f, maxScopeFov = 40f;
    public float fovSmooth = 10f;
    public float minHeightAboveGround = 0.6f;
    public float manualMinPitch = -35f;
    public float manualPivotHeight = 0.7f;   // above the turret mount centre
    public float scopeExtraHeight = 0.9f;    // extra lift while scoped so the weapon does not block the view
    TruckWeapons manualWeapons;
    // Degrees per pixel of mouse movement, times GameSettings.MouseSensitivity.
    public float degreesPerPixel = 0.4f;
    // Caps a single frame's mouse delta so hitches / cursor capture don't snap the camera around.
    public float maxDeltaPerFrame = 150f;

    // Base zoom speed x3 (2026-11-01). Applied in code because the scene serializes zoomPerScroll.
    const float ZoomBoost = 3f;

    [Header("Scroll wheel zoom")]
    // Distance per scroll unit, times ZoomBoost and GameSettings.ZoomSpeed.
    public float zoomPerScroll = 0.08f;

    [Header("Speed feel (physics-neutral)")]
    [Tooltip("Extra orbit distance at 100 km/h, m (the camera drops back as the truck speeds up).")]
    public float speedPullBack = 2.5f;
    [Tooltip("Extra field of view at 100 km/h, degrees.")]
    public float speedFov = 7f;
    public float speedFeelSmooth = 3f;
    float speedFeel;
    Rigidbody targetBody;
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

    // Scope view: first-person from above the cab, narrow field of view. Only in manual mode.
    public static bool Scoped { get; private set; }

    Camera cam;
    float baseFov;
    float yaw;
    bool warpedLastFrame;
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

    public void EndGarageOrbit() { GarageOrbit = false; garageFocus = null; }

    // Base preview (BaseWindow): the orbit circles a point of the base instead of the truck, no hall bounds, longer reach.
    Vector3? garageFocus;

    public void FocusGarage(Vector3 focus, float yaw, float pitch, float distance)
    {
        if (!garageFocus.HasValue) garageLook = target != null ? target.position : focus;
        garageFocus = focus;
        garageYaw = yaw;
        garagePitch = Mathf.Clamp(pitch, 8f, 85f);
        garageDistance = Mathf.Clamp(distance, 6f, 260f);
    }

    public void ClearGarageFocus()
    {
        if (!garageFocus.HasValue) return;
        garageFocus = null;
        garageYaw = target != null ? target.eulerAngles.y + 150f : 35f;
        garagePitch = 22f;
        garageDistance = 10f;
    }

    public void OrbitGarage(Vector2 pixelDelta, float scroll)
    {
        garageYaw += pixelDelta.x * 0.35f;
        bool far = garageFocus.HasValue;
        garagePitch = Mathf.Clamp(garagePitch - pixelDelta.y * 0.35f, far ? 8f : -5f, 85f);
        garageDistance = Mathf.Clamp(garageDistance - scroll * 0.01f * (far ? 0.12f * garageDistance + 4f : 8f), far ? 6f : 3.5f, far ? 260f : 16f);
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
        if (MinimapUI.BigMapOpen) return false;
        var kb = Keyboard.current;
        if (kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed)) return false;
        return Application.isFocused;
    }

    // Centre of the truck's own gun mounts (trailer guns excluded), lifted so the camera sits on top of the turret.
    Vector3 ManualPivot()
    {
        if (manualWeapons == null || manualWeapons.gameObject != target.gameObject) manualWeapons = target.GetComponent<TruckWeapons>();
        Vector3 sum = Vector3.zero;
        int n = 0;
        if (manualWeapons != null)
        {
            int count = Mathf.Min(manualWeapons.TruckMountCount, manualWeapons.mounts.Length);
            for (int i = 0; i < count; i++)
            {
                if (manualWeapons.mounts[i] == null) continue;
                sum += manualWeapons.mounts[i].position;
                n++;
            }
        }
        if (n == 0) return target.position + Vector3.up * 2.4f;
        return sum / n + Vector3.up * (manualPivotHeight + (Scoped ? scopeExtraHeight : 0f));
    }

    void Awake()
    {
        cam = GetComponent<Camera>();
        if (cam != null) baseFov = cam.fieldOfView;
        if (GameSettings.OrbitDistance > 0f) distance = Mathf.Clamp(GameSettings.OrbitDistance, minDistance, maxDistance);
        if (GameSettings.ManualDistance >= 0f) manualDistance = Mathf.Clamp(GameSettings.ManualDistance, manualMinDistance, manualMaxDistance);
    }

    void Update()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;
        if (!TruckWeapons.ManualAim) Scoped = false;

        bool control = HasMouseControl();
        Cursor.lockState = control ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !control;

        // Skip the first frame after capturing: the warp to the screen centre shows up as a big delta.
        if (control && hadControl && !warpedLastFrame)
        {
            Vector2 delta = Vector2.ClampMagnitude(mouse.delta.ReadValue(), maxDeltaPerFrame);
            if (delta.sqrMagnitude > 0.25f)
            {
                bool aiming = TruckWeapons.ManualAim;
                float k = degreesPerPixel * (aiming ? GameSettings.MouseSensitivityManual : GameSettings.MouseSensitivity);
                if (Scoped && cam != null && baseFov > 0f) k *= cam.fieldOfView / baseFov;   // slower when zoomed in
                float dir = (aiming ? GameSettings.InvertVerticalManual : GameSettings.InvertVertical) ? 1f : -1f;
                if (NukeCam.Active) NukeCam.Input(delta.x * k, dir * delta.y * k, 0f);   // missile camera owns the mouse
                else if (BaseCameras.Active) BaseCameras.Input(delta.x * k, dir * delta.y * k, 0f);   // so do the base cameras
                else
                {
                    yaw = Mathf.Repeat(yaw + delta.x * k, 360f);
                    pitch = pitch + dir * delta.y * k;
                }
                idleTime = 0f;
            }
        }
        // Manual fire lets the view tilt up past the horizon, so the crosshair can reach above the ground.
        pitch = Mathf.Clamp(pitch, TruckWeapons.ManualAim ? manualMinPitch : minPitch, maxPitch);
        hadControl = control;

        // Some setups (full screen, remote desktops, mouse drivers) ignore the cursor lock, so the pointer runs into the
        // screen edge and the delta dies. Pull it back to the centre before that; the warp frame's delta is skipped.
        warpedLastFrame = false;
        if (control)
        {
            Vector2 pos = mouse.position.ReadValue();
            float mx = Screen.width * 0.2f, my = Screen.height * 0.2f;
            if (pos.x < mx || pos.x > Screen.width - mx || pos.y < my || pos.y > Screen.height - my)
            {
                mouse.WarpCursorPosition(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
                warpedLastFrame = true;
            }
        }

        if (control)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (TruckWeapons.ManualAim && mouse.rightButton.wasPressedThisFrame) Scoped = !Scoped;
            if (NukeCam.Active)
            {
                if (Mathf.Abs(scroll) > 0.01f) NukeCam.Input(0f, 0f, scroll * zoomPerScroll * ZoomBoost * GameSettings.ZoomSpeed);
            }
            else if (BaseCameras.Active)
            {
                if (Mathf.Abs(scroll) > 0.01f) BaseCameras.Input(0f, 0f, scroll * zoomPerScroll * ZoomBoost * GameSettings.ZoomSpeed);
            }
            else if (Mathf.Abs(scroll) > 0.01f)
            {
                float step = scroll * zoomPerScroll * ZoomBoost * GameSettings.ZoomSpeed;
                if (Scoped) scopeFov = Mathf.Clamp(scopeFov - step * 4f, minScopeFov, maxScopeFov);
                else if (TruckWeapons.ManualAim)
                {
                    manualDistance = Mathf.Clamp(manualDistance - step, manualMinDistance, manualMaxDistance);
                    GameSettings.ManualDistance = manualDistance;
                }
                else
                {
                    distance = Mathf.Clamp(distance - step, minDistance, maxDistance);
                    GameSettings.OrbitDistance = distance;
                }
            }
        }
        else Scoped = false;

        idleTime += Time.unscaledDeltaTime;
        if (target != null && initialized && GameSettings.CameraFollow && !TruckWeapons.ManualAim && idleTime >= followDelay)
            yaw = Mathf.MoveTowardsAngle(yaw, TargetHeading, followTurnSpeed * Time.deltaTime);
    }

    void OnDisable()
    {
        Scoped = false;
        PlayerPrefs.Save();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    bool snapNext;   // the missile camera just let go: jump back to the truck instead of sweeping across the map

    void LateUpdate()
    {
        if (target == null) return;

        if (NukeCam.Step(transform, Time.deltaTime))
        {
            if (cam != null && baseFov > 0f) cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, baseFov, 1f - Mathf.Exp(-fovSmooth * Time.unscaledDeltaTime));
            snapNext = true;
            return;
        }

        if (!GarageOrbit && BaseCameras.Step(transform))
        {
            if (cam != null) cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, BaseCameras.Fov, 1f - Mathf.Exp(-fovSmooth * Time.unscaledDeltaTime));
            snapNext = true;
            return;
        }

        if (GarageOrbit)
        {
            if (cam != null && baseFov > 0f) cam.fieldOfView = baseFov;
            Vector3 pivot = garageFocus ?? (target.position + Vector3.up * 2.1f);
            garageLook = Vector3.Lerp(garageLook == Vector3.zero ? pivot : garageLook, pivot, (garageFocus.HasValue ? 5f : 10f) * Time.unscaledDeltaTime);
            Vector3 want = garageLook + Quaternion.Euler(garagePitch, garageYaw, 0f) * new Vector3(0f, 0f, -garageDistance);
            if (garageBounds.HasValue && !garageFocus.HasValue)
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
        if (targetBody == null || targetBody.transform != target) targetBody = target.GetComponent<Rigidbody>();
        float kmh = targetBody != null && !targetBody.isKinematic ? targetBody.linearVelocity.magnitude * 3.6f : 0f;
        float feelWanted = Scoped || manual ? 0f : Mathf.Clamp01(kmh / 100f);
        speedFeel = Mathf.Lerp(speedFeel, feelWanted, 1f - Mathf.Exp(-speedFeelSmooth * Time.unscaledDeltaTime));
        Quaternion orbitRotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 orbitPivot = manual ? ManualPivot() : target.position;
        Vector3 desiredPosition = orbitPivot + orbitRotation * new Vector3(0f, 0f, -(Scoped ? 0.05f : manual ? manualDistance : distance + speedPullBack * speedFeel));
        if (snapNext)
        {
            snapNext = false;
            smoothedPosition = desiredPosition;
            velocity = Vector3.zero;
            currentLookDir = Vector3.zero;
        }
        smoothedPosition = Vector3.SmoothDamp(smoothedPosition, desiredPosition, ref velocity, positionSmoothTime);
        shake = Mathf.MoveTowards(shake, 0f, shakeDecay * Time.unscaledDeltaTime);
        Vector3 camPos = smoothedPosition + Random.insideUnitSphere * (shake * shake * shakeAmplitude);
        // Never below the terrain (the aim view swings low behind hills).
        var antManager = AntManager.Instance;
        if (antManager != null) camPos.y = Mathf.Max(camPos.y, antManager.GroundHeight(camPos) + minHeightAboveGround);
        transform.position = camPos;
        if (cam != null && baseFov > 0f)
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, Scoped ? scopeFov : baseFov + speedFov * speedFeel, 1f - Mathf.Exp(-fovSmooth * Time.unscaledDeltaTime));

        Vector3 targetLookDir = manual ? orbitRotation * Vector3.forward : (target.position + Vector3.up * 0.5f) - smoothedPosition;
        currentLookDir = Vector3.Slerp(currentLookDir.sqrMagnitude > 0.0001f ? currentLookDir : targetLookDir, targetLookDir, lookSmoothSpeed * Time.deltaTime);
        transform.rotation = Quaternion.LookRotation(currentLookDir, Vector3.up);
    }
}
