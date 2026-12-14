using UnityEngine;
using UnityEngine.Rendering;

namespace Planetarium
{
    /// <summary>
    /// Процедурный пояс астероидов между орбитами Марса и Юпитера.
    /// Рендер через Graphics.RenderMeshInstanced, без GameObject на каждый камень и без коллайдеров
    /// (поэтому пояс не перехватывает луч). Вращение дифференциальное: камни разбиты на кольца-слои,
    /// каждый слой обращается со своей кеплеровой угловой скоростью n ∝ a^(−3/2).
    /// </summary>
    public class AsteroidBelt : MonoBehaviour
    {
        const int k_MaxPerDraw = 1023;
        static readonly int s_FadeId = Shader.PropertyToID("_Fade");

        public SimulationClock clock;
        public SolarSystemRoot system;
        public Material material;

        [Range(500, 4000)] public int count = 2200;
        [Tooltip("Внутренняя и внешняя граница пояса, а.е.")]
        public Vector2 rangeAU = new Vector2(2.15f, 3.3f);
        [Range(2, 32)] public int layers = 12;
        [Tooltip("Размер камня, м (мин/макс)")]
        public Vector2 sizeRange = new Vector2(0.0025f, 0.009f);
        [Tooltip("Максимальное наклонение орбит камней, градусы")]
        public float maxInclinationDeg = 9f;
        [Tooltip("Количество вариантов формы камня")]
        [Range(1, 6)] public int shapeVariants = 4;
        public int seed = 12345;

        Mesh[] m_Meshes;
        // Для каждого варианта меша: локальные матрицы (в осях системы, без учёта вращения слоя), номера слоёв
        Matrix4x4[][] m_Local;
        int[][] m_Layer;
        Matrix4x4[][] m_World;
        int[] m_Counts;
        double[] m_LayerMeanMotionDegPerDay;
        Quaternion[] m_LayerRotation;
        MaterialPropertyBlock m_Block;
        float m_Fade = 1f;
        bool m_Built;

        void Start() => Build();

        public void Build()
        {
            if (system == null || material == null) return;
            m_Block = new MaterialPropertyBlock();
            var rng = new System.Random(seed);

            m_Meshes = new Mesh[shapeVariants];
            for (int v = 0; v < shapeVariants; v++)
                m_Meshes[v] = RockMeshGenerator.Create(rng.Next(), 1);

            // Слои: средняя большая полуось и среднее движение по 3-му закону Кеплера (n = 0.9856°/сут · a^−1.5)
            m_LayerMeanMotionDegPerDay = new double[layers];
            m_LayerRotation = new Quaternion[layers];
            for (int l = 0; l < layers; l++)
            {
                double a = Mathf.Lerp(rangeAU.x, rangeAU.y, (l + 0.5f) / layers);
                m_LayerMeanMotionDegPerDay[l] = 360.0 / (365.25636 * System.Math.Pow(a, 1.5));
            }

            int perVariant = Mathf.CeilToInt(count / (float)shapeVariants);
            m_Local = new Matrix4x4[shapeVariants][];
            m_Layer = new int[shapeVariants][];
            m_World = new Matrix4x4[shapeVariants][];
            m_Counts = new int[shapeVariants];
            for (int v = 0; v < shapeVariants; v++)
            {
                m_Local[v] = new Matrix4x4[perVariant];
                m_Layer[v] = new int[perVariant];
                m_World[v] = new Matrix4x4[perVariant];
            }

            for (int i = 0; i < count; i++)
            {
                int v = i % shapeVariants;
                int slot = m_Counts[v]++;

                // Плотность пояса гуще в середине (сумма двух равномерных ≈ треугольное распределение)
                float t = (float)(rng.NextDouble() + rng.NextDouble()) * 0.5f;
                float a = Mathf.Lerp(rangeAU.x, rangeAU.y, t);
                int layer = Mathf.Clamp((int)(t * layers), 0, layers - 1);
                float ecc = (float)rng.NextDouble() * 0.12f;
                float phase = (float)(rng.NextDouble() * 360.0);
                float node = (float)(rng.NextDouble() * 360.0);
                float inc = (float)((rng.NextDouble() * 2 - 1) * maxInclinationDeg);

                // Радиус с небольшим эксцентриситетом, затем то же сжатие расстояний, что и у планет
                float rAU = a * (1f + ecc * Mathf.Cos((phase - node) * Mathf.Deg2Rad));
                float r = OrbitMath.OrbitScale(a, system.distanceK, system.distanceP) * rAU;
                float h = r * Mathf.Sin(inc * Mathf.Deg2Rad) * Mathf.Sin((phase - node) * Mathf.Deg2Rad);
                Vector3 pos = Quaternion.Euler(0f, -phase, 0f) * new Vector3(r, h, 0f);

                float size = Mathf.Lerp(sizeRange.x, sizeRange.y, Mathf.Pow((float)rng.NextDouble(), 2.2f));
                Vector3 scale = new Vector3(size * (0.7f + 0.6f * (float)rng.NextDouble()),
                                            size * (0.6f + 0.5f * (float)rng.NextDouble()),
                                            size * (0.7f + 0.6f * (float)rng.NextDouble()));
                Quaternion rot = Quaternion.Euler((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f);

                m_Local[v][slot] = Matrix4x4.TRS(pos, rot, scale);
                m_Layer[v][slot] = layer;
            }

            m_Built = true;
        }

        public void SetFade(float fade) => m_Fade = fade;

        void LateUpdate() => Draw();

        /// <summary>Обновляет матрицы экземпляров и отправляет отрисовку (вызывается каждый кадр).</summary>
        public void Draw()
        {
            if (!m_Built || clock == null) return;

            // Угол слоя считается от времени симуляции (а не накапливается по кадрам).
            double days = clock.JulianDate - OrbitMath.J2000;
            for (int l = 0; l < m_LayerRotation.Length; l++)
            {
                double angle = (m_LayerMeanMotionDegPerDay[l] * days) % 360.0;
                // Прямое движение (против часовой стрелки с севера) = отрицательный угол вокруг +Y в Unity
                m_LayerRotation[l] = Quaternion.Euler(0f, -(float)angle, 0f);
            }

            Matrix4x4 parent = transform.localToWorldMatrix;
            for (int v = 0; v < m_Meshes.Length; v++)
            {
                var local = m_Local[v];
                var world = m_World[v];
                var layer = m_Layer[v];
                int n = m_Counts[v];
                for (int i = 0; i < n; i++)
                    world[i] = parent * Matrix4x4.Rotate(m_LayerRotation[layer[i]]) * local[i];
            }

            m_Block.SetFloat(s_FadeId, m_Fade);
            var rp = new RenderParams(material)
            {
                layer = gameObject.layer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                matProps = m_Block,
                worldBounds = new Bounds(transform.position, Vector3.one * 20f)
            };

            for (int v = 0; v < m_Meshes.Length; v++)
            {
                int n = m_Counts[v];
                for (int start = 0; start < n; start += k_MaxPerDraw)
                    Graphics.RenderMeshInstanced(rp, m_Meshes[v], 0, m_World[v], Mathf.Min(k_MaxPerDraw, n - start), start);
            }
        }

        void OnDestroy()
        {
            if (m_Meshes == null) return;
            foreach (var m in m_Meshes)
                if (m != null) Destroy(m);
        }
    }

