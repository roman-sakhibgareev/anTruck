using System;
using UnityEngine;

// Fog of war for the big map: the terrain is a coarse N x N grid (cell = terrain size / N, 32 m on the
// 6400 m map); a cell is revealed once the truck has been within RevealRadius of its centre. The grid
// is bit-packed (N*N/8 bytes, ~5 KB) and saved as a base64 string in SaveData.fog. Static, like the
// other per-run state that survives a scene reload (GameManager resets / restores it on start).
public static class FogOfWar
{
    public const int N = 200;
    public static float RevealRadius => 200f * TownSystem.ScoutMul;   // survivor scouts (TOWNS.md)

    static readonly byte[] bits = new byte[N * N / 8];
    static Vector2 origin;
    static Vector2 size = new Vector2(6400f, 6400f);
    static int lastCell = -1;
    static int revealedCount;

    // Bumped whenever the grid changes (the map redraws its fog texture on a new value).
    public static int Version { get; private set; }

    public static float Fraction => revealedCount / (float)(N * N);

    public static void Configure(Terrain terrain)
    {
        if (terrain == null) return;
        origin = new Vector2(terrain.transform.position.x, terrain.transform.position.z);
        size = new Vector2(terrain.terrainData.size.x, terrain.terrainData.size.z);
    }

    public static void Reset()
    {
        Array.Clear(bits, 0, bits.Length);
        revealedCount = 0;
        lastCell = -1;
        Version++;
    }

    public static bool Get(int cx, int cz)
    {
        int i = cz * N + cx;
        return (bits[i >> 3] & (1 << (i & 7))) != 0;
    }

    // Debug "reveal all" shows everything without touching the saved grid.
    public static bool Revealed(Vector3 world)
    {
        if (DebugOptions.RevealMap) return true;
        int cx = Mathf.FloorToInt((world.x - origin.x) / size.x * N);
        int cz = Mathf.FloorToInt((world.z - origin.y) / size.y * N);
        if (cx < 0 || cz < 0 || cx >= N || cz >= N) return false;
        return Get(cx, cz);
    }

    // Reveals the disc around 'world'. Cheap when the truck stays in the same cell.
    public static void RevealAround(Vector3 world)
    {
        float cellX = size.x / N, cellZ = size.y / N;
        int cx = Mathf.FloorToInt((world.x - origin.x) / cellX);
        int cz = Mathf.FloorToInt((world.z - origin.y) / cellZ);
        int key = cz * N + cx;
        if (key == lastCell) return;
        lastCell = key;
        int rx = Mathf.CeilToInt(RevealRadius / cellX), rz = Mathf.CeilToInt(RevealRadius / cellZ);
        bool changed = false;
        for (int z = Mathf.Max(0, cz - rz); z <= Mathf.Min(N - 1, cz + rz); z++)
        for (int x = Mathf.Max(0, cx - rx); x <= Mathf.Min(N - 1, cx + rx); x++)
        {
            float dx = (x + 0.5f) * cellX + origin.x - world.x, dz = (z + 0.5f) * cellZ + origin.y - world.z;
            if (dx * dx + dz * dz > RevealRadius * RevealRadius) continue;
            int i = z * N + x;
            byte mask = (byte)(1 << (i & 7));
            if ((bits[i >> 3] & mask) != 0) continue;
            bits[i >> 3] |= mask;
            revealedCount++;
            changed = true;
        }
        if (changed) Version++;
    }

    // Reveals a disc anywhere (quest hints), independent of the truck's position.
    public static void RevealDisc(Vector3 world, float radius)
    {
        float cellX = size.x / N, cellZ = size.y / N;
        int cx = Mathf.FloorToInt((world.x - origin.x) / cellX);
        int cz = Mathf.FloorToInt((world.z - origin.y) / cellZ);
        int rx = Mathf.CeilToInt(radius / cellX), rz = Mathf.CeilToInt(radius / cellZ);
        bool changed = false;
        for (int z = Mathf.Max(0, cz - rz); z <= Mathf.Min(N - 1, cz + rz); z++)
        for (int x = Mathf.Max(0, cx - rx); x <= Mathf.Min(N - 1, cx + rx); x++)
        {
            float dx = (x + 0.5f) * cellX + origin.x - world.x, dz = (z + 0.5f) * cellZ + origin.y - world.z;
            if (dx * dx + dz * dz > radius * radius) continue;
            int i = z * N + x;
            byte mask = (byte)(1 << (i & 7));
            if ((bits[i >> 3] & mask) != 0) continue;
            bits[i >> 3] |= mask;
            revealedCount++;
            changed = true;
        }
        if (changed) Version++;
    }

    public static string Encode() => Convert.ToBase64String(bits);

    public static void Restore(string encoded)
    {
        Reset();
        if (string.IsNullOrEmpty(encoded)) return;
        try
        {
            var data = Convert.FromBase64String(encoded);
            if (data.Length != bits.Length) return;
            Array.Copy(data, bits, bits.Length);
        }
        catch (FormatException)
        {
            return;
        }
        int count = 0;
        for (int i = 0; i < N * N; i++)
            if ((bits[i >> 3] & (1 << (i & 7))) != 0) count++;
        revealedCount = count;
    }
}
