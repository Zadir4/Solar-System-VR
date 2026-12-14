using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Planetarium.EditorTools
{
    /// <summary>
    /// Минимальный читатель GLB (glTF 2.0 binary) для модели солнечной системы.
    /// Unity не импортирует .glb без доп. пакетов, а в модели обязательное расширение EXT_texture_webp,
    /// которое не умеет декодировать Unity. Поэтому:
    ///  • меши узлов извлекаются в Mesh-ассеты (Assets/Planetarium/Data/Meshes) с переводом в левостороннюю систему Unity;
    ///  • JPEG/PNG-текстуры сохраняются как есть в Assets/Planetarium/Textures/Planets;
    ///  • WebP-текстуры должны быть заранее конвертированы в PNG с тем же именем
    ///    (см. Editor/Tools~/webp_to_png_blender.py — конвертация установленным Blender).
    /// Исходный GLB не изменяется и не перемещается.
    /// </summary>
    public static class GlbModelImporter
    {
        // ---- Подмножество схемы glTF для JsonUtility ----
        [Serializable] class Root { public Node[] nodes; public MeshDef[] meshes; public Accessor[] accessors; public BufferView[] bufferViews; public MaterialDef[] materials; public TextureDef[] textures; public ImageDef[] images; }
        [Serializable] class Node { public string name; public int mesh = -1; }
        [Serializable] class MeshDef { public string name; public Primitive[] primitives; }
        [Serializable] class Primitive { public Attributes attributes; public int indices = -1; public int material = -1; }
        [Serializable] class Attributes { public int POSITION = -1; public int NORMAL = -1; public int TEXCOORD_0 = -1; }
        [Serializable] class Accessor { public int bufferView = -1; public int byteOffset; public int componentType; public int count; public string type; }
        [Serializable] class BufferView { public int buffer; public int byteOffset; public int byteLength; public int byteStride; }
        [Serializable] class MaterialDef { public string name; public Pbr pbrMetallicRoughness; }
        [Serializable] class Pbr { public TexInfo baseColorTexture; }
        [Serializable] class TexInfo { public int index = -1; }
        [Serializable] class TextureDef { public int source = -1; public TexExt extensions; }
        [Serializable] class TexExt { public WebpExt EXT_texture_webp; }
        [Serializable] class WebpExt { public int source = -1; }
        [Serializable] class ImageDef { public int bufferView = -1; public string mimeType; public string name; }

        public class NodeResult
        {
            public string nodeName;
            public Mesh mesh;
            public Texture2D texture;
            public string textureNote;
        }

        /// <summary>
        /// Извлекает меши и текстуры для заданных узлов. nodeToId: имя узла в модели → id тела (имя файлов).
        /// </summary>
        public static Dictionary<string, NodeResult> Import(IDictionary<string, string> nodeToId, ICollection<string> skipMeshFor)
        {
            var results = new Dictionary<string, NodeResult>();
            string full = PlanetariumPaths.ProjectRelativeToFull(PlanetariumPaths.ModelPath);
            if (!File.Exists(full))
            {
                Debug.LogError($"[Planetarium] Модель не найдена: {PlanetariumPaths.ModelPath}");
                return results;
            }

            byte[] glb = File.ReadAllBytes(full);
            if (glb.Length < 20 || BitConverter.ToUInt32(glb, 0) != 0x46546C67)
            {
                Debug.LogError("[Planetarium] Файл не является GLB");
                return results;
            }
            int jsonLen = BitConverter.ToInt32(glb, 12);
            string json = Encoding.UTF8.GetString(glb, 20, jsonLen);
            int binStart = 20 + jsonLen + 8; // заголовок BIN-чанка: длина + тип
            var gltf = JsonUtility.FromJson<Root>(json);

            PlanetariumPaths.EnsureAllFolders();

            foreach (var node in gltf.nodes)
            {
                if (node.mesh < 0 || !nodeToId.TryGetValue(node.name, out string id)) continue;
                var res = new NodeResult { nodeName = node.name };
                var meshDef = gltf.meshes[node.mesh];
                var prim = meshDef.primitives[0];

                if (skipMeshFor == null || !skipMeshFor.Contains(id))
                    res.mesh = SaveMesh(BuildMesh(gltf, glb, binStart, prim, id), $"{PlanetariumPaths.Meshes}/{id}.asset");

                res.texture = ExtractTexture(gltf, glb, binStart, prim.material, id, out res.textureNote);
                results[id] = res;
            }
            AssetDatabase.SaveAssets();
            return results;
        }

        static Mesh BuildMesh(Root gltf, byte[] glb, int binStart, Primitive prim, string id)
        {
            Vector3[] pos = ReadVec3(gltf, glb, binStart, prim.attributes.POSITION);
            Vector3[] nrm = prim.attributes.NORMAL >= 0 ? ReadVec3(gltf, glb, binStart, prim.attributes.NORMAL) : null;
            Vector2[] uv = prim.attributes.TEXCOORD_0 >= 0 ? ReadVec2(gltf, glb, binStart, prim.attributes.TEXCOORD_0) : null;
            int[] idx = ReadIndices(gltf, glb, binStart, prim.indices, pos.Length);

            // glTF правосторонний (+Y вверх, +Z вперёд к зрителю), Unity левосторонний:
            // зеркалим X, разворачиваем порядок вершин треугольников, V текстуры переворачиваем (у glTF начало сверху).
            for (int i = 0; i < pos.Length; i++) pos[i].x = -pos[i].x;
            if (nrm != null) for (int i = 0; i < nrm.Length; i++) nrm[i].x = -nrm[i].x;
            if (uv != null) for (int i = 0; i < uv.Length; i++) uv[i].y = 1f - uv[i].y;
            for (int i = 0; i < idx.Length; i += 3) (idx[i + 1], idx[i + 2]) = (idx[i + 2], idx[i + 1]);

            // Сферы модели низкополигональные (32 сегмента): в режиме фокуса (0.45 м перед глазами) виден
            // гранёный силуэт. Пересобираем гладкую UV-сферу с ТОЙ ЖЕ развёрткой, что у меша модели
            // (направление и сдвиг долготы, направление широты определяются по вершинам исходного меша).
            if (uv != null && TryFitSphereMapping(pos, uv, out float lonSign, out float lonOffset, out float latSign))
                return BuildSmoothSphere(id, lonSign, lonOffset, latSign, 96, 48);

            var mesh = new Mesh { name = id };
            if (pos.Length > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = pos;
            if (nrm != null) mesh.normals = nrm;
            if (uv != null) mesh.uv = uv;
            mesh.triangles = idx;
            if (nrm == null) mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(false);
            return mesh;
        }

        static Mesh SaveMesh(Mesh mesh, string path) => PlanetariumPaths.CreateOrReplace(mesh, path);

        /// <summary>
        /// Определяет развёртку сферы: u = lonSign·λ/2π + lonOffset (mod 1), v = 0.5 + latSign·φ/π.
        /// Возвращает false, если меш не похож на UV-сферу с равнопромежуточной развёрткой.
        /// </summary>
        static bool TryFitSphereMapping(Vector3[] pos, Vector2[] uv, out float lonSign, out float lonOffset, out float latSign)
        {
            lonSign = 1f; lonOffset = 0f; latSign = 1f;
            double bestR = -1, bestAngle = 0;
            foreach (float s in new[] { 1f, -1f })
            {
                double cx = 0, cy = 0;
                int n = 0;
                for (int i = 0; i < pos.Length; i++)
                {
                    Vector3 p = pos[i].normalized;
                    if (Mathf.Abs(p.y) > 0.95f) continue;
                    float lonF = Mathf.Atan2(p.z, p.x) / (2f * Mathf.PI);
                    double a = 2.0 * System.Math.PI * (uv[i].x - s * lonF);
                    cx += System.Math.Cos(a); cy += System.Math.Sin(a); n++;
                }
                if (n == 0) return false;
                double r = System.Math.Sqrt(cx * cx + cy * cy) / n;
                if (r > bestR) { bestR = r; lonSign = s; bestAngle = System.Math.Atan2(cy, cx); }
            }
            lonOffset = (float)(bestAngle / (2.0 * System.Math.PI));
            if (lonOffset < 0) lonOffset += 1f;

            double corr = 0, err = 0;
            int m = 0;
            for (int i = 0; i < pos.Length; i++)
            {
                Vector3 p = pos[i].normalized;
                corr += (uv[i].y - 0.5) * p.y;
            }
            latSign = corr >= 0 ? 1f : -1f;
            for (int i = 0; i < pos.Length; i++)
            {
                Vector3 p = pos[i].normalized;
                double expected = 0.5 + latSign * System.Math.Asin(Mathf.Clamp(p.y, -1f, 1f)) / System.Math.PI;
                err += System.Math.Abs(expected - uv[i].y);
                m++;
            }
            // Хорошее совпадение: долгота согласована (R≈1), широта линейна (средняя ошибка < 2% высоты текстуры)
            return bestR > 0.98 && m > 0 && err / m < 0.02;
        }

        static Mesh BuildSmoothSphere(string id, float lonSign, float lonOffset, float latSign, int cols, int rows)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            for (int j = 0; j <= rows; j++)
            {
                float v = j / (float)rows;                       // 0..1 по текстуре
                float lat = latSign * (v - 0.5f) * Mathf.PI;     // v = 0.5 + latSign·φ/π
                for (int i = 0; i <= cols; i++)
                {
                    float u = i / (float)cols;
                    float lon = lonSign * (u - lonOffset) * 2f * Mathf.PI;
                    var p = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                    verts.Add(p);
                    normals.Add(p);
                    uvs.Add(new Vector2(u, v));
                }
            }
            var tris = new List<int>();
            int stride = cols + 1;
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    int a = j * stride + i, b = a + 1, c = a + stride, d = c + 1;
                    AddTri(verts, tris, a, c, b);
                    AddTri(verts, tris, b, c, d);
                }
            var mesh = new Mesh { name = id };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        static void AddTri(List<Vector3> v, List<int> tris, int a, int b, int c)
        {
            // Вырожденные треугольники у полюсов пропускаем; нормаль Unity = cross(b−a, c−a) должна смотреть наружу
            Vector3 n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (n.sqrMagnitude < 1e-12f) return;
            if (Vector3.Dot(n, v[a] + v[b] + v[c]) < 0f) (b, c) = (c, b);
            tris.Add(a); tris.Add(b); tris.Add(c);
        }

        static Texture2D ExtractTexture(Root gltf, byte[] glb, int binStart, int materialIndex, string id, out string note)
        {
            note = null;
            if (materialIndex < 0 || gltf.materials == null || materialIndex >= gltf.materials.Length) { note = "нет материала"; return null; }
            var mat = gltf.materials[materialIndex];
            int texIndex = mat.pbrMetallicRoughness?.baseColorTexture?.index ?? -1;
            if (texIndex < 0) { note = "у материала нет текстуры"; return FindExisting(id); }

            var tex = gltf.textures[texIndex];
            int imageIndex = tex.source;
            bool webp = false;
            if (tex.extensions?.EXT_texture_webp != null && tex.extensions.EXT_texture_webp.source >= 0)
            {
                imageIndex = tex.extensions.EXT_texture_webp.source;
                webp = true;
            }
            if (imageIndex < 0) { note = "нет изображения"; return FindExisting(id); }
            var image = gltf.images[imageIndex];
            if (image.mimeType == "image/webp") webp = true;

            if (webp)
            {
                var existing = FindExisting(id);
                note = existing != null
                    ? "WebP из модели, используется конвертированный PNG"
                    : "WebP из модели не конвертирован: запустите Editor/Tools~/webp_to_png_blender.py";
                return existing;
            }

            string ext = image.mimeType == "image/png" ? "png" : "jpg";
            string path = $"{PlanetariumPaths.PlanetTextures}/{id}.{ext}";
            var view = gltf.bufferViews[image.bufferView];
            var bytes = new byte[view.byteLength];
            Buffer.BlockCopy(glb, binStart + view.byteOffset, bytes, 0, view.byteLength);
            string full = PlanetariumPaths.ProjectRelativeToFull(path);
            if (!File.Exists(full) || new FileInfo(full).Length != bytes.Length)
                File.WriteAllBytes(full, bytes);
            AssetDatabase.ImportAsset(path);
            note = $"извлечено из модели ({image.name})";
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        public static Texture2D FindExisting(string id)
        {
            foreach (var ext in new[] { "png", "jpg" })
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PlanetariumPaths.PlanetTextures}/{id}.{ext}");
                if (t != null) return t;
            }
            return null;
        }

        // ---- Чтение аксессоров ----
        static int Offset(Root g, int accessor, out Accessor acc, out BufferView view, int binStart)
        {
            acc = g.accessors[accessor];
            view = g.bufferViews[acc.bufferView];
            return binStart + view.byteOffset + acc.byteOffset;
        }

        static Vector3[] ReadVec3(Root g, byte[] glb, int binStart, int accessor)
        {
            int o = Offset(g, accessor, out var acc, out var view, binStart);
            int stride = view.byteStride > 0 ? view.byteStride : 12;
            var r = new Vector3[acc.count];
            for (int i = 0; i < acc.count; i++)
            {
                int p = o + i * stride;
                r[i] = new Vector3(BitConverter.ToSingle(glb, p), BitConverter.ToSingle(glb, p + 4), BitConverter.ToSingle(glb, p + 8));
            }
            return r;
        }

        static Vector2[] ReadVec2(Root g, byte[] glb, int binStart, int accessor)
        {
            int o = Offset(g, accessor, out var acc, out var view, binStart);
            int stride = view.byteStride > 0 ? view.byteStride : 8;
            var r = new Vector2[acc.count];
            for (int i = 0; i < acc.count; i++)
            {
                int p = o + i * stride;
                r[i] = new Vector2(BitConverter.ToSingle(glb, p), BitConverter.ToSingle(glb, p + 4));
            }
            return r;
        }

        static int[] ReadIndices(Root g, byte[] glb, int binStart, int accessor, int vertexCount)
        {
            if (accessor < 0)
            {
                var seq = new int[vertexCount];
                for (int i = 0; i < vertexCount; i++) seq[i] = i;
                return seq;
            }
            int o = Offset(g, accessor, out var acc, out _, binStart);
            var r = new int[acc.count];
            for (int i = 0; i < acc.count; i++)
            {
                r[i] = acc.componentType switch
                {
                    5121 => glb[o + i],
                    5123 => BitConverter.ToUInt16(glb, o + i * 2),
                    _ => (int)BitConverter.ToUInt32(glb, o + i * 4)
                };
            }
            return r;
        }
    }
}
