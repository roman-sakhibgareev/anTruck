using System.Collections.Generic;
using UnityEngine;

// Target switch (Tab): the truck's automatic weapons all aim at one chosen ant instead of their own
// nearest one. Tab steps to the next ant in nearest-first order; the choice ends when that ant dies,
// hides or leaves every weapon's reach, and auto-targeting resumes. Docs/Design/TARGET_SWITCH.md.
public class TargetSwitch : MonoBehaviour
{
    static TargetSwitch instance;
    public static AntManager.Ant Target { get; private set; }
    static int targetId;
    static TruckEntity owner;
    static int checkedFrame = -1;
    const float DropRangeScale = 1.1f; // hysteresis: keep the pick a little past the weapons' range

    readonly List<AntManager.Ant> candidates = new List<AntManager.Ant>();
    LineRenderer ring;
    Material material;

    // The chosen ant if it is still a valid pick, else null.
    public static AntManager.Ant Current
    {
        get
        {
            if (Target != null && (!Target.alive || Target.id != targetId || Target.Hidden)) Target = null;
            // Once per frame: drop the pick when no weapon can engage it any more (range +10%, elevation, walls).
            // It is never re-selected on its own when it comes back.
            if (Target != null && checkedFrame != Time.frameCount)
            {
                checkedFrame = Time.frameCount;
                if (!InReach(Target)) Target = null;
            }
            return Target;
        }
    }

    public static void Clear() => Target = null;

    static bool InReach(AntManager.Ant ant)
    {
        if (owner == null || owner.Weapons == null) return false;
        var weapons = owner.Weapons;
        for (int m = 0; m < weapons.MountCount; m++)
        {
            var slot = weapons.GetSlot(m);
            if (slot != null && slot.controller != null && slot.controller.CanTarget(ant, DropRangeScale)) return true;
        }
        return false;
    }

    // Tab pressed: the next ant after the current one (nearest first) that some truck weapon can engage.
    public static void Next(TruckEntity truck)
    {
        var ants = AntManager.Instance;
        if (ants == null || truck == null || truck.Weapons == null) return;
        owner = truck;
        var weapons = truck.Weapons;
        var controllers = new List<WeaponController>();
        float reach = 0f;
        for (int m = 0; m < weapons.MountCount; m++)
        {
            var slot = weapons.GetSlot(m);
            if (slot == null || slot.controller == null) continue;
            controllers.Add(slot.controller);
            reach = Mathf.Max(reach, slot.controller.Stats.Range);
        }
        if (controllers.Count == 0) return;

        var list = new List<AntManager.Ant>();
        ants.CollectNearest(truck.transform.position, reach + 5f, a => controllers.Exists(c => c.CanTarget(a)), list);
        if (list.Count == 0) { Target = null; return; }
        var cur = Current;
        int at = cur == null ? -1 : list.IndexOf(cur);
        Target = list[(at + 1) % list.Count];
        targetId = Target.id;
    }

    void Awake() => instance = this;

    void LateUpdate()
    {
        var ant = Current;
        if (ant == null) { if (ring != null) ring.enabled = false; return; }
        if (ring == null) BuildRing();
        ring.enabled = true;
        // Flat ring on the ground around the ant, pulsing a little; grows with big ants.
        float r = 0.9f + 0.1f * Mathf.Sin(Time.time * 8f);
        float size = Mathf.Max(0.8f, ant.Radius * 1.6f) * r;
        Vector3 c = ant.position + Vector3.up * 0.15f;
        const int n = 24;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            ring.SetPosition(i, c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * size);
        }
    }

    void BuildRing()
    {
        var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        material = new Material(shader) { color = new Color(1f, 0.25f, 0.15f, 1f) };
        var go = new GameObject("TargetMarker");
        go.transform.SetParent(transform, false);
        ring = go.AddComponent<LineRenderer>();
        ring.sharedMaterial = material;
        ring.loop = true;
        ring.useWorldSpace = true;
        ring.positionCount = 24;
        ring.widthMultiplier = 0.18f;
        ring.startColor = ring.endColor = material.color;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
    }

    // One marker for the whole game, created on first use.
    public static void EnsureExists()
    {
        if (instance != null) return;
        new GameObject("TargetSwitch").AddComponent<TargetSwitch>();
    }
}
