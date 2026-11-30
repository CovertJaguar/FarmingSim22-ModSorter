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

            string cachePath = Path.Combine(AppContext.BaseDirectory, "mods_index_v7.json");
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

            // Build the list from each folder explicitly. Do not infer the folder from a path
            // prefix: "mods_disabled" starts with "mods", which would mark parked zips as enabled.
            var files = new List<(string Path, bool Enabled)>();
            foreach (string path in Directory.GetFiles(ModsDir, "*.zip", SearchOption.TopDirectoryOnly))
            {
                files.Add((path, true));
            }

            if (Directory.Exists(DisabledDir))
            {
                foreach (string path in Directory.GetFiles(DisabledDir, "*.zip", SearchOption.TopDirectoryOnly))
                {
                    files.Add((path, false));
                }
            }

            foreach (var file in files)
            {
                string path = file.Path;
                bool enabled = file.Enabled;
                string name = Path.GetFileName(path);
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
                string otherDir = enable ? DisabledDir : ModsDir;
                Directory.CreateDirectory(targetDir);

                string target = Path.Combine(targetDir, entry.FileName);
                string other = Path.Combine(otherDir, entry.FileName);

                // Resolve against the disk instead of trusting the cached path. A second
                // window (or a fast double toggle) may already have moved the zip, which
                // used to leave the model pointing at a file that no longer existed.
                bool atTarget = File.Exists(target);
                bool atOther = File.Exists(other);

                if (atTarget && atOther)
                {
                    message = "Cannot move: " + entry.FileName + " exists in both mods and the disabled folder.";
                    return false;
                }

                if (atTarget)
                {
                    entry.FilePath = target;
                    entry.Enabled = enable;
                    message = entry.FileName + " is already " + (enable ? "enabled" : "disabled") + " — state refreshed.";
                    return true;
                }

                if (!atOther && !string.IsNullOrEmpty(entry.FilePath) && File.Exists(entry.FilePath))
                {
                    other = entry.FilePath;
                    atOther = true;
                }

                if (!atOther)
                {
                    message = "Cannot move " + entry.FileName + ": the zip is in neither mods nor the disabled folder. Rescan.";
                    return false;
                }

                if (File.Exists(target))
                {
                    message = "Cannot move: " + entry.FileName + " already exists in " + targetDir;
                    return false;
                }

                File.Move(other, target);
                entry.FilePath = target;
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

                    string storeImage = null;

                    // A map declares <maps><map .../></maps> in modDesc.xml, which is authoritative.
                    // The map.xml location varies between maps (maps/map.xml, maps/map/map.xml, ...).
                    bool hasMap = string.Equals(entry.Kind, "map", StringComparison.OrdinalIgnoreCase) ||
                                  zip.Entries.Any(e =>
                                      e.FullName.Equals("maps/map.xml", StringComparison.OrdinalIgnoreCase) ||
                                      e.FullName.Equals("map.xml", StringComparison.OrdinalIgnoreCase));

                    if (hasMap)
                    {
                        entry.Kind = "map";
                        entry.Categories.Add("map");
                        entry.ImageEntry = ResolveImage(zip, entry.ImageEntry);
                        if (entry.ImageEntry == null) entry.ImageEntry = FindFirstImage(zip, "preview", "icon", "map");
                        return entry;
                    }

                    var categories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    int xmlsRead = 0;

                    foreach (var e in zip.Entries)
                    {
                        if (xmlsRead >= 10) break;
                        if (e.Length <= 0 || e.Length > 4000000) continue;
                        if (!e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
                        if (e.FullName.Equals("modDesc.xml", StringComparison.OrdinalIgnoreCase)) continue;

                        string text = ReadEntryText(e);
                        if (text == null) continue;
                        if (text.IndexOf("<storeData", StringComparison.OrdinalIgnoreCase) < 0) continue;

                        xmlsRead++;

                        if (storeImage == null)
                        {
                            var imageMatch = System.Text.RegularExpressions.Regex.Match(text, "<image>([^<]+)</image>");
                            if (imageMatch.Success) storeImage = imageMatch.Groups[1].Value.Trim();
                        }

                        foreach (System.Text.RegularExpressions.Match m in
                                 System.Text.RegularExpressions.Regex.Matches(text, "<category>([^<]+)</category>"))
                        {
                            string cat = m.Groups[1].Value.Trim();
                            if (cat.Length > 0 && cat.Length < 40) categories.Add(cat);
                        }

                        if (text.IndexOf("<vehicle", StringComparison.OrdinalIgnoreCase) >= 0) entry.Kind = "vehicle";
                        else if (text.IndexOf("<placeable", StringComparison.OrdinalIgnoreCase) >= 0) entry.Kind = "placeable";
                    }

                    // The mod's declared icon (modDesc <iconFilename>) is what FS22 shows in the
                    // mod list, so it is the most reliable representative image. Store images are
                    // only a fallback: packs often expose an arbitrary sub-item first (e.g. a pallet).
                    string iconCandidate = entry.ImageEntry;
                    entry.ImageEntry = ResolveImage(zip, iconCandidate);
                    if (entry.ImageEntry == null) entry.ImageEntry = ResolveImage(zip, storeImage);
                    if (entry.ImageEntry == null) entry.ImageEntry = FindFirstImage(zip, "icon", "modicon", "store");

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
                try
                {
                    doc.LoadXml(text);
                }
                catch (XmlException)
                {
                    // Some mods declare <?xml version="1.1"?>. The XML parser only accepts 1.0,
                    // and these files do not actually use 1.1-only features.
                    string downgraded = System.Text.RegularExpressions.Regex.Replace(
                        text, "<\\?xml\\s+version\\s*=\\s*\"1\\.1\"", "<?xml version=\"1.0\"");
                    doc.LoadXml(downgraded);
                }

                string title = FirstText(doc, "/modDesc/title/en");
                if (string.IsNullOrWhiteSpace(title)) title = FirstText(doc, "/modDesc/title");
                if (!string.IsNullOrWhiteSpace(title)) entry.Title = title.Trim();

                string author = FirstText(doc, "/modDesc/author");
                if (!string.IsNullOrWhiteSpace(author)) entry.Author = author.Trim();

                string version = FirstText(doc, "/modDesc/version");
                if (!string.IsNullOrWhiteSpace(version)) entry.Version = version.Trim();

                string description = FirstText(doc, "/modDesc/description/en");
                if (string.IsNullOrWhiteSpace(description)) description = FirstText(doc, "/modDesc/description");
                if (!string.IsNullOrWhiteSpace(description))
                {
                    description = description.Trim();
                    if (description.Length > 4000) description = description.Substring(0, 4000) + "…";
                    entry.Description = description;
                }

                string icon = FirstText(doc, "/modDesc/iconFilename");
                if (!string.IsNullOrWhiteSpace(icon)) entry.ImageEntry = icon.Trim();

                var mapsNode = doc.SelectSingleNode("/modDesc/maps");
                if (mapsNode != null && mapsNode.SelectNodes("map") != null && mapsNode.SelectNodes("map").Count > 0)
                {
                    entry.Kind = "map";
                }

                var dependencies = doc.SelectNodes("/modDesc/dependencies/dependency");
                if (dependencies != null)
                {
                    foreach (XmlNode dependency in dependencies)
                    {
                        string name = dependency.InnerText != null ? dependency.InnerText.Trim() : string.Empty;
                        if (name.Length > 0 &&
                            !entry.Dependencies.Contains(name, StringComparer.OrdinalIgnoreCase))
                        {
                            entry.Dependencies.Add(name);
                        }
                    }
                }
            }
            catch { }
        }

        private static string ResolveImage(ZipArchive zip, string candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate)) return null;
            if (candidate.StartsWith("$", StringComparison.Ordinal)) return null;

            string name = candidate.Replace('\\', '/').Trim();
            while (name.StartsWith("./", StringComparison.Ordinal)) name = name.Substring(2);
            name = name.TrimStart('/');

            var entry = FindEntry(zip, name);
            if (entry != null) return entry.FullName;

            // Mods often declare a .png icon while shipping the same image as .dds (or vice versa).
            string swapped = null;
            string ext = Path.GetExtension(name).ToLowerInvariant();
            if (ext == ".png") swapped = Path.ChangeExtension(name, ".dds");
            else if (ext == ".dds") swapped = Path.ChangeExtension(name, ".png");
            else if (ext == ".jpg" || ext == ".jpeg") swapped = Path.ChangeExtension(name, ".dds");

            if (swapped != null)
            {
                entry = FindEntry(zip, swapped);
                if (entry != null) return entry.FullName;
            }

            return null;
        }

        private static ZipArchiveEntry FindEntry(ZipArchive zip, string name)
        {
            return zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Last-resort image lookup: any root-level image whose name starts with one of the
        /// given prefixes, shortest name first (so "store.dds" beats "store_bucketJD1.dds").
        /// </summary>
        private static string FindFirstImage(ZipArchive zip, params string[] prefixes)
        {
            foreach (string prefix in prefixes)
            {
                var match = zip.Entries
                    .Where(e => e.FullName.IndexOf('/') < 0)
                    .Where(e => e.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    .Where(e => e.FullName.EndsWith(".dds", StringComparison.OrdinalIgnoreCase) ||
                                e.FullName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                                e.FullName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(e => e.FullName.Length)
                    .ThenBy(e => e.FullName, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();

                if (match != null) return match.FullName;
            }

            return null;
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
