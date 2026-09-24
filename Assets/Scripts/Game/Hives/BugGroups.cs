using System.Collections.Generic;
using UnityEngine;

public enum GroupKind { Hive, Squad, Pack }

// Abstract "owner" of bugs. population is the true number of bugs in the group; the ones
// currently standing near a truck as GameObjects are listed in 'bugs' and are part of
// that number, not extra. Killing a materialized bug lowers population; despawning one
// (trucks drove away) does not. Structures (hives, construction sites) are damageable by id.
public abstract class BugGroup : IDamageable
{
    public int id;                     // stable entity id (EntityIds), kept in saves
    public Vector3 position;           // anchor on the ground: hive centre / squad or pack position
    public int population;
    public bool aggro;                 // whole group is attacking a truck…
    public int targetTruckId;          // …this one
    public bool removed;
    public HiveSystem system;
    public readonly List<BugManager.Bug> bugs = new List<BugManager.Bug>();

    // Structure part (hive or construction site) that the turret can shoot.
    public float health;
    public float maxHealth;
    public float radius;               // horizontal radius of the structure / area bugs keep out of

    // Scratch values of the materializer, refreshed every frame.
    public float playerDistance;
    public int desired;

    public abstract GroupKind Kind { get; }
    public int Materialized => bugs.Count;
    public virtual bool IsTraveling => false;    // bugs walk in formation around the moving anchor
    public virtual bool IsStructure => false;    // can be shot by the turret
    public virtual Vector3 AimPoint => position + Vector3.up * 1.5f;
    // Structure hit volume is an ellipsoid: 'radius' wide, radius * HeightRatio tall.
    public virtual float HeightRatio => 0.6f;

    public int Id => id;
    public bool IsAlive => !removed && IsStructure;
    public void TakeDamage(float amount, int sourceId) => system.DamageStructure(this, amount, sourceId);
    public void Kill(int sourceId) => system.DamageStructure(this, health + 1f, sourceId);
}

public class Hive : BugGroup
{
    public int level = 1;
    public float productionTimer;
    public float levelTimer;
    public float expansionTimer;
    public float packTimer;
    public HiveView view;

    public override GroupKind Kind => GroupKind.Hive;
    public override bool IsStructure => true;
    public override Vector3 AimPoint => position + Vector3.up * (radius * 0.3f);
}

// Expansion squad: walks to 'target', then builds a hive there (construction site).
public class Squad : BugGroup
{
    public Hive parent;
    public Vector3 target;
    public bool building;
    public float buildTimer;
    public SiteView view;

    public override GroupKind Kind => GroupKind.Squad;
    public override bool IsTraveling => !building;
    public override bool IsStructure => building;
    public override Vector3 AimPoint => position + Vector3.up * 0.3f;
    public override float HeightRatio => 0.15f;
}

// Roaming pack: wanders from its hive to another hive and joins it.
public class Pack : BugGroup
{
    public Hive destination;

    public override GroupKind Kind => GroupKind.Pack;
    public override bool IsTraveling => true;
}
