using System;
using System.Linq;

namespace FS22ModSorter
{
    public static class ConsoleRunner
    {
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
