using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Debug (F1 → "Намерения групп"): for every ant group an arrow from its anchor to where it is
// going (raid waypoint, chased truck, storm point / garage, expedition target, reinforcement
// destination) and a label with its kind, state and numbers.
public class GroupIntentsView : MonoBehaviour
{
    public AnthillSystem anthills;
    public Material lineMaterial;
    [Tooltip("Groups farther than this from the camera are not drawn.")]
    public float maxDistance = 900f;

    class View
    {
        public LineRenderer line;
        public Text label;
    }

    // Indexed by AntTactic.
    static readonly string[] TacticNames = { "", "оборона", "все в бой", "прикрытие", "атака", "окружение", "отступление" };

    readonly List<View> views = new List<View>();
    Transform lineRoot;
    RectTransform canvas;
    int used;

    void Awake()
    {
        lineRoot = new GameObject("GroupIntents").transform;
        canvas = (RectTransform)UIFactory.Canvas("IntentsCanvas", transform, 3);
    }

    void LateUpdate()
    {
        used = 0;
        var cam = Camera.main;
        if (DebugOptions.ShowIntents && cam != null && anthills != null)
            foreach (var g in anthills.Groups) Draw(g, cam);
        for (int i = used; i < views.Count; i++)
        {
            if (views[i].line.enabled) views[i].line.enabled = false;
            if (views[i].label.enabled) views[i].label.enabled = false;
        }
    }

    void Draw(AntGroup g, Camera cam)
    {
        if (Vector3.Distance(cam.transform.position, g.position) > maxDistance) return;
        string text;
        Color color;
        Vector3 target = g.position;
        var truck = g.aggro ? TruckEntity.Find(g.targetTruckId) : null;
        switch (g)
        {
            case Anthill h:
                color = h.IsRuins ? Color.gray : new Color(1f, 0.7f, 0.3f);
                var town = anthills.FindColony(h.colonyId);
                string townInfo = town != null ? $"  город #{town.id}: {town.hills} холм., щитов {town.shields}" : "";
                text = h.IsRuins ? $"Муравейник L{h.level}: руины" : h.abomination
                    ? $"МЕРЗОСТЬ HP {h.health:0}/{h.maxHealth:0}\nгигантов {h.TotalSoldiers}(охр {h.guardSoldiers}) Р{h.TotalWorkers}{townInfo}"
                    : $"Муравейник L{h.level} HP {h.health:0}/{h.maxHealth:0}{(h.state == AnthillState.Damaged ? " (повреждён)" : "")}\n" +
                    $"ур. {h.levelProgress:0}/{anthills.settings.GetLevel(h.level).levelUpSupplies:0}  королева {(h.queenReady ? "ГОТОВА" : $"{h.queenProgress:0}/{anthills.QueenNeed(h):0}")}\n" +
                    $"С{h.TotalSoldiers}(охр {h.guardSoldiers}) Р{h.TotalWorkers} еда {h.food:0}{townInfo}";
                if (truck != null) target = truck.transform.position;
                break;
            case Raid r:
                color = r.Storming ? Color.red : new Color(1f, 0.55f, 0.1f);
                string state = r.tactic == AntTactic.Retreat ? (r.destination != null ? "отходит к муравейнику" : "убегает") : r.destination != null ? "подкрепление" : r.state == RaidState.Roam ? "бродит" : r.state == RaidState.Chase ? "погоня" : r.insideBase ? "штурм: внутри" : "штурм";
                text = $"Рейд{(r.enraged ? " (ярость)" : "")}: {state}\nС{r.Soldiers} Р{r.Workers}";
                target = r.destination != null ? r.destination.position
                    : r.state == RaidState.Roam ? r.waypoint
                    : r.state == RaidState.Chase && truck != null ? truck.transform.position
                    : r.insideBase && BaseDefense.Instance != null ? BaseDefense.Instance.Center : anthills.SiegePoint(r);
                break;
            case Expedition e:
                color = new Color(0.85f, 0.35f, 1f);
                string es = e.state == ExpeditionState.Travel ? "идёт" : e.state == ExpeditionState.Build ? $"строит {e.progress * 100f:0}%" : $"ждёт строителей {e.stallTimer:0} с";
                text = $"Экспедиция: {es}\nкоролева {e.queenHealth:0}  С{e.Soldiers} Р{e.Workers}";
                target = e.target;
                break;
            case Forager f:
                color = f.state == ForagerState.Return ? (f.carrying ? new Color(0.5f, 1f, 0.4f) : new Color(0.7f, 0.9f, 0.5f)) : new Color(0.4f, 0.9f, 0.9f);
                string fs = f.state == ForagerState.Out ? "идёт за припасами" : f.state == ForagerState.Gather ? $"собирает {f.gatherTimer:0} с" : f.carrying ? "несёт припасы" : "возвращается";
                text = $"Колонна: {fs}\nС{f.Soldiers} Р{f.Workers}";
                var home = anthills.FindAnthill(f.sourceId);
                target = f.state == ForagerState.Return && home != null ? home.position : f.target;
                break;
            default:
                return;
        }
        if (g.tactic != AntTactic.Idle) text += "\nтактика: " + TacticNames[(int)g.tactic];

        var v = Next();
        Vector3 a = g.position + Vector3.up * 4f, b = target + Vector3.up * 4f;
        Vector3 dir = b - a;
        dir.y = 0f;
        if (dir.sqrMagnitude > 1f)
        {
            // Shaft plus the two halves of the arrow head.
            Vector3 d = dir.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, d);
            float head = Mathf.Min(8f, dir.magnitude * 0.3f);
            v.line.positionCount = 5;
            v.line.SetPositions(new[] { a, b, b - d * head + side * head * 0.5f, b, b - d * head - side * head * 0.5f });
            v.line.startColor = v.line.endColor = color;
            v.line.enabled = true;
        }
        else
        {
            v.line.enabled = false;
        }

        Vector3 screen = cam.WorldToScreenPoint(g.position + Vector3.up * 10f);
        if (screen.z <= 0f)
        {
            v.label.enabled = false;
            return;
        }
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, null, out Vector2 local);
        v.label.rectTransform.anchoredPosition = local;
        v.label.text = text;
        v.label.color = color;
        v.label.enabled = true;
    }

    View Next()
    {
        if (used < views.Count) return views[used++];
        var go = new GameObject("Intent", typeof(LineRenderer));
        go.transform.SetParent(lineRoot, false);
        var line = go.GetComponent<LineRenderer>();
        line.sharedMaterial = lineMaterial;
        line.widthMultiplier = 0.6f;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        var label = SovietUI.Body("Label", canvas, 18, TextAnchor.LowerCenter);
        var rt = label.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(360f, 60f);
        var v = new View { line = line, label = label };
        views.Add(v);
        used++;
        return v;
    }
}
