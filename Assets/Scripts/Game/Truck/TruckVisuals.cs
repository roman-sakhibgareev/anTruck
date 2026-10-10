using UnityEngine;

// Shows the armor plates matching the installed armor part, and the placeholder tire look of the
// installed wheels. (Weapon models are built by TruckWeapons on the mount points.)
public class TruckVisuals : MonoBehaviour
{
    public GameObject lightArmor;
    public GameObject heavyArmor;

    public void Apply(TruckPart part)
    {
        if (part.slot == PartSlot.Wheels)
        {
            var tires = GetComponent<TireVisuals>();
            if (tires == null) tires = gameObject.AddComponent<TireVisuals>();
            tires.SetTier(part.tire != null ? part.tire.tier : 0);
            return;
        }
        if (part.slot != PartSlot.Armor) return;
        lightArmor.SetActive(part.visual == PartVisual.LightArmor);
        heavyArmor.SetActive(part.visual == PartVisual.HeavyArmor);
    }
}
