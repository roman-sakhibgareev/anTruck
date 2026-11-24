using UnityEngine;

// Stateless formation calculations. The caller supplies refreshed direction, time and tuning.
public static class AntFormationMath
{
    public static Vector3 Slot(Vector3 offset, Vector3 travelDirection, float formationRadius, int antCount, bool soldier)
    {
        Vector3 fwd = travelDirection;
        Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
        float r0 = Mathf.Max(0.5f, formationRadius);
        float u = Mathf.Clamp(offset.x / r0, -1f, 1f);   // sideways -1..1
        float v = Mathf.Clamp(offset.z / r0, -1f, 1f);   // depth -1..1
        float size = r0 * Mathf.Clamp(Mathf.Sqrt(antCount / 10f), 0.8f, 2.4f);
        float side, ahead;
        if (soldier)
        {
            side = u * size * 1.5f;
            ahead = size * (0.9f - Mathf.Abs(u) * 1.3f) + v * size * 0.15f;
        }
        else
        {
            side = u * Mathf.Abs(u) * size * 1.1f;
            ahead = -size * (0.5f + (v * 0.5f + 0.5f) * 1.3f);
        }
        return fwd * ahead + right * side;
    }

    // Group wave plus per-ant breathing/wobble; columns halve only the group wave amplitude.
    public static Vector3 Wave(Vector3 offset, Vector3 travelDirection, float time, float groupPhase, int antId,
        bool column, float waveAmp, float waveFreq, float slotDrift)
    {
        Vector3 dir = travelDirection;
        Vector3 perp = new Vector3(-dir.z, 0f, dir.x);
        float t = time;
        float amp = waveAmp * (column ? 0.5f : 1f);
        Vector3 wave = perp * (Mathf.Sin(t * waveFreq + groupPhase) * amp);
        float ph = Phase(antId);
        float breathe = 1f + Mathf.Sin(t * 0.4f + ph) * slotDrift;
        Vector3 slot = offset * (breathe - 1f);
        Vector3 wobble = perp * (Mathf.Sin(t * 1.3f + ph * 1.7f) * slotDrift * 3f)
                       + dir * (Mathf.Sin(t * 0.9f + ph * 2.3f) * slotDrift * 3f);
        return wave + slot + wobble;
    }

    // 0..2pi, fixed for the ant.
    public static float Phase(int antId)
    {
        uint h = (uint)antId * 2246822519u;
        h ^= h >> 15;
        return (h % 6283u) * 0.001f;
    }

}
