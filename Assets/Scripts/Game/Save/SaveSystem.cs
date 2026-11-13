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
    // Manual slots 1..10, then two rotating autosaves (ids 11, 12; files save_auto1/2.json).
    public const int ManualSlots = 10;
    public const int AutoSlots = 2;
    public const int TotalSlots = ManualSlots + AutoSlots;
    public const int SlotCount = ManualSlots;
    public const int MaxNameLength = 24;
    public static bool IsAuto(int slot) => slot > ManualSlots;

    const string LastSlotKey = "save.lastSlot";
    static int currentSlot;
    static bool migrated;

    // 1-based.
    public static int CurrentSlot
    {
        get
        {
            if (currentSlot == 0) currentSlot = Mathf.Clamp(PlayerPrefs.GetInt(LastSlotKey, 1), 1, TotalSlots);
            return currentSlot;
        }
        set
        {
            currentSlot = Mathf.Clamp(value, 1, TotalSlots);
            PlayerPrefs.SetInt(LastSlotKey, currentSlot);
            PlayerPrefs.Save();
        }
    }

    public static string FilePath => SlotPath(CurrentSlot);

    public static string SlotPath(int slot)
    {
        MigrateLegacy();
        return Path.Combine(Application.persistentDataPath, IsAuto(slot) ? $"save_auto{slot - ManualSlots}.json" : $"save_slot{slot}.json");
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
        public string name;        // custom name, empty = default
        public string gameVersion; // build that wrote it, empty in older saves
        public int seed;
    }

    // Name shown on the cards: the custom one, else "Слот N" / "Автосохранение N".
    public static string DisplayName(int slot, string custom) =>
        !string.IsNullOrWhiteSpace(custom) ? custom.Trim() : IsAuto(slot) ? $"Автосохранение {slot - ManualSlots}" : $"Слот {slot}";

    // The autosave to write next: an empty or unreadable one first, else the older one.
    public static int NextAutoSlot()
    {
        int best = ManualSlots + 1;
        long bestTime = long.MaxValue;
        for (int i = ManualSlots + 1; i <= TotalSlots; i++)
        {
            long t = ReadValidHeader(i, out var h) ? h.savedAtUtc : -1;
            if (t < bestTime) { bestTime = t; best = i; }
        }
        return best;
    }

    // The manual slot a new game or a manual save goes to when no slot was picked: the current one, or after loading an
    // autosave the first empty manual slot (else the oldest one).
    public static int ManualTarget()
    {
        if (!IsAuto(CurrentSlot)) return CurrentSlot;
        int oldest = 1;
        long oldestTime = long.MaxValue;
        for (int i = 1; i <= ManualSlots; i++)
        {
            if (!ReadValidHeader(i, out var h)) { if (GetState(i) == SlotState.Empty) return i; continue; }
            if (h.savedAtUtc < oldestTime) { oldestTime = h.savedAtUtc; oldest = i; }
        }
        return oldest;
    }

    // A lost game leaves no autosave of its own world behind.
    public static void DeleteRunAutosaves(int seed)
    {
        for (int i = ManualSlots + 1; i <= TotalSlots; i++)
            if (ReadValidHeader(i, out var h) && h.seed == seed) Delete(i);
    }

    // Writes a new name into an existing save (empty = back to the default).
    public static bool Rename(int slot, string name)
    {
        if (!TryLoad(slot, out var data)) return false;
        data.name = CleanName(name);
        return Save(slot, data, true);
    }

    static string CleanName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        name = name.Trim().Replace('\n', ' ').Replace('\r', ' ');
        return name.Length > MaxNameLength ? name.Substring(0, MaxNameLength) : name;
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
            for (int i = 1; i <= TotalSlots; i++) if (GetState(i) == SlotState.Incompatible) return true;
            return false;
        }
    }

    // The slot saved most recently (0 if none is valid); "Продолжить" opens it.
    public static int LatestSlot()
    {
        int best = 0;
        long bestTime = -1;
        for (int i = 1; i <= TotalSlots; i++)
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
        info.name = data.name;
        info.gameVersion = data.gameVersion;
        info.seed = data.seed;
        if (data.savedAtUtc > 0) info.savedAt = new DateTime(data.savedAtUtc, DateTimeKind.Utc).ToLocalTime();
        return true;
    }

    public static bool TryGetInfo(out SaveInfo info) => TryGetInfo(CurrentSlot, out info);

    public static bool Save(SaveData data) => Save(CurrentSlot, data);

    // False when writing failed (disk full, no access); the old save stays as it was.
    public static bool Save(int slot, SaveData data) => Save(slot, data, false);

    static bool Save(int slot, SaveData data, bool keepStamp)
    {
        data.version = Version;
        if (!keepStamp)
        {
            data.savedAtUtc = DateTime.UtcNow.Ticks;
            data.gameVersion = Application.version;
            // Saving over a slot keeps the name the player gave it.
            if (string.IsNullOrEmpty(data.name) && !IsAuto(slot) && ReadValidHeader(slot, out var old)) data.name = old.name;
        }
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
            if (!keepStamp) WorldMarks.Write(slot);   // a rename must not replace the marks with the live world's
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
        public int seed;
        public string name;
        public string gameVersion;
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
