using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Planetarium.EditorTools
{
    /// <summary>
    /// Пакетный режим (CI / проверка без открытия редактора):
    ///   Unity -batchmode -projectPath … -executeMethod Planetarium.EditorTools.BatchTools.BuildAll -quit
    ///   … -executeMethod Planetarium.EditorTools.BatchTools.RenderPreview -previewOut C:/tmp
    ///   … -buildTarget Android -executeMethod Planetarium.EditorTools.BatchTools.BuildApk
    /// Меню Planetarium → Debug → Render Preview делает то же в редакторе.
    /// </summary>
    public static class BatchTools
    {
        public static void BuildAll()
        {
            var sb = new StringBuilder();
            BuildConfigurator.Configure(sb);
            Debug.Log(sb.ToString());
            Debug.Log(SceneBuilder.BuildScene());
        }

        [MenuItem("Planetarium/Debug/Render Preview", priority = 100)]
        public static void RenderPreviewMenu()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "PlanetariumPreview"));
            Render(dir);
            EditorUtility.RevealInFinder(dir);
        }

        public static void RenderPreview()
        {
            string dir = GetArg("-previewOut") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "PlanetariumPreview"));
            Render(dir);
        }

        static void Render(string dir)
        {
            Directory.CreateDirectory(dir);
            var scene = EditorSceneManager.OpenScene(PlanetariumPaths.ScenePath, OpenSceneMode.Single);
            var system = UnityEngine.Object.FindAnyObjectByType<SolarSystemRoot>();
            var controller = UnityEngine.Object.FindAnyObjectByType<PlanetariumController>();
            system.EditorPreview();
            system.asteroidBelt.Build();

            var camGo = new GameObject("PreviewCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 90f;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 200f;
            cam.allowMSAA = true;
            var headPos = new Vector3(0f, 1.6f, 0f);
            cam.transform.SetPositionAndRotation(headPos, Quaternion.LookRotation(new Vector3(0f, -0.12f, 1f)));
            system.PlaceInFront(cam.transform);
            system.EditorPreview();

            RenderTo(cam, system, Path.Combine(dir, "01_overview.png"));

            // Обучение (первая и последняя страницы)
            if (controller.tutorial != null)
            {
                var tut = controller.tutorial;
                tut.Open(cam.transform);
                tut.canvasGroup.alpha = 1f;
                tut.panel.localScale = Vector3.one;
                RenderTo(cam, system, Path.Combine(dir, "04_tutorial_1.png"));
                while (tut.Next()) { }
                RenderTo(cam, system, Path.Combine(dir, "04_tutorial_last.png"));
                tut.canvasGroup.alpha = 0f;
                tut.gameObject.SetActive(false);
            }

            // Наведение на Юпитер
            var jupiter = system.bodies.First(b => b.data.id == "jupiter");
            jupiter.SetHighlight(1f);
            jupiter.ForceApply();
            if (controller.hoverLabel != null)
            {
                var lbl = controller.hoverLabel;
                lbl.text.text = jupiter.data.displayName;
                lbl.canvasGroup.alpha = 1f;
                lbl.transform.position = jupiter.labelAnchor.position;
                lbl.transform.rotation = Quaternion.LookRotation(lbl.transform.position - cam.transform.position);
            }
            RenderTo(cam, system, Path.Combine(dir, "02_hover.png"));
            jupiter.SetHighlight(0f);
            jupiter.ForceApply();
            if (controller.hoverLabel != null) controller.hoverLabel.canvasGroup.alpha = 0f;

            // Фокус на нескольких телах: имитация конечного состояния анимации
            foreach (var id in new[] { "earth", "saturn", "sun", "uranus" })
            {
                var body = system.bodies.First(b => b.data.id == id);
                SimulateFocus(controller, system, body, cam.transform);
                RenderTo(cam, system, Path.Combine(dir, $"03_focus_{id}.png"));
                ResetFocus(system, body, controller);
            }

            UnityEngine.Object.DestroyImmediate(camGo);
            Debug.Log($"[Planetarium] Превью сохранены в {dir}");
            EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single); // сбросить изменения в памяти
        }

        static void SimulateFocus(PlanetariumController c, SolarSystemRoot system, CelestialBody body, Transform head)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            Vector3 target = head.position + fwd * c.focusDistance + Vector3.down * c.focusDrop - right * c.focusLeftShift;
            float worldRadiusAtOne = body.visualRadius * body.transform.parent.lossyScale.x;
            body.IsDetached = true;
            body.transform.position = target;
            body.ScaleMultiplier = body.data.focusDiameter * 0.5f / worldRadiusAtOne;
            Vector3 pole = body.tiltPivot.up;
            Vector3 toViewer = (head.position - target).normalized;
            float a = Vector3.Angle(pole, toViewer);
            float opening = Mathf.Abs(90f - a);
            if (opening < c.minEquatorOpeningDeg)
            {
                Vector3 np = Vector3.RotateTowards(pole, a <= 90f ? toViewer : -toViewer, (c.minEquatorOpeningDeg - opening) * Mathf.Deg2Rad, 0f);
                body.manipPivot.rotation = Quaternion.FromToRotation(pole, np) * body.manipPivot.rotation;
            }
            system.SetFadeExcept(body, c.fadedLevel);
            body.SetFade(1f);
            body.SetFocusLight(1f, (-fwd * 0.75f + Vector3.up * 0.45f - right * 0.55f).normalized);
            if (body.data.kind == CelestialBodyKind.Star) body.SetDim(c.sunFocusDim);
            foreach (var b in system.bodies) b.ForceApply();

            var panel = c.infoPanel;
            float r = body.data.focusDiameter * 0.5f * (body.data.hasRings ? body.data.ringRadii.y : 1f);
            Vector3 panelPos = target + right * (r + c.panelGap) + Vector3.up * c.focusDrop * 0.5f;
            panel.Show(body.data);
            panel.canvasGroup.alpha = 1f;
            panel.panel.localScale = Vector3.one;
            panel.transform.position = panelPos;
            panel.transform.rotation = Quaternion.LookRotation(panelPos - head.position, Vector3.up);
        }

        static void ResetFocus(SolarSystemRoot system, CelestialBody body, PlanetariumController c)
        {
            body.IsDetached = false;
            body.ScaleMultiplier = 1f;
            body.manipPivot.localRotation = Quaternion.identity;
            body.SetFocusLight(0f, Vector3.forward);
            body.SetDim(0f);
            system.SetFadeExcept(null, 1f);
            foreach (var b in system.bodies) b.ForceApply();
            system.EditorPreview();
            c.infoPanel.canvasGroup.alpha = 0f;
            c.infoPanel.gameObject.SetActive(false);
        }

        static void RenderTo(Camera cam, SolarSystemRoot system, string path)
        {
            Shader.SetGlobalVector("_PlanetariumSunPos", system.sun.transform.position);
            Canvas.ForceUpdateCanvases();
            system.asteroidBelt.Draw();
            var rt = new RenderTexture(1600, 1000, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
        }

        public static void BuildApk()
        {
            var sb = new StringBuilder();
            BuildConfigurator.Configure(sb);
            Debug.Log(sb.ToString());
            if (!File.Exists(PlanetariumPaths.ProjectRelativeToFull(PlanetariumPaths.ScenePath)))
                Debug.Log(SceneBuilder.BuildScene());

            string output = GetArg("-apkOut") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Planetarium.apk"));
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var options = new BuildPlayerOptions
            {
                scenes = new[] { PlanetariumPaths.ScenePath },
                locationPathName = output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            // summary.totalSize — несжатый объём ресурсов; реальный размер APK берём у файла
            long apkBytes = System.IO.File.Exists(options.locationPathName) ? new System.IO.FileInfo(options.locationPathName).Length : 0;
            Debug.Log($"[Planetarium] Сборка APK: {summary.result}, {apkBytes / (1024 * 1024)} МБ, ошибок {summary.totalErrors}, время {summary.totalTime}");
            if (Application.isBatchMode)
                EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        static string GetArg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
