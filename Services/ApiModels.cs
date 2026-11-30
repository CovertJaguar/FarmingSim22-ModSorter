using System.Collections.Generic;
using System.ComponentModel;

namespace FS22ModSorter
{
    /// <summary>
    /// Body of POST /action. Every field is optional; which ones are required depends on
    /// <see cref="Action"/>. See /llms.txt for the action list.
    /// </summary>
    public sealed class ApiActionRequest
    {
        [Description("Action to run: enable, disable, select, set-search, set-category, set-sort, " +
                     "set-hide-giants, set-hide-maps, set-only-in-save, import-save, match-save, " +
                     "enable-giants, disable-giants, save-profile, load-profile, delete-profile, " +
                     "rescan, set-paths.")]
        public string Action { get; set; }

        [Description("Mod zip file names (see GET /mods) for enable/disable. Names are matched " +
                     "case-insensitively; a title also works. Other mods are left untouched.")]
        public List<string> Mods { get; set; }

        [Description("Value for actions that take one: the mod file name for select, the text for " +
                     "set-search, the category for set-category, the sort mode for set-sort, or " +
                     "\"true\"/\"false\" for set-hide-giants and set-only-in-save.")]
        public string Value { get; set; }

        [Description("Save game name (as shown in /state saves) or folder name such as savegame2, " +
                     "for import-save and match-save.")]
        public string SaveName { get; set; }

        [Description("Profile name for save-profile, load-profile and delete-profile. " +
                     "save-profile snapshots the currently enabled mods under this name.")]
        public string ProfileName { get; set; }

        [Description("New game profile folder for set-paths. Must contain a 'mods' folder. " +
                     "Usually the Farming Simulator 2022 user data folder.")]
        public string GameFolder { get; set; }

        [Description("New folder where disabled mod zips are parked for set-paths. " +
                     "Created if missing; defaults to <gameFolder>\\mods_disabled when omitted.")]
        public string DisabledModsFolder { get; set; }
    }
}
