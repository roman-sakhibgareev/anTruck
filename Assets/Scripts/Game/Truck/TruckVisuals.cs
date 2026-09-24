using UnityEngine;

// Swaps the turret weapon model and armor plates to match installed parts.
public class TruckVisuals : MonoBehaviour
{
    public Turret turret;
    public GameObject cannon;
    public Transform[] cannonMuzzles;
    public GameObject machineGun;
    public Transform[] machineGunMuzzles;
    public GameObject lightArmor;
    public GameObject heavyArmor;

    public void Apply(TruckPart part)
    {
        switch (part.slot)
        {
            case PartSlot.Weapon:
                bool mg = part.visual == PartVisual.MachineGun;
                cannon.SetActive(!mg);
                machineGun.SetActive(mg);
                turret.SetWeapon(mg ? machineGun.transform : cannon.transform, mg ? machineGunMuzzles : cannonMuzzles);
                break;
            case PartSlot.Armor:
                lightArmor.SetActive(part.visual == PartVisual.LightArmor);
                heavyArmor.SetActive(part.visual == PartVisual.HeavyArmor);
                break;
        }
    }
}
