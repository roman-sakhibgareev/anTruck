using UnityEditor;

// Play Mode straight into the game, skipping the main menu (GameManager.DebugQuickStart reads the pref).
public static class QuickStartMenu
{
    const string Key = "TruckPrototype.QuickStart";
    const string Off = "Tools/Truck Prototype/Quick start/Off (main menu)";
    const string New = "Tools/Truck Prototype/Quick start/New game";
    const string Continue = "Tools/Truck Prototype/Quick start/Continue last save";

    [MenuItem(Off)] static void SetOff() => EditorPrefs.SetInt(Key, 0);
    [MenuItem(New)] static void SetNew() => EditorPrefs.SetInt(Key, 1);
    [MenuItem(Continue)] static void SetContinue() => EditorPrefs.SetInt(Key, 2);

    [MenuItem(Off, true)] static bool CheckOff() { Menu.SetChecked(Off, EditorPrefs.GetInt(Key, 0) == 0); return true; }
    [MenuItem(New, true)] static bool CheckNew() { Menu.SetChecked(New, EditorPrefs.GetInt(Key, 0) == 1); return true; }
    [MenuItem(Continue, true)] static bool CheckContinue() { Menu.SetChecked(Continue, EditorPrefs.GetInt(Key, 0) == 2); return true; }
}
