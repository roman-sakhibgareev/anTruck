using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Play-session telemetry for balance work (Docs/Design/SESSION_LOG.md). Writes one JSON object per line to
// <folder of the .exe>/SessionLogs/session_v<version>_save<seed>s<slot>_<date>_<time>.jsonl in every build (a friend can send the file), analysed by
// Tools/analyze_session.py. Events: kill, pickup, hill, unload, death, wave, hurt (truck damage per second by kind), buy (purchase: method name, price, bio left), snap (every SnapInterval s (5)).
// Everything is cheap string appends; the file is flushed every few seconds and on quit.
public static class SessionLog
{
    public static bool Enabled = true;
    public const float SnapInterval = 5f;

    static StreamWriter writer;
    static float lastFlush;
    static readonly StringBuilder sb = new StringBuilder(256);

    // Tag for the next orb drop(s): who made the loot ("kill", "hill", ...). Read once by BiomassSystem.Drop.
    public static string DropSource;
    public static string TakeSource() { string s = DropSource ?? "other"; DropSource = null; return s; }

    public static string Path { get; private set; }

    // Damage the player truck took, summed per second by kind (ram, bite, spike, impact, other); written as a "hurt" event.
    static float hurtStart = -1f;
    static readonly string[] hurtKinds = { "ram", "bite", "spike", "impact", "other" };
    static readonly float[] hurtSum = new float[5];

    public static void Hurt(string kind, float amount)
    {
        var game = GameManager.Instance;
        if (game == null || !game.IsStarted || amount <= 0f) return;
        if (hurtStart >= 0f && game.GameTime - hurtStart >= 1f) FlushHurt();
        if (hurtStart < 0f) hurtStart = game.GameTime;
        int i = Array.IndexOf(hurtKinds, kind);
        hurtSum[i < 0 ? 4 : i] += amount;
    }

    static void FlushHurt()
    {
        if (hurtStart < 0f) return;
        hurtStart = -1f;
        float total = 0f;
        for (int i = 0; i < hurtSum.Length; i++) total += hurtSum[i];
        var r = hurtSum;
        float ram = r[0], bite = r[1], spike = r[2], impact = r[3], other = r[4];
        Array.Clear(hurtSum, 0, hurtSum.Length);
        if (total <= 0f) return;
        var lt = GameManager.Instance != null ? GameManager.Instance.LocalTruck : null;
        var p = lt != null ? lt.transform.position : Vector3.zero;
        Event("hurt", "total", total, "ram", ram, "bite", bite, "spike", spike, "impact", impact, "other", other,
            "x", Mathf.Round(p.x), "z", Mathf.Round(p.z));
    }

    static bool Open()
    {
        if (writer != null) return true;
        if (!Enabled) return false;
        try
        {
            // Next to the .exe (in the editor: next to the Assets folder); if that folder is not writable, the user data folder.
            string dir = System.IO.Path.Combine(Directory.GetParent(Application.dataPath).FullName, "SessionLogs");
            try { Directory.CreateDirectory(dir); File.WriteAllText(System.IO.Path.Combine(dir, ".w"), ""); }
            catch (Exception)
            {
                dir = System.IO.Path.Combine(Application.persistentDataPath, "sessions");
                Directory.CreateDirectory(dir);
            }
            Path = System.IO.Path.Combine(dir, "session_v" + Application.version + "_save" + (GameManager.Instance != null ? GameManager.Instance.Seed : 0) + "s" + SaveSystem.CurrentSlot + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".jsonl");
            writer = new StreamWriter(Path, false, new UTF8Encoding(false));
            lastFlush = Time.realtimeSinceStartup;
            // seed = the world seed saved with the game: the same seed + slot across files means the same save, different sessions.
            var gm = GameManager.Instance;
            Raw("{\"e\":\"start\",\"version\":\"" + Application.version + "\",\"wall\":\"" + DateTime.Now.ToString("s")
                + "\",\"slot\":" + SaveSystem.CurrentSlot + ",\"seed\":" + (gm != null ? gm.Seed : 0)
                + ",\"gameTime\":" + F(gm != null ? gm.GameTime : 0f) + ",\"save\":\"" + (gm != null ? gm.Seed : 0) + "_s" + SaveSystem.CurrentSlot + "\"}");
            return true;
        }
        catch (Exception) { Enabled = false; writer = null; return false; }
    }

    // Closed when a new game / load starts so every run gets its own file.
    public static void Close()
    {
        try { writer?.Flush(); writer?.Dispose(); } catch (Exception) { }
        writer = null;
    }

    static void Raw(string line)
    {
        writer.WriteLine(line);
        if (Time.realtimeSinceStartup - lastFlush > 5f) { writer.Flush(); lastFlush = Time.realtimeSinceStartup; }
    }

    static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    // Builds {"e":name,"t":gameTime, ...pairs}; pairs are key, value (string / number / bool) alternating.
    public static void Event(string name, params object[] kv)
    {
        var game = GameManager.Instance;
        if (game == null || !game.IsStarted || !Open()) return;
        if (hurtStart >= 0f && name != "hurt" && (name == "death" || game.GameTime - hurtStart >= 1f)) FlushHurt();
        sb.Clear();
        sb.Append("{\"e\":\"").Append(name).Append("\",\"t\":").Append(F(game.GameTime));
        for (int i = 0; i + 1 < kv.Length; i += 2)
        {
            sb.Append(",\"").Append(kv[i]).Append("\":");
            switch (kv[i + 1])
            {
                case string s: sb.Append('"').Append(s.Replace("\"", "'")).Append('"'); break;
                case float f: sb.Append(F(f)); break;
                case double d: sb.Append(F((float)d)); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case null: sb.Append("null"); break;
                default: sb.Append(Convert.ToString(kv[i + 1], CultureInfo.InvariantCulture)); break;
            }
        }
        sb.Append('}');
        Raw(sb.ToString());
    }

    // Position fields shared by most events: x, z, and the distance to the base centre.
    public static object[] At(Vector3 p, params object[] more)
    {
        var game = GameManager.Instance;
        float d = game != null ? game.DistToBase(p) : 0f;
        var r = new object[more.Length + 6];
        r[0] = "x"; r[1] = Mathf.Round(p.x); r[2] = "z"; r[3] = Mathf.Round(p.z); r[4] = "d"; r[5] = Mathf.Round(d);
        Array.Copy(more, 0, r, 6, more.Length);
        return r;
    }
}
