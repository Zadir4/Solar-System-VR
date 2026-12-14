using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Planetarium.EditorTools
{
    /// <summary>
    /// Planetarium → Import Data: меши и текстуры из модели, описания из файлов пользователя,
    /// справочные данные NASA/JPL → ассеты CelestialBodyData в Assets/Planetarium/Data.
    /// Повторный запуск обновляет ассеты на месте (GUID и ссылки сохраняются).
    /// </summary>
    public static class PlanetariumDataBuilder
    {
        public const string Placeholder = "Описание будет добавлено";
        const string RingNode = "кольца сатурна";

        [MenuItem("Planetarium/Import Data", priority = 10)]
        public static void ImportDataMenu()
        {
            var report = new StringBuilder();
            Build(report);
            Debug.Log(report.ToString());
        }

        public static List<CelestialBodyData> Build(StringBuilder report)
        {
            PlanetariumPaths.EnsureAllFolders();
            var entries = CelestialCatalog.All();

            // 1. Модель: меши и текстуры
            var nodeToId = new Dictionary<string, string>();
            foreach (var e in entries) nodeToId[e.nodeName] = e.id;
            nodeToId[RingNode] = "saturn_rings";
            // Тор из модели не используем как меш: его развёртка не подходит к текстуре-«виду сверху».
            // Берём из модели текстуру колец, а меш — плоское кольцо с планарной UV (см. CreateRingMesh).
            var model = GlbModelImporter.Import(nodeToId, new HashSet<string> { "saturn_rings" });
            report.AppendLine("[Planetarium] Импорт данных");
            report.AppendLine($"Модель: {PlanetariumPaths.ModelPath}");
            foreach (var kv in model)
                report.AppendLine($"  • {kv.Key}: меш {(kv.Value.mesh != null ? kv.Value.mesh.vertexCount + " верш." : "—")}, текстура: {kv.Value.textureNote}");

            var ringMesh = CreateRingMesh();

            // 2. Описания
            var texts = DescriptionImporter.Load(out string sourceInfo);
            report.AppendLine($"Описания: {sourceInfo} найдено {texts.Count}");

            // 3. Ассеты данных
            var result = new List<CelestialBodyData>();
            var byId = new Dictionary<string, CelestialBodyData>();
            var missing = new List<string>();
            foreach (var e in entries)
            {
                string path = $"{PlanetariumPaths.Data}/{e.id}.asset";
                var d = AssetDatabase.LoadAssetAtPath<CelestialBodyData>(path);
                if (d == null)
                {
                    d = ScriptableObject.CreateInstance<CelestialBodyData>();
                    AssetDatabase.CreateAsset(d, path);
                }

                d.id = e.id;
                d.displayName = e.nameRu;
                d.kind = e.kind;
                d.order = e.order;
                d.modelNodeName = e.nodeName;
                if (texts.TryGetValue(e.nameRu, out string desc)) d.description = desc;
                else
                {
                    d.description = Placeholder;
                    missing.Add(e.nameRu);
                }

                if (model.TryGetValue(e.id, out var m))
                {
                    if (m.mesh != null) d.mesh = m.mesh;
                    d.albedo = m.texture != null ? m.texture : GlbModelImporter.FindExisting(e.id);
                }
                else
                {
                    report.AppendLine($"  ! Узел «{e.nodeName}» не найден в модели");
                }

                d.semiMajorAxisAU = e.a; d.semiMajorAxisRate = e.aDot;
                d.eccentricity = e.e; d.eccentricityRate = e.eDot;
                d.inclinationDeg = e.i; d.inclinationRate = e.iDot;
                d.meanLongitudeDeg = e.L; d.meanLongitudeRate = e.LDot;
                d.longitudePerihelionDeg = e.w; d.longitudePerihelionRate = e.wDot;
                d.longitudeAscendingNodeDeg = e.node; d.longitudeAscendingNodeRate = e.nodeDot;
                d.siderealPeriodDays = e.periodDays;
                d.rotationPeriodHours = e.rotationHours;
                d.axialTiltDeg = e.tilt;
                d.poleRightAscensionDeg = e.poleRa;
                d.poleDeclinationDeg = e.poleDec;
                d.meanRadiusKm = e.radiusKm;

                d.glowColor = Color.white;
                d.glowIntensity = e.glow;
                d.rimColor = e.rim;
                d.rimIntensity = e.rimIntensity;
                d.orbitColor = e.orbit;
                d.focusDiameter = e.focusDiameter;
                d.hasRings = e.id == "saturn";
                if (d.hasRings)
                {
                    d.ringTexture = GlbModelImporter.FindExisting("saturn_rings");
                    d.ringRadii = new Vector2(RingInner, RingOuter);
                }

                EditorUtility.SetDirty(d);
                result.Add(d);
                byId[e.id] = d;
            }

            foreach (var e in entries)
                if (!string.IsNullOrEmpty(e.parentId) && byId.TryGetValue(e.parentId, out var parent))
                {
                    byId[e.id].parent = parent;
                    byId[e.id].satelliteVisualOrbitRadius = 0.085f;
                    EditorUtility.SetDirty(byId[e.id]);
                }

            ConfigureTextures(result);
            AssetDatabase.SaveAssets();

            if (missing.Count > 0)
                report.AppendLine($"  ! Нет описания для: {string.Join(", ", missing)} — поставлена заглушка «{Placeholder}»");
            report.AppendLine($"Кольца Сатурна: меш {ringMesh.vertexCount} верш., текстура из модели");
            return result;
        }

        // Радиусы колец в радиусах Сатурна. Текстура из модели — вид сверху, её внешний край ≈ 0.985
        // от половины ширины, поэтому весь квадрат текстуры соответствует радиусу RingTextureRadius.
        const float RingTextureRadius = 2.36f;
        const float RingInner = 1.1f;
        const float RingOuter = 2.33f;

        static Mesh CreateRingMesh()
        {
            const int segments = 160;
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int s = 0; s <= segments; s++)
            {
                float a = s * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                foreach (float r in new[] { RingInner, RingOuter })
                {
                    Vector3 p = dir * r;
                    verts.Add(p);
                    normals.Add(Vector3.up);
                    uvs.Add(new Vector2(p.x / (2f * RingTextureRadius) + 0.5f, p.z / (2f * RingTextureRadius) + 0.5f));
                }
            }
            for (int s = 0; s < segments; s++)
            {
                int i0 = s * 2, i1 = s * 2 + 1, i2 = s * 2 + 2, i3 = s * 2 + 3;
                tris.AddRange(new[] { i0, i1, i3, i0, i3, i2 });
            }
            var mesh = new Mesh { name = "saturn_rings" };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return PlanetariumPaths.CreateOrReplace(mesh, $"{PlanetariumPaths.Meshes}/saturn_rings.asset");
        }

        public static Mesh RingMesh => AssetDatabase.LoadAssetAtPath<Mesh>($"{PlanetariumPaths.Meshes}/saturn_rings.asset");

        /// <summary>Импорт текстур планет: до 2048 (кроме Земли и Юпитера — тоже 2048, их исходники больше),
        /// ASTC 6×6 для Android, мип-карты, повтор по U.</summary>
        static void ConfigureTextures(List<CelestialBodyData> bodies)
        {
            var textures = new List<Texture2D>();
            foreach (var b in bodies)
            {
                if (b.albedo != null) textures.Add(b.albedo);
                if (b.ringTexture != null) textures.Add(b.ringTexture);
            }
            foreach (var tex in textures)
            {
                string path = AssetDatabase.GetAssetPath(tex);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                bool ring = path.Contains("saturn_rings");
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.mipmapEnabled = true;
                ti.alphaSource = TextureImporterAlphaSource.None;
                ti.wrapModeU = ring ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                ti.wrapModeV = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Trilinear;
                ti.anisoLevel = 2;
                ti.maxTextureSize = 2048;
                ti.npotScale = TextureImporterNPOTScale.ToNearest;
                ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                {
                    name = "Android",
                    overridden = true,
                    maxTextureSize = 2048,
                    format = TextureImporterFormat.ASTC_6x6,
                    compressionQuality = 50
                });
                ti.SaveAndReimport();
            }
        }
    }
}
