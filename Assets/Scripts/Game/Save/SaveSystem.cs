using System;
using System.IO;
using UnityEngine;

public static class SaveSystem
{
    public static string FilePath => Path.Combine(Application.persistentDataPath, "save.json");

    public static bool Exists => File.Exists(FilePath);

    public static void Save(SaveData data)
    {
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
            return data != null;
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to read save {FilePath}: {e.Message}");
            return false;
        }
    }

    public static void Delete()
    {
        if (Exists) File.Delete(FilePath);
    }
}

// How the next scene load should start: show the main menu, or go straight into a game
// (used by the debug "load now" button, which reloads the scene).
public static class GameSession
{
    public enum StartMode { Menu, Continue, NewGame }

    public static StartMode NextStart = StartMode.Menu;
}
