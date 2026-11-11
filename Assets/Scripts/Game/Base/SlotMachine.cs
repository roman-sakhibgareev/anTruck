using System.Collections.Generic;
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
    [Tooltip("Biomass from the base storage for the first spin; every spin made this session adds +1.")]
    public int basePrice = 50;
    public int price { get { int p = basePrice + totalRolls; var gm = GameManager.Instance; var t = gm != null ? gm.LocalTruck : null; return t != null && t.State != null && t.State.slotDiscount ? Mathf.Max(1, Mathf.RoundToInt(p * 0.75f)) : p; } }
    [Tooltip("Every tier above Common is this many times less likely than in a level-up roll.")]
    public float rigDivisor = 2f;

    [Tooltip("Pity: every 3 rolls in a row without any rarity card adds this much to the multiplier of all rarity rolls (0.25 = x1.25, x1.5, ...). Resets on any non-Common drop.")]
    public float pityStep = 0.25f;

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
    RectTransform plateRt, resultBoxRt, resultTextRt;
    Text historyText, summaryText, pityText;
    Color resultBaseColor = Color.white;
    const float PlateX = -170f;

    // Animation state (unscaled time).
    readonly bool[] reelDone = new bool[3];
    readonly float[] doneAt = new float[3];
    float flipStart, resultAt = -10f, shakeAt = -10f, shakeAmp;
    Color resultFlash = Color.white;

    // Last 20 rolled cards, newest first (kept for the whole session).
    struct HistoryEntry { public CardTier tier; public string title, value; }
    static readonly List<HistoryEntry> history = new List<HistoryEntry>();
    const int HistoryMax = 20;
    bool pausedByMe;

    // Spin animation (unscaled time, the game is paused while the screen is open).
    bool spinning;
    float spinTime, nextFlip;
    readonly float[] stopAt = { 0.9f, 1.5f, 2.1f };
    CardPick last;
    string lastDescription;
    bool hasLast;

    public bool IsOpen => panel != null && panel.activeSelf;

    // The machine lives in the garage menu (a shiny button in GarageView), not in the world: created on demand, no model.
    static void TrySpawn()
    {
        if (Instance != null) return;
        var bc = FindFirstObjectByType<BaseController>();
        if (bc == null) return;
        var go = new GameObject("SlotMachine");
        go.AddComponent<SlotMachine>().baseController = bc;
    }

    // Garage button: opens the spin screen (the garage is closed first by the caller).
    public static bool OpenFromGarage()
    {
        TrySpawn();
        if (Instance == null) return false;
        Instance.Open();
        return true;
    }

    // Text of the garage button: current price.
    public static string ButtonLabel()
    {
        TrySpawn();
        return Instance != null ? $"★ ИГРОВОЙ АВТОМАТ ★\nкрутить за {Instance.price} био" : "★ ИГРОВОЙ АВТОМАТ ★";
    }

    // Esc handler hook (CardsPanel.Close): true when the spin screen was open.
    public static bool CloseOpen() => Instance != null && Instance.Close();

    void Awake()
    {
        Instance = this;
        if (baseController == null) baseController = GetComponentInParent<BaseController>();
        transform.localPosition = localPosition;
        transform.localRotation = Quaternion.Euler(0f, localYaw, 0f);
        BuildPanel(UIFactory.Canvas("SlotMachineCanvas", transform, 24));
        panel.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ---------- Odds ----------

    public float TierPercent(CardTier t) => Cards.RiggedChancePercent(t, rigDivisor, CurrentLuck, PityBoost);

    float CurrentLuck => GameManager.Instance != null && GameManager.Instance.LocalTruck != null ? GameManager.Instance.LocalTruck.Stats.Luck : 0f;

    // Pity (session only): rolls since the last non-Common card; every 3 add pityStep to the rarity multiplier.
    static int missStreak;
    static int totalRolls;
    static readonly int[] tierCounts = new int[Cards.TierCount];
    int PityLevel => missStreak / 3;
    float PityBoost => 1f + pityStep * PityLevel;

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
        plateRt = plate.rectTransform;
        UIFactory.PlaceCentered(plateRt, new Vector2(0.5f, 0.5f), new Vector2(PlateX, 0f), new Vector2(1160f, 800f));
        BuildHistory(dim.transform);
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
            // Clipped window so the reel text can scroll through it.
            var clip = new GameObject("ReelClip" + i, typeof(RectTransform), typeof(RectMask2D));
            clip.transform.SetParent(t, false);
            UIFactory.PlaceCentered((RectTransform)clip.transform, new Vector2(0.5f, 0.5f), new Vector2(x, 120f), new Vector2(296f, 104f));
            var txt = SovietUI.Label("Reel" + i, clip.transform, 36, TextAnchor.MiddleCenter);
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = 18;
            txt.resizeTextMaxSize = 36;
            txt.text = "?";
            UIFactory.Stretch(txt.rectTransform);
            reelTexts[i] = txt;
        }

        resultBox = SovietUI.Inset("ResultBack", t);
        resultBoxRt = resultBox.rectTransform;
        resultBaseColor = resultBox.color;
        UIFactory.PlaceCentered(resultBox.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(1020f, 170f));
        resultText = SovietUI.Label("Result", t, 30, TextAnchor.MiddleCenter, false);
        resultText.supportRichText = true;
        resultText.horizontalOverflow = HorizontalWrapMode.Wrap;
        resultTextRt = resultText.rectTransform;
        UIFactory.PlaceCentered(resultText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(980f, 150f));

        oddsText = SovietUI.Label("Odds", t, 19, TextAnchor.MiddleCenter, false);
        oddsText.supportRichText = true;
        UIFactory.PlaceCentered(oddsText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -190f), new Vector2(1080f, 34f));

        pityText = SovietUI.Label("Pity", t, 19, TextAnchor.MiddleCenter, false);
        pityText.supportRichText = true;
        UIFactory.PlaceCentered(pityText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -226f), new Vector2(1080f, 30f));

        var spin = SovietUI.Button("Spin", t, TrySpin, out spinLabel, 32);
        UIFactory.PlaceCentered((RectTransform)spin.transform, new Vector2(0.5f, 0.5f), new Vector2(-250f, -280f), new Vector2(460f, 76f));
        var close = SovietUI.Button("Close", t, () => Close(), out var closeLabel, 30);
        closeLabel.text = "Уйти  (E / Esc)";
        UIFactory.PlaceCentered((RectTransform)close.transform, new Vector2(0.5f, 0.5f), new Vector2(250f, -280f), new Vector2(460f, 76f));
        SovietUI.Ants(t, 6);

        RefreshOdds();
    }

    void BuildHistory(Transform parent)
    {
        var box = SovietUI.LargePanel("History", parent);
        UIFactory.PlaceCentered(box.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(PlateX + 580f + 10f + 160f, 0f), new Vector2(320f, 800f));
        var head = SovietUI.Label("HistoryHead", box.transform, 28, TextAnchor.MiddleCenter, false);
        head.text = "ИСТОРИЯ";
        UIFactory.PlaceCentered(head.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 360f), new Vector2(240f, 44f));
        summaryText = SovietUI.Label("HistorySummary", box.transform, 20, TextAnchor.UpperLeft, false);
        summaryText.supportRichText = true;
        UIFactory.PlaceCentered(summaryText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 255f), new Vector2(240f, 170f));
        historyText = SovietUI.Label("HistoryList", box.transform, 20, TextAnchor.UpperLeft, false);
        historyText.supportRichText = true;
        historyText.horizontalOverflow = HorizontalWrapMode.Wrap;
        historyText.verticalOverflow = VerticalWrapMode.Truncate;
        historyText.resizeTextForBestFit = true;
        historyText.resizeTextMinSize = 12;
        historyText.resizeTextMaxSize = 20;
        UIFactory.PlaceCentered(historyText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -110f), new Vector2(240f, 500f));
    }

    // "+7.4%" for the history: the sign and number that open the card description, else the raw value.
    static string ValueText(CardPick pick, string description)
    {
        if (!string.IsNullOrEmpty(description) && (description[0] == '+' || description[0] == '−'))
        {
            int sp = description.IndexOf(' ');
            return sp > 0 ? description.Substring(0, sp) : description;
        }
        return "+" + (pick.value * 100f).ToString("0.#") + "%";
    }

    void RefreshOdds()
    {
        if (oddsText == null) return;
        var sb = new StringBuilder("Шансы автомата:  ");
        for (int i = 0; i < Cards.TierCount; i++)
        {
            var tier = (CardTier)i;
            if (i > 0) sb.Append("   ");
            sb.Append("<color=#").Append(SovietUI.Hex(Cards.TierColor(tier))).Append('>').Append(Cards.TierName(tier)).Append(' ')
              .Append(TierPercent(tier).ToString("0.###")).Append("%</color>");
        }
        oddsText.text = sb.ToString();
        int lvl = PityLevel;
        int toNext = 3 - missStreak % 3;
        pityText.text = (lvl > 0
            ? $"Бонус удачи: {SovietUI.Rich.Ok("×" + PityBoost.ToString("0.##"))} к шансам редких   "
            : "Бонус удачи: нет   ")
            + SovietUI.Rich.Mute($"(без редких: {missStreak}, рост через {toNext})");
    }

    void RefreshHistory()
    {
        if (historyText == null) return;
        RefreshOdds();
        var ss = new StringBuilder("Круток: ").Append(SovietUI.Rich.Hi(totalRolls.ToString()));
        for (int i = 0; i < Cards.TierCount; i++)
        {
            float pct = totalRolls > 0 ? tierCounts[i] * 100f / totalRolls : 0f;
            ss.Append("\n<color=#").Append(SovietUI.Hex(Cards.TierColor((CardTier)i))).Append('>').Append(Cards.TierName((CardTier)i))
              .Append("</color>: ").Append(tierCounts[i]).Append("  ").Append(SovietUI.Rich.Mute(pct.ToString("0.#") + "%"));
        }
        summaryText.text = ss.ToString();
        if (history.Count == 0) { historyText.text = SovietUI.Rich.Mute("Пока пусто."); return; }
        var sb = new StringBuilder();
        for (int i = 0; i < history.Count; i++)
        {
            var h = history[i];
            if (i > 0) sb.Append('\n');
            sb.Append("<color=#").Append(SovietUI.Hex(Cards.TierColor(h.tier))).Append('>').Append(h.title).Append("</color> ").Append(h.value);
        }
        historyText.text = sb.ToString();
    }

    void Open()
    {
        var g = GameManager.Instance;
        spinning = false;
        hasLast = false;
        resultAt = shakeAt = -10f;
        for (int i = 0; i < 3; i++) { reelTexts[i].text = "?"; reelTexts[i].color = SovietUI.Cream; reelDone[i] = true; doneAt[i] = -10f; }
        RefreshHistory();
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
        spinLabel.text = spinning ? "Пропустить  (Enter)" : $"Крутить — {price} био  (Enter)";
    }

    void TrySpin()
    {
        var g = GameManager.Instance;
        var truck = g != null ? g.LocalTruck : null;
        if (spinning) { Skip(); return; }
        if (truck == null || !truck.IsAlive || baseController == null) return;
        if (!baseController.TrySpend(price))
        {
            RefreshInfo($"Не хватает биомассы: нужно {price}, на складе {baseController.Storage}");
            resultText.text = SovietUI.Rich.Mute("Привезите биомассу на базу и возвращайтесь.");
            Sfx.Play2D(Sfx.Id.Click);
            return;
        }

        var pool = UpgradeSystem.Pool(baseController != null && GameManager.Instance != null ? GameManager.Instance.LocalTruck : null);
        last = Cards.Roll(rng, pool[rng.Next(pool.Count)], Cards.RollTierRigged(rng, rigDivisor, truck.Stats.Luck, PityBoost));
        totalRolls++;
        tierCounts[(int)last.Tier]++;
        missStreak = last.Tier == CardTier.Common ? missStreak + 1 : 0;
        lastDescription = UpgradeSystem.Describe(last, truck.Stats).description;
        truck.Stats.ApplyPick(last);
        hasLast = true;
        history.Insert(0, new HistoryEntry { tier = last.Tier, title = Cards.Title(last.Type).ToUpperInvariant(), value = ValueText(last, lastDescription) });
        if (history.Count > HistoryMax) history.RemoveRange(HistoryMax, history.Count - HistoryMax);
        spinning = true;
        spinTime = 0f;
        nextFlip = 0f;
        flipStart = 0f;
        resultAt = -10f;
        for (int i = 0; i < 3; i++) reelDone[i] = false;
        resultText.text = "";
        RefreshInfo(null);
        Sfx.Play2D(Sfx.Id.Click);
    }

    // Second press while spinning: stop all reels at once and show the card.
    void Skip()
    {
        for (int i = 0; i < 3; i++)
            if (!reelDone[i]) FinishReel(i);
        spinning = false;
        ShowResult();
    }

    void FinishReel(int i)
    {
        reelDone[i] = true;
        doneAt[i] = Time.unscaledTime;
        ShowFinal(i);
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
            AnimateFx();
            return;
        }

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
        if (flip)
        {
            nextFlip = spinTime + 0.07f;
            flipStart = spinTime;
        }

        for (int i = 0; i < 3; i++)
        {
            if (reelDone[i]) continue;
            if (spinTime >= stopAt[i]) { FinishReel(i); continue; }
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

    // Per-frame visual effects: scrolling reels, stop bounce, result pop + tier flash, plate shake.
    void AnimateFx()
    {
        float now = Time.unscaledTime;
        for (int i = 0; i < 3; i++)
        {
            float y = 0f;
            var c = reelTexts[i].color;
            if (!reelDone[i])
            {
                float ph = Mathf.Clamp01((spinTime - flipStart) / 0.07f);
                y = Mathf.Lerp(56f, -56f, ph);   // new word drops in from the top
                c.a = 0.7f;
            }
            else
            {
                float t = now - doneAt[i];
                if (t >= 0f && t < 0.6f) y = 38f * Mathf.Exp(-14f * t) * Mathf.Cos(30f * t);
                c.a = 1f;
            }
            reelTexts[i].rectTransform.anchoredPosition = new Vector2(0f, y);
            reelTexts[i].color = c;
        }

        float rt2 = now - resultAt;
        if (rt2 >= 0f && rt2 < 1.2f)
        {
            float pop = 1f + 0.09f * Mathf.Exp(-9f * rt2) * Mathf.Cos(20f * rt2);
            resultBoxRt.localScale = resultTextRt.localScale = new Vector3(pop, pop, 1f);
            resultBox.color = Color.Lerp(resultFlash, resultBaseColor, Mathf.Clamp01(rt2));
        }
        else
        {
            resultBoxRt.localScale = resultTextRt.localScale = Vector3.one;
            resultBox.color = resultBaseColor;
        }

        float st = now - shakeAt;
        Vector2 sh = Vector2.zero;
        if (st >= 0f && st < 0.7f)
        {
            float k = shakeAmp * (1f - st / 0.7f);
            sh = new Vector2(Mathf.Sin(st * 90f) * k, Mathf.Cos(st * 77f) * k);
        }
        plateRt.anchoredPosition = new Vector2(PlateX, 0f) + sh;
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
            $"<color=#{tierHex}>{Cards.TierName(last.Tier).ToUpperInvariant()}</color>   <color=#{SovietUI.Hex(SovietUI.Cream)}>{Cards.Title(last.Type).ToUpperInvariant()}</color>\n" +
            lastDescription.Replace("\n", " ") + "\n" +
            SovietUI.Rich.Ok("Карточка установлена на грузовик");
        RefreshInfo(null);
        RefreshHistory();
        resultAt = Time.unscaledTime;
        resultFlash = Color.Lerp(Color.white, Cards.TierColor(last.Tier), last.Tier == CardTier.Common ? 0.15f : 0.85f);
        if ((int)last.Tier >= 2)
        {
            shakeAt = resultAt;
            shakeAmp = 4f * ((int)last.Tier - 1);
        }
        Sfx.Play2D(Sfx.Id.Click);
    }
}
