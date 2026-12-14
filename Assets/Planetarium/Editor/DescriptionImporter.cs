using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Planetarium.EditorTools
{
    /// <summary>
    /// Читает описания тел из файлов пользователя в Assets/Planetarium/Data/Source:
    ///  • .docx (Word): текст берётся из word/document.xml (docx — это zip-архив);
    ///  • .txt (UTF-8) — тот же формат.
    /// Формат записи (как в «Информация о солнечной системе.docx»): «Название. Название — текст…».
    /// Тексты не редактируются и не дописываются.
    /// </summary>
    public static class DescriptionImporter
    {
        // «Меркурий. Меркурий — …»: имя, точка, то же имя, тире
        static readonly Regex s_Entry = new Regex(@"(?<name>[А-ЯЁ][а-яё]+)\.\s*(?=\k<name>\s*[—–-])", RegexOptions.Compiled);

        /// <summary>Возвращает словарь: отображаемое имя (как в документе) → описание.</summary>
        public static Dictionary<string, string> Load(out string sourceInfo)
        {
            var result = new Dictionary<string, string>();
            var sb = new StringBuilder();
            string folder = PlanetariumPaths.ProjectRelativeToFull(PlanetariumPaths.Source);
            if (!Directory.Exists(folder))
            {
                sourceInfo = "папка с описаниями не найдена";
                return result;
            }

            var files = new List<string>();
            foreach (var f in Directory.GetFiles(folder))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext == ".docx" || ext == ".txt") files.Add(f);
            }
            files.Sort();

            foreach (var file in files)
            {
                string text = Path.GetExtension(file).ToLowerInvariant() == ".docx" ? ReadDocx(file) : File.ReadAllText(file, Encoding.UTF8);
                Parse(text, result);
                sb.Append(Path.GetFileName(file)).Append("; ");
            }
            sourceInfo = sb.Length > 0 ? sb.ToString() : "файлов описаний нет";
            return result;
        }

        static void Parse(string text, Dictionary<string, string> result)
        {
            var matches = s_Entry.Matches(text);
            for (int i = 0; i < matches.Count; i++)
            {
                var m = matches[i];
                int start = m.Index + m.Length;
                int end = i + 1 < matches.Count ? matches[i + 1].Index : text.Length;
                string body = Normalize(text.Substring(start, end - start));
                string name = m.Groups["name"].Value;
                if (!string.IsNullOrEmpty(body)) result[name] = body;
            }
        }

        static string Normalize(string s)
        {
            s = s.Replace(' ', ' ').Trim();
            s = Regex.Replace(s, @"[ \t]+", " ");
            s = Regex.Replace(s, @"\s*\n\s*", "\n");
            return s;
        }

        static string ReadDocx(string path)
        {
            using var fs = File.OpenRead(path);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
            var entry = zip.GetEntry("word/document.xml");
            if (entry == null) return string.Empty;
            string xml;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                xml = reader.ReadToEnd();

            var sb = new StringBuilder();
            foreach (Match p in Regex.Matches(xml, @"<w:p[ >].*?</w:p>", RegexOptions.Singleline))
            {
                foreach (Match t in Regex.Matches(p.Value, @"<w:t(?:\s[^>]*)?>([^<]*)</w:t>"))
                    sb.Append(System.Net.WebUtility.HtmlDecode(t.Groups[1].Value));
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
