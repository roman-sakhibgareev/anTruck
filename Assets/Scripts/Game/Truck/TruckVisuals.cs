using UnityEngine;

// Placeholder tire look of the installed wheels. Armor is drawn by TruckArmor (breakable plates fitted to each
// chassis, ARMOR_PLATES.md); the old scene-built plate sets stay hidden. (Weapon models are built by TruckWeapons.)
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
        if (lightArmor != null) lightArmor.SetActive(false);
        if (heavyArmor != null) heavyArmor.SetActive(false);
    }
}
