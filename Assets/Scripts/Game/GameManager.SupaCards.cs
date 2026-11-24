using System.Collections.Generic;
using UnityEngine;

public partial class GameManager
{
    bool TryStartLastConvoy(TruckEntity truck, TruckWreck wreck)
    {
        var state = truck.State;
        if (state.supa55 != TruckSupaCards.LastConvoy || state.convoyUsed || state.convoyEscaping
            || truck.PlayerId == 0 || IsDefeated || truck.Chassis == null) return false;
        if (truck == localTruck) { garage.Close(); upgrades.ResetPending(); Streak.Reset(); }
        Stats.deaths++;
        Stats.longestLife = Mathf.Max(Stats.longestLife, state.lifetime);
        Stats.bestLevel = Mathf.Max(Stats.bestLevel, state.level);
        ConvoyCoverFire.Create(truck, wreck);
        int level = state.level, xp = state.xp, cargo = state.cargo;
        var cards = (CardPick[])state.cards.Clone(); var counts = (int[])state.cardLevels.Clone();
        var position = truck.transform.position;
        Vector3 forward = Vector3.ProjectOnPlane(truck.transform.forward, Vector3.up);
        var rotation = Quaternion.LookRotation(forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward);
        truck.Loadout.LoseInstalledWeapons(new List<string>(), new List<string>());
        if (truck.Ammo != null) truck.Ammo.OnDeath();
        WeaponOptics.OnDeath(state, truck.Loadout);
        ResetTruck(truck);
        state.level = level; state.xp = xp; state.cards = cards; state.cardLevels = counts; state.cargo = cargo;
        state.convoyEscaping = true; state.convoyUsed = true;
        truck.Chassis.Select(SupaCardModels.EscapeId);
        state.parkedTrucks = null; // the destroyed loadout must never be parked by Select/RefitMounts
        state.weapons = new string[0];
        truck.Stats.RefreshCards(); truck.ClearStatus(); truck.Health.Revive();
        truck.Health.ProtectEscapeLaunch();
        Vector3 landing = EscapeSpawnPosition(position, rotation);
        Vector3 launch = position + Vector3.up * 3f;
        truck.transform.SetPositionAndRotation(launch, rotation);
        truck.Body.position = truck.transform.position; truck.Body.rotation = rotation;
        SetTruckActive(truck, true); truck.Weapons.SetFiring(false);
        const float flightSeconds = 2f;
        truck.Body.linearVelocity = (landing - launch - Physics.gravity * (0.5f * flightSeconds * flightSeconds)) / flightSeconds;
        truck.Body.angularVelocity = Vector3.zero;
        if (truck.Fuel != null) truck.Fuel.Fill();
        ui.ShowToast("Последний конвой: спасайтесь в ангар!", 8f);
        Save();
        return true;
    }

    Vector3 EscapeSpawnPosition(Vector3 origin, Quaternion rotation)
    {
        Vector3 candidate = origin + Vector3.up;
        float heading = Random.Range(0f, 360f);
        for (int i = 0; i < 12; i++)
        {
            float angle = heading + i * 137.5f;
            float distance = Random.Range(8f, 16f);
            candidate = origin + rotation * Quaternion.Euler(0f, angle, 0f) * Vector3.right * distance;
            candidate.y = (ants != null ? ants.GroundHeight(candidate) : origin.y) + 0.7f;
            if (!Physics.CheckBox(candidate + Vector3.up * 0.85f, new Vector3(0.85f, 0.55f, 1.55f), rotation, ~0, QueryTriggerInteraction.Ignore)) break;
        }
        return candidate;
    }

    public void CompleteLastConvoy(TruckEntity truck)
    {
        if (!truck.State.convoyEscaping || !truck.IsAlive || !truck.InGarage) return;
        truck.State.convoyEscaping = false;
        truck.Loadout.SelectChassisForRestore(truck.Chassis, TruckSpecs.StartingTruck);
        truck.State.parkedTrucks = null;
        truck.Loadout.ResetToDefaults(); truck.State.convoyUsed = false;
        truck.Stats.RefreshCards(); truck.Health.Revive();
        truck.Weapons.SetFiring(true);
        ui.ShowToast("Конвой спасён: опыт, карты и биомасса сохранены.", 6f);
        Save();
    }
}

// Detached copies of the lost guns use a fixed stat snapshot, not the emergency vehicle's loadout.
public class ConvoyCoverFire : MonoBehaviour
{
    float left = 12f;
    class Snapshot : IWeaponStats
    {
        public float Damage { get; set; }
        public float FireRate { get; set; }
        public float Range { get; set; }
        public float Spread { get; set; }
        public float TurnSpeed { get; set; }
        public float ReloadSpeed { get; set; }
        public float MagazineFactor { get; set; }
        public Snapshot(IWeaponStats s)
        { Damage = s.Damage; FireRate = s.FireRate; Range = s.Range; Spread = s.Spread; TurnSpeed = s.TurnSpeed; ReloadSpeed = s.ReloadSpeed; MagazineFactor = s.MagazineFactor; }
    }
    public static void Create(TruckEntity truck, TruckWreck wreck)
    {
        if (wreck == null) return;
        var root = new GameObject("LastConvoyCoverFire"); root.transform.SetParent(wreck.transform, false);
        root.AddComponent<ConvoyCoverFire>();
        for (int i = 0; i < truck.Weapons.MountCount; i++)
        {
            var slot = truck.Weapons.GetSlot(i);
            if (slot.root == null || slot.controller == null || slot.controller.Stats == null) continue;
            var copy = Object.Instantiate(slot.root, root.transform);
            copy.transform.SetPositionAndRotation(slot.root.transform.position, slot.root.transform.rotation);
            foreach (var c in copy.GetComponentsInChildren<Collider>()) c.enabled = false;
            foreach (var gun in copy.GetComponentsInChildren<WeaponController>())
            { gun.Stats = new Snapshot(slot.controller.Stats); gun.truckWeapon = false; gun.enabled = true; }
        }
    }
    void Update()
    {
        left -= Time.deltaTime;
        if (left <= 0f) Destroy(gameObject);
    }
}
