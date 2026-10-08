using System;
using UnityEngine;

// The player's truck can sit on any unlocked chassis (a Blender truck model). Every chassis is
// built into the scene once (TruckChassisBuilder) as a variant: model, body colliders, wheel
// layout, weapon platforms. Select() switches the active variant and retargets the wheel
// colliders, hull, weapon platforms and chassis stat bonuses.
public class TruckChassis : MonoBehaviour
{
    [Serializable]
    public class Variant
    {
        public string id;
        public GameObject model;
        public Transform collidersRoot;
        public Transform[] wheelMeshes = new Transform[4];     // FL, FR, RL, RR (null = driven only through extras)
        public CarController.ExtraWheel[] extras = new CarController.ExtraWheel[0];
        public Vector3[] colliderPositions = new Vector3[4];
        public float[] colliderRadius = new float[4];
        public TruckWeapons.MountSet[] mountSets = new TruckWeapons.MountSet[0];
        public float cabRoofHeight;
        public Vector3 hullCenter, hullSize;
    }

    public Variant[] variants = new Variant[0];
    [Tooltip("Armor plates are authored for the starting truck; they are scaled to the chassis.")]
    public Transform armorRoot;

    public string Current { get; private set; }

    // Model, body colliders, wheel layout and hull of a variant (safe in the editor).
    public void ApplyBody(Variant chosen)
    {
        foreach (var v in variants)
        {
            bool on = v == chosen;
            if (v.model != null) v.model.SetActive(on);
            if (v.collidersRoot != null) v.collidersRoot.gameObject.SetActive(on);
        }

        var car = GetComponent<CarController>();
        var wheels = new[] { car.frontLeft, car.frontRight, car.rearLeft, car.rearRight };
        for (int i = 0; i < 4; i++)
        {
            wheels[i].transform.localPosition = chosen.colliderPositions[i];
            wheels[i].radius = chosen.colliderRadius[i];
        }
        car.frontLeftMesh = chosen.wheelMeshes[0];
        car.frontRightMesh = chosen.wheelMeshes[1];
        car.rearLeftMesh = chosen.wheelMeshes[2];
        car.rearRightMesh = chosen.wheelMeshes[3];
        car.extraWheels = chosen.extras;

        var entity = GetComponent<TruckEntity>();
        if (entity != null)
        {
            entity.hullCenter = chosen.hullCenter;
            entity.hullSize = chosen.hullSize;
        }
    }

    public void Select(string id)
    {
        if (variants.Length == 0) return;
        if (string.IsNullOrEmpty(id)) id = TruckSpecs.StartingTruck;
        Variant chosen = variants[0];
        foreach (var v in variants)
            if (v.id == id) chosen = v;
        bool changed = Current != chosen.id;
        Current = chosen.id;
        var spec = TruckSpecs.Get(chosen.id);

        ApplyBody(chosen);
        // A garage preview does not touch the saved state (TruckLoadout.EndPreview puts the old one back).
        var previewLoadout = GetComponent<TruckLoadout>();
        if (previewLoadout == null || !previewLoadout.Previewing)
            GetComponent<TruckEntity>().State.modelId = chosen.id == TruckSpecs.StartingTruck ? null : chosen.id;

        if (armorRoot != null)
        {
            var start = TruckSpecs.All[0];
            var scale = new Vector3(spec.halfWidth / start.halfWidth, spec.height / start.height, spec.Length / start.Length);
            armorRoot.localScale = scale;
            armorRoot.localPosition = new Vector3(0f, 0f, (spec.zFront + spec.zRear) * 0.5f - (start.zFront + start.zRear) * 0.5f * scale.z);
        }

        GetComponent<TruckStats>().SetModifiers(TruckSpecs.ChassisSource, spec.Modifiers());
        GetComponent<TruckWeapons>().SetChassis(chosen.mountSets, chosen.collidersRoot, chosen.cabRoofHeight);
        var loadout = GetComponent<TruckLoadout>();
        if (loadout != null && loadout.weapons != null) loadout.RefitMounts();

        // A longer truck would start inside the ground: drop it from a little higher.
        var body = GetComponent<Rigidbody>();
        if (changed && Application.isPlaying && body != null && !body.isKinematic)
        {
            body.position += Vector3.up * 0.4f;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
    }
}
