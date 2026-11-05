using UnityEngine;

// A destructible fence segment, gate leaf or pillar of a secret site (SecretSites.Perimeter). Shots, blasts and a fast truck
// break it; the debris is the concrete-wall burst of DebrisSystem. Not saved: walls are back after a load.
public class SecretWall : MonoBehaviour
{
    float hp, maxHp;
    public bool Broken { get; private set; }
    Vector3 half;       // footprint half sizes + height, for the debris
    Material template;
    DestructKind kind = DestructKind.ConcreteWall;

    public static SecretWall Of(Collider c) => c == null ? null : c.GetComponentInParent<SecretWall>();

    public static SecretWall Add(GameObject go, float hp, DestructKind kind = DestructKind.ConcreteWall, Vector3? half = null)
    {
        var w = go.AddComponent<SecretWall>();
        w.hp = w.maxHp = hp;
        w.kind = kind;
        var mr = go.GetComponentInChildren<MeshRenderer>();
        w.template = mr != null ? mr.sharedMaterial : null;
        var col = go.GetComponentInChildren<BoxCollider>();
        if (half.HasValue) w.half = half.Value;
        else if (col != null) w.half = new Vector3(col.size.x * 0.5f * go.transform.lossyScale.x, col.size.y * go.transform.lossyScale.y, col.size.z * 0.5f * go.transform.lossyScale.z);
        else w.half = new Vector3(1.5f, 3f, 0.3f);
        return w;
    }

    public void Shot(float caliberMm, Vector3 dir) => Hurt(MapDestructibles.PropDamage(caliberMm), dir);

    public bool Ram(Vector3 normal, Vector3 truckVelocity, float truckMass, out float keep, out float damageScale)
    {
        keep = 1f; damageScale = 1f;
        if (Broken) return false;
        float approach = -Vector3.Dot(truckVelocity, normal);
        if (approach < 2f) return false;
        float momentum = truckMass * approach;
        if (momentum > maxHp * 90f) { Hurt(maxHp + 1f, -normal); keep = 0.55f; damageScale = 0.4f; return true; }
        Hurt(momentum / 250f, -normal);
        return true;
    }

    public void Hurt(float dmg, Vector3 dir)
    {
        if (Broken || dmg <= 0f) return;
        hp -= dmg;
        if (hp <= 0f) Break(dir);
    }

    void Break(Vector3 dir)
    {
        Broken = true;
        if (template != null)
            DebrisSystem.Burst(kind, transform.position, half.x, half.z, transform.eulerAngles.y, half.y, dir, null, template);
        Sfx.Play(Sfx.Id.Hit, transform.position, 0.8f, 0.7f);   // not the splash / explosion banks: they read as ants dying or blowing up
        gameObject.SetActive(false);
    }

    public void Restore()
    {
        Broken = false; hp = maxHp;
        gameObject.SetActive(true);
    }
}
