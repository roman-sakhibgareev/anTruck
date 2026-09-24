using UnityEngine;

// Small health bar made of two cubes that faces the camera; hidden while at full health.
public class HealthBar
{
    readonly Transform root;
    readonly Transform fill;
    readonly float width;

    public HealthBar(Transform parent, float height, float width, Material background, Material fillMaterial)
    {
        this.width = width;
        root = new GameObject("HealthBar").transform;
        root.SetParent(parent, false);
        root.localPosition = Vector3.up * height;
        StructureViews.Part(PrimitiveType.Cube, "Bg", root, Vector3.zero, new Vector3(width + 0.3f, 0.6f, 0.1f), background, false);
        fill = StructureViews.Part(PrimitiveType.Cube, "Fill", root, new Vector3(0f, 0f, -0.06f), new Vector3(width, 0.4f, 0.1f), fillMaterial, false).transform;
        root.gameObject.SetActive(false);
    }

    public void Set(float fraction)
    {
        fraction = Mathf.Clamp01(fraction);
        root.gameObject.SetActive(fraction < 0.999f);
        fill.localScale = new Vector3(width * fraction, 0.4f, 0.1f);
        fill.localPosition = new Vector3(-width * (1f - fraction) * 0.5f, 0f, -0.06f);
    }

    public void SetHeight(float height) => root.localPosition = Vector3.up * height;

    public void FaceCamera(Camera cam)
    {
        if (cam != null && root.gameObject.activeSelf) root.rotation = cam.transform.rotation;
    }
}

public class AnthillView : MonoBehaviour
{
    Transform dome;
    Renderer domeRenderer;
    HealthBar healthBar;
    float punch;
    float diameter;

    public static AnthillView Create(Transform parent, Vector3 position, Material barBackground, Material barFill)
    {
        var go = new GameObject("Anthill");
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        var view = go.AddComponent<AnthillView>();

        var domeGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        domeGo.name = "Dome";
        Object.Destroy(domeGo.GetComponent<Collider>());
        domeGo.AddComponent<MeshCollider>().sharedMesh = domeGo.GetComponent<MeshFilter>().sharedMesh;
        domeGo.transform.SetParent(go.transform, false);
        view.dome = domeGo.transform;
        view.domeRenderer = domeGo.GetComponent<Renderer>();
        view.healthBar = new HealthBar(go.transform, 0f, 8f, barBackground, barFill);
        return view;
    }

    public void SetLevel(float newDiameter, Material material)
    {
        diameter = newDiameter;
        domeRenderer.sharedMaterial = material;
        ApplyScale();
        healthBar.SetHeight(diameter * 0.3f + 3f);
    }

    public void SetHealth(float fraction) => healthBar.Set(fraction);

    public void Hit() => punch = 1f;

    void ApplyScale()
    {
        float s = diameter * (1f + punch * 0.04f);
        // Sphere centred at ground level, squashed: a dome ~0.3 * diameter tall.
        dome.localScale = new Vector3(s, diameter * 0.6f, s);
        dome.localPosition = Vector3.down * 0.5f;
    }

    void LateUpdate()
    {
        if (punch > 0f)
        {
            punch = Mathf.MoveTowards(punch, 0f, Time.deltaTime * 8f);
            ApplyScale();
        }
        healthBar.FaceCamera(Camera.main);
    }
}

public class SiteView : MonoBehaviour
{
    Transform progress;
    HealthBar healthBar;
    float diameter;

    public static SiteView Create(Transform parent, Vector3 position, float diameter, Material siteMaterial, Material progressMaterial, Material barBackground, Material barFill)
    {
        var go = new GameObject("ConstructionSite");
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        var view = go.AddComponent<SiteView>();
        view.diameter = diameter;
        StructureViews.Part(PrimitiveType.Cylinder, "Disc", go.transform, Vector3.up * 0.1f, new Vector3(diameter, 0.05f, diameter), siteMaterial, false);
        view.progress = StructureViews.Part(PrimitiveType.Cylinder, "Progress", go.transform, Vector3.up * 0.15f, Vector3.zero, progressMaterial, false).transform;
        view.healthBar = new HealthBar(go.transform, 4f, 6f, barBackground, barFill);
        view.SetProgress(0f);
        return view;
    }

    public void SetProgress(float fraction)
    {
        float d = diameter * Mathf.Clamp01(fraction);
        progress.localScale = new Vector3(d, 0.06f, d);
    }

    public void SetHealth(float fraction) => healthBar.Set(fraction);

    void LateUpdate() => healthBar.FaceCamera(Camera.main);
}

public static class StructureViews
{
    public static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (!keepCollider) Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    // Destruction effect: physical cubes flying apart, removed after a few seconds.
    public static void Burst(Vector3 center, float radius, Material mat, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 offset = new Vector3(Random.Range(-1f, 1f), Random.Range(0.2f, 1f), Random.Range(-1f, 1f));
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Debris";
            go.transform.position = center + Vector3.Scale(offset, new Vector3(radius, radius * 0.4f, radius));
            go.transform.rotation = Random.rotation;
            go.transform.localScale = Vector3.one * Random.Range(0.6f, 1.6f);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 20f;
            rb.linearVelocity = new Vector3(offset.x * 12f, Random.Range(8f, 16f), offset.z * 12f);
            rb.angularVelocity = Random.insideUnitSphere * 8f;
            Object.Destroy(go, Random.Range(2.5f, 4f));
        }
    }
}
