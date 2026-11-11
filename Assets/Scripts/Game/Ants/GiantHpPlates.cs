using UnityEngine;

// Health plates over giant ants (Brute / Titan / Horror): name, bar and numbers, drawn with OnGUI for the few giants
// near the camera. Can be switched off in the graphics settings (GameSettings.GiantHpPlates).
public class GiantHpPlates : MonoBehaviour
{
    const float MaxDistance = 320f;
    const float BarWidth = 150f, BarHeight = 12f;
    static GUIStyle style;

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || !GameSettings.GiantHpPlates) return;
        var ants = AntManager.Instance;
        var cam = Camera.main;
        var game = GameManager.Instance;
        if (ants == null || cam == null || game == null || !game.IsStarted) return;
        if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 14, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
        var tex = Texture2D.whiteTexture;
        Vector3 camPos = cam.transform.position;
        var list = ants.Alive;
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            if (a == null || !a.alive || a.role == null || !a.role.IsGiant || a.maxHealth <= 0f) continue;
            if ((a.position - camPos).sqrMagnitude > MaxDistance * MaxDistance) continue;
            float top = a.position.y + 6f;
            if (a.renderers != null && a.renderers.Length > 0 && a.renderers[0] != null) top = Mathf.Max(top, a.renderers[0].bounds.max.y);
            Vector3 sp = cam.WorldToScreenPoint(new Vector3(a.position.x, top + 1.5f, a.position.z));
            if (sp.z <= 0f) continue;
            float f = Mathf.Clamp01(a.health / a.maxHealth);
            float x = sp.x - BarWidth * 0.5f, y = Screen.height - sp.y;
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.DrawTexture(new Rect(x - 2f, y - 2f, BarWidth + 4f, BarHeight + 4f), tex);
            GUI.color = Color.Lerp(new Color(0.85f, 0.15f, 0.1f), new Color(0.9f, 0.75f, 0.2f), f);
            GUI.DrawTexture(new Rect(x, y, BarWidth * f, BarHeight), tex);
            GUI.color = Color.white;
            GUI.Label(new Rect(x - 40f, y - 22f, BarWidth + 80f, 20f), $"{Name(a.role.type)}  {Mathf.CeilToInt(a.health)} / {Mathf.CeilToInt(a.maxHealth)}", style);
        }
        GUI.color = Color.white;
    }

    static string Name(AntRoleType t) => t == AntRoleType.Giant ? "Громила" : t == AntRoleType.GiantTitan ? "Титан" : "Ужас";
}
