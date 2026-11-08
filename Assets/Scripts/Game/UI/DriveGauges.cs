using UnityEngine;
using UnityEngine.UI;

// Round tachometer (with the gear in the middle) and speedometer in the lower left corner of the
// HUD, styled as truck dashboard instruments (no backing plate: the dials float over the view). Dial faces are drawn
// into textures at startup and redrawn when the scale changes (top speed, redline); only the
// needles move. Built from code like the rest of the HUD.
public class DriveGauges
{
    const float StartAngle = -135f;
    const float SweepAngle = 270f;
    const int TextureSize = 256;
    const float DialSize = 230f;
    const float FuelDialSize = 150f;
    const float FuelStart = -50f;
    const float FuelSweep = 100f;

    static readonly Color NeedleColor = new Color(0.86f, 0.36f, 0.06f);
    static readonly Color NeedleRedline = new Color(0.72f, 0.04f, 0.04f);
    static readonly Color ShiftColor = new Color(0.80f, 0.42f, 0.04f);

    class Dial
    {
        public RectTransform root;
        public Image face;
        public RectTransform needle;
        public Image needleImage;
        public Text[] labels = new Text[0];
        public float max;
        public float redFrom;
        public float major;
        public float minor;
        public bool Built;
    }

    readonly GameObject root;
    readonly Dial tach = new Dial(), speedo = new Dial(), fuelDial = new Dial();
    readonly Text gearText, rpmText, speedText, surfaceText, statusText, fuelText, consumptionText;
    readonly Image fuelLamp;
    readonly Text cruiseText;
    Texture2D tachTexture, speedoTexture, fuelTexture;

