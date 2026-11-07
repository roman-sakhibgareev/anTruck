using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Play-session telemetry for balance work (Docs/Design/SESSION_LOG.md). Writes one JSON object per line to
// <folder of the .exe>/SessionLogs/session_<date>_<time>.jsonl in every build (a friend can send the file), analysed by
// Tools/analyze_session.py. Events: kill, pickup, hill, unload, death, wave, snap (every SnapInterval s (5)).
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
            Path = System.IO.Path.Combine(dir, "session_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".jsonl");
            writer = new StreamWriter(Path, false, new UTF8Encoding(false));
            lastFlush = Time.realtimeSinceStartup;
            Raw("{\"e\":\"start\",\"version\":\"" + Application.version + "\",\"wall\":\"" + DateTime.Now.ToString("s") + "\"}");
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
