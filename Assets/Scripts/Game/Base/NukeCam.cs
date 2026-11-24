using UnityEngine;

// Missile camera of the mini-nuke (Docs/Design/COMMAND_CENTER_NUKE.md). K while a missile is in flight toggles it.
// Follow phase: orbits the missile (mouse turns, wheel zooms). When the missile comes down to WatchHeight above the
// target (or explodes first) the camera lets go and settles at a safe watch point off to the side, looking at the
// target so the flash and the mushroom are in view; it returns to the truck AfterBlast seconds after the final impact
// (or on K). CameraFollow calls Step from LateUpdate while Active and routes mouse/wheel input here.
public static class NukeCam
{
    public const float WatchHeight = 650f;      // missile height above the target where the camera stops following
    const float WatchDistance = 760f;            // watch point: horizontal distance from the target...
    const float WatchLook = 170f;                // ...looking at this height above it
    const float AfterBlast = 14f;

    public static bool Active { get; private set; }
    public static bool Watching { get; private set; }

    static float yaw, pitch = 18f, zoom = 70f, watchPitch = 14f;
    static float blastClock = -1f;
    static Vector3 vel, look;

    public static void Toggle()
    {
        if (Active) { Stop(); return; }
        var cc = CommandCenter.Instance;
        if (cc == null || !cc.StrikeInProgress) return;
        Active = true;
        Watching = false;
        blastClock = -1f;
        vel = Vector3.zero;
        var cam = Camera.main;
        yaw = cam != null ? cam.transform.eulerAngles.y : 0f;
        pitch = 18f;
        look = cam != null ? cam.transform.position + cam.transform.forward * 50f : Vector3.zero;
    }

    public static void Stop()
    {
        if (!Active) return;
        Active = false;
        Watching = false;
        blastClock = -1f;
    }

    // Detonation happened (CommandCenter): start the return timer, let go of the missile at once.
    public static void OnDetonate()
    {
        if (!Active) return;
        if (!Watching) BeginWatch();
        blastClock = 0f;
    }

    // Mouse deltas in degrees and wheel steps from CameraFollow (already scaled by sensitivity).
    public static void Input(float dYaw, float dPitch, float scroll)
    {
        yaw = Mathf.Repeat(yaw + dYaw, 360f);
        if (Watching) watchPitch = Mathf.Clamp(watchPitch + dPitch, 2f, 45f);
        else pitch = Mathf.Clamp(pitch + dPitch, -30f, 85f);
        if (Mathf.Abs(scroll) > 0.01f && !Watching) zoom = Mathf.Clamp(zoom * (1f - scroll * 0.08f), 20f, 300f);
    }

    static void BeginWatch()
    {
        Watching = true;
        var cc = CommandCenter.Instance;
        var cam = Camera.main;
        if (cc == null || cam == null) return;
        // Keep the side the camera was on, so the move is short and smooth.
        Vector3 d = cc.Target - cam.transform.position; d.y = 0f;
        if (d.sqrMagnitude > 1f) yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        watchPitch = 14f;
        vel = Vector3.zero;
    }

    static float Ground(Vector3 p)
    {
        var ants = AntManager.Instance;
        return ants != null ? ants.GroundHeight(p) : p.y;
    }

    // Places the camera. false = the camera is not ours this frame (CameraFollow does its usual job).
    public static bool Step(Transform t, float dt)
    {
        if (!Active) return false;
        var cc = CommandCenter.Instance;
        var game = GameManager.Instance;
        if (cc == null || game == null || !game.IsStarted || game.IsDefeated) { Stop(); return false; }
        if (blastClock >= 0f)
        {
            // A cluster strike is still falling after the main missile has split/opened.
            if (!cc.StrikeInProgress) blastClock += dt;
            if (blastClock > AfterBlast) { Stop(); return false; }
        }
        else if (!cc.StrikeInProgress) { Stop(); return false; }   // cancelled flight

        // Also arm the return timer when K enables the camera after the carrier has already opened.
        if (!cc.Flying && blastClock < 0f) OnDetonate();

        Vector3 target = cc.Target;
        bool hasMissile = cc.MissilePosition(out Vector3 missile);
        if (!hasMissile) missile = cc.SiloPosition + Vector3.up * 6f;
        if (!Watching && hasMissile && cc.MissileDescending && missile.y - target.y < WatchHeight) BeginWatch();

        Vector3 wantPos, wantLook;
        if (!Watching)
        {
            wantLook = missile;
            wantPos = missile + Quaternion.Euler(pitch, yaw, 0f) * new Vector3(0f, 0f, -zoom);
            t.position = Vector3.SmoothDamp(t.position, wantPos, ref vel, 0.12f, Mathf.Infinity, dt);
        }
        else
        {
            Vector3 pivot = target + Vector3.up * WatchLook;
            wantLook = hasMissile ? Vector3.Lerp(pivot, missile, 0.35f) : pivot;
            wantPos = pivot + Quaternion.Euler(watchPitch, yaw, 0f) * new Vector3(0f, 0f, -WatchDistance);
            t.position = Vector3.SmoothDamp(t.position, wantPos, ref vel, 1.4f, 900f, dt);
        }
        Vector3 p = t.position;
        p.y = Mathf.Max(p.y, Ground(p) + 3f);
        t.position = p;
        look = Vector3.Lerp(look, wantLook, 1f - Mathf.Exp(-(Watching ? 3f : 14f) * dt));
        Vector3 dir = look - t.position;
        if (dir.sqrMagnitude > 1e-4f) t.rotation = Quaternion.LookRotation(dir, Vector3.up);
        return true;
    }
}
