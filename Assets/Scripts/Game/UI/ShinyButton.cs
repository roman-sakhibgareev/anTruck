using System;
using UnityEngine;
using UnityEngine.UI;

// Eye-catching button: gold pulse, gentle size throb and a white glint sweeping across (used for the garage slot machine).
public class ShinyButton : MonoBehaviour
{
    Image image;
    RectTransform rt, glint;
    Text label;
    Func<string> labelProvider;
    float nextLabel;
    static readonly Color Gold = new Color(1f, 0.78f, 0.15f, 1f), Bright = new Color(1f, 0.95f, 0.55f, 1f);

    public void Init(Text text, Func<string> provider)
    {
        label = text;
        labelProvider = provider;
        image = GetComponent<Image>();
        rt = (RectTransform)transform;
        // Clipped strip holding the glint so it never leaves the button.
        var clip = new GameObject("GlintClip", typeof(RectTransform), typeof(RectMask2D));
        clip.transform.SetParent(transform, false);
        var crt = (RectTransform)clip.transform;
        crt.anchorMin = Vector2.zero; crt.anchorMax = Vector2.one; crt.offsetMin = crt.offsetMax = Vector2.zero;
        var g = new GameObject("Glint", typeof(RectTransform), typeof(Image));
        g.transform.SetParent(clip.transform, false);
        var gi = g.GetComponent<Image>();
        gi.color = new Color(1f, 1f, 1f, 0.55f);
        gi.raycastTarget = false;
        glint = (RectTransform)g.transform;
        glint.anchorMin = new Vector2(0f, 0f); glint.anchorMax = new Vector2(0f, 1f);
        glint.pivot = new Vector2(0.5f, 0.5f);
        glint.sizeDelta = new Vector2(34f, 40f);
        glint.localRotation = Quaternion.Euler(0f, 0f, 18f);
        label.transform.SetAsLastSibling();
        Refresh();
    }

    void Refresh()
    {
        if (label != null && labelProvider != null) label.text = labelProvider();
    }

    void Update()
    {
        if (image == null) return;
        float t = Time.unscaledTime;
        image.color = Color.Lerp(Gold, Bright, 0.5f + 0.5f * Mathf.Sin(t * 4f));
        rt.localScale = Vector3.one * (1f + 0.025f * Mathf.Sin(t * 4f));
        // A glint pass every ~2.2 s.
        float p = Mathf.Repeat(t, 2.2f) / 0.8f;
        float w = rt.rect.width;
        glint.anchoredPosition = new Vector2(Mathf.Lerp(-40f, w + 40f, Mathf.Clamp01(p)), 0f);
        glint.sizeDelta = new Vector2(34f, rt.rect.height * 1.6f);
        if (t >= nextLabel) { nextLabel = t + 0.5f; Refresh(); }
    }
}