    public DriveGauges(Transform parent)
    {
        root = new GameObject("DriveGauges", typeof(RectTransform));
        root.transform.SetParent(parent, false);
        UIFactory.Stretch((RectTransform)root.transform);


        BuildDial(tach, "Tachometer", new Vector2(20f + DialSize * 0.5f, 70f + DialSize * 0.5f), 1);
        BuildDial(speedo, "Speedometer", new Vector2(20f + DialSize * 1.5f + 10f, 70f + DialSize * 0.5f), 2);
        BuildDial(fuelDial, "FuelGauge", new Vector2(20f + DialSize * 2f + 20f + FuelDialSize * 0.5f, 70f + FuelDialSize * 0.5f + 24f), 3, FuelDialSize);
        fuelDial.needleImage.color = NeedleColor;
        fuelText = SovietUI.Label("FuelLevel", fuelDial.root, 18, TextAnchor.MiddleCenter, true, SovietUI.Ink, false);
        UIFactory.PlaceCentered(fuelText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -32f), new Vector2(110f, 24f));
        // Consumption sits inside the dial face, under the level readout.
        consumptionText = SovietUI.Label("FuelConsumption", fuelDial.root, 14, TextAnchor.MiddleCenter, true, SovietUI.Ink, false);
        UIFactory.PlaceCentered(consumptionText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -54f), new Vector2(104f, 18f));
        fuelLamp = UIFactory.Image("LowFuelLamp", fuelDial.root, new Color(0.9f, 0.1f, 0.05f, 0f));
        fuelLamp.sprite = SovietTextures.Hub();
        fuelLamp.raycastTarget = false;
        UIFactory.PlaceCentered(fuelLamp.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -8f), new Vector2(18f, 18f));

        gearText = SovietUI.Label("Gear", tach.root, 52, TextAnchor.MiddleCenter, true, SovietUI.Ink, false);
        UIFactory.PlaceCentered(gearText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(120f, 64f));
        rpmText = SovietUI.Label("Rpm", tach.root, 17, TextAnchor.MiddleCenter, false, SovietUI.Ink, false);
        rpmText.fontStyle = FontStyle.Bold;
        UIFactory.PlaceCentered(rpmText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -86f), new Vector2(150f, 24f));

        speedText = SovietUI.Label("Kmh", speedo.root, 44, TextAnchor.MiddleCenter, true, SovietUI.Ink, false);
        UIFactory.PlaceCentered(speedText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -36f), new Vector2(150f, 56f));
        var unit = SovietUI.Label("Unit", speedo.root, 17, TextAnchor.MiddleCenter, false, SovietUI.Ink, false);
        unit.fontStyle = FontStyle.Bold;
        unit.text = "км/ч";
        UIFactory.PlaceCentered(unit.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(100f, 22f));
        surfaceText = SovietUI.Label("Surface", speedo.root, 17, TextAnchor.MiddleCenter, false, SovietUI.Ink, false);
        surfaceText.fontStyle = FontStyle.Bold;
        UIFactory.PlaceCentered(surfaceText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -92f), new Vector2(150f, 22f));
        statusText = SovietUI.Label("Status", speedo.root, 22, TextAnchor.MiddleCenter, true, SovietUI.Ink, false);
        UIFactory.PlaceCentered(statusText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 38f), new Vector2(150f, 26f));
        cruiseText = SovietUI.Label("Cruise", speedo.root, 16, TextAnchor.MiddleCenter, true, SovietUI.Ink, false);
        cruiseText.text = SovietUI.Rich.Ok("АВТОГАЗ");
        UIFactory.PlaceCentered(cruiseText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -111f), new Vector2(110f, 20f));
        cruiseText.gameObject.SetActive(false);
    }

    public void SetActive(bool on) => root.SetActive(on);

    void BuildDial(Dial d, string name, Vector2 center, int seed, float size = DialSize)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(root.transform, false);
        d.root = (RectTransform)go.transform;
        UIFactory.PlaceCentered(d.root, Vector2.zero, center, new Vector2(size, size));

        d.face = UIFactory.Image("Face", d.root, Color.white);
        UIFactory.Stretch(d.face.rectTransform);
        d.face.raycastTarget = false;

        var needleGo = UIFactory.Image("Needle", d.root, NeedleColor);
        needleGo.raycastTarget = false;
        d.needleImage = needleGo;
        d.needle = needleGo.rectTransform;
        d.needle.anchorMin = d.needle.anchorMax = new Vector2(0.5f, 0.5f);
        d.needle.pivot = new Vector2(0.5f, 0f);
        d.needle.sizeDelta = new Vector2(size < DialSize ? 4f : 5f, size * 0.40f);
        d.needle.anchoredPosition = Vector2.zero;
        var hub = UIFactory.Image("Hub", d.root, Color.white);
        hub.sprite = SovietTextures.Hub();
        hub.raycastTarget = false;
        UIFactory.PlaceCentered(hub.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size < DialSize ? 16f : 24f, size < DialSize ? 16f : 24f));
        needleGo.transform.SetAsLastSibling();
    }

    void Rebuild(Dial d, ref Texture2D tex, float max, float redFrom, float major, float minor, System.Func<float, string> label)
    {
        if (d.Built && Mathf.Approximately(d.max, max) && Mathf.Approximately(d.redFrom, redFrom)) return;
        d.Built = true;
        d.max = max;
        d.redFrom = redFrom;
        d.major = major;
        d.minor = minor;
        tex = SovietTextures.DialFace(TextureSize, max, redFrom, major, minor, StartAngle, SweepAngle, tex);
        d.face.sprite = Sprite.Create(tex, new Rect(0, 0, TextureSize, TextureSize), new Vector2(0.5f, 0.5f), 100f);

        foreach (var old in d.labels) if (old != null) Object.Destroy(old.gameObject);
        int count = Mathf.FloorToInt(max / major + 0.001f) + 1;
        d.labels = new Text[count];
        for (int i = 0; i < count; i++)
        {
            float value = i * major;
            float ang = (StartAngle + value / max * SweepAngle) * Mathf.Deg2Rad;
            var text = SovietUI.Label("Label", d.root, 20, TextAnchor.MiddleCenter, true, value >= redFrom ? SovietUI.StampRed : SovietUI.Ink, false);
            text.text = label(value);
            Vector2 pos = new Vector2(Mathf.Sin(ang), Mathf.Cos(ang)) * DialSize * 0.5f * 0.56f;
            UIFactory.PlaceCentered(text.rectTransform, new Vector2(0.5f, 0.5f), pos, new Vector2(40f, 24f));
            d.labels[i] = text;
        }
        d.needle.SetAsLastSibling();
    }

    static void SetNeedle(Dial d, float value)
    {
        float t = Mathf.Clamp01(value / d.max);
        d.needle.localRotation = Quaternion.Euler(0f, 0f, -(StartAngle + t * SweepAngle));
    }

    static string SurfaceName(Surface s)
    {
        switch (s)
        {
            case Surface.Road: return "дорога";
            case Surface.Dirt: return "грунт";
            case Surface.Grass: return "трава";
            default: return "поле";
        }
    }

    // Fuel gauge: E ... F over a short arc, red below the reserve.
    void UpdateFuel(TruckFuel fuel, bool outOfFuel)
    {
        if (fuel == null) return;
        float low = fuel.lowFraction;
        if (!fuelDial.Built || !Mathf.Approximately(fuelDial.redFrom, low))
        {
            fuelDial.Built = true;
            fuelDial.redFrom = low;
            fuelTexture = SovietTextures.DialFace(TextureSize, 1f, 2f, 0.5f, 0.125f, FuelStart, FuelSweep, fuelTexture, low);
            fuelDial.face.sprite = Sprite.Create(fuelTexture, new Rect(0, 0, TextureSize, TextureSize), new Vector2(0.5f, 0.5f), 100f);
            foreach (var old in fuelDial.labels) if (old != null) Object.Destroy(old.gameObject);
            string[] names = { "E", "1/2", "F" };
            fuelDial.labels = new Text[3];
            for (int i = 0; i < 3; i++)
            {
                float ang = (FuelStart + i * 0.5f * FuelSweep) * Mathf.Deg2Rad;
                var text = SovietUI.Label("Label", fuelDial.root, 20, TextAnchor.MiddleCenter, true, i == 0 ? SovietUI.StampRed : SovietUI.Ink, false);
                text.text = names[i];
                UIFactory.PlaceCentered(text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(Mathf.Sin(ang), Mathf.Cos(ang)) * FuelDialSize * 0.5f * 0.58f, new Vector2(40f, 24f));
                fuelDial.labels[i] = text;
            }
            fuelDial.needle.SetAsLastSibling();
        }
        float t = Mathf.Clamp01(fuel.Fraction);
        fuelDial.needle.localRotation = Quaternion.Euler(0f, 0f, -(FuelStart + t * FuelSweep));
        fuelDial.needleImage.color = fuel.IsLow ? NeedleRedline : NeedleColor;
        fuelText.text = $"{fuel.Amount:0} л";
        consumptionText.text = fuel.TryGetAverageConsumption(out float per100) ? $"{per100:0} л/100 км" : "— л/100 км";
        // Low-fuel lamp: blinks below the reserve, steady when dry.
        bool blink = outOfFuel || (fuel.IsLow && Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f);
        fuelLamp.color = new Color(0.95f, 0.12f, 0.05f, blink ? 1f : fuel.IsLow ? 0.25f : 0.08f);
    }

    // Armor plates left, a bar under the fuel gauge (hidden while no plates are fitted).
    RectTransform armorBar;
    Image armorFill;
    Text armorLabel;
    int lastArmorShown = int.MinValue;

    void BuildArmorBar()
    {
        var fill = SovietUI.Bar("ArmorBar", root.transform, new Color(0.55f, 0.6f, 0.4f), out armorLabel, out armorFill);
        armorBar = (RectTransform)fill.parent.parent;
        armorBar.anchorMin = armorBar.anchorMax = Vector2.zero;
        armorBar.pivot = new Vector2(0.5f, 0.5f);
        armorBar.anchoredPosition = new Vector2(20f + DialSize * 2f + 20f + FuelDialSize * 0.5f, 70f + 12f);
        armorBar.sizeDelta = new Vector2(FuelDialSize, 22f);
        armorLabel.fontSize = 14;
        armorBar.gameObject.SetActive(false);
    }

    void UpdateArmor(TruckArmor armor)
    {
        int max = armor != null ? armor.MaxHits : 0;
        if (armorBar == null) return;
        bool on = max > 0;
        if (armorBar.gameObject.activeSelf != on) armorBar.gameObject.SetActive(on);
        if (!on) { lastArmorShown = int.MinValue; return; }
        float f = armor.Fraction;
        armorFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(f), 1f);
        armorFill.color = f <= 0.25f ? NeedleRedline : new Color(0.55f, 0.6f, 0.4f);
        int shown = Mathf.CeilToInt(armor.Hits);
        if (shown != lastArmorShown) { lastArmorShown = shown; armorLabel.text = $"БРОНЯ {shown}/{max}"; }
    }

    int lastRpmShown = int.MinValue, lastSpeedShown = int.MinValue;

    public void Update(CarController car, TruckFuel fuel = null, TruckArmor armor = null)
    {
        if (car == null) return;
        if (armorBar == null) BuildArmorBar();
        UpdateArmor(armor);
        UpdateFuel(fuel, car.OutOfFuel);
        float redline = car.RedlineRpm;
        float tachMax = Mathf.Ceil(redline * 1.12f / 500f) * 500f;
        Rebuild(tach, ref tachTexture, tachMax, redline - 300f, 1000f, 500f, v => (v / 1000f).ToString("0"));
        float speedMax = Mathf.Max(60f, Mathf.Ceil(car.TopSpeedKmh * 1.15f / 20f) * 20f);
        float step = speedMax > 140f ? 40f : 20f;
        speedMax = Mathf.Ceil(speedMax / step) * step;
        Rebuild(speedo, ref speedoTexture, speedMax, speedMax * 2f, step, step / 2f, v => v.ToString("0"));

        float rpm = car.Rpm;
        SetNeedle(tach, rpm);
        SetNeedle(speedo, car.SpeedKmh);
        tach.needleImage.color = car.RevLimiter || rpm > redline - 300f ? NeedleRedline : NeedleColor;

        gearText.text = car.GearLabel;
        gearText.color = car.Shifting ? ShiftColor : car.Gear < 0 ? SovietUI.StampRed : SovietUI.Ink;
        // Strings only when the shown number changes (rpm to the nearest 10): no per-frame garbage.
        int rpmShown = Mathf.RoundToInt(rpm / 10f) * 10, speedShown = Mathf.RoundToInt(car.SpeedKmh);
        if (rpmShown != lastRpmShown) { lastRpmShown = rpmShown; rpmText.text = $"{rpmShown} об/мин"; }
        if (speedShown != lastSpeedShown) { lastSpeedShown = speedShown; speedText.text = speedShown.ToString(); }

        // Rear wheels' surface, and a warning when the tyres are sliding.
        var surface = car.SurfaceUnder(2);
        surfaceText.text = SurfaceName(surface);
        float slide = Mathf.Max(Mathf.Abs(car.SlipSide(2)), Mathf.Abs(car.SlipSide(3)), Mathf.Abs(car.SlipSide(0)));
        float spin = Mathf.Max(Mathf.Abs(car.SlipForward(2)), Mathf.Abs(car.SlipForward(3)));
        if (car.OutOfFuel) statusText.text = SovietUI.Rich.Bad("НЕТ ТОПЛИВА — ползём");
        else if (car.Handbrake) statusText.text = SovietUI.Rich.Bad("РУЧНИК");
        else if (slide > 0.45f && car.SpeedKmh > 8f) statusText.text = SovietUI.Rich.Bad("ЗАНОС");
        else if (spin > 0.6f && car.Throttle > 0.3f) statusText.text = SovietUI.Rich.Bad("БУКСУЕТ");
        else statusText.text = "";
        if (cruiseText.gameObject.activeSelf != LocalTruckInput.CruiseOn) cruiseText.gameObject.SetActive(LocalTruckInput.CruiseOn);
    }
}
