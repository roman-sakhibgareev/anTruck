using UnityEngine;

// Marker: this renderer is hidden on purpose (e.g. the model's own track mesh, replaced by the procedural tracks).
// GameManager.SetTruckActive turns every truck renderer back on, and must skip these.
public class KeepHidden : MonoBehaviour
{
    public static void Hide(Renderer r)
    {
        r.enabled = false;
        if (r.GetComponent<KeepHidden>() == null) r.gameObject.AddComponent<KeepHidden>();
    }
}
