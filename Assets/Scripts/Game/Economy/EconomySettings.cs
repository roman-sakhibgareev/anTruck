using UnityEngine;

// Biomass drops, pickups and base services. Part prices live on the TruckPart assets.
[CreateAssetMenu(menuName = "Truck Prototype/Economy Settings", fileName = "EconomySettings")]
public class EconomySettings : ScriptableObject
{
    [Header("Biomass drops")]
    [Tooltip("A big drop is split into at most this many pickups.")]
    public int maxPickupsPerDrop = 10;
    [Tooltip("Biomass dropped per kill = role biomass x this.")]
    public float biomassDropMultiplier = 4f;
    [Tooltip("XP dropped per kill = role xp x this.")]
    public float xpDropMultiplier = 2f;

    [Header("Pickups")]
    [Tooltip("Pickups closer than this to the truck fly into the cargo bed.")]
    public float pickupRadius = 12f;
    [Tooltip("Seconds a pickup lies on the ground before disappearing.")]
    public float pickupLifetime = 1800f;   // 1.5 game days (day = 20 min)
    public float attractSpeed = 12f;

    [Header("Base")]
    [Tooltip("Seconds to repair from zero to full health while inside the base.")]
    public float repairTime = 5f;
}
