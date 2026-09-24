using UnityEngine;

// Shows the armor plates matching the installed armor part. (Weapon models are built by
// TruckWeapons on the mount points.)
public class TruckVisuals : MonoBehaviour
{
    public GameObject lightArmor;
    public GameObject heavyArmor;

    public void Apply(TruckPart part)
    {
        if (part.slot != PartSlot.Armor) return;
        lightArmor.SetActive(part.visual == PartVisual.LightArmor);
        heavyArmor.SetActive(part.visual == PartVisual.HeavyArmor);
    }
}
