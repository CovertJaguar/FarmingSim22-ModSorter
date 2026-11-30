using System;
using System.Collections.Generic;

namespace FS22ModSorter
{
    public sealed class ModProfile
    {
        public string Name { get; set; }
        public List<string> Files { get; set; } = new List<string>();
        public string SavedUtc { get; set; }

        public override string ToString()
        {
            return string.Format("{0} ({1})", Name, Files == null ? 0 : Files.Count);
        }
    }
}
