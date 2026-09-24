// Stable ids for everything the game logic refers to: players, trucks, anthills and other ant
// groups, ants, projectiles. One counter for the whole world, persisted in the save so ids of
// restored entities never collide with new ones. 0 means "none".
public static class EntityIds
{
    static int next = 1;

    public static int Next() => next++;

    // First id that has not been handed out yet (saved with the world).
    public static int Peek => next;

    public static void Reset() => next = 1;

    // After loading: continue after the highest saved id.
    public static void Restore(int nextId)
    {
        if (nextId > next) next = nextId;
    }

    // Keeps a restored entity's id from being handed out again.
    public static void Reserve(int id)
    {
        if (id >= next) next = id + 1;
    }
}
