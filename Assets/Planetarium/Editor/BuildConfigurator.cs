using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace Planetarium.EditorTools
{
    /// <summary>
    /// Planetarium → Configure Build Settings: Android / Meta Quest 3.
    ///  • Player: IL2CPP, ARM64, Vulkan, ASTC, Linear, minSdk 32 (Android 12L), targetSdk 34;
    ///  • OpenXR (Android): Meta Quest Support (Quest 3 в Target Devices), Single Pass Instanced, foveation;
    ///    отключается Android XR (Google) — для Quest не нужен;
    ///  • URP-ассеты: MSAA 4x, HDR выкл., Render Scale 1.0, SRP Batcher, без теней;
    ///  • сцена Planetarium первой в Build Settings.
    /// </summary>
    public static class BuildConfigurator
    {
        public const string PackageName = "com.planetarium.solarsystemvr";

        [MenuItem("Planetarium/Configure Build Settings", priority = 1)]
        public static void ConfigureMenu()
        {
            var report = new StringBuilder();
            Configure(report);
            Debug.Log(report.ToString());
        }

        public static void Configure(StringBuilder report)
        {
            report.AppendLine("[Planetarium] Configure Build Settings");
            var android = NamedBuildTarget.Android;

            // ---------- Player ----------
            PlayerSettings.productName = "VR-планетарий";
            PlayerSettings.SetApplicationIdentifier(android, PackageName);
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)34;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Low);
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            report.AppendLine($"Player: IL2CPP, ARM64, Vulkan, ASTC, Linear, minSdk 32, targetSdk 34, id {PackageName}");
            ConfigureIcon(report);

            // ---------- XR Plug-in Management ----------
            var generalSettings = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if (generalSettings != null && generalSettings.Manager != null)
            {
                var loaders = generalSettings.Manager.activeLoaders;
                bool hasOpenXR = loaders.Any(l => l is OpenXRLoader);
                report.AppendLine($"XR Plug-in Management (Android): OpenXR {(hasOpenXR ? "включён" : "НЕ включён — включите вручную")}");
            }

            // ---------- OpenXR ----------
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (settings != null)
            {
                settings.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
                foreach (var f in settings.GetFeatures())
                {
                    string type = f.GetType().Name;
                    if (type == "MetaQuestFeature")
                    {
                        f.enabled = true;
                        EnableQuest3(f);
                    }
                    else if (type == "FoveatedRenderingFeature")
                    {
                        f.enabled = true;
                    }
                    else if (type.StartsWith("AndroidXR"))
                    {
                        f.enabled = false; // Google Android XR — не для Quest
                    }
                    else if (type == "MetaQuestTouchPlusControllerProfile" || type == "OculusTouchControllerProfile")
                    {
                        f.enabled = true;
                    }
                }
                TrySetFoveationApi(settings, report);
                EditorUtility.SetDirty(settings);
                report.AppendLine("OpenXR (Android): Meta Quest Support + Quest 3, Single Pass Instanced, Touch-профили, Android XR выкл.");
            }
            else report.AppendLine("  ! OpenXR settings для Android не найдены");

            // ---------- URP ----------
            var assets = new HashSet<UniversalRenderPipelineAsset>();
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset def) assets.Add(def);
            for (int i = 0; i < QualitySettings.count; i++)
                if (QualitySettings.GetRenderPipelineAssetAt(i) is UniversalRenderPipelineAsset q) assets.Add(q);
            foreach (var urp in assets)
            {
                urp.msaaSampleCount = 4;
                urp.supportsHDR = false;
                urp.renderScale = 1f;
                urp.useSRPBatcher = true;
                var so = new SerializedObject(urp);
                SetBool(so, "m_MainLightShadowsSupported", false);
                SetBool(so, "m_AdditionalLightShadowsSupported", false);
                SetBool(so, "m_SupportsSoftShadows", false);
                SetBool(so, "m_RequireDepthTexture", false);
                SetBool(so, "m_RequireOpaqueTexture", false);
                SetInt(so, "m_AdditionalLightsRenderingMode", 2); // Per Vertex — дёшево, точечный свет Солнца работает
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(urp);
            }
            report.AppendLine($"URP: {assets.Count} ассет(а): MSAA 4x, HDR выкл., Render Scale 1.0, SRP Batcher, без теней");

            SetSceneFirstInBuild();
            report.AppendLine("Build Settings: сцена Planetarium первая");
            AssetDatabase.SaveAssets();
        }

        static void EnableQuest3(OpenXRFeature f)
        {
            var so = new SerializedObject(f);
            var devices = so.FindProperty("targetDevices");
            if (devices == null || !devices.isArray) return;
            for (int i = 0; i < devices.arraySize; i++)
            {
                var d = devices.GetArrayElementAtIndex(i);
                var manifest = d.FindPropertyRelative("manifestName");
                var enabled = d.FindPropertyRelative("enabled");
                if (manifest != null && enabled != null && manifest.stringValue == "eureka")
                    enabled.boolValue = true; // eureka — внутреннее имя Quest 3
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void TrySetFoveationApi(OpenXRSettings settings, StringBuilder report)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var prop = typeof(OpenXRSettings).GetProperty("foveatedRenderingApi", flags);
            var field = prop == null ? typeof(OpenXRSettings).GetField("m_foveatedRenderingApi", flags) : null;
            var enumType = prop != null ? prop.PropertyType : field?.FieldType;
            if (enumType == null || !enumType.IsEnum || !System.Enum.IsDefined(enumType, "SRPFoveation"))
            {
                report.AppendLine("  Foveated Rendering: API в этой версии OpenXR не найден, пропущено");
                return;
            }
            var value = System.Enum.Parse(enumType, "SRPFoveation");
            if (prop != null && prop.CanWrite) prop.SetValue(settings, value);
            else field?.SetValue(settings, value);
            report.AppendLine("  Foveated Rendering: SRP Foveation (уровень задаёт FoveationSetup в сцене)");
        }

        static void SetBool(SerializedObject so, string name, bool v)
        {
            var p = so.FindProperty(name);
            if (p != null) p.boolValue = v;
        }

        static void SetInt(SerializedObject so, string name, int v)
        {
            var p = so.FindProperty(name);
            if (p != null) p.intValue = v;
        }

        public const string IconPath = PlanetariumPaths.Textures + "/Icon/app_icon.png";

        /// <summary>Иконка приложения: Textures/Icon/app_icon.png (квадрат 1024×1024) — значок по умолчанию и Android Legacy/Round.</summary>
        static void ConfigureIcon(StringBuilder report)
        {
            var importer = AssetImporter.GetAtPath(IconPath) as TextureImporter;
            if (importer == null)
            {
                report.AppendLine($"Иконка: файл {IconPath} не найден — используется значок Unity");
                return;
            }
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 1024;
            importer.SaveAndReimport();
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);

            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { tex }, IconKind.Any);
            int count = 0;
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.Android))
            {
                var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
                bool changed = false;
                foreach (var icon in icons)
                {
                    // Адаптивные иконки (2 слоя: фон и передний план) не трогаем — для них нужна отдельная раскладка
                    if (icon.maxLayerCount != 1) continue;
                    icon.SetTexture(tex);
                    changed = true;
                    count++;
                }
                if (changed) PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
            }
            report.AppendLine($"Иконка: {IconPath} (Android: {count} размеров)");
        }

        public static void SetSceneFirstInBuild()
        {
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(PlanetariumPaths.ScenePath, true) };
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path != PlanetariumPaths.ScenePath)
                    scenes.Add(new EditorBuildSettingsScene(s.path, false));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
