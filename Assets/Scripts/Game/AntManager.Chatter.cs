using UnityEngine;

// Ant voices: living ants near the camera chatter now and then (more when chasing or biting);
// giants use a pitched-down, louder bank for a heavy bass voice.
public partial class AntManager
{
    const float ChatterRange = 90f;
    const float ChatterInterval = 0.6f;
    float nextChatter;
    // True while a roadkill hit is being applied: Kill() adds the splash sound.
    bool ramKill;

    void UpdateChatter()
    {
        if (Time.time < nextChatter || alive.Count == 0) return;
        nextChatter = Time.time + ChatterInterval;
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 cp = cam.transform.position;
        float r2 = ChatterRange * ChatterRange;
        for (int tries = 0; tries < 6; tries++)
        {
            var a = alive[Random.Range(0, alive.Count)];
            if (a.emergeTimer > 0f || Time.time < a.stunUntil) continue;
            if ((a.position - cp).sqrMagnitude > r2) continue;
            bool active = a.actionTimer > 0f || a.chaseTruck != null;
            if (Random.value > (active ? 0.3f : 0.08f)) return;
            a.chatterSound = Sfx.PlayStoppable(a.role.IsGiant ? Sfx.Id.ChatterGiga : Sfx.Id.Chatter, a.position, 1f, Random.Range(0.9f, 1.15f));
            return;
        }
    }
}
