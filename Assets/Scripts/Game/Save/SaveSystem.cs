using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Three save slots: save_slot1.json .. save_slot3.json, each with the previous good write as
// .bak. A write goes to a temp file first and replaces the slot in one step, so a crash
// mid-write can't corrupt it; if the main file can't be read the backup is used. CurrentSlot is
// where autosaves go (the slot last started, continued or saved to; remembered between runs).
// The header (SaveInfo) is what the slot screen shows. An old single save.json is moved into
// slot 1 the first time the slots are touched.
public static class SaveSystem
{
    // Bump when the save layout changes incompatibly. 2: players list, entity ids, weapons per mount. 3: bugs/hives renamed to ants/anthills.
    public const int Version = 3;
    public const int SlotCount = 3;

    const string LastSlotKey = "save.lastSlot";
    static int currentSlot;
    static bool migrated;

    // 1-based.
    public static int CurrentSlot
    {
        get
        {
            if (currentSlot == 0) currentSlot = Mathf.Clamp(PlayerPrefs.GetInt(LastSlotKey, 1), 1, SlotCount);
            return currentSlot;
        }
        set
        {
            currentSlot = Mathf.Clamp(value, 1, SlotCount);
            PlayerPrefs.SetInt(LastSlotKey, currentSlot);
            PlayerPrefs.Save();
        }
    }

    public static string FilePath => SlotPath(CurrentSlot);

    public static string SlotPath(int slot)
    {
        MigrateLegacy();
        return Path.Combine(Application.persistentDataPath, $"save_slot{slot}.json");
    }

    static string BackupPath(int slot) => SlotPath(slot) + ".bak";

    // The pre-slot save.json (+ .bak) becomes slot 1, unless slot 1 is already in use.
    static void MigrateLegacy()
    {
        if (migrated) return;
        migrated = true;
        try
        {
            string dir = Application.persistentDataPath;
            string old = Path.Combine(dir, "save.json");
            string slot1 = Path.Combine(dir, "save_slot1.json");
            if (File.Exists(slot1) || File.Exists(slot1 + ".bak")) return;
            if (File.Exists(old)) File.Move(old, slot1);
            if (File.Exists(old + ".bak")) File.Move(old + ".bak", slot1 + ".bak");
        }
        catch (Exception e) { Debug.LogError($"Failed to move the old save into slot 1: {e.Message}"); }
    }

    public enum SlotState { Empty, Valid, Incompatible }

    // What the slot screen shows about a save.
    public struct SaveInfo
    {
        public float gameTime;
        public int level;
        public int difficulty;     // GameDifficulty as int
        public DateTime savedAt;   // local time; default if the save has no stamp
    }

    public static SlotState GetState(int slot) =>
        ReadValidHeader(slot, out _) ? SlotState.Valid
        : File.Exists(SlotPath(slot)) || File.Exists(BackupPath(slot)) ? SlotState.Incompatible
        : SlotState.Empty;

    public static bool SlotExists(int slot) => GetState(slot) == SlotState.Valid;

    // The current slot can be continued (its main file, or the backup if that is broken).
    public static bool Exists => SlotExists(CurrentSlot);

    public static bool AnyExists => LatestSlot() != 0;

    // Some slot holds a save from another version of the game and no slot can be continued.
    public static bool IncompatibleSave
    {
        get
        {
            if (AnyExists) return false;
            for (int i = 1; i <= SlotCount; i++) if (GetState(i) == SlotState.Incompatible) return true;
            return false;
        }
    }

    // The slot saved most recently (0 if none is valid); "Продолжить" opens it.
    public static int LatestSlot()
    {
        int best = 0;
        long bestTime = -1;
        for (int i = 1; i <= SlotCount; i++)
        {
            if (!ReadValidHeader(i, out var d)) continue;
            if (d.savedAtUtc > bestTime) { bestTime = d.savedAtUtc; best = i; }
        }
        return best;
    }

    public static bool TryGetInfo(int slot, out SaveInfo info)
    {
        info = default;
        if (!ReadValidHeader(slot, out var data)) return false;
        info.gameTime = data.gameTime;
        info.level = data.level;
        info.difficulty = data.difficulty;
        if (data.savedAtUtc > 0) info.savedAt = new DateTime(data.savedAtUtc, DateTimeKind.Utc).ToLocalTime();
        return true;
    }

    public static bool TryGetInfo(out SaveInfo info) => TryGetInfo(CurrentSlot, out info);

    public static bool Save(SaveData data) => Save(CurrentSlot, data);

    // False when writing failed (disk full, no access); the old save stays as it was.
    public static bool Save(int slot, SaveData data)
    {
        data.version = Version;
        data.savedAtUtc = DateTime.UtcNow.Ticks;
        headers.Clear();
        string path = SlotPath(slot);
        string tmp = path + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
            if (File.Exists(path))
            {
                // Keeps the old file as the backup and puts the new one in its place.
                File.Replace(tmp, path, BackupPath(slot));
            }
            else File.Move(tmp, path);
            WorldMarks.Write(slot);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to write save {path}: {e.Message}");
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
            return false;
        }
    }

    public static bool TryLoad(out SaveData data) => TryLoad(CurrentSlot, out data);

    public static bool TryLoad(int slot, out SaveData data)
    {
        if (ReadValid(slot, out data, out bool fromBackup))
        {
            if (fromBackup) Debug.LogWarning($"{Path.GetFileName(SlotPath(slot))} was unreadable: loaded the .bak instead.");
            return true;
        }
        return false;
    }

    public static void Delete() => Delete(CurrentSlot);

    public static void Delete(int slot)
    {
        string path = SlotPath(slot);
        TryDelete(path);
        TryDelete(path + ".bak");
        TryDelete(path + ".tmp");
        WorldMarks.Delete(slot);
        headers.Clear();
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception e) { Debug.LogError($"Failed to delete {path}: {e.Message}"); }
    }

    static bool ReadValid(int slot, out SaveData data, out bool fromBackup)
    {
        fromBackup = false;
        if (TryRead(SlotPath(slot), out data)) return true;
        if (TryRead(BackupPath(slot), out data)) { fromBackup = true; return true; }
        return false;
    }

    // Only what the menus need; JsonUtility skips the rest of the file's fields.
    [Serializable]
    class SaveHeader
    {
        public int version;
        public float gameTime;
        public long savedAtUtc;
        public int level;
        public int difficulty;
    }

    struct CachedHeader { public DateTime stamp; public long length; public SaveHeader header; }
    static readonly Dictionary<string, CachedHeader> headers = new Dictionary<string, CachedHeader>();

    static bool ReadValidHeader(int slot, out SaveHeader header) =>
        TryReadHeader(SlotPath(slot), out header) || TryReadHeader(BackupPath(slot), out header);

    static bool TryReadHeader(string path, out SaveHeader header)
    {
        header = null;
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) return false;
            if (headers.TryGetValue(path, out var c) && c.stamp == file.LastWriteTimeUtc && c.length == file.Length)
                header = c.header;
            else
            {
                try { header = JsonUtility.FromJson<SaveHeader>(File.ReadAllText(path)); }
                catch (Exception e) { Debug.LogError($"Failed to read save {path}: {e.Message}"); }
                headers[path] = new CachedHeader { stamp = file.LastWriteTimeUtc, length = file.Length, header = header };
            }
            return header != null && header.version == Version;
        }
        catch (Exception) { return false; }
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
