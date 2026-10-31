using UnityEditor;
using UnityEngine;

// Music under Resources/Music is streamed from disk and compressed (the source WAVs are 13-50 MB each).
public class MusicImportSettings : AssetPostprocessor
{
    void OnPreprocessAudio()
    {
        if (!assetPath.Contains("Resources/Music/")) return;
        var imp = (AudioImporter)assetImporter;
        var s = imp.defaultSampleSettings;
        s.loadType = AudioClipLoadType.Streaming;
        s.compressionFormat = AudioCompressionFormat.Vorbis;
        s.quality = 0.6f;
        imp.defaultSampleSettings = s;
        imp.forceToMono = false;
    }
}
