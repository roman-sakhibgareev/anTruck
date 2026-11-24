using UnityEngine;

[System.Serializable]
public class ColonyBossSave
{
    public int colonyId, kind, tier, raidId;
    public Vector3 home, position;
    public Quaternion rotation = Quaternion.identity;
    public float health;
    public float[] moduleHealth;
    public bool dead;
}
