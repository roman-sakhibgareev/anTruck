using System.Collections.Generic;
using UnityEngine;

// Renders a prefab once into a small transparent RenderTexture for the bestiary cards, then caches it.
// The model is staged far below the map with its own point light, so the game scene is not affected.
public static class BestiaryPortraits
{
    const int Size = 256;
    static readonly Vector3 Stage = new Vector3(0f, -4000f, 0f);
    static readonly Dictionary<string, RenderTexture> cache = new Dictionary<string, RenderTexture>();

    public static Texture Get(string key, GameObject prefab, float scale = 1f)
    {
        if (prefab == null) return null;
        if (cache.TryGetValue(key, out var done) && done != null) return done;
        var tex = Render(prefab, scale);
        if (tex != null) cache[key] = tex;
        return tex;
    }

    static RenderTexture Render(GameObject prefab, float scale)
    {
        var stage = new GameObject("BestiaryStage");
        stage.transform.position = Stage;
        RenderTexture rt = null;
        try
        {
            var model = Object.Instantiate(prefab, stage.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = prefab.transform.localScale * (scale > 0f ? scale : 1f);
            foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var a in model.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
            foreach (var a in model.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            foreach (var l in model.GetComponentsInChildren<Light>(true)) l.enabled = false;

            Bounds bounds = default;
            bool any = false;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            if (!any) return null;

            // Ground the model: centre it horizontally on the stage.
            model.transform.position += Stage - new Vector3(bounds.center.x, bounds.center.y, bounds.center.z);
            bounds.center = Stage;

            float radius = Mathf.Max(0.05f, bounds.extents.magnitude);
            var camGo = new GameObject("BestiaryCam");
            camGo.transform.SetParent(stage.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.fieldOfView = 30f;
            float dist = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.5f;
            Vector3 dir = new Vector3(0.75f, 0.45f, -0.9f).normalized;
            camGo.transform.position = Stage + dir * dist;
            camGo.transform.LookAt(Stage);
            cam.nearClipPlane = Mathf.Max(0.01f, dist - radius * 1.5f);
            cam.farClipPlane = dist + radius * 3f;

            var lightGo = new GameObject("BestiaryLight");
            lightGo.transform.SetParent(stage.transform, false);
            lightGo.transform.position = Stage + new Vector3(-0.6f, 1.2f, -1f).normalized * dist * 0.8f;
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = dist * 6f;
            light.intensity = 9f;
            light.color = new Color(1f, 0.96f, 0.88f);
            light.shadows = LightShadows.None;

            rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { name = "BestiaryPortrait", filterMode = FilterMode.Bilinear };
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            return rt;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Bestiary portrait failed: " + e.Message);
            if (rt != null) rt.Release();
            return null;
        }
        finally
        {
            Object.Destroy(stage);
        }
    }
}
