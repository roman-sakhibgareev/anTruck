using UnityEngine;

// Ants killed by an explosion burst: every limb flies off in its own direction (AntLimbRig.Explode),
// giants also lose all body chunks, and a blood burst sprays out (Blood.Burst).
// Cheap by design: nothing happens farther than GoreRange from the camera, at most GoreAntsPerFrame ants
// per frame get the full burst, and when the gib pool is nearly full only two limbs are thrown.
// Everything else falls back to the normal killing-blow limb loss.
public partial class AntManager
{
    // Centre of the blast that is currently dealing damage (set next to ExplosiveDamage = true).
    public static Vector3 BlastOrigin;
    // Strength of that blast, 0 (explosive bullet, ~2 m) .. 1 (big rocket, 7+ m); set next to BlastOrigin.
    // Weak blasts throw the parts gently in every direction, strong ones hurl them far away from the centre.
    public static float BlastPower = 1f;
    public static float BlastPowerFromRadius(float radius) => Mathf.InverseLerp(1.5f, 7f, radius);

    public static bool GoreEnabled = true;
    const float GoreRange = 110f, GiantGoreRange = 70f;
    const int GoreAntsPerFrame = 10;
    static int goreFrame, goreCount, goreGiants;
    // Merged blast gore: the first BlastFullGore bodies of one blast get the full burst, the rest throw one limb and no
    // per-body blood; ProjectileSystem adds one big cloud for the whole blast (fixed effect budget per blast).
    public const int BlastFullGore = 5;
    public static int BlastGoreCount;

    bool ExplosionGore(Ant a)
    {
        if (!GoreEnabled || a.cube || a.limbs == null) return false;
        var cam = Camera.main;
        if (cam == null) return false;
        float distSq = (cam.transform.position - a.position).sqrMagnitude;
        if (distSq > GoreRange * GoreRange) return false;
        if (goreFrame != Time.frameCount) { goreFrame = Time.frameCount; goreCount = 0; goreGiants = 0; }
        if (goreCount >= GoreAntsPerFrame) return false;
        goreCount++;

        Vector3 away = a.AimPoint - BlastOrigin;
        away.y = 0f;
        if (away.sqrMagnitude < 0.04f) away = UnityEngine.Random.onUnitSphere;
        away.y = 0f;
        away.Normalize();

        EnsureRigged(a);
        if (a.limbs == null) return false;
        bool merged = BlastGoreCount++ >= BlastFullGore;
        int maxLimbs = merged ? 1 : GibPool.Crowded ? 2 : 11;
        float power = Mathf.Clamp01(BlastPower);
        a.limbs.Explode(away, maxLimbs, power);

        if (a.role.IsGiant && goreGiants == 0 && distSq < GiantGoreRange * GiantGoreRange && a.role.rigPrefab != null)
        {
            goreGiants++;
            a.limbs.BodyParts.DetachUpTo(GiantBodyParts.PartCount, away);
        }
        float size = a.role.IsGiant ? 3f : a.role.type == AntRoleType.Soldier ? 1.4f : 1f;
        if (!merged)
        {
            Blood.Burst(a.AimPoint, away * power, size);
            Blood.Cloud(a.AimPoint, size, power);
        }
        a.severCooldown = limbCooldown;
        UpdateCondition(a);
        return true;
    }
}
