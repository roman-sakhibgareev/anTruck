using UnityEngine;

// One dirt heap of the wall an anthill's workers pile up around it (AnthillSystem.Mounds).
// A low ridge lying along the ring: a squashed ball as a placeholder (or a Blender model from
// AnthillSettings.moundModels), a box collider on the scenery layer, so trucks and shots stop at it
// (ants simply walk over: they are not physical). Hit points wear down by shots and blasts; when
// they are gone the heap is dust and the workers start over on that slot.
public class AntMound : MonoBehaviour
{
    [System.NonSerialized] public Anthill hill;
    public int slot;
    public float health, maxHealth;
    public float length, depth, height;

    Transform visual;
    GameObject wornModel;
    bool worn;
    BoxCollider box;
    float rise = 1f;
    const float RiseSeconds = 3f;

    static Material material;
    static Mesh sphere;

    public static Material DirtMaterial(Color color)
    {
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "MoundDirt" };
            material.SetFloat("_Smoothness", 0.05f);
            Ps1Style.Convert(material);
        }
        material.SetColor("_BaseColor", color);
        return material;
    }

    static Mesh SphereMesh()
    {
        if (sphere == null)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
        }
        return sphere;
    }

    // 'rising': a heap just finished in front of the player grows out of the ground.
    public static AntMound Create(Anthill hill, int slot, Vector3 position, Vector3 radial, float length, float depth, float height,
        float maxHealth, Color color, GameObject model, GameObject wornModel, bool rising)
    {
        var go = new GameObject($"Mound_{slot}");
        go.layer = MapLayers.Scenery;
        go.transform.SetParent(hill.view.transform, true);
        go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(radial, Vector3.up));
        var m = go.AddComponent<AntMound>();
        m.hill = hill;
        m.slot = slot;
        m.length = length;
        m.depth = depth;
        m.height = height;
        m.maxHealth = m.health = maxHealth;
        m.wornModel = wornModel;

        m.box = go.AddComponent<BoxCollider>();
        m.box.size = new Vector3(length * 0.92f, height, depth * 0.9f);
        m.box.center = Vector3.up * (height * 0.5f);

        var v = new GameObject("Visual");
        v.transform.SetParent(go.transform, false);
        m.visual = v.transform;
        if (model != null)
        {
            // The unit model stays at scale 1: the size lives on 'visual' only, because Apply()/Damage()
            // rewrite visual.localScale. Scaling both squared the heap (15 m -> 240 m) once it rose or was hit.
            Instantiate(model, v.transform, false);
            v.transform.localScale = new Vector3(length, height, depth);
        }
        else
        {
            v.AddComponent<MeshFilter>().sharedMesh = SphereMesh();
            var r = v.AddComponent<MeshRenderer>();
            r.sharedMaterial = DirtMaterial(color);
            // Half buried ball: twice as tall as the visible heap.
            v.transform.localScale = new Vector3(length, height * 2f, depth);
            // A little colour variety so the ring does not look stamped.
            var block = new MaterialPropertyBlock();
            float k = 0.85f + 0.3f * Mathf.Abs(Mathf.Sin(slot * 12.9898f + hill.id));
            block.SetColor("_BaseColor", color * k);
            r.SetPropertyBlock(block);
        }
        if (rising)
        {
            m.rise = 0.05f;
            m.Apply();
        }
        return m;
    }

    void Update()
    {
        if (rise >= 1f) return;
        rise = Mathf.Min(1f, rise + Time.deltaTime / RiseSeconds);
        Apply();
    }

    void Apply()
    {
        // The ball is scaled around its centre on the ground: the part below stays hidden.
        bool ball = visual.GetComponent<MeshFilter>() != null;
        visual.localScale = new Vector3(length, height * (ball ? 2f : 1f) * rise, depth);
        bool solid = rise > 0.3f;
        if (box.enabled != solid)
        {
            box.enabled = solid;
            Physics.SyncTransforms();
        }
    }

    public void Damage(float amount)
    {
        if (health <= 0f || amount <= 0f) return;
        health -= amount;
        // Worn heaps sag.
        float f = Mathf.Clamp01(health / maxHealth);
        // A badly hurt heap swaps to the worn model (half as high, cracked) when there is one.
        if (!worn && f < 0.5f && wornModel != null && visual != null && visual.GetComponent<MeshFilter>() == null)
        {
            worn = true;
            foreach (Transform c in visual) Destroy(c.gameObject);
            Instantiate(wornModel, visual, false);
            box.size = new Vector3(box.size.x, height * 0.5f, box.size.z);
            box.center = Vector3.up * (height * 0.25f);
            visual.localScale = new Vector3(length, height, depth);
        }
        if (worn) return;
        if (rise >= 1f && visual != null)
        {
            bool ball = visual.GetComponent<MeshFilter>() != null;
            float h = height * (0.55f + 0.45f * f);
            visual.localScale = new Vector3(length, ball ? h * 2f : h, depth);
        }
        if (health <= 0f && hill != null && hill.system != null) hill.system.OnMoundDestroyed(this);
    }
}
