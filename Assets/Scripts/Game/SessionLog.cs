using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Local JSONL telemetry; schema and attribution limits: Docs/Design/SESSION_LOG.md.
public static partial class SessionLog
{
    public static bool Enabled = true;
    public const float SnapInterval = 5f;

    static StreamWriter writer;
    static float lastFlush, lastTime;
    public const int Schema = 2;

    // Current group at death, captured before detachment; not historical spawn lineage.
    public static void CaptureKillGroup(AntManager.Ant ant)
    {
        var g = ant.group;
        ant.logGroupId = g != null ? g.id : 0;
        ant.logHome = g is Anthill ? g.id : g is Expedition e ? e.parentId
            : g is Forager f ? f.sourceId : g is Raid r ? r.sourceId : 0;
        ant.logGroup = g is Anthill ? "defender" : g is Expedition ? "expedition"
            : g is Forager ? "forager" : g is Raid raid
                ? raid.hunter ? "hunter" : raid.enraged ? "enraged"
                    : raid.muster != null || raid.Storming ? "base_raider" : "roaming_raid"
            : ant.feral ? "feral" : "ungrouped";
        ant.logGroupState = g is Raid rr ? rr.state.ToString()
            : g is Expedition ee ? ee.state.ToString() : g is Forager ff ? ff.state.ToString() : "";
    }

    static bool testMode;
    public static void MarkTest(bool on) { testMode = on; if (writer != null) Event("test", "active", on); }
    public readonly struct Json { public readonly string Text; public Json(object dto) { Text = JsonUtility.ToJson(dto); } }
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
        if (!Enabled || game == null || !game.IsStarted || amount <= 0f || !Open()) return;
        lastTime = game.GameTime;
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
        Write("hurt", "total", total, "ram", ram, "bite", bite, "spike", spike, "impact", impact, "other", other,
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
            string id = Guid.NewGuid().ToString("N");
            Path = System.IO.Path.Combine(dir, "session_v" + Application.version + "_save" + (GameManager.Instance != null ? GameManager.Instance.Seed : 0) + "s" + SaveSystem.CurrentSlot + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + id.Substring(0, 8) + ".jsonl");
            writer = new StreamWriter(new FileStream(Path, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
            lastFlush = Time.realtimeSinceStartup;
            var gm = GameManager.Instance;
            lastTime = gm != null ? gm.GameTime : 0f;
            combatFrom = lastTime;
            Write("start", "schema", Schema, "session", id, "balance", Balance.Revision,
                "version", Application.version, "buildGuid", Application.buildGUID, "unity", Application.unityVersion,
                "wall", DateTime.Now.ToString("o"), "slot", SaveSystem.CurrentSlot,
                "seed", gm != null ? gm.Seed : 0, "gameTime", lastTime,
                "save", (gm != null ? gm.Seed : 0) + "_s" + SaveSystem.CurrentSlot,
                "difficulty", Difficulty.Current.ToString(), "editor", Application.isEditor, "test", testMode);
            return true;
        }
        catch (Exception) { Enabled = false; writer = null; return false; }
    }

    // Closed when a new game / load starts so every run gets its own file.
    public static void Close()
    {
        if (writer != null) { FlushHurt(); FlushCombat(); Write("end"); }
        try { writer?.Flush(); writer?.Dispose(); } catch (Exception) { }
        writer = null;
        hurtStart = -1f; Array.Clear(hurtSum, 0, hurtSum.Length);
        DropSource = null; ResetTelemetry();
    }

    static void Raw(string line)
    {
        try
        {
            writer?.WriteLine(line);
            if (writer != null && Time.realtimeSinceStartup - lastFlush > 5f) { writer.Flush(); lastFlush = Time.realtimeSinceStartup; }
        }
        catch (Exception) { Enabled = false; try { writer?.Dispose(); } catch (Exception) { } writer = null; }
    }

    static string F(float v) => float.IsNaN(v) || float.IsInfinity(v) ? "null" : v.ToString("0.####", CultureInfo.InvariantCulture);

    // Builds {"e":name,"t":gameTime, ...pairs}; pairs are key, value (string / number / bool) alternating.
    public static void Event(string name, params object[] kv)
    {
        var game = GameManager.Instance;
        if (!Enabled || game == null || !game.IsStarted || !Open()) return;
        lastTime = game.GameTime;
        if (hurtStart >= 0f && name != "hurt" && (name == "death" || game.GameTime - hurtStart >= 1f)) FlushHurt();
        Write(name, kv);
    }

    static void Write(string name, params object[] kv)
    {
        if (writer == null) return;
        sb.Clear();
        sb.Append("{\"e\":"); Quoted(name); sb.Append(",\"t\":").Append(F(lastTime));
        for (int i = 0; i + 1 < kv.Length; i += 2)
        {
            sb.Append(','); Quoted(Convert.ToString(kv[i], CultureInfo.InvariantCulture)); sb.Append(':');
            switch (kv[i + 1])
            {
                case string s: Quoted(s); break;
                case Json json: sb.Append(json.Text); break;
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

    static void Quoted(string value)
    {
        sb.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c); break;
            }
        }
        sb.Append('"');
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
