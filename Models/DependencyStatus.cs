using System.Collections.Generic;

namespace FS22ModSorter
{
    /// <summary>Availability of a mod's declared dependencies in the current library.</summary>
    public sealed class DependencyStatus
    {
        public List<string> Missing { get; } = new List<string>();
        public List<string> Disabled { get; } = new List<string>();

        public bool HasIssues
        {
            get { return Missing.Count > 0 || Disabled.Count > 0; }
        }

        public bool IsEmpty
        {
            get { return Missing.Count == 0 && Disabled.Count == 0; }
        }

        public string Describe()
        {
            var parts = new List<string>();
            if (Missing.Count > 0) parts.Add("missing: " + string.Join(", ", Missing));
            if (Disabled.Count > 0) parts.Add("disabled: " + string.Join(", ", Disabled));
            return string.Join("  ·  ", parts);
        }
    }
}
