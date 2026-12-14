using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Planetarium.EditorTools
{
    /// <summary>
    /// Кириллический Font Asset TextMeshPro и спрайт подложки панели.
    /// Шрифт: Inter (SIL Open Font License 1.1) из ассетов VR Template, копия в Assets/Planetarium/Fonts.
    /// </summary>
    public static class UiAssetsBuilder
    {
        const string TemplateFont = "Assets/VRTemplateAssets/Fonts/Inter/Inter-Regular.ttf";
        public const string FontCopy = PlanetariumPaths.Fonts + "/Inter-Regular.ttf";
        public const string FontAssetPath = PlanetariumPaths.Fonts + "/Inter-Regular Cyrillic SDF.asset";
        public const string PanelSpritePath = PlanetariumPaths.UiTextures + "/panel_frame.png";

        public static TMP_FontAsset BuildFont(IEnumerable<string> extraTexts, StringBuilder report)
        {
            PlanetariumPaths.EnsureAllFolders();
            if (AssetDatabase.LoadAssetAtPath<Font>(FontCopy) == null)
                AssetDatabase.CopyAsset(TemplateFont, FontCopy);
            var font = AssetDatabase.LoadAssetAtPath<Font>(FontCopy);
            if (font == null)
            {
                report?.AppendLine("  ! Шрифт Inter не найден");
                return null;
            }

            // Набор символов: латиница, цифры, кириллица, типографские знаки и всё, что встречается в описаниях
            var chars = new HashSet<char>();
            for (char c = (char)32; c < 127; c++) chars.Add(c);
            for (char c = 'А'; c <= 'я'; c++) chars.Add(c);
            foreach (char c in "ЁёІі°×—–−«»…№’‘“”„•·±≈") chars.Add(c);
            if (extraTexts != null)
                foreach (var t in extraTexts)
                    if (t != null)
                        foreach (char c in t)
                            if (!char.IsControl(c)) chars.Add(c);
            var sb = new StringBuilder();
            foreach (var c in chars) sb.Append(c);
            string charset = sb.ToString();

            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            if (existing != null && HasAll(existing, charset))
            {
                report?.AppendLine("Шрифт: Inter Cyrillic SDF актуален");
                return existing;
            }
            if (existing != null) AssetDatabase.DeleteAsset(FontAssetPath);

            var fa = TMP_FontAsset.CreateFontAsset(font, 72, 8, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, false);
            fa.name = "Inter-Regular Cyrillic SDF";
            AssetDatabase.CreateAsset(fa, FontAssetPath);
            fa.atlasTextures[0].name = "Inter-Regular Cyrillic SDF Atlas";
            AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
            fa.material.name = "Inter-Regular Cyrillic SDF Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);

            fa.TryAddCharacters(charset, out string missing);
            fa.atlasPopulationMode = AtlasPopulationMode.Static;
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(FontAssetPath);

            report?.AppendLine($"Шрифт: Inter Cyrillic SDF, символов {fa.characterTable.Count}" +
                               (string.IsNullOrEmpty(missing) ? "" : $", нет в шрифте: «{missing}»"));
            return fa;
        }

        static bool HasAll(TMP_FontAsset fa, string charset)
        {
            if (fa.characterLookupTable == null) return false;
            foreach (char c in charset)
                if (!fa.characterLookupTable.ContainsKey(c) && !char.IsWhiteSpace(c)) return false;
            return true;
        }

        /// <summary>Подложка панели: скруглённый прямоугольник, тёмно-синяя заливка, светящаяся голубая рамка. 9-slice.</summary>
        public static Sprite BuildPanelSprite()
        {
            PlanetariumPaths.EnsureAllFolders();
            string full = PlanetariumPaths.ProjectRelativeToFull(PanelSpritePath);
            if (!File.Exists(full))
            {
                const int S = 128;
                const float radius = 26f, border = 2.2f, glow = 10f, inset = 12f;
                var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
                var fill = new Color(0.025f, 0.05f, 0.10f, 0.90f);
                var frame = new Color(0.45f, 0.8f, 1f, 1f);
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        // Расстояние со знаком до скруглённого прямоугольника (отступ inset под свечение)
                        float px = Mathf.Abs(x + 0.5f - S / 2f) - (S / 2f - inset - radius);
                        float py = Mathf.Abs(y + 0.5f - S / 2f) - (S / 2f - inset - radius);
                        float outside = new Vector2(Mathf.Max(px, 0), Mathf.Max(py, 0)).magnitude + Mathf.Min(Mathf.Max(px, py), 0f) - radius;
                        Color c = Color.clear;
                        if (outside < 0f)
                            c = fill;
                        float lineA = Mathf.Clamp01(1f - Mathf.Abs(outside + border * 0.5f) / border);
                        float glowA = outside > 0f ? Mathf.Exp(-outside / (glow * 0.45f)) * 0.45f : 0f;
                        float a = Mathf.Max(lineA, glowA);
                        c = Color.Lerp(c, new Color(frame.r, frame.g, frame.b, Mathf.Max(c.a, a)), a);
                        tex.SetPixel(x, y, c);
                    }
                tex.Apply();
                File.WriteAllBytes(full, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(PanelSpritePath);
            }

            if (AssetImporter.GetAtPath(PanelSpritePath) is TextureImporter ti &&
                (ti.textureType != TextureImporterType.Sprite || ti.spriteBorder != new Vector4(48, 48, 48, 48)))
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.spriteBorder = new Vector4(48, 48, 48, 48);
                ti.mipmapEnabled = false;
                ti.alphaIsTransparency = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(PanelSpritePath);
        }
    }
}
