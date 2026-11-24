using System.Collections.Generic;
using UnityEngine;

// Player-bound level-55 abilities. Mutable resources live in TruckState, not on a chassis.
public class TruckSupaCards : MonoBehaviour
{
    public const int LastConvoy = 5, ScrapArmour = 6, FalseConvoy = 7;
    public const float ScrapShare = 0.10f, ScrapReach = 8f, EscapeHealth = 60f;
    public const float DecoySeconds = 6f, DecoyCooldown = 90f, DecoyRadius = 24f;
    public const int DecoyAnts = 12;
    TruckEntity truck;
    TruckState State => truck.State;
    readonly List<GameObject> panels = new List<GameObject>();
    readonly List<AntManager.Ant> candidates = new List<AntManager.Ant>();
    GameObject decoy;
    readonly HashSet<int> distracted = new HashSet<int>();
    float decoyLeft;
    string panelChassis;
    public float ShieldCapacity => truck != null && truck.Health != null ? truck.Health.Max * ScrapShare : 0f;

    void Start()
    {
        truck = GetComponent<TruckEntity>();
        truck.Health.Damaged += OnDamaged;
    }

    void OnDestroy()
    {
        if (truck != null && truck.Health != null) truck.Health.Damaged -= OnDamaged;
        ClearDecoy();
    }

    void Update()
    {
        if (truck == null || Time.deltaTime <= 0f) return;
        State.falseConvoyCooldown = Mathf.Max(0f, State.falseConvoyCooldown - Time.deltaTime);
        if (State.supa55 != FalseConvoy || !truck.IsAlive) ClearDecoy();
        if (decoy != null)
        {
            decoyLeft -= Time.deltaTime;
            if (decoyLeft <= 0f) ClearDecoy();
        }
        if (State.convoyEscaping && truck.IsAlive && truck.InGarage)
            GameManager.Instance.CompleteLastConvoy(truck);
        else if (!State.convoyEscaping && truck.InGarage) State.convoyUsed = false;
        SyncPanels();
    }

    public float AbsorbScrap(float damage)
    {
        if (truck == null) truck = GetComponent<TruckEntity>();
        if (State.supa55 != ScrapArmour || State.convoyEscaping || damage <= 0f) return damage;
        State.scrapShield = Mathf.Clamp(State.scrapShield, 0f, ShieldCapacity);
        float absorbed = Mathf.Min(damage, State.scrapShield);
        State.scrapShield -= absorbed;
        return damage - absorbed;
    }

    // Called only by a fresh Break, never by save restoration or a second hit on the same prop.
    // Nearby destruction is scavenged automatically; the closest eligible player receives it once.
    public static void CollectScrap(Vector3 point, DestructKind kind)
    {
        float share = ScrapYield(kind);
        if (share <= 0f) return;
        TruckSupaCards best = null;
        float nearest = ScrapReach * ScrapReach;
        foreach (var t in TruckEntity.All)
        {
            if (!t.IsAlive || t.PlayerId == 0 || t.State.supa55 != ScrapArmour || t.State.convoyEscaping) continue;
            var s = t.GetComponent<TruckSupaCards>();
            if (s == null || t.State.scrapShield >= s.ShieldCapacity) continue;
            var d = t.transform.position - point; d.y = 0f;
            if (d.sqrMagnitude > nearest) continue;
            nearest = d.sqrMagnitude; best = s;
        }
        if (best != null)
            best.State.scrapShield = Mathf.Min(best.ShieldCapacity, best.State.scrapShield + best.truck.Health.Max * share);
    }

    public static float ScrapYield(DestructKind kind)
    {
        switch (kind)
        {
            case DestructKind.Vehicle: return 0.04f;
            case DestructKind.House: case DestructKind.Shed: return 0.02f;
            case DestructKind.Barrel: case DestructKind.Gate: case DestructKind.Pole: return 0.005f;
            case DestructKind.Fence: case DestructKind.Junk: return 0.0025f;
            default: return 0f; // vegetation, stones and tiny generic props supply no armour
        }
    }

    void OnDamaged(float amount, int source)
    {
        if (State.supa55 != FalseConvoy || State.convoyEscaping || source == 0 || amount <= 0f
            || State.falseConvoyCooldown > 0f || truck.Health.Current <= 0f || truck.Loadout.Previewing) return;
        DeployDecoy();
    }

    public bool DeployDecoy()
    {
        var ants = AntManager.Instance;
        if (ants == null || State.falseConvoyCooldown > 0f) return false;
        ants.CollectNearest(truck.transform.position, DecoyRadius, Eligible, candidates);
        if (candidates.Count == 0) return false;
        ClearDecoy();
        Vector3 p = truck.transform.position - truck.transform.forward * (truck.hullSize.z * 0.5f + 1f);
        p.y = ants.GroundHeight(p);
        decoy = SupaCardModels.Decoy(p);
        for (int i = 0; i < Mathf.Min(DecoyAnts, candidates.Count); i++) distracted.Add(candidates[i].id);
        decoyLeft = DecoySeconds;
        State.falseConvoyCooldown = DecoyCooldown;
        GameManager.Instance.ui.ShowToast("Ложный конвой: приманка сброшена");
        return true;
    }

    public static bool Eligible(AntManager.Ant a) => a != null && a.alive && !a.Hidden && !a.dummy
        && a.affixes == EliteAffix.None && a.boss == null && a.guard == null && !a.escort
        && !a.role.isBoss && !a.role.IsGiant && a.Role != AntRoleType.Queen && !a.inside && a.jumpPhase == 0;

    public static bool DecoyTarget(AntManager.Ant a, out Vector3 point)
    {
        foreach (var t in TruckEntity.All)
        {
            var s = t.GetComponent<TruckSupaCards>();
            if (s != null && s.decoy != null && s.decoyLeft > 0f && t.IsAlive
                && t.State.supa55 == FalseConvoy && s.distracted.Contains(a.id) && Eligible(a))
            { point = s.decoy.transform.position; return true; }
        }
        point = default; return false;
    }

    public void ClearTransient()
    {
        ClearDecoy();
        foreach (var panel in panels) if (panel != null) Destroy(panel);
        panels.Clear(); panelChassis = null;
    }

    void ClearDecoy()
    {
        if (decoy != null) Destroy(decoy);
        decoy = null; decoyLeft = 0f; distracted.Clear();
    }

    void SyncPanels()
    {
        bool show = State.supa55 == ScrapArmour && !State.convoyEscaping && truck.IsAlive;
        State.scrapShield = Mathf.Clamp(State.scrapShield, 0f, ShieldCapacity);
        string chassis = truck.Chassis != null ? truck.Chassis.Current : "";
        if (panelChassis != chassis)
        {
            foreach (var panel in panels) if (panel != null) Destroy(panel);
            panels.Clear(); panelChassis = chassis;
        }
        int count = show && ShieldCapacity > 0f ? Mathf.CeilToInt(6f * State.scrapShield / ShieldCapacity) : 0;
        while (panels.Count < count)
        {
            int i = panels.Count;
            float side = (i & 1) == 0 ? -1f : 1f;
            Vector3 p = truck.hullCenter + new Vector3(side * (truck.hullSize.x * 0.5f + 0.14f), 0f,
                ((i / 2) - 1) * truck.hullSize.z * 0.26f);
            panels.Add(SupaCardModels.ScrapPanel(truck.transform, p, side));
        }
        for (int i = 0; i < panels.Count; i++) panels[i].SetActive(i < count);
    }
}
