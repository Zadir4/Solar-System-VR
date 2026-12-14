using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Planetarium.EditorTools
{
    /// <summary>
    /// Planetarium → Build Scene: собирает сцену Assets/Planetarium/Scenes/Planetarium.unity с нуля.
    /// Сцена каждый раз создаётся заново и перезаписывается, ассеты обновляются на месте — повторный запуск
    /// ничего не дублирует.
    /// </summary>
    public static class SceneBuilder
    {
        const string RigPrefab = "Assets/VRTemplateAssets/Prefabs/Setup/Complete XR Origin Set Up Variant.prefab";

        // Объекты шаблона, которые не нужны в стационарном планетарии (перемещение, телепорт, повороты и т.п.)
        static readonly string[] s_DisableNames =
        {
            "Locomotion", "Teleport Interactor", "Near-Far Interactor", "Poke Interactor", "Gaze Interactor",
            "Gaze Stabilized", "Affordance Callouts Left", "Affordance Callouts Right", "TunnelingVignette",
            "Left Controller Teleport Stabilized Origin", "Right Controller Teleport Stabilized Origin",
            "Poke Point Affordances", "Climb Teleport"
        };

        static readonly string[] s_DisableComponentTypes =
        {
            "ControllerInputActionManager", "DynamicMoveProvider", "LocomotionMediator", "XRBodyTransformer",
            "SnapTurnProvider", "ContinuousTurnProvider", "ContinuousMoveProvider", "TeleportationProvider",
            "GrabMoveProvider", "TwoHandedGrabMoveProvider", "ClimbProvider", "GravityProvider", "JumpProvider"
        };

        [MenuItem("Planetarium/Build Scene", priority = 0)]
        public static void BuildSceneMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var report = BuildScene();
            Debug.Log(report);
        }

        public static string BuildScene()
        {
            var report = new StringBuilder();
            report.AppendLine("[Planetarium] Build Scene");
            PlanetariumPaths.EnsureAllFolders();

            // ---------- Ассеты ----------
            var bodiesData = PlanetariumDataBuilder.Build(report).OrderBy(d => d.order).ToList();
            var skyMat = SkyboxBuilder.Build(report);
            ProceduralAudio.GenerateAll(false, report);
            var mixer = MixerBuilder.Build();
            var font = UiAssetsBuilder.BuildFont(bodiesData.Select(d => d.description).Concat(bodiesData.Select(d => d.displayName)).Concat(new[] { HintText, TutorialPanel.FooterNext, TutorialPanel.FooterLast, "0123456789 /" })
                .Concat(TutorialPanel.Pages.Select(p => p.title)).Concat(TutorialPanel.Pages.Select(p => p.body)), report);
            var panelSprite = UiAssetsBuilder.BuildPanelSprite();
            AudioImportSettings.Apply(report);
            var mats = BuildMaterials(bodiesData);

            // ---------- Сцена ----------
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.skybox = skyMat;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.05f, 0.055f, 0.07f);
            RenderSettings.fog = false;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0.3f;

            // Слабый направленный свет — только для моделей контроллеров (планеты освещаются своим шейдером)
            var dirLight = new GameObject("Controllers Fill Light").AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.intensity = 0.6f;
            dirLight.color = new Color(0.85f, 0.9f, 1f);
            dirLight.shadows = LightShadows.None;
            dirLight.transform.rotation = Quaternion.Euler(40f, -30f, 0f);

            // ---------- XR Origin из шаблона ----------
            var rig = BuildRig(report, out var head, out var leftCtrl, out var rightCtrl, out var leftRay, out var rightRay,
                out var leftHaptics, out var rightHaptics, mats.ray);

            // ---------- Солнечная система ----------
            var clockGo = new GameObject("SimulationClock");
            var clock = clockGo.AddComponent<SimulationClock>();

            var rootGo = new GameObject("SolarSystemRoot");
            var system = rootGo.AddComponent<SolarSystemRoot>();
            system.clock = clock;
            var bodiesContainer = new GameObject("Bodies").transform;
            bodiesContainer.SetParent(rootGo.transform, false);
            var orbitsContainer = new GameObject("Orbits").transform;
            orbitsContainer.SetParent(rootGo.transform, false);

            var bodies = new List<CelestialBody>();
            var byId = new Dictionary<string, CelestialBody>();
            foreach (var d in bodiesData)
            {
                var body = CreateBody(d, bodiesContainer, mats);
                bodies.Add(body);
                byId[d.id] = body;
            }
            foreach (var b in bodies)
                if (b.data.parent != null && byId.TryGetValue(b.data.parent.id, out var parent))
                    b.parentBody = parent;

            var lines = new List<OrbitLine>();
            foreach (var b in bodies)
            {
                if (!b.data.HasOrbit) continue;
                var go = new GameObject($"Orbit_{b.data.id}");
                go.transform.SetParent(orbitsContainer, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = mats.orbit;
                lr.useWorldSpace = false;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.lightProbeUsage = LightProbeUsage.Off;
                lr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                var line = go.AddComponent<OrbitLine>();
                line.data = b.data;
                line.followBody = b.parentBody;
                line.width = b.data.kind == CelestialBodyKind.Moon ? 0.003f : 0.0045f;
                line.segments = b.data.kind == CelestialBodyKind.Moon ? 128 : 256;
                b.orbitLine = line;
                lines.Add(line);
            }

            var beltGo = new GameObject("AsteroidBelt");
            beltGo.transform.SetParent(rootGo.transform, false);
            var belt = beltGo.AddComponent<AsteroidBelt>();
            belt.clock = clock;
            belt.system = system;
            belt.material = mats.asteroid;

            system.bodies = bodies.ToArray();
            system.sun = byId.TryGetValue("sun", out var sunBody) ? sunBody : null;
            system.orbitLines = lines.ToArray();
            system.asteroidBelt = belt;

            if (system.sun != null)
            {
                var lightGo = new GameObject("Sun Point Light");
                lightGo.transform.SetParent(system.sun.transform, false);
                var pl = lightGo.AddComponent<Light>();
                pl.type = LightType.Point;
                pl.range = 30f;
                pl.intensity = 2f;
                pl.color = new Color(1f, 0.93f, 0.8f);
                pl.shadows = LightShadows.None;
            }

            // Превью в редакторе: перед камерой по умолчанию (в шлеме система перецентрируется по голове)
            system.transform.position = new Vector3(0f, 1.5f, system.distanceFromUser);
            system.transform.rotation = Quaternion.Euler(-system.tiltTowardViewerDeg, 0f, 0f);
            system.EditorPreview();

            // ---------- UI ----------
            var label = BuildHoverLabel(font, panelSprite, head);
            var panel = BuildInfoPanel(font, panelSprite);
            var hint = BuildHint(font, panelSprite);
            var tutorial = BuildTutorial(font, panelSprite);

            // ---------- Звук ----------
            var audio = BuildAudio(mixer, report);

            // ---------- Контроллер ----------
            var ctrlGo = new GameObject("PlanetariumController");
            var input = ctrlGo.AddComponent<PlanetariumInput>();
            var controller = ctrlGo.AddComponent<PlanetariumController>();
            ctrlGo.AddComponent<FoveationSetup>();
            controller.system = system;
            controller.clock = clock;
            controller.head = head;
            controller.input = input;
            controller.leftRay = leftRay;
            controller.rightRay = rightRay;
            controller.leftController = leftCtrl;
            controller.rightController = rightCtrl;
            controller.leftHaptics = leftHaptics;
            controller.rightHaptics = rightHaptics;
            controller.infoPanel = panel;
            controller.hoverLabel = label;
            controller.hint = hint;
            controller.tutorial = tutorial;
            controller.sound = audio;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, PlanetariumPaths.ScenePath);
            BuildConfigurator.SetSceneFirstInBuild();
            AssetDatabase.SaveAssets();

            report.AppendLine($"Сцена сохранена: {PlanetariumPaths.ScenePath}. Тел: {bodies.Count}, орбит: {lines.Count}, камней в поясе: {belt.count}");
            if (rig == null) report.AppendLine("  ! XR Origin не создан");
            return report.ToString();
        }

        public const string HintText = "Наведите луч на планету и нажмите курок";

        // ---------------------------------------------------------------------------------------------

        struct Mats
        {
            public Dictionary<string, Material> body;
            public Material orbit, ray, ring, halo, asteroid;
        }

        static Mats BuildMaterials(List<CelestialBodyData> data)
        {
            var m = new Mats { body = new Dictionary<string, Material>() };
            foreach (var d in data)
            {
                bool star = d.kind == CelestialBodyKind.Star;
                var mat = PlanetariumPaths.GetOrCreateMaterial($"Body_{d.id}", star ? "Planetarium/Sun" : "Planetarium/PlanetGlow");
                mat.SetTexture("_BaseMap", d.albedo);
                if (star)
                {
                    mat.SetColor("_RimColor", d.rimColor);
                    mat.SetFloat("_Intensity", d.glowIntensity);
                }
                else
                {
                    mat.SetColor("_GlowColor", d.glowColor);
                    mat.SetFloat("_GlowIntensity", d.glowIntensity);
                    mat.SetColor("_RimColor", d.rimColor);
                    mat.SetFloat("_RimIntensity", d.rimIntensity);
                    mat.SetFloat("_SunIntensity", 1.0f);
                }
                m.body[d.id] = mat;
            }

            m.orbit = PlanetariumPaths.GetOrCreateMaterial("Orbit", "Planetarium/GlowLine");
            m.orbit.SetFloat("_Intensity", 1.1f);
            m.ray = PlanetariumPaths.GetOrCreateMaterial("Ray", "Planetarium/GlowLine");
            m.ray.SetColor("_Color", new Color(0.75f, 0.9f, 1f, 0.9f));
            m.ray.SetFloat("_Intensity", 1.2f);
            m.ring = PlanetariumPaths.GetOrCreateMaterial("SaturnRings", "Planetarium/PlanetRing");
            var saturn = data.FirstOrDefault(d => d.hasRings);
            if (saturn != null) m.ring.SetTexture("_BaseMap", saturn.ringTexture);
            m.halo = PlanetariumPaths.GetOrCreateMaterial("SunHalo", "Planetarium/SunHalo");
            m.asteroid = PlanetariumPaths.GetOrCreateMaterial("Asteroid", "Planetarium/Asteroid");
            m.asteroid.enableInstancing = true;
            AssetDatabase.SaveAssets();
            return m;
        }

        static CelestialBody CreateBody(CelestialBodyData d, Transform parent, Mats mats)
        {
            var go = new GameObject($"Body_{d.id}");
            go.transform.SetParent(parent, false);
            var body = go.AddComponent<CelestialBody>();
            body.data = d;

            var col = go.AddComponent<SphereCollider>();
            body.hitCollider = col;
            var inter = go.AddComponent<XRSimpleInteractable>();
            body.interactable = inter;

            var manip = new GameObject("Manip").transform;
            manip.SetParent(go.transform, false);
            var tilt = new GameObject("Tilt").transform;
            tilt.SetParent(manip, false);
            var spin = new GameObject("Spin").transform;
            spin.SetParent(tilt, false);
            body.manipPivot = manip;
            body.tiltPivot = tilt;
            body.spinPivot = spin;

            var meshGo = new GameObject("Mesh");
            meshGo.transform.SetParent(spin, false);
            meshGo.AddComponent<MeshFilter>().sharedMesh = d.mesh;
            var mr = meshGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mats.body[d.id];
            SetupRenderer(mr);
            body.bodyRenderer = mr;

            if (d.hasRings)
            {
                var ringGo = new GameObject("Rings");
                ringGo.transform.SetParent(tilt, false);
                ringGo.AddComponent<MeshFilter>().sharedMesh = PlanetariumDataBuilder.RingMesh;
                var rr = ringGo.AddComponent<MeshRenderer>();
                rr.sharedMaterial = mats.ring;
                SetupRenderer(rr);
                body.ringRenderer = rr;
            }

            if (d.kind == CelestialBodyKind.Star)
            {
                var haloGo = new GameObject("Halo");
                haloGo.transform.SetParent(manip, false);
                haloGo.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                var hr = haloGo.AddComponent<MeshRenderer>();
                hr.sharedMaterial = mats.halo;
                SetupRenderer(hr);
                body.haloRenderer = hr;
            }

            var anchor = new GameObject("LabelAnchor").transform;
            anchor.SetParent(go.transform, false);
            body.labelAnchor = anchor;
            return body;
        }

        static void SetupRenderer(Renderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        // ---------------------------------------------------------------------------------------------

        static GameObject BuildRig(StringBuilder report, out Transform head, out Transform leftCtrl, out Transform rightCtrl,
            out XRRayInteractor leftRay, out XRRayInteractor rightRay, out HapticImpulsePlayer leftHaptics, out HapticImpulsePlayer rightHaptics,
            Material rayMat)
        {
            head = leftCtrl = rightCtrl = null;
            leftRay = rightRay = null;
            leftHaptics = rightHaptics = null;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefab);
            if (prefab == null)
            {
                report.AppendLine($"  ! Не найден префаб XR Origin шаблона: {RigPrefab}");
                return null;
            }
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            rig.name = "XR Origin (Planetarium)";

            var all = rig.GetComponentsInChildren<Transform>(true);
            int disabled = 0;
            foreach (var t in all)
                if (s_DisableNames.Contains(t.name) && t.gameObject.activeSelf)
                {
                    t.gameObject.SetActive(false);
                    disabled++;
                }
            foreach (var mb in rig.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb != null && s_DisableComponentTypes.Contains(mb.GetType().Name) && mb.enabled)
                {
                    mb.enabled = false;
                    disabled++;
                }
            report.AppendLine($"XR Origin шаблона: отключено объектов/компонентов перемещения и лишних интеракторов: {disabled}");

            var origin = rig.GetComponentInChildren<XROrigin>(true);
            var cam = origin != null ? origin.Camera : rig.GetComponentInChildren<Camera>(true);
            if (cam != null)
            {
                head = cam.transform;
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.nearClipPlane = 0.03f;
                cam.farClipPlane = 200f;
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = false;
                data.antialiasing = AntialiasingMode.None;
                data.renderShadows = false;
            }

            leftCtrl = all.FirstOrDefault(t => t.name == "Left Controller");
            rightCtrl = all.FirstOrDefault(t => t.name == "Right Controller");
            if (leftCtrl != null)
            {
                leftRay = AddRay(leftCtrl, "Planetarium Ray Left", rayMat);
                leftHaptics = leftCtrl.GetComponentInChildren<HapticImpulsePlayer>(true);
            }
            if (rightCtrl != null)
            {
                rightRay = AddRay(rightCtrl, "Planetarium Ray Right", rayMat);
                rightHaptics = rightCtrl.GetComponentInChildren<HapticImpulsePlayer>(true);
            }
            if (leftCtrl == null || rightCtrl == null) report.AppendLine("  ! Контроллеры в XR Origin не найдены");
            if (leftHaptics == null || rightHaptics == null) report.AppendLine("  ! HapticImpulsePlayer не найден — вибрация не будет работать");

            if (Object.FindAnyObjectByType<XRInteractionManager>(FindObjectsInactive.Include) == null)
                new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();
            return rig;
        }

        static XRRayInteractor AddRay(Transform controller, string name, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(controller, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = mat;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.numCapVertices = 0;
            lr.textureMode = LineTextureMode.Stretch;

            var ray = go.AddComponent<XRRayInteractor>();
            ray.lineType = XRRayInteractor.LineType.StraightLine;
            ray.maxRaycastDistance = 12f;
            ray.enableUIInteraction = false;
            ray.hitClosestOnly = true;
            ray.useForceGrab = false;
            ray.manipulateAttachTransform = false;
            ray.raycastTriggerInteraction = QueryTriggerInteraction.Ignore;

            var visual = go.AddComponent<XRInteractorLineVisual>();
            visual.lineWidth = 0.004f;
            visual.overrideInteractorLineLength = true;
            visual.lineLength = 4f;
            visual.autoAdjustLineLength = false;
            visual.stopLineAtFirstRaycastHit = true;
            visual.setLineColorGradient = true;
            visual.validColorGradient = Gradient2(new Color(0.6f, 0.9f, 1f, 1f), new Color(0.6f, 0.9f, 1f, 0.6f));
            visual.invalidColorGradient = Gradient2(new Color(1f, 1f, 1f, 0.35f), new Color(1f, 1f, 1f, 0f));
            visual.smoothMovement = false;
            return ray;
        }

        static Gradient Gradient2(Color a, Color b)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) },
                      new[] { new GradientAlphaKey(a.a, 0f), new GradientAlphaKey(b.a, 1f) });
            return g;
        }

        // ---------------------------------------------------------------------------------------------

        static Canvas NewWorldCanvas(string name, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * 0.001f; // 1 единица канваса = 1 мм
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 4f;
            scaler.referencePixelsPerUnit = 100f;
            return canvas;
        }

        static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static TextMeshProUGUI NewText(string name, Transform parent, TMP_FontAsset font, float size, Color color)
        {
            var rt = NewRect(name, parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.fontSize = size;
            t.color = color;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            return t;
        }

        static Image NewImage(string name, Transform parent, Sprite sprite, Color color)
        {
            var rt = NewRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static void Stretch(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-inset, -inset);
            rt.offsetMax = new Vector2(inset, inset);
        }

        static HoverLabel BuildHoverLabel(TMP_FontAsset font, Sprite sprite, Transform head)
        {
            var canvas = NewWorldCanvas("HoverLabel", new Vector2(800f, 120f));
            canvas.sortingOrder = 10;
            var group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var bg = NewImage("Background", canvas.transform, sprite, new Color(1f, 1f, 1f, 0.95f));
            bg.rectTransform.sizeDelta = new Vector2(280f, 108f);
            bg.rectTransform.anchoredPosition = new Vector2(0f, 54f); // подпись стоит над якорем

            var text = NewText("Text", bg.transform, font, 54f, new Color(0.92f, 0.97f, 1f));
            Stretch(text.rectTransform);
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.text = "Земля";

            var label = canvas.gameObject.AddComponent<HoverLabel>();
            label.canvasGroup = group;
            label.text = text;
            label.background = bg.rectTransform;
            label.head = head;
            label.horizontalPadding = 36f;
            return label;
        }

        static InfoPanel BuildInfoPanel(TMP_FontAsset font, Sprite sprite)
        {
            const float width = 760f, header = 140f, padding = 44f;
            var canvas = NewWorldCanvas("InfoPanel", new Vector2(width, 860f));
            canvas.sortingOrder = 5;
            var group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var panel = NewRect("Panel", canvas.transform);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(width, 420f);

            var bg = NewImage("Background", panel, sprite, Color.white);
            Stretch(bg.rectTransform, 12f); // 12 мм — поле под свечение рамки в спрайте

            var title = NewText("Title", panel, font, 68f, new Color(0.8f, 0.93f, 1f));
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0f, 1f);
            title.rectTransform.offsetMin = new Vector2(padding, -(padding + 94f));
            title.rectTransform.offsetMax = new Vector2(-padding, -padding);
            title.alignment = TextAlignmentOptions.BottomLeft;
            title.fontStyle = FontStyles.Bold;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.characterSpacing = 2f;

            var divider = NewImage("Divider", panel, null, new Color(0.45f, 0.8f, 1f, 0.55f));
            divider.rectTransform.anchorMin = new Vector2(0f, 1f);
            divider.rectTransform.anchorMax = new Vector2(1f, 1f);
            divider.rectTransform.pivot = new Vector2(0.5f, 1f);
            divider.rectTransform.offsetMin = new Vector2(padding, -(padding + 112f));
            divider.rectTransform.offsetMax = new Vector2(-padding, -(padding + 109f));

            var viewport = NewRect("Viewport", panel);
            viewport.anchorMin = viewport.anchorMax = new Vector2(0f, 1f);
            viewport.pivot = new Vector2(0f, 1f);
            viewport.anchoredPosition = new Vector2(padding, -(padding + header));
            viewport.sizeDelta = new Vector2(width - padding * 2f - 18f, 300f);
            viewport.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(0, 12);

            var content = NewRect("Content", viewport);
            content.anchorMin = content.anchorMax = new Vector2(0f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = viewport.sizeDelta;

            var desc = NewText("Description", content, font, 36f, new Color(0.9f, 0.94f, 0.98f));
            Stretch(desc.rectTransform);
            desc.alignment = TextAlignmentOptions.TopLeft;
            desc.lineSpacing = 10f;
            desc.paragraphSpacing = 12f;

            var track = NewImage("ScrollTrack", panel, null, new Color(1f, 1f, 1f, 0.12f));
            track.rectTransform.anchorMin = track.rectTransform.anchorMax = new Vector2(1f, 1f);
            track.rectTransform.pivot = new Vector2(1f, 1f);
            track.rectTransform.anchoredPosition = new Vector2(-padding * 0.5f, -(padding + header));
            track.rectTransform.sizeDelta = new Vector2(6f, 300f);
            var handle = NewImage("Handle", track.transform, null, new Color(0.45f, 0.8f, 1f, 0.85f));
            handle.rectTransform.anchorMin = handle.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            handle.rectTransform.pivot = new Vector2(0.5f, 1f);
            handle.rectTransform.sizeDelta = new Vector2(6f, 80f);

            var ip = canvas.gameObject.AddComponent<InfoPanel>();
            ip.canvasGroup = group;
            ip.panel = panel;
            ip.title = title;
            ip.description = desc;
            ip.viewport = viewport;
            ip.content = content;
            ip.scrollTrack = track.rectTransform;
            ip.scrollHandle = handle.rectTransform;
            ip.width = width;
            ip.headerHeight = header;
            ip.padding = padding;
            ip.maxHeight = 840f;
            ip.minHeight = 360f;
            canvas.transform.position = new Vector3(0.3f, 1.4f, 1.1f);
            return ip;
        }

        static FirstRunHint BuildHint(TMP_FontAsset font, Sprite sprite)
        {
            var canvas = NewWorldCanvas("FirstRunHint", new Vector2(1120f, 140f));
            var group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            var bg = NewImage("Background", canvas.transform, sprite, Color.white);
            Stretch(bg.rectTransform, 12f);
            var text = NewText("Text", canvas.transform, font, 46f, new Color(0.92f, 0.97f, 1f));
            Stretch(text.rectTransform);
            text.alignment = TextAlignmentOptions.Center;
            text.text = HintText;
            var hint = canvas.gameObject.AddComponent<FirstRunHint>();
            hint.canvasGroup = group;
            canvas.transform.position = new Vector3(0f, 1.15f, 1.5f);
            return hint;
        }

        static TutorialPanel BuildTutorial(TMP_FontAsset font, Sprite sprite)
        {
            const float width = 900f, height = 540f, padding = 52f;
            var canvas = NewWorldCanvas("Tutorial", new Vector2(width, height));
            canvas.sortingOrder = 20;
            var group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var panel = NewRect("Panel", canvas.transform);
            Stretch(panel);
            var bg = NewImage("Background", panel, sprite, Color.white);
            Stretch(bg.rectTransform, 12f);

            var title = NewText("Title", panel, font, 62f, new Color(0.8f, 0.93f, 1f));
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0f, 1f);
            title.rectTransform.offsetMin = new Vector2(padding, -(padding + 86f));
            title.rectTransform.offsetMax = new Vector2(-padding, -padding);
            title.alignment = TextAlignmentOptions.BottomLeft;
            title.fontStyle = FontStyles.Bold;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.enableAutoSizing = true;
            title.fontSizeMin = 44f;
            title.fontSizeMax = 62f;

            var divider = NewImage("Divider", panel, null, new Color(0.45f, 0.8f, 1f, 0.55f));
            divider.rectTransform.anchorMin = new Vector2(0f, 1f);
            divider.rectTransform.anchorMax = new Vector2(1f, 1f);
            divider.rectTransform.offsetMin = new Vector2(padding, -(padding + 104f));
            divider.rectTransform.offsetMax = new Vector2(-padding, -(padding + 101f));

            var body = NewText("Body", panel, font, 40f, new Color(0.9f, 0.94f, 0.98f));
            body.rectTransform.anchorMin = Vector2.zero;
            body.rectTransform.anchorMax = Vector2.one;
            body.rectTransform.offsetMin = new Vector2(padding, padding + 60f);
            body.rectTransform.offsetMax = new Vector2(-padding, -(padding + 128f));
            body.alignment = TextAlignmentOptions.TopLeft;
            body.lineSpacing = 8f;
            body.paragraphSpacing = 16f;

            var footer = NewText("Footer", panel, font, 32f, new Color(0.55f, 0.85f, 1f, 0.95f));
            footer.rectTransform.anchorMin = new Vector2(0f, 0f);
            footer.rectTransform.anchorMax = new Vector2(1f, 0f);
            footer.rectTransform.pivot = new Vector2(0f, 0f);
            footer.rectTransform.offsetMin = new Vector2(padding, padding - 6f);
            footer.rectTransform.offsetMax = new Vector2(-padding - 120f, padding + 40f);
            footer.alignment = TextAlignmentOptions.BottomLeft;
            footer.textWrappingMode = TextWrappingModes.NoWrap;

            var page = NewText("Page", panel, font, 30f, new Color(0.75f, 0.85f, 0.95f, 0.8f));
            page.rectTransform.anchorMin = new Vector2(1f, 0f);
            page.rectTransform.anchorMax = new Vector2(1f, 0f);
            page.rectTransform.pivot = new Vector2(1f, 0f);
            page.rectTransform.sizeDelta = new Vector2(120f, 46f);
            page.rectTransform.anchoredPosition = new Vector2(-padding, padding - 6f);
            page.alignment = TextAlignmentOptions.BottomRight;
            page.textWrappingMode = TextWrappingModes.NoWrap;

            var tp = canvas.gameObject.AddComponent<TutorialPanel>();
            tp.canvasGroup = group;
            tp.panel = panel;
            tp.title = title;
            tp.body = body;
            tp.footer = footer;
            tp.pageIndicator = page;
            canvas.transform.position = new Vector3(0f, 1.45f, 1.35f);
            return tp;
        }

        // ---------------------------------------------------------------------------------------------

        static PlanetariumAudio BuildAudio(AudioMixer mixer, StringBuilder report)
        {
            var go = new GameObject("Audio");
            var pa = go.AddComponent<PlanetariumAudio>();
            var music = go.AddComponent<AudioSource>();
            var sfx = go.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.loop = true;
            music.spatialBlend = 0f;
            music.volume = 0.5f;
            music.priority = 0;
            sfx.playOnAwake = false;
            sfx.spatialBlend = 0f;

            if (mixer != null)
            {
                var musicGroup = mixer.FindMatchingGroups("Music").FirstOrDefault();
                var sfxGroup = mixer.FindMatchingGroups("SFX").FirstOrDefault();
                music.outputAudioMixerGroup = musicGroup;
                sfx.outputAudioMixerGroup = sfxGroup;
                pa.normalSnapshot = mixer.FindSnapshot("Normal");
                pa.focusSnapshot = mixer.FindSnapshot("Focus");
                if (musicGroup == null || sfxGroup == null || pa.normalSnapshot == null || pa.focusSnapshot == null)
                    report.AppendLine("  ! AudioMixer: не найдены группы или снапшоты");
                else report.AppendLine("AudioMixer: группы Music/SFX, снапшоты Normal/Focus");
            }

            music.clip = FindMusic(report);
            pa.musicSource = music;
            pa.sfxSource = sfx;
            pa.hoverClip = LoadClip("sfx_hover");
            pa.selectClip = LoadClip("sfx_select");
            pa.returnClip = LoadClip("sfx_return");
            pa.panelClip = LoadClip("sfx_panel");
            return pa;
        }

        static AudioClip LoadClip(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{PlanetariumPaths.Audio}/{name}.wav");

        /// <summary>Скачанная музыка (Audio/music_*.ogg|mp3|wav, кроме процедурной) имеет приоритет.</summary>
        static AudioClip FindMusic(StringBuilder report)
        {
            string folder = PlanetariumPaths.ProjectRelativeToFull(PlanetariumPaths.Audio);
            foreach (var f in Directory.GetFiles(folder))
            {
                string name = Path.GetFileName(f);
                string ext = Path.GetExtension(name).ToLowerInvariant();
                if (name.StartsWith("music_") && !name.Contains("procedural") && (ext == ".ogg" || ext == ".mp3" || ext == ".wav"))
                {
                    report.AppendLine($"Музыка: {name}");
                    return AssetDatabase.LoadAssetAtPath<AudioClip>($"{PlanetariumPaths.Audio}/{name}");
                }
            }
            report.AppendLine("Музыка: процедурный ambient-луп (скачанной музыки нет)");
            return LoadClip("music_ambient_procedural");
        }
    }
}
