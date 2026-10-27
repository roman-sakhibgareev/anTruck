using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The slot machine in the base yard. Drive up (slowly), E opens the spin screen; a spin costs a
// fixed amount of stored biomass and grants one random level-up card (the same CardPick the level-up
// panel hands out, applied with TruckStats.ApplyPick). The odds are rigged: Common keeps its normal
// chance, every other tier is `rigDivisor` times rarer (Cards.RollTierRigged). The reels are cosmetic:
// the card is rolled and granted when the spin starts. Created at runtime next to the BaseController
// (Bootstrap), so no scene rebuild is needed. Doc: Docs/Design/SLOT_MACHINE.md.
public class SlotMachine : MonoBehaviour
{
    // Prompt for the HUD (null = none); rewritten every frame.
    public static string Hint { get; private set; }
    public static SlotMachine Instance { get; private set; }

    [Header("Rules")]
    [Tooltip("Biomass from the base storage per spin.")]
    public int price = 50;
    [Tooltip("Every tier above Common is this many times less likely than in a level-up roll.")]
    public float rigDivisor = 3f;

    [Header("Placement")]
    [Tooltip("Hangar-local position of the machine (inside, left of the truck lane, clear of the turntable and benches).")]
    public Vector3 localPosition = new Vector3(-8.5f, 0.08f, 8f);
    [Tooltip("Hangar-local yaw: 90 = faces +X, towards the truck lane.")]
    public float localYaw = 90f;
    [Tooltip("A truck this close (m, flat) and slower than maxSpeed can use it.")]
    public float useRange = 5f;
    public float maxSpeed = 6f;

    public BaseController baseController;

    System.Random rng = new System.Random();
    GameObject panel;
    Text infoText, resultText, oddsText, spinLabel;
    readonly Text[] reelTexts = new Text[3];
    Image resultBox;
    bool pausedByMe;

    // Spin animation (unscaled time, the game is paused while the screen is open).
    bool spinning;
    float spinTime, nextFlip;
    readonly float[] stopAt = { 0.9f, 1.5f, 2.1f };
    CardPick last;
    string lastDescription;
    bool hasLast;

