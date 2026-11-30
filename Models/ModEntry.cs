using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace FS22ModSorter
{
    public sealed class ModEntry
    {
        public string FileName { get; set; }
        public string FilePath { get; set; }
        public bool Enabled { get; set; }
        public string Title { get; set; }
        public string Author { get; set; }
        public string Version { get; set; }
        public string Kind { get; set; }
        public List<string> Categories { get; set; } = new List<string>();
        public List<string> Dependencies { get; set; } = new List<string>();
        public long SizeBytes { get; set; }
        public DateTime ModifiedUtc { get; set; }
        public string Description { get; set; }
        public string ImageEntry { get; set; }

        [JsonIgnore]
        public bool HasImage
        {
            get { return !string.IsNullOrEmpty(ImageEntry); }
        }

        [JsonIgnore]
        public bool InSave { get; set; }

        [JsonIgnore]
        public bool IsGiants
        {
            get
            {
                return !string.IsNullOrEmpty(Author) &&
                       Author.IndexOf("giants", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        [JsonIgnore]
        public bool IsMap
        {
            get
            {
                return !string.IsNullOrEmpty(Kind) &&
                       Kind.Equals("map", StringComparison.OrdinalIgnoreCase);
            }
        }

        [JsonIgnore]
        public string CategoryLabel
        {
            get
            {
                if (Categories == null || Categories.Count == 0) return Kind ?? "other";
                if (Categories.Count <= 2) return string.Join(", ", Categories);
                return Categories[0] + " +" + (Categories.Count - 1);
            }
        }

        [JsonIgnore]
        public string Subtitle
        {
            get
            {
                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(Author)) parts.Add(Author);
                if (!string.IsNullOrWhiteSpace(Version)) parts.Add("v" + Version);
                parts.Add(SizeText);
                if (!Enabled) parts.Add("disabled");
                return string.Join("  ·  ", parts);
            }
        }

        [JsonIgnore]
        public string SizeText
        {
            get
            {
                double mb = SizeBytes / 1024.0 / 1024.0;
                if (mb >= 1024) return (mb / 1024.0).ToString("0.0") + " GB";
                if (mb >= 10) return mb.ToString("0") + " MB";
                return mb.ToString("0.0") + " MB";
            }
        }

        [JsonIgnore]
        public string SearchBlob
        {
            get
            {
                return ((Title ?? "") + " " + (Author ?? "") + " " + FileName + " " +
                        (Categories == null ? "" : string.Join(" ", Categories))).ToLowerInvariant();
            }
        }
    }
}
