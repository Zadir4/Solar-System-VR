using System.IO;
using UnityEditor;
using UnityEngine;

namespace Planetarium.EditorTools
{
    /// <summary>
    /// Небо: материал Skybox/Panoramic с equirectangular-картой.
    /// Если в Assets/Planetarium/Textures/Sky лежит скачанная карта (starmap*.exr/.tif/.png/.jpg — например,
    /// NASA SVS Deep Star Maps), используется она. Иначе генерируется процедурное звёздное небо 4096×2048
    /// с полосой Млечного Пути (запасной вариант, без внешних лицензий).
    /// </summary>
    public static class SkyboxBuilder
    {
        const string ProceduralPath = PlanetariumPaths.SkyTextures + "/procedural_starfield.png";
        const string MaterialPath = PlanetariumPaths.Materials + "/Sky.mat";

        public static Material Build(System.Text.StringBuilder report)
        {
            PlanetariumPaths.EnsureAllFolders();
            string texPath = FindDownloadedMap();
            if (texPath == null)
            {
                if (AssetDatabase.LoadAssetAtPath<Texture2D>(ProceduralPath) == null || ProceduralVersionChanged())
                    GenerateProcedural(ProceduralPath);
                texPath = ProceduralPath;
                report?.AppendLine("Небо: процедурная карта звёзд (скачанной карты в Textures/Sky нет)");
            }
            else report?.AppendLine($"Небо: {texPath}");

            ConfigureImport(texPath);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Skybox/Panoramic")) { name = "Sky" };
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            mat.shader = Shader.Find("Skybox/Panoramic");
            mat.SetTexture("_MainTex", tex);
            mat.SetFloat("_Mapping", 1f);          // Latitude-Longitude
            mat.SetFloat("_ImageType", 0f);        // 360°
            mat.SetFloat("_MirrorOnBack", 0f);
            mat.SetFloat("_Layout", 0f);
            bool downloaded = texPath != ProceduralPath;
            mat.SetFloat("_Exposure", downloaded ? 0.55f : 1f);
            mat.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            mat.SetFloat("_Rotation", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // Версия генератора: при изменении параметров карта пересоздаётся при следующей сборке
        const int ProceduralVersion = 2;
        const string VersionKey = "Planetarium.ProceduralSkyVersion";

        static bool ProceduralVersionChanged()
        {
            if (EditorPrefs.GetInt(VersionKey, 0) == ProceduralVersion) return false;
            EditorPrefs.SetInt(VersionKey, ProceduralVersion);
            return true;
        }

        static string FindDownloadedMap()
        {
            string folder = PlanetariumPaths.ProjectRelativeToFull(PlanetariumPaths.SkyTextures);
            if (!Directory.Exists(folder)) return null;
            foreach (var f in Directory.GetFiles(folder))
            {
                string name = Path.GetFileName(f).ToLowerInvariant();
                string ext = Path.GetExtension(name);
                if (name.StartsWith("starmap") && (ext == ".exr" || ext == ".tif" || ext == ".tiff" || ext == ".png" || ext == ".jpg" || ext == ".hdr"))
                    return $"{PlanetariumPaths.SkyTextures}/{Path.GetFileName(f)}";
            }
            return null;
        }

        static void ConfigureImport(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
            ti.textureType = TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.sRGBTexture = true;
            // Без мип-карт: иначе на шве equirect-карты (u = 0/1) появляется линия
            ti.mipmapEnabled = false;
            ti.wrapModeU = TextureWrapMode.Repeat;
            ti.wrapModeV = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.maxTextureSize = 4096;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.alphaSource = TextureImporterAlphaSource.None;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android",
                overridden = true,
                maxTextureSize = 4096,
                format = TextureImporterFormat.ASTC_6x6,
                compressionQuality = 100
            });
            ti.SaveAndReimport();
        }

