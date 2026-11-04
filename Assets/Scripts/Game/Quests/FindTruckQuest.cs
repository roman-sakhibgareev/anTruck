using UnityEngine;

// "Найти ГАЗ-53": the first chassis after the stock one stands hidden somewhere on the map. The quest is open from the
// first minute, shows on the HUD tracker / journal / map with the exact spot, and ends when the truck is unlocked
// at the base (towed in). Nothing is saved: the state is derived from BaseState.unlockedTrucks (Docs/Design/FIND_TRUCK_QUEST.md).
public static class FindTruckQuest
{
    public const string TruckId = "GAZ_53";
    public const int TaskId = -2;   // TownSystem.TaskLine.mission for this entry

    public static bool HiddenOnHud;   // tracker toggle, per session

    static HiddenTruckSite Site()
    {
        var game = GameManager.Instance;
        if (game == null || game.hiddenTrucks == null || game.hiddenTrucks.Sites == null) return null;
        foreach (var s in game.hiddenTrucks.Sites)
            if (s != null && s.truckId == TruckId) return s;
        return null;
    }

    // Open until the GAZ-53 is unlocked. Position = the parked truck (not the tarp's centre).
    public static bool Active(out Vector3 pos, out HiddenTruckSite.Phase phase)
    {
        pos = default; phase = HiddenTruckSite.Phase.Hidden;
        var game = GameManager.Instance;
        if (game == null || !game.IsStarted || game.baseController == null || game.baseController.IsTruckUnlocked(TruckId)) return false;
        var site = Site();
        if (site == null || site.truck == null) return false;
        pos = site.truck.position;
        phase = site.PhaseNow;
        return true;
    }

    public static bool MarkerPosition(out Vector3 pos) => Active(out pos, out _);

    static readonly string[] Compass = { "С", "СВ", "В", "ЮВ", "Ю", "ЮЗ", "З", "СЗ" };

    public static string Detail(Vector3 from)
    {
        if (!Active(out var to, out var phase)) return "";
        var d = to - from; d.y = 0f;
        string where = $"{Mathf.RoundToInt(d.magnitude / 10f) * 10} м {Compass[Mathf.RoundToInt((Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg + 360f) % 360f / 45f) % 8]}";
        return phase == HiddenTruckSite.Phase.Hidden ? where + " · метка на карте"
            : phase == HiddenTruckSite.Phase.Revealed ? "найден: отбуксируйте на базу · " + where
            : "везите на базу";
    }
}
