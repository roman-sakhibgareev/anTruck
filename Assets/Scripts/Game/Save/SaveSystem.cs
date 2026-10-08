using System;
using System.IO;
using UnityEngine;

// One save file (save.json) plus the previous good one (save.json.bak). A write goes to a temp
// file first and replaces the save in one step, so a crash mid-write can't corrupt it; if the
// main file can't be read the backup is used. The header (SaveInfo) is what the main menu shows
// on the Continue button.
public static class SaveSystem
{
    // Bump when the save layout changes incompatibly. 2: players list, entity ids, weapons per mount. 3: bugs/hives renamed to ants/anthills.
    public const int Version = 3;

    public static string FilePath => Path.Combine(Application.persistentDataPath, "save.json");
    static string BackupPath => FilePath + ".bak";

    // What the menu shows about a save.
    public struct SaveInfo
    {
        public float gameTime;
        public int level;
        public DateTime savedAt;   // local time; default if the save has no stamp
    }

    // A save file exists and can be continued (the main file, or the backup if it is broken).
    public static bool Exists => ReadValid(out _, out _);

    // A save file exists but was written by an older (or newer) version of the game.
    public static bool IncompatibleSave => !Exists && (File.Exists(FilePath) || File.Exists(BackupPath));

    public static bool TryGetInfo(out SaveInfo info)
    {
        info = default;
        if (!ReadValid(out var data, out _)) return false;
        info.gameTime = data.gameTime;
        info.level = data.level;
        if (data.savedAtUtc > 0) info.savedAt = new DateTime(data.savedAtUtc, DateTimeKind.Utc).ToLocalTime();
        return true;
    }

    // False when writing failed (disk full, no access); the old save stays as it was.
    public static bool Save(SaveData data)
    {
        data.version = Version;
        data.savedAtUtc = DateTime.UtcNow.Ticks;
        string tmp = FilePath + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
            if (File.Exists(FilePath))
            {
                // Keeps the old file as the backup and puts the new one in its place.
                File.Replace(tmp, FilePath, BackupPath);
            }
            else File.Move(tmp, FilePath);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to write save {FilePath}: {e.Message}");
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
            return false;
        }
    }

    public static bool TryLoad(out SaveData data)
    {
        if (ReadValid(out data, out bool fromBackup))
        {
            if (fromBackup) Debug.LogWarning("save.json was unreadable: loaded save.json.bak instead.");
            return true;
        }
        return false;
    }

    public static void Delete()
    {
        TryDelete(FilePath);
        TryDelete(BackupPath);
        TryDelete(FilePath + ".tmp");
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception e) { Debug.LogError($"Failed to delete {path}: {e.Message}"); }
    }

    static bool ReadValid(out SaveData data, out bool fromBackup)
    {
        fromBackup = false;
        if (TryRead(FilePath, out data)) return true;
        if (TryRead(BackupPath, out data)) { fromBackup = true; return true; }
        return false;
    }

    static bool TryRead(string path, out SaveData data)
    {
        data = null;
        if (!File.Exists(path)) return false;
        try
        {
            data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
            return data != null && data.version == Version;
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to read save {path}: {e.Message}");
            return false;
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
