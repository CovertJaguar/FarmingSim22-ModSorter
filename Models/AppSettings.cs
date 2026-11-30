using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FS22ModSorter
{
    public sealed class AppSettings
    {
        public string GameFolder { get; set; } = @"Q:\Games\FarmingSimulator2022";
        public string DisabledModsFolder { get; set; } = @"Q:\Games\FarmingSimulator2022\mods_disabled";

        /// <summary>Name of the profile that was last loaded, shown in the UI after a restart.</summary>
        public string LastProfile { get; set; }

        [JsonIgnore]
        public string ModsFolder
        {
            get { return Path.Combine(GameFolder, "mods"); }
        }

        [JsonIgnore]
        public static string SettingsPath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FS22ModSorter");
                return Path.Combine(dir, "settings.json");
            }
        }

        public static AppSettings Load()
        {
            try
            {
                string path = SettingsPath;
                if (File.Exists(path))
                {
                    var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path));
                    if (settings != null)
                    {
                        if (string.IsNullOrWhiteSpace(settings.GameFolder))
                            settings.GameFolder = @"Q:\Games\FarmingSimulator2022";
                        if (string.IsNullOrWhiteSpace(settings.DisabledModsFolder))
                            settings.DisabledModsFolder = Path.Combine(settings.GameFolder, "mods_disabled");
                        return settings;
                    }
                }
            }
            catch { }

            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                string path = SettingsPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }

        public AppSettings Clone()
        {
            return new AppSettings
            {
                GameFolder = GameFolder,
                DisabledModsFolder = DisabledModsFolder,
                LastProfile = LastProfile
            };
        }
    }
}
