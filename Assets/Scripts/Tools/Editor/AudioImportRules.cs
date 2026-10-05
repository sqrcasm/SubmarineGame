using UnityEditor;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Import settings for the synthesized audio: mono Vorbis everywhere; short one-shots decompress on load (no
    /// runtime decode cost), long one-shots and loops stay compressed in memory, the ambience beds stream.
    /// </summary>
    public class AudioImportRules : AssetPostprocessor
    {
        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Audio/")) return;
            var importer = (AudioImporter)assetImporter;
            importer.forceToMono = true;
            importer.loadInBackground = true;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.sampleRateSetting = AudioSampleRateSetting.OptimizeSampleRate;
            bool ambience = assetPath.Contains("/Loops/Amb_");
            bool loop = assetPath.Contains("/Loops/");
            bool longShot = assetPath.Contains("Distant") || assetPath.Contains("Whale") || assetPath.Contains("Groan") ||
                            assetPath.Contains("HullImpactHeavy") || assetPath.Contains("Clamps");
            settings.quality = ambience ? 0.45f : 0.6f;
            settings.loadType = ambience ? AudioClipLoadType.Streaming
                : loop || longShot ? AudioClipLoadType.CompressedInMemory
                : AudioClipLoadType.DecompressOnLoad;
            settings.preloadAudioData = !ambience;
            importer.defaultSampleSettings = settings;
        }
    }
}
