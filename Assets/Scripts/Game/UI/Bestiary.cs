using UnityEngine;

// Bestiary: what the player has met. Discovery flags live in PlayerPrefs (one profile for all save slots, so the
// main menu can show them without picking a slot). BestiaryScreen shows only discovered entries (BESTIARY.md).
public static class Bestiary
{
    const string RolesKey = "bestiary.roles", AffixKey = "bestiary.affix", TierKey = "bestiary.tier",
        HillKey = "bestiary.hills", HiveKey = "bestiary.hives", EliteKey = "bestiary.elite";

    public static int Roles => PlayerPrefs.GetInt(RolesKey, 0);
    public static int Affixes => PlayerPrefs.GetInt(AffixKey, 0);
    public static int MaxTier => PlayerPrefs.GetInt(TierKey, 0);
    public static int HillMask => PlayerPrefs.GetInt(HillKey, 0);   // bit n = a level n+1 anthill seen
    public static int HiveMask => PlayerPrefs.GetInt(HiveKey, 0);   // bit n = a mega hive of variant n seen
    public static bool Any => Roles != 0 || HillMask != 0;

    public static bool SeenRole(AntRoleType r) => (Roles & (1 << (int)r)) != 0;
    public static bool SeenAffix(EliteAffix a) => (Affixes & (int)a) != 0;
    public static bool SeenHill(int level) => level >= 1 && (HillMask & (1 << (level - 1))) != 0;
    public static bool SeenHive(int variant) => (HiveMask & (1 << variant)) != 0;

    static void Or(string key, int bits)
    {
        int old = PlayerPrefs.GetInt(key, 0);
        if ((old | bits) != old) PlayerPrefs.SetInt(key, old | bits);
    }

    public static void Reset()
    {
        foreach (var k in new[] { RolesKey, AffixKey, TierKey, HillKey, HiveKey, EliteKey }) PlayerPrefs.DeleteKey(k);
    }

    // One scan of what is near the camera. Cheap: called twice a second.
    public static void Scan(GameManager game)
    {
        if (game == null || game.ants == null) return;
        var cam = Camera.main;
        Vector3 eye = cam != null ? cam.transform.position : (game.LocalTruck != null ? game.LocalTruck.transform.position : Vector3.zero);
        int roles = Roles, affixes = Affixes, tier = MaxTier, newRoles = 0, newAffixes = 0;
        var list = game.ants.Alive;
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            if (a == null || !a.alive || a.dummy || a.role == null) continue;
            bool big = a.role.type == AntRoleType.Queen || (int)a.role.type >= (int)AntRoleType.Giant && (int)a.role.type <= (int)AntRoleType.GiantHorror;
            float range = big ? 300f : 120f;
            if ((a.position - eye).sqrMagnitude > range * range) continue;
            int bit = 1 << (int)a.role.type;
            if ((roles & bit) == 0) newRoles |= bit;
            if (a.tier > tier) tier = a.tier;
            if (a.affixes != EliteAffix.None) newAffixes |= (int)a.affixes & ~affixes;
        }
        if (newRoles != 0) Or(RolesKey, newRoles);
        if (newAffixes != 0) Or(AffixKey, newAffixes);
        if (tier > MaxTier) PlayerPrefs.SetInt(TierKey, tier);

        var hills = game.anthills != null ? game.anthills.Anthills : null;
        if (hills != null)
        {
            int newHills = 0, newHives = 0;
            for (int i = 0; i < hills.Count; i++)
            {
                var h = hills[i];
                if (h == null || h.IsRuins) continue;
                float range = 260f + h.level * 10f;
                if ((h.position - eye).sqrMagnitude > range * range) continue;
                if (h.abomination) newHives |= 1 << Mathf.Clamp(h.giantKind, 0, 20);
                else newHills |= 1 << Mathf.Clamp(h.level - 1, 0, 20);
            }
            if (newHills != 0) Or(HillKey, newHills);
            if (newHives != 0) Or(HiveKey, newHives);
        }
    }
}

// Calls Bestiary.Scan while a game is running.
public class BestiaryTracker : MonoBehaviour
{
    float next;

    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.5f;
        var game = GameManager.Instance;
        if (game == null || game.IsPaused) return;
        Bestiary.Scan(game);
    }
}
