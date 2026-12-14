using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Planetarium.EditorTools
{
    /// <summary>
    /// Импорт аудио для Android: музыка — Vorbis + Streaming, короткие звуки — ADPCM + Decompress On Load.
    /// </summary>
    public static class AudioImportSettings
    {
        public static void Apply(StringBuilder report)
        {
            string folder = PlanetariumPaths.ProjectRelativeToFull(PlanetariumPaths.Audio);
            if (!Directory.Exists(folder)) return;
            foreach (var f in Directory.GetFiles(folder))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".wav" && ext != ".ogg" && ext != ".mp3") continue;
                string path = $"{PlanetariumPaths.Audio}/{Path.GetFileName(f)}";
                if (!(AssetImporter.GetAtPath(path) is AudioImporter ai)) continue;
                bool music = Path.GetFileName(f).StartsWith("music_");

                var s = new AudioImporterSampleSettings
                {
                    loadType = music ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad,
                    compressionFormat = music ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM,
                    quality = music ? 0.55f : 1f,
                    sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                    preloadAudioData = !music
                };
                ai.defaultSampleSettings = s;
                ai.SetOverrideSampleSettings(BuildTargetGroup.Android.ToString(), s);
                ai.forceToMono = false;
                ai.loadInBackground = music;
                ai.SaveAndReimport();
            }
            report?.AppendLine("Аудио: музыка Vorbis/Streaming, звуки ADPCM/Decompress On Load");
        }
    }
}
