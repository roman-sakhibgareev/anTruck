using System;

[Flags]
public enum TruckActions
{
    None = 0,
    Flip = 1,       // put an overturned truck back on its wheels
    Respawn = 2,    // new truck after death
    Interact = 4,   // garage
    Board = 8,      // climb into a found (wild) truck
}

// Everything a truck's controller asks of it this frame. Filled by an input source (local
// keyboard, debug autopilot — later a network client); gameplay code only reads this.
public struct TruckCommands
{
    public float throttle;   // -1..1
    public float steer;      // -1..1
    public bool brake;
}
