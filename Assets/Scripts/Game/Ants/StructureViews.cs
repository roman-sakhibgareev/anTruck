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
