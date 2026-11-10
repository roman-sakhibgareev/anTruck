using UnityEngine;

// Night ants (NIGHT_ANTS.md, REQUESTS row 7): the eye materials of the ant models (A_Eye, A_MutEye, giants' *Eye) glow red
// after dusk. No Blender work: the eyes already have their own material, so this only sets its emission from DayNightCycle.Night.
public class AntEyeGlow : MonoBehaviour
{
    static readonly Color Glow = new Color(2.2f, 0.35f, 0.15f);
    Material[] eyes = new Material[0];
    float nextScan, applied = -1f;

    // Also matches runtime copies ("A_Eye_ps1", "A_Eye (Instance)", "A_Eye (2-sided)"): they would otherwise keep the emission they were cloned with.
    static bool IsEye(string n)
    {
        if (n.StartsWith("A_Eye") || n.StartsWith("A_MutEye")) return true;
        if (!n.StartsWith("G_")) return false;
        return n.EndsWith("Eye") || n.Contains("Eye_ps1") || n.Contains("Eye (");
    }

    void Update()
    {
        var dn = DayNightCycle.Instance;
        if (dn == null) return;
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + 5f;    // models and their materials appear as ants of a new kind spawn
            var list = new System.Collections.Generic.List<Material>();
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (m != null && IsEye(m.name) && m.HasProperty("_EmissionColor")) list.Add(m);
            eyes = list.ToArray();
            applied = -1f;
        }
        float k = Mathf.Round(Mathf.Clamp01((dn.Night - 0.3f) / 0.5f) * 20f) / 20f;   // steps: no per-frame material writes
        if (Mathf.Approximately(k, applied)) return;
        applied = k;
        foreach (var m in eyes)
        {
            if (m == null) continue;
            if (k > 0f) m.EnableKeyword("_EMISSION"); else m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Glow * k);
        }
    }

    void OnDestroy()
    {
        foreach (var m in eyes) if (m != null) { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
    }
}
