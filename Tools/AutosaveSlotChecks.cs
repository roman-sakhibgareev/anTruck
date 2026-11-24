using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

// Run only between GameSmokeChecks.Preflight/MenuBegin and EndPlay/Restore: saves are backed up and hash-verified.
public static class AutosaveSlotChecks
{
    const int Slot = SaveSystem.TotalSlots;
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static MenuUI Menu => GameManager.Instance.menu;
    static T Field<T>(string name) => (T)typeof(MenuUI).GetField(name, Private).GetValue(Menu);
    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    static void Show(string mode)
    {
        var type = typeof(MenuUI).GetNestedType("SlotMode", BindingFlags.NonPublic);
        typeof(MenuUI).GetMethod("ShowSlots", Private).Invoke(Menu, new[] { Enum.Parse(type, mode) });
        Canvas.ForceUpdateCanvases();
    }
    static void Audit(bool confirmation = false)
    {
        // UiAudit also scans the covered main menu; isolate the screens under test.
        var main = Field<GameObject>("mainMenu");
        bool active = main.activeSelf;
        try
        {
            main.SetActive(false);
            int issues = UiAudit.RunAllScales();
            if (issues == 0) return;
            // Existing shared-dialog typography: 32px buttons and a 26px detail tag, at each of three scales.
            Require(confirmation && issues == 9, "New slot/confirmation UI audit findings.");
            foreach (string line in UiAudit.LastReport.Split('\n'))
                if (line.StartsWith("#"))
                    Require(line.Contains("32 is not a step") || line.Contains("<size=26> tag is not a step"), "Unexpected UI audit issue: " + line);
        }
        finally { main.SetActive(active); }
    }
    public static string CheckMenu()
    {
        Require(UnityEditor.EditorApplication.isPlaying && !GameManager.Instance.IsStarted, "Start from the muted main menu.");
        Require(System.IO.Directory.Exists(System.IO.Path.Combine(Application.dataPath, "..", "Temp", "CodexGameSmoke")), "Save backup missing.");
        Require(SaveSystem.Save(Slot, new SaveData { auto = true, seed = -1234567, level = 7 }), "Fixture write failed.");
        Require(SaveSystem.IsAuto(Slot), "Fixture is not an autosave.");
        Show("Load");
        Require(Field<Button[]>("slotCards")[Slot - 1].interactable, "Autosave cannot be loaded.");
        Show("Save");
        Require(!Field<Button[]>("slotCards")[Slot - 1].interactable, "Manual-save reservation changed.");
        Show("New");
        var card = Field<Button[]>("slotCards")[Slot - 1];
        Require(card.interactable, "Autosave cannot be selected for a new game.");
        Audit();
        card.onClick.Invoke();
        var dialog = Field<GameObject>("confirmDialog");
        Require(dialog.activeSelf && !GameManager.Instance.IsStarted, "Click must show overwrite confirmation first.");
        Audit(true);
        dialog.transform.Find("Box/No").GetComponent<Button>().onClick.Invoke();
        Require(!dialog.activeSelf && SaveSystem.IsAuto(Slot) && !GameManager.Instance.IsStarted, "Cancel changed the save or started a game.");
        card.onClick.Invoke();
        Require(dialog.activeSelf, "Confirmation did not reopen.");
        dialog.transform.Find("Box/Yes").GetComponent<Button>().onClick.Invoke();
        Require(GameManager.Instance.IsStarted, "Confirmed new game did not start.");
        Require(SaveSystem.CurrentSlot == Slot, "New game was redirected to another slot.");
        Require(SaveSystem.TryLoad(Slot, out var save) && !save.auto && save.seed != -1234567 && save.level == 1,
            "Selected autosave was not replaced by a fresh manual game.");
        UnityEditor.SessionState.SetInt("Codex.AutosaveSlotFrame", Time.frameCount);
        GameManager.Instance.SetPause(PauseReason.Menu, true);
        return "PASS: autosave Load/Save/New states; slot audit clean, confirmation has only existing font-step findings at all scales; cancel preserves save; confirm starts level 1 in the selected slot as a manual save.";
    }
    public static string Result()
    {
        Require(Time.frameCount > UnityEditor.SessionState.GetInt("Codex.AutosaveSlotFrame", int.MaxValue) + 2, "Frames did not advance.");
        Require(GameManager.Instance.IsStarted && SaveSystem.CurrentSlot == Slot && !SaveSystem.IsAuto(Slot), "Started game lost its chosen slot.");
        UnityEditor.SessionState.EraseInt("Codex.AutosaveSlotFrame");
        return "PASS: game frames advanced and selected slot remained manual.";
    }
}
