using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace Planetarium.EditorTools
{
    /// <summary>
    /// AudioMixer с группами Master → Music, SFX и двумя снапшотами: Normal и Focus (музыка тише на 8 дБ).
    /// У Unity нет публичного API для создания микшера, поэтому ассет пишется в формате YAML напрямую
    /// (тот же формат, что сохраняет редактор). Идентификаторы детерминированы — повторный запуск даёт тот же файл.
    /// </summary>
    public static class MixerBuilder
    {
        public const string MixerPath = PlanetariumPaths.Audio + "/PlanetariumMixer.mixer";

        public const float MusicNormalDb = -4f;
        public const float MusicFocusDb = -12f;

        public static AudioMixer Build()
        {
            PlanetariumPaths.EnsureAllFolders();
            string full = PlanetariumPaths.ProjectRelativeToFull(MixerPath);
            string yaml = Yaml();
            if (!File.Exists(full) || File.ReadAllText(full) != yaml)
            {
                File.WriteAllText(full, yaml, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(MixerPath, ImportAssetOptions.ForceUpdate);
            }
            return AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        }

        static string G(string seed)
        {
            // Детерминированный GUID (32 hex) из строки
            using var md5 = System.Security.Cryptography.MD5.Create();
            var h = md5.ComputeHash(Encoding.UTF8.GetBytes("PlanetariumMixer/" + seed));
            var sb = new StringBuilder(32);
            foreach (var b in h) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        static string Yaml()
        {
            string masterId = G("master"), musicId = G("music"), sfxId = G("sfx");
            string masterVol = G("master.vol"), musicVol = G("music.vol"), sfxVol = G("sfx.vol");
            string masterPitch = G("master.pitch"), musicPitch = G("music.pitch"), sfxPitch = G("sfx.pitch");

            var sb = new StringBuilder();
            sb.Append("%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n");

            // Контроллер микшера
            sb.Append("--- !u!241 &24100000\nAudioMixerController:\n");
            Header(sb, 0, "PlanetariumMixer");
            sb.Append("  m_OutputGroup: {fileID: 0}\n");
            sb.Append("  m_MasterGroup: {fileID: 24300002}\n");
            sb.Append("  m_Snapshots:\n  - {fileID: 24500006}\n  - {fileID: 24500008}\n");
            sb.Append("  m_StartSnapshot: {fileID: 24500006}\n");
            sb.Append("  m_SuspendThreshold: -80\n  m_EnableSuspend: 1\n  m_UpdateMode: 1\n");
            sb.Append("  m_ExposedParameters: []\n");
            sb.Append($"  m_AudioMixerGroupViews:\n  - guids:\n    - {masterId}\n    - {musicId}\n    - {sfxId}\n    name: View\n");
            sb.Append("  m_CurrentViewIndex: 0\n  m_TargetSnapshot: {fileID: 24500006}\n");

            Group(sb, 24300002, "Master", masterId, masterVol, masterPitch, 24400004, "  m_Children:\n  - {fileID: 24300010}\n  - {fileID: 24300012}\n");
            Effect(sb, 24400004, G("master.fx"), G("master.mix"));
            Group(sb, 24300010, "Music", musicId, musicVol, musicPitch, 24400014, "  m_Children: []\n");
            Effect(sb, 24400014, G("music.fx"), G("music.mix"));
            Group(sb, 24300012, "SFX", sfxId, sfxVol, sfxPitch, 24400016, "  m_Children: []\n");
            Effect(sb, 24400016, G("sfx.fx"), G("sfx.mix"));

            Snapshot(sb, 24500006, "Normal", G("snap.normal"), musicVol, MusicNormalDb);
            Snapshot(sb, 24500008, "Focus", G("snap.focus"), musicVol, MusicFocusDb);
            return sb.ToString();
        }

        static void Header(StringBuilder sb, int hideFlags, string name)
        {
            sb.Append($"  m_ObjectHideFlags: {hideFlags}\n");
            sb.Append("  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n");
            sb.Append($"  m_Name: {name}\n");
        }

        static void Group(StringBuilder sb, long fileId, string name, string groupId, string vol, string pitch, long effectId, string children)
        {
            sb.Append($"--- !u!243 &{fileId}\nAudioMixerGroupController:\n");
            Header(sb, 0, name);
            sb.Append("  m_AudioMixer: {fileID: 24100000}\n");
            sb.Append($"  m_GroupID: {groupId}\n");
            sb.Append(children);
            sb.Append($"  m_Volume: {vol}\n  m_Pitch: {pitch}\n  m_Send: 00000000000000000000000000000000\n");
            sb.Append($"  m_Effects:\n  - {{fileID: {effectId}}}\n");
            sb.Append("  m_UserColorIndex: 0\n  m_Mute: 0\n  m_Solo: 0\n  m_BypassEffects: 0\n");
        }

        static void Effect(StringBuilder sb, long fileId, string effectId, string mixId)
        {
            sb.Append($"--- !u!244 &{fileId}\nAudioMixerEffectController:\n");
            Header(sb, 3, "");
            sb.Append($"  m_EffectID: {effectId}\n  m_EffectName: Attenuation\n  m_MixLevel: {mixId}\n");
            sb.Append("  m_Parameters: []\n  m_SendTarget: {fileID: 0}\n  m_EnableWetMix: 0\n  m_Bypass: 0\n");
        }

        static void Snapshot(StringBuilder sb, long fileId, string name, string snapId, string musicVol, float musicDb)
        {
            sb.Append($"--- !u!245 &{fileId}\nAudioMixerSnapshotController:\n");
            Header(sb, 0, name);
            sb.Append("  m_AudioMixer: {fileID: 24100000}\n");
            sb.Append($"  m_SnapshotID: {snapId}\n");
            sb.Append($"  m_FloatValues:\n    {musicVol}: {musicDb.ToString(System.Globalization.CultureInfo.InvariantCulture)}\n");
            sb.Append("  m_TransitionOverrides: {}\n");
        }
    }
}
