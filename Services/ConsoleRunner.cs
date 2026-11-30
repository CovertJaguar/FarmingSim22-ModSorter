using System;
using System.Linq;

namespace FS22ModSorter
{
    public static class ConsoleRunner
    {
        public static void RunImageTest(string[] args)
        {
            int index = Array.FindIndex(args, a => string.Equals(a, "--image", StringComparison.OrdinalIgnoreCase));
            if (index < 0 || index + 1 >= args.Length)
            {
                Console.WriteLine("usage: --image <mod zip> [more zips...]");
                return;
            }

            string outDir = System.IO.Path.Combine(AppContext.BaseDirectory, "previews");
            System.IO.Directory.CreateDirectory(outDir);

            foreach (string path in args.Skip(index + 1).Where(a => !a.StartsWith("--")))
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(path);

                ModEntry entry = null;
                try
                {
                    var method = typeof(ModRepository).GetMethod("ReadMod",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                    entry = (ModEntry)method.Invoke(null, new object[] { path, true });
                }
                catch (Exception ex)
                {
                    Console.WriteLine(name + ": scan failed: " + ex.Message);
                    continue;
                }

                if (entry == null || string.IsNullOrEmpty(entry.ImageEntry))
                {
                    Console.WriteLine(name + ": no image entry");
                    continue;
                }

                byte[] data = ImagePreview.ExtractEntry(path, entry.ImageEntry);
                if (data == null)
                {
                    Console.WriteLine(name + ": could not extract " + entry.ImageEntry);
                    continue;
                }

                byte[] rgba;
                int w, h;
                if (!DdsDecoder.TryDecode(data, out rgba, out w, out h))
                {
                    Console.WriteLine(name + ": not a decodable DDS (" + entry.ImageEntry + ", " + data.Length + " bytes)");
                    continue;
                }

                if (w > 1024 || h > 1024)
                {
                    double scale = Math.Min(1024.0 / w, 1024.0 / h);
                    int nw = Math.Max(1, (int)(w * scale));
                    int nh = Math.Max(1, (int)(h * scale));
                    rgba = ImagePreview.Downscale(rgba, w, h, nw, nh);
                    w = nw;
                    h = nh;
                }

                string outPath = System.IO.Path.Combine(outDir, name + ".bmp");
                DdsDecoder.WriteBmp(outPath, rgba, w, h);
                Console.WriteLine(name + ": " + entry.ImageEntry + " -> " + w + "x" + h + " -> " + outPath);
            }
        }

        public static void RunScan(string[] args)
        {
            string logPath = System.IO.Path.Combine(AppContext.BaseDirectory, "scan.log");
            using (var log = new System.IO.StreamWriter(logPath, false, System.Text.Encoding.UTF8))
            {
                Action<string> write = s => { Console.WriteLine(s); log.WriteLine(s); log.Flush(); };

                var repository = new ModRepository();
                write("Scanning " + repository.ModsDir + " and " + repository.DisabledDir);

                var sw = System.Diagnostics.Stopwatch.StartNew();
                bool cached;
                var mods = repository.LoadOrScan(out cached, s => write(s), args.Any(a => a == "--force"));
                sw.Stop();

                write("Mods: " + mods.Count + "  (cache hit: " + cached + ")  in " + sw.Elapsed.TotalSeconds.ToString("0.0") + "s");
                foreach (var g in mods.GroupBy(m => m.Kind).OrderBy(g => g.Key))
                {
                    write("  " + g.Key + ": " + g.Count());
                }

                write("Top categories:");
                foreach (var g in mods.SelectMany(m => m.Categories).GroupBy(c => c).OrderByDescending(g => g.Count()).Take(30))
                {
                    write("  " + g.Key + ": " + g.Count());
                }
            }
        }
        public static void RunSaves(string[] args)
        {
            string logPath = System.IO.Path.Combine(AppContext.BaseDirectory, "saves.log");
            using (var log = new System.IO.StreamWriter(logPath, false, System.Text.Encoding.UTF8))
            {
                Action<string> write = s => { Console.WriteLine(s); log.WriteLine(s); log.Flush(); };

                var repository = new ModRepository();
                var profile = System.IO.Path.GetDirectoryName(repository.ModsDir);
                var saves = SaveImporter.Discover(profile);
                bool cached;
                var mods = repository.LoadOrScan(out cached, null, false);
                var names = new System.Collections.Generic.HashSet<string>(
                    mods.Select(m => System.IO.Path.GetFileNameWithoutExtension(m.FileName)),
                    StringComparer.OrdinalIgnoreCase);

                write("Saves found: " + saves.Count);
                foreach (var save in saves)
                {
                    int found = save.ModNames.Count(n => names.Contains(n));
                    write(string.Format("  {0}  | listed {1} | found {2} | missing {3}",
                        save, save.ModCount, found, save.ModCount - found));
                }
            }
        }
    }

}
