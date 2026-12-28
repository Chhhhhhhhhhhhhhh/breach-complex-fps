using UnityEditor;
using UnityEngine;

namespace TacOps.Editor
{
    // Small mono attack transients must not acquire codec pre-echo or streaming latency.
    internal sealed class FieldReportImport : AssetPostprocessor
    {
        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Resources/FieldReports/", System.StringComparison.Ordinal) &&
                !assetPath.StartsWith("Assets/Resources/Footfalls/", System.StringComparison.Ordinal)) return;
            var importer = (AudioImporter)assetImporter;
            var settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.PCM;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            settings.preloadAudioData = true;
            importer.defaultSampleSettings = settings;
        }
    }
}
