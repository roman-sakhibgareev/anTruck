using UnityEngine;
using UnityEngine.InputSystem;

// Input source of the local player's truck: keyboard (or the debug autopilot) → TruckCommands
// and one-shot TruckActions. The only place that reads driving keys.
public class LocalTruckInput : MonoBehaviour
{
    public GameManager game;

    void Update()
    {
        var truck = game != null ? game.LocalTruck : null;
        if (truck == null) return;

        var commands = new TruckCommands();
        var kb = Keyboard.current;
        bool playing = game.IsStarted && !game.IsPaused;

        if (kb != null && playing)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) commands.throttle += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) commands.throttle -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) commands.steer += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) commands.steer -= 1f;
            commands.brake = kb.spaceKey.isPressed;

            if (kb.fKey.wasPressedThisFrame) truck.QueueAction(TruckActions.Flip);
            if (kb.enterKey.wasPressedThisFrame || kb.rKey.wasPressedThisFrame) truck.QueueAction(TruckActions.Respawn);
            if (kb.eKey.wasPressedThisFrame) truck.QueueAction(TruckActions.Interact);
            if (kb.tKey.wasPressedThisFrame) TruckWeapons.ManualAim = !TruckWeapons.ManualAim;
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
            // Ammo: X picks the turret, Q cycles the kind it fires (Shift+Q backwards).
            if (truck.Ammo != null && truck.Weapons != null)
            {
                int mounts = truck.Weapons.MountCount;
                if (mounts > 0 && kb.xKey.wasPressedThisFrame) truck.Ammo.SelectedMount = (truck.Ammo.SelectedMount + 1) % mounts;
                if (mounts > 0 && kb.qKey.wasPressedThisFrame)
                    truck.Ammo.Cycle(Mathf.Clamp(truck.Ammo.SelectedMount, 0, mounts - 1), kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed ? -1 : 1);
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
