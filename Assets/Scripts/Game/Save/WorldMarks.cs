using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

// Ground marks (tyre tracks, blood) saved next to each slot as save_slotN.json.marks: a gzip stream,
// ~20 bytes a track quad and ~20 a splat. Written whenever the slot is saved, read when it is
// continued, deleted with it. A missing or broken file just means clean ground.
public static class WorldMarks
{
    const int Magic = 0x4D4B5331; // "MKS1"

    static string PathOf(int slot) => SaveSystem.SlotPath(slot) + ".marks";

    public static void Write(int slot)
    {
        string path = PathOf(slot), tmp = path + ".tmp";
        try
        {
            using (var file = File.Create(tmp))
            using (var gz = new GZipStream(file, System.IO.Compression.CompressionLevel.Fastest))
            using (var w = new BinaryWriter(gz))
            {
                w.Write(Magic);
                if (TyreTracks.Instance != null) TyreTracks.Instance.Write(w); else w.Write(0);
                Blood.WriteAll(w);
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to write ground marks {path}: {e.Message}");
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
        }
    }

    public static void Read(int slot)
    {
        string path = PathOf(slot);
        if (!File.Exists(path)) return;
        try
        {
            using (var file = File.OpenRead(path))
            using (var gz = new GZipStream(file, CompressionMode.Decompress))
            using (var r = new BinaryReader(gz))
            {
                if (r.ReadInt32() != Magic) return;
                if (TyreTracks.Instance != null) TyreTracks.Instance.Read(r);
                else r.ReadInt32();
                Blood.ReadAll(r);
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to read ground marks {path}: {e.Message}");
        }
    }

    public static void Delete(int slot)
    {
        try { File.Delete(PathOf(slot)); } catch (Exception) { }
        try { File.Delete(PathOf(slot) + ".tmp"); } catch (Exception) { }
    }
}
