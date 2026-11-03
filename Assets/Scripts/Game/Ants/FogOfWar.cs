using System;
using System.Collections.Generic;
using UnityEngine;

// Fog of war of the maps (Docs/Design/MAP_INTEL.md): the terrain is a coarse N x N grid (cell = terrain size / N,
// 32 m on the 6400 m map). Two layers:
//  - explored: a cell is explored once any vision source (truck, base, radar, outpost) covered it. Bit-packed
//    (N*N/8 bytes, ~5 KB) and saved as a base64 string in SaveData.fog.
//  - visible: the cells some vision source covers right now (rebuilt by MapIntel a few times a second, not saved).
//    Only visible cells show live objects; the rest of the explored map shows what was seen last (MapIntel memory).
// Static, like the other per-run state that survives a scene reload (GameManager resets / restores it on start).
public static class FogOfWar
{
    public const int N = 200;
    public static float RevealRadius => 250f * TownSystem.ScoutMul;   // truck sight; survivor scouts (TOWNS.md)

    static readonly byte[] bits = new byte[N * N / 8];
    static readonly byte[] visible = new byte[N * N];     // 1 = covered by a vision source now
    static readonly byte[] nextVisible = new byte[N * N];
    static int visibleCount;
    static Vector2 origin;
    static Vector2 size = new Vector2(6400f, 6400f);
    static int revealedCount;

    // Bumped whenever the grid changes (the map redraws its fog texture on a new value).
    public static int Version { get; private set; }
    // Bumped whenever the visible set changes.
    public static int VisibleVersion { get; private set; }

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
        Array.Clear(visible, 0, visible.Length);
        visibleCount = 0;
        VisibleVersion++;
        revealedCount = 0;
        Version++;
    }

    public static bool Get(int cx, int cz)
    {
        int i = cz * N + cx;
        return (bits[i >> 3] & (1 << (i & 7))) != 0;
    }

    public static float CellSize => size.x / N;
    public static Vector2 Origin => origin;
    public static Vector2 Size => size;

    // Cell index (z * N + x) of a world point, -1 off the terrain.
    public static int CellOf(Vector3 world)
    {
        int cx = Mathf.FloorToInt((world.x - origin.x) / size.x * N);
        int cz = Mathf.FloorToInt((world.z - origin.y) / size.y * N);
        if (cx < 0 || cz < 0 || cx >= N || cz >= N) return -1;
        return cz * N + cx;
    }

    public static Vector3 CellCenter(int cx, int cz) => new Vector3(origin.x + (cx + 0.5f) * size.x / N, 0f, origin.y + (cz + 0.5f) * size.y / N);

    public static bool GetIndex(int i) => (bits[i >> 3] & (1 << (i & 7))) != 0;

    // Debug "reveal all" shows everything without touching the saved grid.
    public static bool Revealed(Vector3 world)
    {
        if (DebugOptions.RevealMap) return true;
        int i = CellOf(world);
        return i >= 0 && GetIndex(i);
    }

    // Is this point covered by a vision source right now (live objects are shown there)?
    public static bool Visible(Vector3 world)
    {
        if (DebugOptions.RevealMap) return true;
        int i = CellOf(world);
        return i >= 0 && visible[i] != 0;
    }

    // Without the debug "reveal all" (the map memory must not learn from it).
    public static bool VisibleRaw(int i) => i >= 0 && visible[i] != 0;

    public static bool VisibleIndex(int i) => DebugOptions.RevealMap || (i >= 0 && visible[i] != 0);

    // ---------- live vision (MapIntel rebuilds it: BeginVision, Stamp per source, EndVision) ----------

    public static void BeginVision() => Array.Clear(nextVisible, 0, nextVisible.Length);

    // Marks the disc as visible now and explores it.
    public static void Stamp(Vector3 world, float radius)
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
            nextVisible[i] = 1;
            byte mask = (byte)(1 << (i & 7));
            if ((bits[i >> 3] & mask) != 0) continue;
            bits[i >> 3] |= mask;
            revealedCount++;
            changed = true;
        }
        if (changed) Version++;
    }

    // Marks a rectangle of cells (a radar sector) as visible now and explores it.
    public static void StampCells(int x0, int z0, int x1, int z1)
    {
        bool changed = false;
        for (int z = Mathf.Max(0, z0); z <= Mathf.Min(N - 1, z1); z++)
        for (int x = Mathf.Max(0, x0); x <= Mathf.Min(N - 1, x1); x++)
        {
            int i = z * N + x;
            nextVisible[i] = 1;
            byte mask = (byte)(1 << (i & 7));
            if ((bits[i >> 3] & mask) != 0) continue;
            bits[i >> 3] |= mask;
            revealedCount++;
            changed = true;
        }
        if (changed) Version++;
    }

    public static void EndVision()
    {
        bool changed = false;
        int count = 0;
        for (int i = 0; i < visible.Length; i++)
        {
            byte v = nextVisible[i];
            if (v != visible[i]) { visible[i] = v; changed = true; }
            count += v;
        }
        visibleCount = count;
        if (changed) VisibleVersion++;
    }

    public static int VisibleCount => visibleCount;

    // Hint reveals are also visible for a moment, so the map memory learns what is there (a recon report).
    struct Pulse { public Vector3 pos; public float radius, until; }
    static readonly List<Pulse> pulses = new List<Pulse>();

    public static void StampPulses()
    {
        for (int i = pulses.Count - 1; i >= 0; i--)
        {
            if (Time.time > pulses[i].until) { pulses.RemoveAt(i); continue; }
            Stamp(pulses[i].pos, pulses[i].radius);
        }
    }

    // Reveals a disc anywhere (quest hints), independent of the truck's position.
    public static void RevealDisc(Vector3 world, float radius)
    {
        pulses.Add(new Pulse { pos = world, radius = radius, until = Time.time + 2f });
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
