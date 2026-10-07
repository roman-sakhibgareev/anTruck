using System.Collections.Generic;
using UnityEngine;

// Visual of one anthill: the Anthill_L<n> model of its level (Intact / Damaged / Ruins states
// and their dome colliders), the entrances new ants come out of, the queen's spot and — for
// a hill under construction — how far it has risen out of the ground.
public class AnthillView : MonoBehaviour
{
    GameObject model;
    Transform intact, damaged, ruins, collider, colliderRuins;
    readonly List<Transform> entrances = new List<Transform>();
    // Marker chain of every entrance (Hole = rim, HoleIn = hidden point inside, Ground = foot).
    readonly Dictionary<int, Transform> holes = new Dictionary<int, Transform>(), holesIn = new Dictionary<int, Transform>(), grounds = new Dictionary<int, Transform>();
    readonly List<int> entranceIds = new List<int>();
    float[] entranceReady = new float[0];
    int nextEntrance;
    float diameter, height;
    bool queenOnTop;
    float rise = 1f;
    AnthillState state;

    public float Diameter => diameter;
    public float Height => height;

    public static AnthillView Create(Transform parent, Vector3 position, float yaw)
    {
        var go = new GameObject("Anthill");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        return go.AddComponent<AnthillView>();
    }

    int tier;

    // Evolution tier: the dome is tinted like the ants.
    public void SetTier(int newTier)
    {
        tier = newTier;
        ApplyTint();
    }

    void ApplyTint()
    {
        if (model == null) return;
        var block = new MaterialPropertyBlock();
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            if (tier <= 0) { r.SetPropertyBlock(null); continue; }
            r.GetPropertyBlock(block);
            Color baseColor = r.sharedMaterial != null && r.sharedMaterial.HasProperty("_BaseColor") ? r.sharedMaterial.GetColor("_BaseColor") : Color.white;
            Color tint = Color.Lerp(Color.white, Evolution.Tint(tier), 0.6f);
            block.SetColor("_BaseColor", baseColor * tint);
            r.SetPropertyBlock(block);
        }
    }

    // New level: replace the model.
    public void SetLevel(AnthillSettings.AnthillLevel level)
    {
        if (model != null) Destroy(model);
        diameter = level.Diameter;
        height = level.Height;
        queenOnTop = level.queenOnTop;
        model = Instantiate(level.prefab, transform, false);
        model.name = level.prefab.name;
        model.transform.localScale = Vector3.one * level.Scale;
        intact = damaged = ruins = collider = colliderRuins = null;
        entrances.Clear();
        entranceIds.Clear();
        holes.Clear();
        holesIn.Clear();
        grounds.Clear();
        foreach (Transform c in model.transform)
        {
            string n = c.name;
            int id = MarkerIndex(n);
            if (n.Contains("_HoleIn_")) { holesIn[id] = c; continue; }
            if (n.Contains("_Hole_")) { holes[id] = c; continue; }
            if (n.Contains("_Ground_")) { grounds[id] = c; continue; }
            if (n.EndsWith("_Intact")) intact = c;
            else if (n.EndsWith("_Damaged")) damaged = c;
            else if (n.EndsWith("_Collider_Ruins")) colliderRuins = c;
            else if (n.EndsWith("_Collider")) collider = c;
            else if (n.EndsWith("_Ruins")) ruins = c;
            else if (n.Contains("_Spawn_")) { entrances.Add(c); entranceIds.Add(id); }
        }
        entranceReady = new float[entrances.Count];
        ApplyState();
        ApplyRise();
        ApplyTint();
    }

    public void SetState(AnthillState newState)
    {
        if (state == newState && model != null) return;
        state = newState;
        ApplyState();
    }

    void ApplyState()
    {
        if (model == null) return;
        if (intact != null) intact.gameObject.SetActive(state == AnthillState.Intact);
        if (damaged != null) damaged.gameObject.SetActive(state == AnthillState.Damaged);
        if (ruins != null) ruins.gameObject.SetActive(state == AnthillState.Ruins);
        if (collider != null) collider.gameObject.SetActive(state != AnthillState.Ruins);
        if (colliderRuins != null) colliderRuins.gameObject.SetActive(state == AnthillState.Ruins);
    }

    // Construction: 0 = under the ground, 1 = built. Colliders only once it's up.
    public void SetRise(float fraction)
    {
        rise = Mathf.Clamp01(fraction);
        ApplyRise();
    }

    void ApplyRise()
    {
        if (model == null) return;
        model.transform.localPosition = Vector3.down * (height + 0.5f) * (1f - rise);
        if (collider != null) collider.gameObject.SetActive(rise >= 1f && state != AnthillState.Ruins);
    }

    // Round robin over the entrances, each at most once per 'interval' (game time).
    static int MarkerIndex(string name)
    {
        int k = name.LastIndexOf('_');
        return k >= 0 && int.TryParse(name.Substring(k + 1), out int v) ? v : 0;
    }

    // The way out of entrance i: from the hidden point inside the tunnel through the rim and
    // the spawn point on the slope down to the foot of the hill.
    Vector3[] EntrancePath(int i)
    {
        int id = entranceIds[i];
        var list = new List<Vector3>(4);
        if (holesIn.TryGetValue(id, out var a)) list.Add(a.position);
        if (holes.TryGetValue(id, out var b)) list.Add(b.position);
        list.Add(entrances[i].position);
        if (grounds.TryGetValue(id, out var c)) list.Add(c.position);
        return list.ToArray();
    }

    public bool TakeEntrance(float interval, out Vector3 position, out Vector3 heading) => TakeEntrance(interval, out position, out heading, out _);

    public bool TakeEntrance(float interval, out Vector3 position, out Vector3 heading, out Vector3[] path)
    {
        path = null;
        position = transform.position;
        heading = transform.forward;
        if (entrances.Count == 0 || rise < 1f) return false;
        float now = Time.time;
        for (int k = 0; k < entrances.Count; k++)
        {
            int i = (nextEntrance + k) % entrances.Count;
            if (entranceReady[i] > now) continue;
            entranceReady[i] = now + interval;
            nextEntrance = i + 1;
            position = entrances[i].position;
            heading = Vector3.ProjectOnPlane(entrances[i].forward, Vector3.up).normalized;
            path = EntrancePath(i);
            return true;
        }
        return false;
    }

    // The queen lies on top of a big hill, or alongside a small one (she is longer than it).
    public bool QueenPose(float yaw, float queenWidth, out Vector3 position, out Vector3 heading)
    {
        Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        if (queenOnTop)
        {
            position = transform.position + Vector3.up * (height * 0.82f * rise);
            heading = dir;
        }
        else
        {
            position = transform.position + dir * (diameter * 0.5f + queenWidth * 0.45f);
            heading = Vector3.Cross(Vector3.up, dir);
        }
        return true;
    }

    public Material RuinsMaterial()
    {
        var r = ruins != null ? ruins.GetComponent<Renderer>() : null;
        return r != null ? r.sharedMaterial : null;
    }
}
