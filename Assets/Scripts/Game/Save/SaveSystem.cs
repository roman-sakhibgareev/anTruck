using System;
using System.IO;
using UnityEngine;

public static class SaveSystem
{
    // Bump when the save layout changes incompatibly. 2: players list, entity ids, weapons per mount. 3: bugs/hives renamed to ants/anthills.
    public const int Version = 3;

    public static string FilePath => Path.Combine(Application.persistentDataPath, "save.json");

    // A save file exists and can be continued.
    public static bool Exists => File.Exists(FilePath) && ReadVersion() == Version;

    // A save file exists but was written by an older (or newer) version of the game.
    public static bool IncompatibleSave => File.Exists(FilePath) && ReadVersion() != Version;

    public static void Save(SaveData data)
    {
        data.version = Version;
        // Write to a temp file first so a crash mid-write can't corrupt the existing save.
        string tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
        if (File.Exists(FilePath)) File.Delete(FilePath);
        File.Move(tmp, FilePath);
    }

    public static bool TryLoad(out SaveData data)
    {
        data = null;
        if (!Exists) return false;
        try
        {
            data = JsonUtility.FromJson<SaveData>(File.ReadAllText(FilePath));
            return data != null && data.version == Version;
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to read save {FilePath}: {e.Message}");
            return false;
        }
    }

    public static void Delete()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }

    [Serializable]
    class VersionOnly
    {
        public int version;
    }

    static int ReadVersion()
    {
        try
        {
            var v = JsonUtility.FromJson<VersionOnly>(File.ReadAllText(FilePath));
            return v != null ? v.version : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }
}

// How the next scene load should start: show the main menu, or go straight into a game
// (used by the debug "load now" button, which reloads the scene).
public static class GameSession
{
    public enum StartMode { Menu, Continue, NewGame }

    public static StartMode NextStart = StartMode.Menu;
}
