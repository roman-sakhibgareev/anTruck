using UnityEngine;
using UnityEngine.InputSystem;

// Input source of the local player's truck: keyboard (or the debug autopilot) → TruckCommands
// and one-shot TruckActions. The only place that reads driving keys.
public class LocalTruckInput : MonoBehaviour
{
    public GameManager game;

    bool cruise;
    // Shown on the speedometer (DriveGauges).
    public static bool CruiseOn { get; private set; }

    void Update()
    {
        var truck = game != null ? game.LocalTruck : null;
        if (truck == null) return;

        var commands = new TruckCommands();
        var kb = Keyboard.current;
        bool playing = game.IsStarted && !game.IsPaused;

        // Cruise survives the level-up / card pauses; any other pause or a stopped game cancels it.
        if (!playing && (!game.IsStarted || (game.PauseReasons & ~(PauseReason.LevelUp | PauseReason.Cards)) != 0)) cruise = false;
        CruiseOn = cruise;
        if (kb != null && playing)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) commands.throttle += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) commands.throttle -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) commands.steer += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) commands.steer -= 1f;
            commands.brake = kb.spaceKey.isPressed;

            // F: cruise (full throttle forward; S / Space cancel it). A tipped-over truck is righted by U (Unstuck skill).
            if (kb.fKey.wasPressedThisFrame) cruise = !cruise;
            if (cruise && (commands.throttle < 0f || kb.spaceKey.isPressed || !truck.IsAlive)) cruise = false;
            if (cruise && commands.throttle < 1f) commands.throttle = 1f;
            CruiseOn = cruise;
            if (kb.enterKey.wasPressedThisFrame || kb.rKey.wasPressedThisFrame) truck.QueueAction(TruckActions.Respawn);
            if (kb.rKey.wasPressedThisFrame && truck.IsAlive && truck.Weapons != null) truck.Weapons.ReloadAll();
            if (kb.eKey.wasPressedThisFrame) truck.QueueAction(TruckActions.Interact);
            if (kb.qKey.wasPressedThisFrame) truck.QueueAction(TruckActions.Board);
            if (kb.tKey.wasPressedThisFrame) TruckWeapons.ManualAim = !TruckWeapons.ManualAim;
            // Manual fire: LMB fires every mount; holding 1..9 fires that one mount at once (0 stays the x2 game speed). Ctrl+digits stay the auto-target modes.
            TruckWeapons.ManualKeyMask = 0;
            if (TruckWeapons.ManualAim && !(game.garage != null && game.garage.IsOpen) && !kb.leftCtrlKey.isPressed && !kb.rightCtrlKey.isPressed)
            {
                var digits = new[] { kb.digit1Key, kb.digit2Key, kb.digit3Key, kb.digit4Key, kb.digit5Key, kb.digit6Key, kb.digit7Key, kb.digit8Key, kb.digit9Key };
                var pad = new[] { kb.numpad1Key, kb.numpad2Key, kb.numpad3Key, kb.numpad4Key, kb.numpad5Key, kb.numpad6Key, kb.numpad7Key, kb.numpad8Key, kb.numpad9Key };
                for (int d = 0; d < digits.Length; d++)
                    if ((digits[d].isPressed || pad[d].isPressed) && truck.Weapons != null && d < truck.Weapons.MountCount)
                        TruckWeapons.ManualKeyMask |= 1 << d;
            }
            // Tab: the weapons' target moves to the next enemy (nearest first).
            if (kb.tabKey.wasPressedThisFrame && !TruckWeapons.ManualAim)
            {
                TargetSwitch.EnsureExists();
                TargetSwitch.Next(truck);
            }
            // Ctrl+1 / Ctrl+2 / Ctrl+3: auto-target mode (closest / highest HP / lowest HP). Not while the garage is open
            // (the other 1/2/3 screens - level-up, cards, slot machine, menus - pause the game, so 'playing' is false).
            if (!(game.garage != null && game.garage.IsOpen) && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed))
            {
                if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) TargetModes.Current = TargetMode.Closest;
                else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) TargetModes.Current = TargetMode.Fattest;
                else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) TargetModes.Current = TargetMode.Weakest;
            }
        }
        if (DebugOptions.TryGetAutopilot(truck.transform, out float autoThrottle, out float autoSteer))
        {
            commands.throttle = autoThrottle;
            commands.steer = autoSteer;
            commands.brake = false;
        }
        if (DebugOptions.TryGetManual(out var scripted)) commands = scripted;
        truck.Commands = commands;
    }
}