    /// <summary>Генератор low-poly камня: икосаэдр, вершины смещены шумом, плоское затенение.</summary>
    public static class RockMeshGenerator
    {
        public static Mesh Create(int seed, int subdivisions)
        {
            var rng = new System.Random(seed);
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var verts = new System.Collections.Generic.List<Vector3>
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1)
            };
            var tris = new System.Collections.Generic.List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;

            for (int s = 0; s < subdivisions; s++)
            {
                var cache = new System.Collections.Generic.Dictionary<long, int>();
                var newTris = new System.Collections.Generic.List<int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (cache.TryGetValue(key, out int idx)) return idx;
                    verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
                    cache[key] = verts.Count - 1;
                    return verts.Count - 1;
                }
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    newTris.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = newTris;
            }

            // Неровная форма: случайные «вмятины» вдоль нескольких направлений
            var dents = new Vector3[5];
            for (int d = 0; d < dents.Length; d++)
                dents[d] = new Vector3((float)rng.NextDouble() * 2 - 1, (float)rng.NextDouble() * 2 - 1, (float)rng.NextDouble() * 2 - 1).normalized;
            for (int i = 0; i < verts.Count; i++)
            {
                Vector3 p = verts[i];
                float r = 1f + ((float)rng.NextDouble() - 0.5f) * 0.25f;
                foreach (var d in dents)
                    r -= Mathf.Max(0f, Vector3.Dot(p, d) - 0.6f) * 0.7f;
                verts[i] = p * r;
            }

            // Плоское затенение: раздельные вершины у каждого треугольника
            var fv = new Vector3[tris.Count];
            var fi = new int[tris.Count];
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 a = verts[tris[i]] * 0.5f, b = verts[tris[i + 1]] * 0.5f, c = verts[tris[i + 2]] * 0.5f;
                // Нормаль Unity = cross(b−a, c−a); она должна смотреть наружу, иначе меняем порядок вершин
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) (b, c) = (c, b);
                fv[i] = a; fv[i + 1] = b; fv[i + 2] = c;
                fi[i] = i; fi[i + 1] = i + 1; fi[i + 2] = i + 2;
            }
            var mesh = new Mesh { name = "Asteroid_" + seed };
            mesh.vertices = fv;
            mesh.triangles = fi;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
