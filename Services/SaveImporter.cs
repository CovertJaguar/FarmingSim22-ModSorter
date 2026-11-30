using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

namespace FS22ModSorter
{
    public sealed class SaveInfo
    {
        public string Folder { get; set; }
        public string Name { get; set; }
        public string MapTitle { get; set; }
        public string SaveDate { get; set; }
        public int ModCount { get; set; }
        public HashSet<string> ModNames { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public override string ToString()
        {
            return string.Format("{0} — {1} — {2} ({3} mods)",
                string.IsNullOrWhiteSpace(Name) ? Path.GetFileName(Folder) : Name,
                string.IsNullOrWhiteSpace(MapTitle) ? "?" : MapTitle,
                string.IsNullOrWhiteSpace(SaveDate) ? "?" : SaveDate,
                ModCount);
        }
    }

    public static class SaveImporter
    {
        public static List<SaveInfo> Discover(string profileDir)
        {
            var saves = new List<SaveInfo>();
            if (!Directory.Exists(profileDir)) return saves;

            foreach (string dir in Directory.GetDirectories(profileDir))
            {
                string folder = Path.GetFileName(dir);
                if (!folder.StartsWith("savegame", StringComparison.OrdinalIgnoreCase)) continue;

                string file = Path.Combine(dir, "careerSavegame.xml");
                if (!File.Exists(file)) continue;

                try
                {
                    var doc = new XmlDocument();
                    doc.Load(file);

                    var info = new SaveInfo { Folder = dir };

                    var nameNode = doc.SelectSingleNode("/careerSavegame/settings/savegameName");
                    info.Name = nameNode != null ? nameNode.InnerText.Trim() : folder;

                    var mapNode = doc.SelectSingleNode("/careerSavegame/settings/mapTitle");
                    info.MapTitle = mapNode != null ? mapNode.InnerText.Trim() : "";

                    var dateNode = doc.SelectSingleNode("/careerSavegame/settings/saveDateFormatted");
                    if (dateNode == null) dateNode = doc.SelectSingleNode("/careerSavegame/settings/saveDate");
                    info.SaveDate = dateNode != null ? dateNode.InnerText.Trim() : "";

                    foreach (XmlNode mod in doc.SelectNodes("/careerSavegame/mod"))
                    {
                        var nameAttr = mod.Attributes["modName"];
                        if (nameAttr == null) continue;
                        string modName = nameAttr.Value.Trim();
                        if (modName.Length == 0) continue;
                        info.ModNames.Add(modName);
                    }

                    info.ModCount = info.ModNames.Count;
                    saves.Add(info);
                }
                catch { }
            }

            return saves.OrderBy(s => SlotNumber(s.Folder)).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static int SlotNumber(string folder)
        {
            string name = Path.GetFileName(folder);
            string digits = new string(name.SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit).ToArray());
            int n;
            return int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 9999;
        }
    }
}
