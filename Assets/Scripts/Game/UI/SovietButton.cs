using UnityEngine;
using UnityEngine.EventSystems;

// Tactile feel for the Soviet-style buttons: the label sinks a few pixels while the button is
// held, and cards can swell slightly under the cursor. Runs on unscaled time (paused menus).
public class SovietButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerEnterHandler
{
    public RectTransform label;
    public float hoverScale = 1f;
    public float pressDepth = 3f;

    Vector2 labelMin, labelMax;
    bool captured, pressed, hovered;
    float scale = 1f;

    void Capture()
    {
        if (captured || label == null) return;
        captured = true;
        labelMin = label.offsetMin;
        labelMax = label.offsetMax;
    }

    void SetPressed(bool value)
    {
        Capture();
        if (label == null || pressed == value) return;
        pressed = value;
        var shift = value ? new Vector2(0f, -pressDepth) : Vector2.zero;
        label.offsetMin = labelMin + shift;
        label.offsetMax = labelMax + shift;
    }

    public void OnPointerDown(PointerEventData e) => SetPressed(true);
    public void OnPointerUp(PointerEventData e) => SetPressed(false);
    public void OnPointerExit(PointerEventData e) { SetPressed(false); hovered = false; }
    public void OnPointerEnter(PointerEventData e) => hovered = true;

    void OnDisable()
    {
        SetPressed(false);
        hovered = false;
        scale = 1f;
        transform.localScale = Vector3.one;
    }

    void Update()
    {
        if (hoverScale == 1f) return;
        scale = Mathf.MoveTowards(scale, hovered ? hoverScale : 1f, Time.unscaledDeltaTime * 0.6f);
        transform.localScale = new Vector3(scale, scale, 1f);
    }
}
