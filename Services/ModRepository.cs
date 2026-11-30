using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace FS22ModSorter
{
    public sealed class ModRepository
    {
        public string ModsDir { get; private set; }
        public string DisabledDir { get; private set; }

        private DateTime _lastGameCheck = DateTime.MinValue;
        private bool _gameRunning;

        public ModRepository(string modsDir = null, string disabledDir = null)
        {
            ModsDir = string.IsNullOrWhiteSpace(modsDir) ? @"Q:\Games\FarmingSimulator2022\mods" : modsDir;
            DisabledDir = string.IsNullOrWhiteSpace(disabledDir) ? @"Q:\Games\FarmingSimulator2022\mods_disabled" : disabledDir;
        }

        public void Configure(string modsDir, string disabledDir)
        {
            ModsDir = modsDir;
            DisabledDir = disabledDir;
        }

        public bool GameRunning
        {
            get
            {
                if ((DateTime.UtcNow - _lastGameCheck).TotalSeconds > 3)
                {
                    _gameRunning = Process.GetProcessesByName("FarmingSimulator2022Game").Length > 0;
                    _lastGameCheck = DateTime.UtcNow;
                }
                return _gameRunning;
            }
        }

        public List<ModEntry> LoadOrScan(out bool fromCache, Action<string> progress = null, bool force = false)
        {
            Directory.CreateDirectory(DisabledDir);

            string cachePath = Path.Combine(AppContext.BaseDirectory, "mods_index.json");
            var cache = new Dictionary<string, ModEntry>(StringComparer.OrdinalIgnoreCase);
            if (!force && File.Exists(cachePath))
            {
                try
                {
                    var cached = JsonSerializer.Deserialize<List<ModEntry>>(File.ReadAllText(cachePath));
                    if (cached != null)
                    {
                        foreach (var e in cached) cache[e.FileName] = e;
                    }
                }
                catch { }
            }

            var result = new List<ModEntry>();
            int scanned = 0, reused = 0;

            var files = new List<string>();
            files.AddRange(Directory.GetFiles(ModsDir, "*.zip", SearchOption.TopDirectoryOnly));
            files.AddRange(Directory.GetFiles(DisabledDir, "*.zip", SearchOption.TopDirectoryOnly));

            foreach (string path in files)
            {
                string name = Path.GetFileName(path);
                bool enabled = path.StartsWith(ModsDir, StringComparison.OrdinalIgnoreCase);
                var fi = new FileInfo(path);

                ModEntry entry;
                if (cache.TryGetValue(name, out entry) &&
                    entry.SizeBytes == fi.Length && entry.ModifiedUtc == fi.LastWriteTimeUtc)
                {
                    entry.FilePath = path;
                    entry.Enabled = enabled;
                    reused++;
                }
                else
                {
                    entry = ReadMod(path, enabled);
                    if (entry == null) continue;
                    scanned++;
                }

                result.Add(entry);

                if (progress != null && (scanned + reused) % 25 == 0)
                {
                    progress(string.Format("Scanned {0} mods ({1} read, {2} cached)...", scanned + reused, scanned, reused));
                }
            }

            try { File.WriteAllText(cachePath, JsonSerializer.Serialize(result)); } catch { }

            fromCache = scanned == 0;
            return result.OrderBy(e => e.Title ?? e.FileName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public bool TryMove(ModEntry entry, bool enable, out string message)
        {
            if (GameRunning)
            {
                message = "Close Farming Simulator first — FS22 is running and mods cannot be moved.";
                return false;
            }

            try
            {
                string targetDir = enable ? ModsDir : DisabledDir;
                Directory.CreateDirectory(targetDir);
                string target = Path.Combine(targetDir, entry.FileName);

                if (!string.Equals(entry.FilePath, target, StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(target))
                    {
                        message = "Cannot move: " + entry.FileName + " already exists in " + targetDir;
                        return false;
                    }

                    File.Move(entry.FilePath, target);
                    entry.FilePath = target;
                }

                entry.Enabled = enable;
                message = (enable ? "Enabled " : "Disabled ") + entry.FileName +
                          (enable ? " — now in mods" : " — moved to mods_disabled");
                return true;
            }
            catch (Exception ex)
            {
                message = "Move failed: " + ex.Message;
                return false;
            }
        }

        private static ModEntry ReadMod(string path, bool enabled)
        {
            try
            {
                var fi = new FileInfo(path);
                var entry = new ModEntry
                {
                    FileName = Path.GetFileName(path),
                    FilePath = path,
                    Enabled = enabled,
                    Title = Path.GetFileNameWithoutExtension(path),
                    Kind = "script",
                    SizeBytes = fi.Length,
                    ModifiedUtc = fi.LastWriteTimeUtc
                };

                using (var zip = ZipFile.OpenRead(path))
                {
                    var desc = zip.GetEntry("modDesc.xml");
                    if (desc != null) ReadModDesc(desc, entry);

                    bool hasMap = zip.Entries.Any(e =>
                        e.FullName.Equals("maps/map.xml", StringComparison.OrdinalIgnoreCase) ||
                        e.FullName.Equals("map.xml", StringComparison.OrdinalIgnoreCase));

                    if (hasMap)
                    {
                        entry.Kind = "map";
                        entry.Categories.Add("map");
                        return entry;
                    }

                    var categories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    int xmlsRead = 0;

                    foreach (var e in zip.Entries)
                    {
                        if (xmlsRead >= 10) break;
                        if (e.Length <= 0 || e.Length > 250000) continue;
                        if (!e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
                        if (e.FullName.Equals("modDesc.xml", StringComparison.OrdinalIgnoreCase)) continue;

                        string text = ReadEntryText(e);
                        if (text == null) continue;
                        if (text.IndexOf("<storeData", StringComparison.OrdinalIgnoreCase) < 0) continue;

                        xmlsRead++;

                        foreach (System.Text.RegularExpressions.Match m in
                                 System.Text.RegularExpressions.Regex.Matches(text, "<category>([^<]+)</category>"))
                        {
                            string cat = m.Groups[1].Value.Trim();
                            if (cat.Length > 0 && cat.Length < 40) categories.Add(cat);
                        }

                        if (text.IndexOf("<vehicle", StringComparison.OrdinalIgnoreCase) >= 0) entry.Kind = "vehicle";
                        else if (text.IndexOf("<placeable", StringComparison.OrdinalIgnoreCase) >= 0) entry.Kind = "placeable";
                    }

                    foreach (var c in categories) entry.Categories.Add(c);
                    if (entry.Categories.Count == 0) entry.Categories.Add(entry.Kind);
                }

                return entry;
            }
            catch
            {
                return null;
            }
        }

        private static void ReadModDesc(ZipArchiveEntry desc, ModEntry entry)
        {
            try
            {
                string text = ReadEntryText(desc);
                if (string.IsNullOrEmpty(text)) return;

                var doc = new XmlDocument();
                doc.LoadXml(text);

                string title = FirstText(doc, "/modDesc/title/en");
                if (string.IsNullOrWhiteSpace(title)) title = FirstText(doc, "/modDesc/title");
                if (!string.IsNullOrWhiteSpace(title)) entry.Title = title.Trim();

                string author = FirstText(doc, "/modDesc/author");
                if (!string.IsNullOrWhiteSpace(author)) entry.Author = author.Trim();

                string version = FirstText(doc, "/modDesc/version");
                if (!string.IsNullOrWhiteSpace(version)) entry.Version = version.Trim();
            }
            catch { }
        }

        private static string FirstText(XmlDocument doc, string xpath)
        {
            try
            {
                var node = doc.SelectSingleNode(xpath);
                return node != null ? node.InnerText : null;
            }
            catch { return null; }
        }

        private static string ReadEntryText(ZipArchiveEntry e)
        {
            try
            {
                using (var s = e.Open())
                using (var r = new StreamReader(s, Encoding.UTF8, true))
                {
                    return r.ReadToEnd();
                }
            }
            catch { return null; }
        }
    }
}
