using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FS22ModSorter
{
    public static class ProfileStore
    {
        public static string ProfilesPath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FS22ModSorter");
                return Path.Combine(dir, "profiles.json");
            }
        }

        public static List<ModProfile> Load()
        {
            try
            {
                if (!File.Exists(ProfilesPath)) return new List<ModProfile>();

                var profiles = JsonSerializer.Deserialize<List<ModProfile>>(File.ReadAllText(ProfilesPath));
                if (profiles == null) return new List<ModProfile>();

                foreach (var p in profiles)
                {
                    if (p.Files == null) p.Files = new List<string>();
                }

                return profiles;
            }
            catch
            {
                return new List<ModProfile>();
            }
        }

        public static void Save(List<ModProfile> profiles)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ProfilesPath));
                File.WriteAllText(ProfilesPath,
                    JsonSerializer.Serialize(profiles.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList(),
                        new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }
    }
}
