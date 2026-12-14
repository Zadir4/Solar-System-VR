using System.IO;
using UnityEditor;
using UnityEngine;

namespace Planetarium.EditorTools
{
    /// <summary>Пути проекта и общие хелперы для идемпотентного создания ассетов.</summary>
    public static class PlanetariumPaths
    {
        public const string Root = "Assets/Planetarium";
        public const string Data = Root + "/Data";
        public const string Meshes = Data + "/Meshes";
        public const string Source = Data + "/Source";
        public const string DescriptionsDocx = Source + "/Информация о солнечной системе.docx";
        public const string Materials = Root + "/Materials";
        public const string Shaders = Root + "/Shaders";
        public const string Audio = Root + "/Audio";
        public const string Textures = Root + "/Textures";
        public const string PlanetTextures = Textures + "/Planets";
        public const string SkyTextures = Textures + "/Sky";
        public const string UiTextures = Textures + "/UI";
        public const string Fonts = Root + "/Fonts";
        public const string Prefabs = Root + "/Prefabs";
        public const string Scenes = Root + "/Scenes";
        public const string ScenePath = Scenes + "/Planetarium.unity";
        public const string ModelPath = "Assets/Assets Solar System/солнечная система.glb";

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        public static void EnsureAllFolders()
        {
            foreach (var p in new[] { Data, Meshes, Source, Materials, Shaders, Audio, PlanetTextures, SkyTextures, UiTextures, Fonts, Prefabs, Scenes })
                EnsureFolder(p);
        }

        /// <summary>
        /// Создаёт ассет или обновляет существующий «на месте» (GUID сохраняется, ссылки не ломаются).
        /// </summary>
        public static T CreateOrReplace<T>(T asset, string path) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(asset, path);
                return asset;
            }
            EditorUtility.CopySerialized(asset, existing);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(asset);
            return existing;
        }

        public static Material GetOrCreateMaterial(string name, string shaderName)
        {
            string path = $"{Materials}/{name}.mat";
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError($"[Planetarium] Шейдер не найден: {shaderName}");
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static string ProjectRelativeToFull(string assetPath) =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
    }
}
