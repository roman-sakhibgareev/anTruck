using System.Collections.Generic;
using UnityEngine;

public enum GroupKind { Anthill, Squad, Pack }

// Abstract "owner" of ants. population is the true number of ants in the group; the ones
// currently standing near a truck as GameObjects are listed in 'ants' and are part of
// that number, not extra. Killing a materialized ant lowers population; despawning one
// (trucks drove away) does not. Structures (anthills, construction sites) are damageable by id.
public abstract class AntGroup : IDamageable
{
    public int id;                     // stable entity id (EntityIds), kept in saves
    public Vector3 position;           // anchor on the ground: anthill centre / squad or pack position
    public int population;
    public bool aggro;                 // whole group is attacking a truck…
    public int targetTruckId;          // …this one
    public bool removed;
    public AnthillSystem system;
    public readonly List<AntManager.Ant> ants = new List<AntManager.Ant>();

    // Structure part (anthill or construction site) that the turret can shoot.
    public float health;
    public float maxHealth;
    public float radius;               // horizontal radius of the structure / area ants keep out of

    // Scratch values of the materializer, refreshed every frame.
    public float playerDistance;
    public int desired;

    public abstract GroupKind Kind { get; }
    public int Materialized => ants.Count;

    public int MaterializedOf(AntRoleType role)
    {
        int n = 0;
        for (int i = 0; i < ants.Count; i++) if (ants[i].Role == role) n++;
        return n;
    }

    // A materialized ant of this group was killed.
    public virtual void OnKilled(AntRoleType role) => population--;
    public virtual bool IsTraveling => false;    // ants walk in formation around the moving anchor
    public virtual bool IsStructure => false;    // can be shot by the turret
    public virtual Vector3 AimPoint => position + Vector3.up * 1.5f;
    // Structure hit volume is an ellipsoid: 'radius' wide, radius * HeightRatio tall.
    public virtual float HeightRatio => 0.6f;

    public int Id => id;
    public bool IsAlive => !removed && IsStructure;
    public void TakeDamage(float amount, int sourceId) => system.DamageStructure(this, amount, sourceId);
    public void Kill(int sourceId) => system.DamageStructure(this, health + 1f, sourceId);
}

public class Anthill : AntGroup
{
    public int level = 1;
    public float productionTimer;
    public float levelTimer;
    public float expansionTimer;
    public float packTimer;
    public AnthillView view;

    public override GroupKind Kind => GroupKind.Anthill;
    public override bool IsStructure => true;
    public override Vector3 AimPoint => position + Vector3.up * (radius * 0.3f);
}

// Expansion squad: walks to 'target', then builds an anthill there (construction site).
public class Squad : AntGroup
{
    public Anthill parent;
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

// Roaming pack: wanders from its anthill to another anthill and joins it.
public class Pack : AntGroup
{
    public Anthill destination;

    public override GroupKind Kind => GroupKind.Pack;
    public override bool IsTraveling => true;
}
