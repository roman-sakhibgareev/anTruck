using System.Text;
using UnityEngine;

// Ghost-ant safeguards (Docs/Design/ANT_GHOSTS.md): ant models that no ant owns, and ants stuck in a
// state where nothing can target or hurt them.
public partial class AntManager
{
    const float AuditInterval = 2f;
    const float MaxInsideSeconds = 90f;      // healing in a hill takes a few seconds
    const float MaxBurrowSeconds = 45f;      // a dive + tunnel + heave
    float nextAudit;

    // Ant models standing in the scene root (left there by an editor test or an interrupted prefab
    // build and saved with the scene) are not in any list: no weapon sees them, nothing kills them.
    void RemoveStrayAntModels()
    {
        int n = 0;
        foreach (var go in gameObject.scene.GetRootGameObjects())
        {
            if (!go.name.StartsWith("Ant_") || go.GetComponent<AntLimbRig>() == null) continue;
            Debug.LogWarning($"AntManager: stray ant model '{go.name}' at {go.transform.position} in the scene root removed (ghost ant).");
            Destroy(go);
            n++;
        }
        StrayModelsRemoved += n;
    }

    public int StrayModelsRemoved { get; private set; }
    public int AuditFixes { get; private set; }

    void AuditTick()
    {
        if (Time.time < nextAudit) return;
        nextAudit = Time.time + AuditInterval;
        for (int i = alive.Count - 1; i >= 0; i--)
        {
            Ant a = alive[i];
            if (a.Hidden) a.hiddenTime += AuditInterval; else a.hiddenTime = 0f;

            Vector3 p = a.position;
            if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z) || Mathf.Abs(p.x) > 1e5f || Mathf.Abs(p.z) > 1e5f
                || p.y < GroundHeight(p) - 20f)
            {
                AuditFix(a, "invalid position");
                Kill(a, false, 0);
                continue;
            }
            if (a.inside && a.hiddenTime > MaxInsideSeconds)
            {
                AuditFix(a, "stuck inside a hill");
                ReleaseInside(a, a.group as Anthill);
                a.hiddenTime = 0f;
            }
            else if ((a.burrow == 2 || a.burrow == 3) && a.hiddenTime > MaxBurrowSeconds)
            {
                AuditFix(a, "stuck underground");
                a.burrow = 0;
                a.yOffset = 0f;
                a.position.y = GroundHeight(a.position);
                if (a.visual != null) a.visual.SetActive(true);
                a.hiddenTime = 0f;
            }
        }
    }

    void AuditFix(Ant a, string why)
    {
        AuditFixes++;
        Debug.LogWarning($"AntManager audit: {a.role.type}#{a.id} at {a.position}: {why} (hp {a.health:0}/{a.maxHealth:0}, burrow {a.burrow}, inside {a.inside}).");
    }

    // Debug (CLI eval): every ant within 'radius' of 'center' with the flags that decide whether it can be
    // targeted / hurt, plus ant models in the scene that no ant owns.
    public string AuditReport(Vector3 center, float radius)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"alive={alive.Count} corpses={corpses.Count} fixes={AuditFixes} strayModelsRemoved={StrayModelsRemoved}");
        foreach (var a in alive)
        {
            Vector3 d = a.position - center;
            d.y = 0f;
            if (d.magnitude > radius) continue;
            sb.AppendLine($"{a.role.type}#{a.id} d={d.magnitude:0} pos={a.position} hp={a.health:0}/{a.maxHealth:0} hidden={a.Hidden} inside={a.inside} burrow={a.burrow}"
                + $" visual={(a.visual != null && a.visual.activeSelf)} group={(a.group != null ? a.group.GetType().Name : "none")} feral={a.feral} legs={(a.limbs != null ? a.limbs.LegsLost : -1)}");
        }
        var owned = new System.Collections.Generic.HashSet<GameObject>();
        foreach (var a in alive) if (a.visual != null) owned.Add(a.visual);
        foreach (var a in corpses) if (a.visual != null) owned.Add(a.visual);
        foreach (var l in antRoot.GetComponentsInChildren<AntLimbRig>(false))
            if (!owned.Contains(l.gameObject) && l.transform.parent == antRoot) sb.AppendLine($"ORPHAN active model {l.name} at {l.transform.position}");
        foreach (var go in gameObject.scene.GetRootGameObjects())
            if (go.name.StartsWith("Ant_") && go.GetComponent<AntLimbRig>() != null) sb.AppendLine($"STRAY root model {go.name} at {go.transform.position}");
        return sb.ToString();
    }
}