    public bool IsOpen => panel != null && panel.activeSelf;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        var bc = FindFirstObjectByType<BaseController>();
        if (bc == null || FindFirstObjectByType<SlotMachine>() != null) return;
        var go = new GameObject("SlotMachine");
        go.transform.SetParent(bc.hangar != null ? bc.hangar.transform : bc.transform, false);
        go.AddComponent<SlotMachine>().baseController = bc;
    }

    // Esc handler hook (CardsPanel.Close): true when the spin screen was open.
    public static bool CloseOpen() => Instance != null && Instance.Close();

    void Awake()
    {
        Instance = this;
        if (baseController == null) baseController = GetComponentInParent<BaseController>();
        transform.localPosition = localPosition;
        transform.localRotation = Quaternion.Euler(0f, localYaw, 0f);
        BuildModel();
        BuildPanel(UIFactory.Canvas("SlotMachineCanvas", transform, 24));
        panel.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ---------- Odds ----------

    public float TierPercent(CardTier t) => Cards.RiggedChancePercent(t, rigDivisor, GameManager.Instance != null && GameManager.Instance.LocalTruck != null ? GameManager.Instance.LocalTruck.Stats.Luck : 0f);

    // ---------- World model (placeholder primitives; Blender request in Docs/Blender/REQUESTS.md) ----------

    void BuildModel()
    {
        var body = new Color(0.55f, 0.1f, 0.08f);
        var dark = new Color(0.12f, 0.12f, 0.11f);
        var brass = new Color(0.85f, 0.65f, 0.2f);
        Prim("Base", PrimitiveType.Cube, new Vector3(0f, 0.2f, 0f), new Vector3(1.9f, 0.4f, 1.3f), dark, true);
        Prim("Body", PrimitiveType.Cube, new Vector3(0f, 1.15f, 0f), new Vector3(1.6f, 1.5f, 1.1f), body, true);
        Prim("Head", PrimitiveType.Cube, new Vector3(0f, 2.15f, 0f), new Vector3(1.7f, 0.6f, 1.2f), body, false);
        Prim("Window", PrimitiveType.Cube, new Vector3(0f, 1.5f, 0.56f), new Vector3(1.3f, 0.55f, 0.06f), dark, false);
        for (int i = 0; i < 3; i++)
            Prim("Reel" + i, PrimitiveType.Cube, new Vector3((i - 1) * 0.42f, 1.5f, 0.6f), new Vector3(0.36f, 0.45f, 0.04f), new Color(0.93f, 0.88f, 0.7f), false);
        Prim("Tray", PrimitiveType.Cube, new Vector3(0f, 0.75f, 0.62f), new Vector3(0.8f, 0.12f, 0.25f), dark, false);
        Prim("Lamp", PrimitiveType.Sphere, new Vector3(0f, 2.62f, 0f), new Vector3(0.4f, 0.4f, 0.4f), new Color(1f, 0.75f, 0.1f), false, true);
        var arm = Prim("LeverArm", PrimitiveType.Cylinder, new Vector3(0.95f, 1.6f, 0f), new Vector3(0.08f, 0.45f, 0.08f), brass, false);
        arm.transform.localRotation = Quaternion.Euler(0f, 0f, -15f);
        Prim("LeverKnob", PrimitiveType.Sphere, new Vector3(1.0f, 2.1f, 0f), new Vector3(0.28f, 0.28f, 0.28f), new Color(0.7f, 0.1f, 0.08f), false);
    }

    GameObject Prim(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Color color, bool collide, bool emissive = false)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(transform, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        if (!collide) Destroy(go.GetComponent<Collider>());
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = PartMaterial(color, emissive);
        return go;
    }

    // CreatePrimitive's built-in default material is the Standard shader: pink under URP in the player.
    // Same recipe as AntMound: URP/Lit (always included, see PlayerBuild.RuntimeShaders) converted to Ps1/Lit.
    static readonly System.Collections.Generic.Dictionary<Color, Material> partMaterials = new System.Collections.Generic.Dictionary<Color, Material>();
    static Material PartMaterial(Color color, bool emissive)
    {
        var key = emissive ? new Color(color.r, color.g, color.b, 0.5f) : color;
        if (partMaterials.TryGetValue(key, out var cached) && cached != null) return cached;
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        var mat = new Material(sh) { name = "SlotMachine_" + ColorUtility.ToHtmlStringRGB(color) };
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", 0.1f);
        mat.SetFloat("_Metallic", 0f);
        if (emissive)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 1.5f);
        }
        Ps1Style.Convert(mat);
        partMaterials[key] = mat;
        return mat;
    }

    // ---------- Spin screen ----------

    void BuildPanel(Transform canvas)
    {
        var dim = UIFactory.Image("SlotMachinePanel", canvas, SovietUI.Dim);
        UIFactory.Stretch(dim.rectTransform);
        panel = dim.gameObject;
        var plate = SovietUI.LargePanel("Plate", dim.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1160f, 800f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 336f), new Vector2(760f, 84f));
        var title = SovietUI.Label("Title", banner.transform, 50, TextAnchor.MiddleCenter);
        title.text = "ИГРОВОЙ АВТОМАТ";
        UIFactory.Stretch(title.rectTransform);
        var t = plate.transform;

        infoText = SovietUI.Label("Info", t, 28, TextAnchor.MiddleCenter, false);
        infoText.supportRichText = true;
        UIFactory.PlaceCentered(infoText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 262f), new Vector2(1060f, 44f));

        string[] heads = { "КАТЕГОРИЯ", "КАРТОЧКА", "РЕДКОСТЬ" };
        for (int i = 0; i < 3; i++)
        {
            float x = (i - 1) * 350f;
            var head = SovietUI.Label("ReelHead" + i, t, 24, TextAnchor.MiddleCenter, false, SovietUI.Muted);
            head.text = heads[i];
            UIFactory.PlaceCentered(head.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, 205f), new Vector2(320f, 32f));
            var back = SovietUI.Inset("ReelBack" + i, t);
            UIFactory.PlaceCentered(back.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, 120f), new Vector2(320f, 120f));
            var txt = SovietUI.Label("Reel" + i, t, 36, TextAnchor.MiddleCenter);
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = 18;
            txt.resizeTextMaxSize = 36;
            txt.text = "?";
            UIFactory.PlaceCentered(txt.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, 120f), new Vector2(296f, 104f));
            reelTexts[i] = txt;
        }

        resultBox = SovietUI.Inset("ResultBack", t);
        UIFactory.PlaceCentered(resultBox.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(1020f, 170f));
        resultText = SovietUI.Label("Result", t, 30, TextAnchor.MiddleCenter, false);
        resultText.supportRichText = true;
        resultText.horizontalOverflow = HorizontalWrapMode.Wrap;
        UIFactory.PlaceCentered(resultText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(980f, 150f));

        oddsText = SovietUI.Label("Odds", t, 19, TextAnchor.MiddleCenter, false);
        oddsText.supportRichText = true;
        UIFactory.PlaceCentered(oddsText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -190f), new Vector2(1080f, 34f));

        var spin = SovietUI.Button("Spin", t, TrySpin, out spinLabel, 32);
        UIFactory.PlaceCentered((RectTransform)spin.transform, new Vector2(0.5f, 0.5f), new Vector2(-250f, -280f), new Vector2(460f, 76f));
        var close = SovietUI.Button("Close", t, () => Close(), out var closeLabel, 30);
        closeLabel.text = "Уйти  (E / Esc)";
        UIFactory.PlaceCentered((RectTransform)close.transform, new Vector2(0.5f, 0.5f), new Vector2(250f, -280f), new Vector2(460f, 76f));
        SovietUI.Ants(t, 6);

        var sb = new StringBuilder("Шансы автомата:  ");
        for (int i = 0; i < Cards.TierCount; i++)
        {
            var tier = (CardTier)i;
            if (i > 0) sb.Append("   ");
            sb.Append("<color=#").Append(SovietUI.Hex(Cards.TierColor(tier))).Append('>').Append(Cards.TierName(tier)).Append(' ')
              .Append(TierPercent(tier).ToString("0.#")).Append("%</color>");
        }
        oddsText.text = sb.ToString();
    }

    void Open()
    {
        var g = GameManager.Instance;
        spinning = false;
        hasLast = false;
        for (int i = 0; i < 3; i++) reelTexts[i].text = "?";
        resultText.text = SovietUI.Rich.Mute("Опустите рычаг — выпадет случайная карточка.");
        RefreshInfo(null);
        panel.SetActive(true);
        if (!pausedByMe)
        {
            pausedByMe = true;
            g.SetPause(PauseReason.Cards, true);
        }
    }

    public bool Close()
    {
        if (!IsOpen) return false;
        panel.SetActive(false);
        spinning = false;
        if (pausedByMe && GameManager.Instance != null) GameManager.Instance.SetPause(PauseReason.Cards, false);
        pausedByMe = false;
        return true;
    }

    void RefreshInfo(string warning)
    {
        int bio = baseController != null ? baseController.Storage : 0;
        string cost = $"Цена: {SovietUI.Rich.Hi(price.ToString())} биомассы     На складе: {(bio >= price ? SovietUI.Rich.Ok(bio.ToString()) : SovietUI.Rich.Bad(bio.ToString()))}";
        infoText.text = warning != null ? SovietUI.Rich.Bad(warning) : cost;
        spinLabel.text = $"Крутить — {price} био  (Enter)";
    }

    void TrySpin()
    {
        var g = GameManager.Instance;
        var truck = g != null ? g.LocalTruck : null;
        if (spinning || truck == null || !truck.IsAlive || baseController == null) return;
        if (!baseController.TrySpend(price))
        {
            RefreshInfo($"Не хватает биомассы: нужно {price}, на складе {baseController.Storage}");
            resultText.text = SovietUI.Rich.Mute("Привезите биомассу на базу и возвращайтесь.");
            Sfx.Play2D(Sfx.Id.Click);
            return;
        }

        var pool = UpgradeSystem.Pool(baseController != null && GameManager.Instance != null ? GameManager.Instance.LocalTruck : null);
        last = Cards.Roll(rng, pool[rng.Next(pool.Count)], Cards.RollTierRigged(rng, rigDivisor, truck.Stats.Luck));
        lastDescription = UpgradeSystem.Describe(last, truck.Stats).description;
        truck.Stats.ApplyPick(last);
        hasLast = true;
        spinning = true;
        spinTime = 0f;
        nextFlip = 0f;
        resultText.text = "";
        RefreshInfo(null);
        Sfx.Play2D(Sfx.Id.Click);
    }

    void Update()
    {
        Hint = null;
        var g = GameManager.Instance;
        if (g == null || !g.IsStarted || baseController == null) return;
        var truck = g.LocalTruck;
        var kb = Keyboard.current;

        if (IsOpen)
        {
            if (truck == null || !truck.IsAlive || g.IsTruckDead) { Close(); return; }
            if (kb != null)
            {
                if (kb.eKey.wasPressedThisFrame) { Close(); return; }
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) TrySpin();
            }
            if (spinning) Animate();
            return;
        }

        if (g.IsPaused || truck == null || !truck.IsAlive) return;
        if (!string.IsNullOrEmpty(HiddenTruckSystem.Hint) || (g.garage != null && g.garage.IsOpen)) return;
        if (!InReach(truck)) return;
        Hint = SovietUI.Rich.Hi("E") + $" — игровой автомат ({price} био)";
        if (kb != null && kb.eKey.wasPressedThisFrame) Open();
    }

    bool InReach(TruckEntity truck)
    {
        Vector3 d = truck.transform.position - transform.position;
        d.y = 0f;
        return d.magnitude <= useRange && truck.Speed <= maxSpeed;
    }

    void Animate()
    {
        spinTime += Time.unscaledDeltaTime;
        bool flip = spinTime >= nextFlip;
        if (flip) nextFlip = spinTime + 0.07f;

        for (int i = 0; i < 3; i++)
        {
            if (spinTime >= stopAt[i]) { ShowFinal(i); continue; }
            if (!flip) continue;
            switch (i)
            {
                case 0:
                {
                    var c = (CardCategory)rng.Next(3);
                    Paint(0, Cards.CategoryName(c), Cards.CategoryColor(c));
                    break;
                }
                case 1:
                    Paint(1, Cards.Title(UpgradeSystem.AllKinds[rng.Next(UpgradeSystem.AllKinds.Length)]).ToUpperInvariant(), SovietUI.Cream);
                    break;
                default:
                {
                    var tier = (CardTier)rng.Next(Cards.TierCount);
                    Paint(2, Cards.TierName(tier).ToUpperInvariant(), Cards.TierColor(tier));
                    break;
                }
            }
        }

        if (spinTime >= stopAt[2] + 0.25f)
        {
            spinning = false;
            ShowResult();
        }
    }

    void ShowFinal(int reel)
    {
        switch (reel)
        {
            case 0:
            {
                var c = Cards.CategoryOf(last.Type);
                Paint(0, Cards.CategoryName(c), Cards.CategoryColor(c));
                break;
            }
            case 1: Paint(1, Cards.Title(last.Type).ToUpperInvariant(), SovietUI.Cream); break;
            default: Paint(2, Cards.TierName(last.Tier).ToUpperInvariant(), Cards.TierColor(last.Tier)); break;
        }
    }

    void Paint(int reel, string text, Color color)
    {
        reelTexts[reel].text = text;
        reelTexts[reel].color = color;
    }

    void ShowResult()
    {
        if (!hasLast) return;
        string tierHex = SovietUI.Hex(Cards.TierColor(last.Tier));
        resultText.text =
            $"<color=#{tierHex}>{Cards.TierName(last.Tier).ToUpperInvariant()}</color>   {SovietUI.Rich.Hi(Cards.Title(last.Type).ToUpperInvariant())}\n" +
            lastDescription.Replace("\n", " ") + "\n" +
            SovietUI.Rich.Ok("Карточка установлена на грузовик");
        RefreshInfo(null);
        Sfx.Play2D(Sfx.Id.Click);
    }
}
