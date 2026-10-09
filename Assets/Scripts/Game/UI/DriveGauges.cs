using UnityEngine;
using UnityEngine.UI;

// Round tachometer (with the gear in the middle) and speedometer in the lower left corner of the
// HUD. Dial faces are drawn into textures at startup and redrawn when the scale changes (top speed,
// redline); only the needles move. Built from code like the rest of the HUD.
public class DriveGauges
{
    const float StartAngle = -135f;
    const float SweepAngle = 270f;
    const int TextureSize = 256;
    const float DialSize = 230f;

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
    readonly Dial tach = new Dial(), speedo = new Dial();
    readonly Text gearText, rpmText, speedText, surfaceText, statusText;
    Texture2D tachTexture, speedoTexture;

    public DriveGauges(Transform parent)
    {
        root = new GameObject("DriveGauges", typeof(RectTransform));
        root.transform.SetParent(parent, false);
        UIFactory.Stretch((RectTransform)root.transform);

        BuildDial(tach, "Tachometer", new Vector2(20f + DialSize * 0.5f, 70f + DialSize * 0.5f));
        BuildDial(speedo, "Speedometer", new Vector2(20f + DialSize * 1.5f + 10f, 70f + DialSize * 0.5f));

        gearText = UIFactory.Text("Gear", tach.root, 64, TextAnchor.MiddleCenter);
        gearText.fontStyle = FontStyle.Bold;
        UIFactory.PlaceCentered(gearText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -4f), new Vector2(120f, 80f));
        rpmText = UIFactory.Text("Rpm", tach.root, 17, TextAnchor.MiddleCenter);
        UIFactory.PlaceCentered(rpmText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -62f), new Vector2(150f, 24f));

        speedText = UIFactory.Text("Kmh", speedo.root, 52, TextAnchor.MiddleCenter);
        speedText.fontStyle = FontStyle.Bold;
        UIFactory.PlaceCentered(speedText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -4f), new Vector2(150f, 70f));
        var unit = UIFactory.Text("Unit", speedo.root, 17, TextAnchor.MiddleCenter);
        unit.text = "км/ч";
        UIFactory.PlaceCentered(unit.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -50f), new Vector2(100f, 24f));
        surfaceText = UIFactory.Text("Surface", speedo.root, 17, TextAnchor.MiddleCenter);
        UIFactory.PlaceCentered(surfaceText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -74f), new Vector2(150f, 24f));
        statusText = UIFactory.Text("Status", speedo.root, 20, TextAnchor.MiddleCenter);
        statusText.fontStyle = FontStyle.Bold;
        UIFactory.PlaceCentered(statusText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 38f), new Vector2(150f, 26f));
    }

    public void SetActive(bool on) => root.SetActive(on);

    void BuildDial(Dial d, string name, Vector2 center)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(root.transform, false);
        d.root = (RectTransform)go.transform;
        UIFactory.PlaceCentered(d.root, Vector2.zero, center, new Vector2(DialSize, DialSize));

        d.face = UIFactory.Image("Face", d.root, Color.white);
        UIFactory.Stretch(d.face.rectTransform);
        d.face.raycastTarget = false;

        var needleGo = UIFactory.Image("Needle", d.root, new Color(1f, 0.45f, 0.1f));
        needleGo.raycastTarget = false;
        d.needleImage = needleGo;
        d.needle = needleGo.rectTransform;
        d.needle.anchorMin = d.needle.anchorMax = new Vector2(0.5f, 0.5f);
        d.needle.pivot = new Vector2(0.5f, 0f);
        d.needle.sizeDelta = new Vector2(5f, DialSize * 0.40f);
        d.needle.anchoredPosition = Vector2.zero;
        var hub = UIFactory.Image("Hub", d.root, new Color(0.12f, 0.12f, 0.14f));
        hub.raycastTarget = false;
        UIFactory.PlaceCentered(hub.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16f, 16f));
        needleGo.transform.SetAsLastSibling();
    }

    // Draws the dial face: dark disc, rim, tick marks, red zone from 'redFrom' to 'max'.
    static Texture2D DrawFace(float max, float redFrom, float major, float minor, Texture2D reuse)
    {
        var tex = reuse != null ? reuse : new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var pixels = new Color[TextureSize * TextureSize];
        float c = (TextureSize - 1) * 0.5f;
        var disc = new Color(0.04f, 0.045f, 0.055f, 0.72f);
        var rim = new Color(0.55f, 0.57f, 0.6f, 0.95f);
        var tick = new Color(0.92f, 0.92f, 0.9f, 1f);
        var red = new Color(0.95f, 0.18f, 0.12f, 1f);
        for (int y = 0; y < TextureSize; y++)
        for (int x = 0; x < TextureSize; x++)
        {
            float dx = x - c, dy = y - c;
            float r = Mathf.Sqrt(dx * dx + dy * dy) / c;
            var col = new Color(0f, 0f, 0f, 0f);
            if (r <= 1f)
            {
                col = disc;
                if (r > 0.955f) col = rim;
                float ang = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;   // 0 = up, clockwise positive
                float t = (ang - StartAngle) / SweepAngle;
                if (t >= -0.002f && t <= 1.002f)
                {
                    float value = t * max;
                    if (r > 0.86f && r < 0.93f) col = value >= redFrom ? red : new Color(0.3f, 0.32f, 0.35f, 1f);
                    float degPerUnit = SweepAngle / max;
                    if (IsTick(value, major, degPerUnit, 1.1f) && r > 0.70f && r <= 0.93f) col = value >= redFrom ? red : tick;
                    else if (minor > 0f && IsTick(value, minor, degPerUnit, 0.7f) && r > 0.8f && r <= 0.93f) col = tick;
                }
            }
            pixels[y * TextureSize + x] = col;
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    // Within 'halfDeg' degrees of a multiple of 'step'.
    static bool IsTick(float value, float step, float degPerUnit, float halfDeg)
    {
        float nearest = Mathf.Round(value / step) * step;
        return Mathf.Abs(value - nearest) * degPerUnit < halfDeg;
    }

    void Rebuild(Dial d, ref Texture2D tex, float max, float redFrom, float major, float minor, System.Func<float, string> label)
    {
        if (d.Built && Mathf.Approximately(d.max, max) && Mathf.Approximately(d.redFrom, redFrom)) return;
        d.Built = true;
        d.max = max;
        d.redFrom = redFrom;
        d.major = major;
        d.minor = minor;
        tex = DrawFace(max, redFrom, major, minor, tex);
        d.face.sprite = Sprite.Create(tex, new Rect(0, 0, TextureSize, TextureSize), new Vector2(0.5f, 0.5f), 100f);

        foreach (var old in d.labels) if (old != null) Object.Destroy(old.gameObject);
        int count = Mathf.FloorToInt(max / major + 0.001f) + 1;
        d.labels = new Text[count];
        for (int i = 0; i < count; i++)
        {
            float value = i * major;
            float ang = (StartAngle + value / max * SweepAngle) * Mathf.Deg2Rad;
            var text = UIFactory.Text("Label", d.root, 17, TextAnchor.MiddleCenter);
            text.text = label(value);
            Vector2 pos = new Vector2(Mathf.Sin(ang), Mathf.Cos(ang)) * DialSize * 0.5f * 0.58f;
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

    public void Update(CarController car)
    {
        if (car == null) return;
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
        tach.needleImage.color = car.RevLimiter || rpm > redline - 300f ? new Color(1f, 0.15f, 0.1f) : new Color(1f, 0.6f, 0.15f);

        gearText.text = car.GearLabel;
        gearText.color = car.Shifting ? new Color(1f, 0.8f, 0.2f) : car.Gear < 0 ? new Color(1f, 0.55f, 0.45f) : Color.white;
        rpmText.text = $"{rpm:0} об/мин";
        speedText.text = car.SpeedKmh.ToString("0");

        // Rear wheels' surface, and a warning when the tyres are sliding.
        var surface = car.SurfaceUnder(2);
        surfaceText.text = SurfaceName(surface);
        float slide = Mathf.Max(Mathf.Abs(car.SlipSide(2)), Mathf.Abs(car.SlipSide(3)), Mathf.Abs(car.SlipSide(0)));
        float spin = Mathf.Max(Mathf.Abs(car.SlipForward(2)), Mathf.Abs(car.SlipForward(3)));
        if (car.Handbrake) statusText.text = "<color=#ff6050>РУЧНИК</color>";
        else if (slide > 0.45f && car.SpeedKmh > 8f) statusText.text = "<color=#ffb030>ЗАНОС</color>";
        else if (spin > 0.6f && car.Throttle > 0.3f) statusText.text = "<color=#ffb030>БУКСУЕТ</color>";
        else statusText.text = "";
    }
}