        /// <summary>Процедурное небо: звёзды со степенным распределением яркости и цветовой температурой,
        /// полоса Млечного Пути вдоль галактического экватора (наклонён к эклиптике на ~60°).</summary>
        static void GenerateProcedural(string assetPath)
        {
            const int W = 4096, H = 2048;
            var px = new Color32[W * H];
            var acc = new float[W * H * 3];
            var rng = new System.Random(20261214);

            // Ось галактического полюса в осях Unity (эклиптика XZ, +Y — северный полюс эклиптики):
            // северный галактический полюс имеет эклиптическую широту ≈ 29.8°, долготу ≈ 180.0°.
            Vector3 galPole = Dir(180.0f, 29.8f);
            Vector3 galCenter = Dir(266.8f, -5.5f); // направление на центр Галактики (Стрелец)

            // Диффузное свечение Млечного Пути
            for (int y = 0; y < H; y++)
            {
                float lat = (0.5f - (y + 0.5f) / H) * Mathf.PI;
                for (int x = 0; x < W; x++)
                {
                    float lon = ((x + 0.5f) / W) * 2f * Mathf.PI;
                    Vector3 d = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                    float b = Mathf.Asin(Mathf.Clamp(Vector3.Dot(d, galPole), -1f, 1f)) * Mathf.Rad2Deg;
                    float band = Mathf.Exp(-(b * b) / (2f * 7.5f * 7.5f));
                    float bulge = Mathf.Pow(Mathf.Max(0f, Vector3.Dot(d, galCenter)), 6f);
                    if (band < 0.003f) continue; // вдали от полосы шум не нужен
                    float n = Fbm(d * 3.1f) * 0.65f + Fbm(d * 9.7f + new Vector3(5, 1, 3)) * 0.35f;
                    float dust = Mathf.Clamp01(Fbm(d * 6.3f + new Vector3(2, 7, 1)) * 1.6f - 0.45f);
                    float glow = band * (0.35f + 0.65f * n) * (1f - 0.65f * dust * band) * (0.6f + 1.2f * bulge);
                    int i = (y * W + x) * 3;
                    acc[i] += glow * 0.020f;
                    acc[i + 1] += glow * 0.019f;
                    acc[i + 2] += glow * 0.023f;
                }
            }

            // Звёзды: равномерно по сфере + сгущение к полосе Млечного Пути
            int stars = 26000;
            for (int s = 0; s < stars; s++)
            {
                Vector3 d = RandomDir(rng);
                float b = Mathf.Abs(Mathf.Asin(Vector3.Dot(d, galPole)) * Mathf.Rad2Deg);
                if (b > 20f && rng.NextDouble() < 0.45) continue; // меньше звёзд вдали от Галактики
                float mag = Mathf.Pow((float)rng.NextDouble(), 7f); // большинство тусклые
                float bright = 0.012f + mag * 1.3f;
                Color c = StarColor((float)rng.NextDouble());
                float lon = Mathf.Atan2(d.z, d.x); if (lon < 0) lon += 2f * Mathf.PI;
                float lat = Mathf.Asin(d.y);
                float fx = lon / (2f * Mathf.PI) * W;
                float fy = (0.5f - lat / Mathf.PI) * H;
                // Горизонтальное растяжение equirect-проекции у полюсов
                float stretch = 1f / Mathf.Max(0.05f, Mathf.Cos(lat));
                float radius = (mag > 0.35f ? 1.0f : 0.6f);
                Splat(acc, W, H, fx, fy, radius * stretch, radius, c * bright);
            }

            for (int i = 0; i < W * H; i++)
            {
                // Мягкая тональная кривая, небо остаётся тёмным
                float r = 1f - Mathf.Exp(-acc[i * 3] * 1.4f);
                float g = 1f - Mathf.Exp(-acc[i * 3 + 1] * 1.4f);
                float bl = 1f - Mathf.Exp(-acc[i * 3 + 2] * 1.4f);
                px[i] = new Color32((byte)(Mathf.LinearToGammaSpace(r) * 255f), (byte)(Mathf.LinearToGammaSpace(g) * 255f), (byte)(Mathf.LinearToGammaSpace(bl) * 255f), 255);
            }

            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            // В массиве y = 0 — верхняя строка неба, а у Texture2D y = 0 — нижняя: меняем порядок строк
            var flipped = new Color32[W * H];
            for (int y = 0; y < H; y++)
                System.Array.Copy(px, y * W, flipped, (H - 1 - y) * W, W);
            tex.SetPixels32(flipped);
            tex.Apply();
            File.WriteAllBytes(PlanetariumPaths.ProjectRelativeToFull(assetPath), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(assetPath);
        }

        static Vector3 Dir(float lonDeg, float latDeg)
        {
            float lo = lonDeg * Mathf.Deg2Rad, la = latDeg * Mathf.Deg2Rad;
            // эклиптические (x, y, z) → Unity (x, z, y)
            return new Vector3(Mathf.Cos(la) * Mathf.Cos(lo), Mathf.Sin(la), Mathf.Cos(la) * Mathf.Sin(lo)).normalized;
        }

        static Vector3 RandomDir(System.Random r)
        {
            float z = (float)(r.NextDouble() * 2 - 1);
            float t = (float)(r.NextDouble() * 2 * System.Math.PI);
            float s = Mathf.Sqrt(1 - z * z);
            return new Vector3(s * Mathf.Cos(t), z, s * Mathf.Sin(t));
        }

        static Color StarColor(float t)
        {
            if (t < 0.12f) return new Color(0.7f, 0.8f, 1f);
            if (t < 0.55f) return new Color(0.95f, 0.95f, 1f);
            if (t < 0.85f) return new Color(1f, 0.93f, 0.8f);
            return new Color(1f, 0.78f, 0.6f);
        }

        static void Splat(float[] acc, int W, int H, float fx, float fy, float rx, float ry, Color c)
        {
            int x0 = Mathf.FloorToInt(fx - rx * 2), x1 = Mathf.CeilToInt(fx + rx * 2);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(fy - ry * 2)), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(fy + ry * 2));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f - fx) / rx, dy = (y + 0.5f - fy) / ry;
                    float w = Mathf.Exp(-(dx * dx + dy * dy) * 1.6f);
                    if (w < 0.01f) continue;
                    int xx = ((x % W) + W) % W;
                    int i = (y * W + xx) * 3;
                    acc[i] += c.r * w; acc[i + 1] += c.g * w; acc[i + 2] += c.b * w;
                }
        }

        // 3D value noise (без швов на сфере)
        static float Hash(int x, int y, int z)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + z * 1274126177;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0x7fffffff) / (float)0x7fffffff;
            }
        }

        static float Noise(Vector3 p)
        {
            int xi = Mathf.FloorToInt(p.x), yi = Mathf.FloorToInt(p.y), zi = Mathf.FloorToInt(p.z);
            float xf = p.x - xi, yf = p.y - yi, zf = p.z - zi;
            float u = xf * xf * (3 - 2 * xf), v = yf * yf * (3 - 2 * yf), w = zf * zf * (3 - 2 * zf);
            float Lerp(float a, float b, float t) => a + (b - a) * t;
            float x00 = Lerp(Hash(xi, yi, zi), Hash(xi + 1, yi, zi), u);
            float x10 = Lerp(Hash(xi, yi + 1, zi), Hash(xi + 1, yi + 1, zi), u);
            float x01 = Lerp(Hash(xi, yi, zi + 1), Hash(xi + 1, yi, zi + 1), u);
            float x11 = Lerp(Hash(xi, yi + 1, zi + 1), Hash(xi + 1, yi + 1, zi + 1), u);
            return Lerp(Lerp(x00, x10, v), Lerp(x01, x11, v), w);
        }

        static float Fbm(Vector3 p)
        {
            float sum = 0, amp = 0.5f;
            for (int o = 0; o < 4; o++) { sum += Noise(p) * amp; p *= 2.03f; amp *= 0.5f; }
            return sum / 0.9375f;
        }
    }
}
