using UnityEngine;
using UnityEngine.InputSystem;

// O toggles health bars over damaged base walls, the gate and towers (only the hurt ones, within range of the camera).
public class StructureHpBars : MonoBehaviour
{
    const float MaxDistance = 140f;
    const float BarWidth = 64f, BarHeight = 8f;

    public static bool Visible;

    void Update()
    {
        var kb = Keyboard.current;
        var gm = GameManager.Instance;
        if (kb != null && kb.oKey.wasPressedThisFrame && (gm == null || !gm.IsPaused)) Visible = !Visible;
    }

    void OnGUI()
    {
        if (!Visible || Event.current.type != EventType.Repaint) return;
        var def = BaseDefense.Instance;
        var cam = Camera.main;
        if (def == null || cam == null) return;
        var tex = Texture2D.whiteTexture;
        Vector3 camPos = cam.transform.position;
        var list = def.Structures;
        for (int i = 0; i < list.Count; i++)
        {
            var s = list[i];
            if (s == null || s.destroyed || s.inactive || s.kind == StructureKind.Garage) continue;
            float f = s.Fraction;
            if (f >= 0.999f) continue;
            Vector3 world = s.center + Vector3.up * (s.height + 1.5f);
            if ((world - camPos).sqrMagnitude > MaxDistance * MaxDistance) continue;
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0f) continue;
            float x = sp.x - BarWidth * 0.5f, y = Screen.height - sp.y;
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.DrawTexture(new Rect(x - 1f, y - 1f, BarWidth + 2f, BarHeight + 2f), tex);
            GUI.color = Color.Lerp(new Color(0.85f, 0.15f, 0.1f), new Color(0.35f, 0.85f, 0.25f), f);
            GUI.DrawTexture(new Rect(x, y, BarWidth * Mathf.Clamp01(f), BarHeight), tex);
        }
        GUI.color = Color.white;
    }
}
