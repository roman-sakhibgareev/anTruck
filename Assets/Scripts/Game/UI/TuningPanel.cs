using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// F3: sliders for everything in DriveTuning, live while driving. "Зафиксировать" (lock in) saves the
// values into Assets/Resources/DriveTuning.asset (editor); "Вернуть" goes back to the last locked set.
// Built lazily on first use, installs itself.
public class TuningPanel : MonoBehaviour
{
    public static bool Visible { get; private set; }

    class Row
    {
        public Slider slider;
        public Text label;
        public Func<float> get;
        public string title, format;
    }

    readonly List<Row> rows = new List<Row>();
    GameObject panel;
    Text telemetry, status;
    bool built;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (FindAnyObjectByType<TuningPanel>() != null) return;
        var go = new GameObject("TuningPanel");
        DontDestroyOnLoad(go);
        go.AddComponent<TuningPanel>();
    }

    void OnDestroy() => Visible = false;

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && DevMode.Enabled && kb.f3Key.wasPressedThisFrame)
        {
            if (!built) Build();
            Visible = !Visible;
            panel.SetActive(Visible);
            if (Visible) Refresh();
        }
        if (!Visible) return;

        var game = GameManager.Instance;
        var car = game != null && game.LocalTruck != null ? game.LocalTruck.Car : null;
        if (car != null)
        {
            telemetry.text = car.Report() + $"\nTracks: {TyreTracks.QuadCount} quads in {TyreTracks.CellCount} cells";
            var t = DriveTuning.Instance;
            foreach (var r in rows) r.label.text = $"{r.title}: <b>{string.Format(r.format, r.get())}</b>";
        }
    }

    void Refresh()
    {
        foreach (var r in rows) r.slider.SetValueWithoutNotify(r.get());
    }

    void Build()
    {
        built = true;
        var root = UIFactory.Canvas("TuningCanvas", transform, 3, true);
        panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(root, false);
        var rt = (RectTransform)panel.transform;
        UIFactory.Place(rt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-1500f, -1040f), new Vector2(-16f, -16f));
        panel.GetComponent<Image>().color = new Color(0.04f, 0.05f, 0.07f, 0.88f);

        var title = UIFactory.Text("Title", panel.transform, 26, TextAnchor.UpperLeft);
        title.text = "<b>НАСТРОЙКА ЕЗДЫ (F3)</b>   ползунки действуют сразу";
        UIFactory.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -44f), new Vector2(-16f, -8f));

        telemetry = UIFactory.Text("Telemetry", panel.transform, 19, TextAnchor.UpperLeft);
        UIFactory.Place(telemetry.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -96f), new Vector2(-16f, -46f));
        telemetry.color = new Color(0.7f, 0.9f, 1f);

        var t = DriveTuning.Instance;
        float colW = 480f;
        int col = 0;
        float y = -110f;
        void Header(string name)
        {
            var h = UIFactory.Text("H", panel.transform, 20, TextAnchor.LowerLeft);
            h.text = $"<color=#ffcc55><b>{name}</b></color>";
            UIFactory.Place(h.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f + col * colW, y - 26f), new Vector2(16f + col * colW + 440f, y));
            y -= 30f;
        }
        void Add(string name, Func<float> get, Action<float> set, float min, float max, string format = "{0:0.##}")
        {
            var label = UIFactory.Text("L", panel.transform, 18, TextAnchor.MiddleLeft);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIFactory.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f + col * colW, y - 22f), new Vector2(16f + col * colW + 440f, y));
            var slider = MakeSlider(panel.transform, new Vector2(16f + col * colW, y - 40f), 440f, min, max);
            slider.SetValueWithoutNotify(get());
            slider.onValueChanged.AddListener(v => set(v));
            rows.Add(new Row { slider = slider, label = label, get = get, title = name, format = format });
            y -= 46f;
        }
        void NextColumn()
        {
            col++;
            y = -110f;
        }

        Header("Двигатель и коробка");
        Add("Макс. скорость ×", () => t.topSpeedScale, v => t.topSpeedScale = v, 0.4f, 2.5f);
        Add("Мощность двигателя ×", () => t.enginePowerScale, v => t.enginePowerScale = v, 0.3f, 3f);
        Add("Обороты отсечки", () => t.redlineRpm, v => t.redlineRpm = v, 2500f, 6500f, "{0:0}");
        Add("Вверх: лёгкий газ, об/мин", () => t.upshiftRpmLight, v => t.upshiftRpmLight = v, 1500f, 4500f, "{0:0}");
        Add("Вверх: газ в пол, об/мин", () => t.upshiftRpmFull, v => t.upshiftRpmFull = v, 2000f, 6000f, "{0:0}");
        Add("Вниз, об/мин", () => t.downshiftRpm, v => t.downshiftRpm = v, 900f, 2500f, "{0:0}");
        Add("Время переключения, с", () => t.shiftTime, v => t.shiftTime = v, 0.05f, 1.5f);
        Add("Маховик (низшие передачи) ×", () => t.engineInertia, v => t.engineInertia = v, 0f, 3f);
        Add("Торможение двигателем", () => t.engineBrake, v => t.engineBrake = v, 0f, 600f, "{0:0}");
        Add("Сопротивление воздуха", () => t.airDrag, v => t.airDrag = v, 0f, 8f);
        Header("Педали и руль");
        Add("Газ: нажатие, 1/с", () => t.throttleRise, v => t.throttleRise = v, 0.5f, 12f);
        Add("Газ: отпускание, 1/с", () => t.throttleFall, v => t.throttleFall = v, 0.5f, 12f);
        Add("Тормоз: нажатие, 1/с", () => t.brakeRise, v => t.brakeRise = v, 0.5f, 12f);
        Add("Инерция мотора, об/мин в с", () => t.revRate, v => t.revRate = v, 800f, 9000f, "{0:0}");
        Add("Руль: нажатие, 1/с", () => t.steerInputRise, v => t.steerInputRise = v, 0.5f, 12f);
        NextColumn();
        Header("Руль");
        Add("Угол поворота, °", () => t.maxSteerAngle, v => t.maxSteerAngle = v, 10f, 45f, "{0:0}");
        Add("Скорость руля, °/с", () => t.steerRate, v => t.steerRate = v, 20f, 200f, "{0:0}");
        Add("Возврат руля, °/с", () => t.steerReturnRate, v => t.steerReturnRate = v, 30f, 300f, "{0:0}");
        Add("Руль на макс. скорости", () => t.highSpeedSteerFraction, v => t.highSpeedSteerFraction = v, 0.1f, 1f);
        Header("Устойчивость");
        Add("Руль по сцеплению (боковое g)", () => t.steerLateralG, v => t.steerLateralG = v, 0.3f, 1.5f);
        Add("Мин. угол руля, доля", () => t.minLockFraction, v => t.minLockFraction = v, 0.1f, 1f);
        Add("Стабилизатор, сила", () => t.stabilityStrength, v => t.stabilityStrength = v, 0f, 3f);
        Add("Угол сноса, °", () => t.slipAngleLimitDeg, v => t.slipAngleLimitDeg = v, 4f, 35f, "{0:0}");
        Add("Макс. скорость вращения, рад/с", () => t.maxYawRate, v => t.maxYawRate = v, 1f, 5f);
        Header("Вес");
        Add("Масса грузовика ×", () => t.massScale, v => t.massScale = v, 0.4f, 2.5f);
        Add("Центр масс, высота", () => t.centerOfMassY, v => t.centerOfMassY = v, -1.6f, 0f);

        Header("Шины и тормоза");
        Add("Сцепление вперёд", () => t.gripForward, v => t.gripForward = v, 0.3f, 2f);
        Add("Сцепление боковое", () => t.gripSideways, v => t.gripSideways = v, 0.3f, 2f);
        Add("Задняя ось (боковое)", () => t.rearSideGripBias, v => t.rearSideGripBias = v, 0.4f, 1.4f);
        Add("Ручник: боковое сцепление зад", () => t.handbrakeRearGrip, v => t.handbrakeRearGrip = v, 0.1f, 1f);
        Add("Антибуксовка", () => t.tractionControl, v => t.tractionControl = v, 0f, 1f);
        Add("Тормоз, Нм", () => t.brakeTorque, v => t.brakeTorque = v, 500f, 8000f, "{0:0}");
        Add("Ручник, Нм", () => t.handbrakeTorque, v => t.handbrakeTorque = v, 1000f, 12000f, "{0:0}");
        NextColumn();
        Header("Покрытия: сцепление");
        Add("Дорога", () => t.gripRoad, v => t.gripRoad = v, 0.2f, 1.5f);
        Add("Грунт", () => t.gripDirt, v => t.gripDirt = v, 0.2f, 1.5f);
        Add("Трава", () => t.gripGrass, v => t.gripGrass = v, 0.2f, 1.5f);
        Add("Поле", () => t.gripField, v => t.gripField = v, 0.2f, 1.5f);
        Header("Покрытия: сопротивление качению");
        Add("Дорога ", () => t.rollRoad, v => t.rollRoad = v, 0f, 0.15f, "{0:0.000}");
        Add("Грунт ", () => t.rollDirt, v => t.rollDirt = v, 0f, 0.15f, "{0:0.000}");
        Add("Трава ", () => t.rollGrass, v => t.rollGrass = v, 0f, 0.15f, "{0:0.000}");
        Add("Поле ", () => t.rollField, v => t.rollField = v, 0f, 0.15f, "{0:0.000}");
        Header("Прицепы (опыт)");
        Add("Масса прицепов ×", () => t.trailerMassScale, v => t.trailerMassScale = v, 0.3f, 4f);
        Add("Сопротивление прицепов ×", () => t.trailerDragScale, v => t.trailerDragScale = v, 0f, 4f);
        Add("Потеря руля на прицеп", () => t.trailerSteerPenalty, v => t.trailerSteerPenalty = v, 0f, 0.3f);
        Add("Макс. угол прицепа, °", () => t.trailerMaxAngle, v => t.trailerMaxAngle = v, 30f, 90f, "{0:0}");

        // Buttons along the bottom.
        float bx = 16f;
        void Button(string text, Action action, float width)
        {
            var b = UIFactory.Button("B", panel.transform, action, out var label, 21);
            label.text = text;
            UIFactory.Place((RectTransform)b.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(bx, 14f), new Vector2(bx + width, 58f));
            bx += width + 10f;
        }
        Button("ЗАФИКСИРОВАТЬ", () => { status.text = DriveTuning.Instance.LockIn(); }, 230f);
        Button("Вернуть зафиксированное", () => { DriveTuning.Instance.Revert(); Refresh(); status.text = "Возвращено последнее зафиксированное"; }, 290f);
        Button("Следы: вкл/выкл", () => { TyreTracks.Enabled = !TyreTracks.Enabled; status.text = TyreTracks.Enabled ? "Следы включены" : "Следы выключены"; }, 210f);
        Button("Стереть следы", TyreTracks.Clear, 190f);
        // Second row: sharing settings with whoever is tuning the game.
        bx = 16f;
        void Button2(string text, Action action, float width)
        {
            var b = UIFactory.Button("B", panel.transform, action, out var label, 21);
            label.text = text;
            UIFactory.Place((RectTransform)b.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(bx, 66f), new Vector2(bx + width, 110f));
            bx += width + 10f;
        }
        Button2("ЭКСПОРТ (в буфер)", () =>
        {
            var game = GameManager.Instance;
            string name = game != null && game.LocalTruck != null ? game.LocalTruck.Car.ModelName : "?";
            status.text = DriveTuning.Instance.Export(name);
        }, 270f);
        Button2("ИМПОРТ (из буфера)", () =>
        {
            bool ok = DriveTuning.Instance.Import(GUIUtility.systemCopyBuffer);
            Refresh();
            status.text = ok ? "Настройки загружены из буфера (ползунки обновлены)" : "В буфере нет настроек";
        }, 270f);
        Button2("СБРОС К УМОЛЧАНИЯМ", () =>
        {
            bool ok = DriveTuning.Instance.ResetToDefaults();
            Refresh();
            status.text = ok ? "Заводские настройки (файл только для чтения). «Зафиксировать» их не меняет, пока вы сами не зафиксируете" : "Файл умолчаний не найден";
        }, 290f);
        status = UIFactory.Text("Status", panel.transform, 18, TextAnchor.LowerLeft);
        status.horizontalOverflow = HorizontalWrapMode.Wrap;
        UIFactory.Place(status.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(500f, 118f), new Vector2(-16f, 190f));
        status.color = new Color(0.6f, 1f, 0.6f);

        panel.SetActive(false);
    }

    static Slider MakeSlider(Transform parent, Vector2 topLeft, float width, float min, float max)
    {
        var go = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        UIFactory.Place(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(topLeft.x, topLeft.y), new Vector2(topLeft.x + width, topLeft.y + 18f));

        var hit = UIFactory.Image("Hit", go.transform, new Color(0f, 0f, 0f, 0f));
        UIFactory.Place(hit.rectTransform, Vector2.zero, Vector2.one, new Vector2(-4f, -6f), new Vector2(4f, 6f));
        var bg = UIFactory.Image("Background", go.transform, new Color(0.18f, 0.2f, 0.25f, 1f));
        UIFactory.Place(bg.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -4f), new Vector2(0f, 4f));

        var fillArea = new GameObject("Fill Area", typeof(RectTransform));
        fillArea.transform.SetParent(go.transform, false);
        UIFactory.Place((RectTransform)fillArea.transform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -4f), new Vector2(0f, 4f));
        var fill = UIFactory.Image("Fill", fillArea.transform, new Color(0.9f, 0.55f, 0.15f, 1f));
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = new Vector2(0f, 1f);
        fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;

        var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleArea.transform.SetParent(go.transform, false);
        UIFactory.Place((RectTransform)handleArea.transform, Vector2.zero, Vector2.one, new Vector2(9f, 0f), new Vector2(-9f, 0f));
        var handle = UIFactory.Image("Handle", handleArea.transform, new Color(0.95f, 0.95f, 0.95f, 1f));
        handle.rectTransform.sizeDelta = new Vector2(18f, 0f);
        handle.rectTransform.anchorMin = new Vector2(0f, 0f);
        handle.rectTransform.anchorMax = new Vector2(0f, 1f);

        var slider = go.GetComponent<Slider>();
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = min;
        slider.maxValue = max;
        return slider;
    }
}
