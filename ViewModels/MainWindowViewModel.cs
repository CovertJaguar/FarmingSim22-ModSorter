using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace FS22ModSorter.ViewModels
{
    public partial class MainWindowViewModel : ObservableObject
    {
        public const string AllCategories = "All categories";

        private readonly ModRepository _repository = new ModRepository();
        private string _profileDir;
        private AppSettings _settings;
        private List<ModEntry> _all = new List<ModEntry>();
        private List<ModProfile> _profiles = new List<ModProfile>();
        private readonly Dictionary<string, Bitmap> _previewCache = new Dictionary<string, Bitmap>();
        private readonly List<string> _previewOrder = new List<string>();
        private int _previewToken;
        private bool _disablePromptOpen;
        private readonly DispatcherTimer _refreshTimer;

        public AppSettings Settings { get { return _settings; } }
        public Func<Task<AppSettings>> SettingsDialog { get; set; }
        public Func<string, Task<string>> ProfileNameDialog { get; set; }

        /// <summary>
        /// Confirmation prompt: title, message, primary button, optional secondary button.
        /// Returns Cancel when the window is closed.
        /// </summary>
        public Func<string, string, string, string, Task<DialogChoice>> ChoiceDialog { get; set; }

        public ObservableCollection<string> Profiles { get; } = new ObservableCollection<string>();

        [ObservableProperty]
        private string _selectedProfileName;

        [ObservableProperty]
        private string _profileStatusText = string.Empty;

        [ObservableProperty]
        private bool _isProfileLoaded;

        [ObservableProperty]
        private bool _isProfileModified;

        public ObservableCollection<ModItemViewModel> Mods { get; } = new ObservableCollection<ModItemViewModel>();
        public ObservableCollection<string> Categories { get; } = new ObservableCollection<string>();
        public ObservableCollection<SaveInfo> Saves { get; } = new ObservableCollection<SaveInfo>();

        public string[] SortOptions { get; } = { "Title", "Category", "Save first", "Enabled first", "Disabled first", "Size" };

        [ObservableProperty]
        private string _searchText = string.Empty;

        [ObservableProperty]
        private string _selectedCategory = AllCategories;

        [ObservableProperty]
        private string _selectedSort = "Title";

        [ObservableProperty]
        private string _statusText = "Starting...";

        [ObservableProperty]
        private string _listSummary = string.Empty;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(MatchSaveCommand))]
        private bool _isBusy;

        [ObservableProperty]
        private bool _onlyInSave;

        [ObservableProperty]
        private bool _hideGiants;

        [ObservableProperty]
        private bool _hideMaps;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(MatchSaveCommand))]
        private bool _allowMatch;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(MatchSaveCommand))]
        private SaveInfo _selectedSave;

        [ObservableProperty]
        private ModItemViewModel _selectedMod;

        [ObservableProperty]
        private Bitmap _previewImage;

        [ObservableProperty]
        private bool _previewLoading;

        [ObservableProperty]
        private bool _showPreviewPlaceholder = true;

        [ObservableProperty]
        private string _previewDescription = string.Empty;

        [ObservableProperty]
        private string _previewTitle = "Select a mod";

        [ObservableProperty]
        private string _previewMeta = string.Empty;

        [ObservableProperty]
        private string _dependencyText = string.Empty;

        [ObservableProperty]
        private string _dependencyWarning = string.Empty;

        [ObservableProperty]
        private bool _hasDependencies;

        [ObservableProperty]
        private bool _hasDependencyWarning;

        public MainWindowViewModel()
        {
            _settings = AppSettings.Load();
            _profiles = ProfileStore.Load();

            _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _refreshTimer.Tick += delegate
            {
                _refreshTimer.Stop();
                Refresh();
            };

            ApplyPaths();
            RefreshSaves();
            RefreshProfileNames();
            RestoreLastProfile();

            _ = LoadAsync(false, true);
        }

        private ModProfile FindProfile(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;

            return _profiles.FirstOrDefault(p => string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private void RestoreLastProfile()
        {
            string last = _settings.LastProfile;
            if (string.IsNullOrWhiteSpace(last)) return;

            var profile = FindProfile(last);
            if (profile == null)
            {
                _settings.LastProfile = null;
                _settings.Save();
                return;
            }

            SelectedProfileName = profile.Name;
        }

        /// <summary>
        /// Compares the currently enabled mods with the last loaded profile so the UI can say
        /// whether that profile is still in effect.
        /// </summary>
        private void UpdateProfileStatus()
        {
            var profile = FindProfile(_settings.LastProfile);

            if (profile == null)
            {
                ProfileStatusText = string.Empty;
                IsProfileLoaded = false;
                IsProfileModified = false;
                return;
            }

            var files = new HashSet<string>(profile.Files ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var enabled = _all.Where(m => m.Enabled).ToList();
            bool same = enabled.Count == files.Count && enabled.All(m => files.Contains(m.FileName));

            IsProfileLoaded = same;
            IsProfileModified = !same;
            ProfileStatusText = (same ? "Loaded: " : "Changed since load: ") + profile.Name;
        }

        private void RefreshProfileNames()
        {
            Profiles.Clear();
            foreach (var profile in _profiles.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
            {
                Profiles.Add(profile.Name);
            }
        }

        private void ApplyPaths()
        {
            _repository.Configure(_settings.ModsFolder, _settings.DisabledModsFolder);
            _profileDir = _settings.GameFolder;
        }

        private void RefreshSaves()
        {
            Saves.Clear();
            foreach (var save in SaveImporter.Discover(_profileDir))
            {
                Saves.Add(save);
            }
        }

        [RelayCommand]
        private async Task OpenSettings()
        {
            if (SettingsDialog == null) return;

            var result = await SettingsDialog();
            if (result == null) return;

            result.LastProfile = _settings.LastProfile;
            _settings = result;
            _settings.Save();
            ApplyPaths();
            RefreshSaves();

            await LoadAsync(true, false);
            StatusText = "Settings saved — scanning " + _settings.ModsFolder;
        }

        partial void OnSearchTextChanged(string value) { ApplyFilter(); }

        partial void OnSelectedCategoryChanged(string value) { ApplyFilter(); }

        partial void OnSelectedSortChanged(string value) { ApplyFilter(); }

        partial void OnOnlyInSaveChanged(bool value) { ApplyFilter(); }

        partial void OnHideGiantsChanged(bool value) { ApplyFilter(); }

        partial void OnHideMapsChanged(bool value) { ApplyFilter(); }

        partial void OnSelectedSaveChanged(SaveInfo value)
        {
            if (OnlyInSave) ApplyFilter();
        }

        partial void OnSelectedModChanged(ModItemViewModel value)
        {
            _ = LoadPreviewAsync(value);
        }

        private async Task LoadPreviewAsync(ModItemViewModel item)
        {
            int token = ++_previewToken;

            PreviewImage = null;
            PreviewLoading = false;
            PreviewDescription = string.Empty;
            PreviewMeta = string.Empty;
            PreviewTitle = "Select a mod";
            ShowPreviewPlaceholder = true;

            DependencyText = string.Empty;
            DependencyWarning = string.Empty;
            HasDependencies = false;
            HasDependencyWarning = false;

            if (item == null) return;

            var model = item.Model;

            PreviewTitle = model.Title ?? model.FileName;
            PreviewMeta = BuildMeta(model);
            UpdateDependencyInfo(model);

            PreviewDescription = string.IsNullOrWhiteSpace(model.Description)
                ? "No description in modDesc.xml."
                : model.Description.Trim();

            if (!model.HasImage || !File.Exists(model.FilePath)) return;

            string key = model.FilePath + "|" + model.ImageEntry;
            Bitmap cached;
            if (_previewCache.TryGetValue(key, out cached))
            {
                PreviewImage = cached;
                ShowPreviewPlaceholder = false;
                return;
            }

            PreviewLoading = true;
            ShowPreviewPlaceholder = false;

            string path = model.FilePath;
            string entry = model.ImageEntry;

            byte[] data = null;
            await Task.Run(() => { data = ImagePreview.ExtractEntry(path, entry); });

            if (token != _previewToken) return;

            if (data == null)
            {
                PreviewLoading = false;
                ShowPreviewPlaceholder = true;
                return;
            }

            Bitmap bitmap = null;
            try
            {
                bitmap = ImagePreview.ToBitmap(data, entry);
            }
            catch { }

            if (token != _previewToken)
            {
                return;
            }

            PreviewLoading = false;
            PreviewImage = bitmap;
            ShowPreviewPlaceholder = bitmap == null;

            if (bitmap != null) CachePreview(key, bitmap);
        }

        private void CachePreview(string key, Bitmap bitmap)
        {
            _previewCache[key] = bitmap;
            _previewOrder.Add(key);

            const int limit = 48;
            while (_previewOrder.Count > limit)
            {
                string oldest = _previewOrder[0];
                _previewOrder.RemoveAt(0);

                Bitmap stale;
                if (_previewCache.TryGetValue(oldest, out stale) && stale != PreviewImage)
                {
                    _previewCache.Remove(oldest);
                    try { stale.Dispose(); } catch { }
                }
            }
        }

        [RelayCommand]
        private async Task Rescan()
        {
            await LoadAsync(true, false);
        }

        [RelayCommand]
        private void ImportSave()
        {
            if (SelectedSave == null)
            {
                StatusText = "Choose a save first.";
                return;
            }

            int found = 0;
            foreach (var mod in _all)
            {
                string name = Path.GetFileNameWithoutExtension(mod.FileName);
                mod.InSave = SelectedSave.ModNames.Contains(name);
                if (mod.InSave) found++;
            }

            ApplyFilter();
            StatusText = string.Format("Save \"{0}\": {1} mods listed, {2} found in your mod folders.",
                SelectedSave.Name, SelectedSave.ModCount, found);
        }

        private bool CanMatchSave()
        {
            return AllowMatch && SelectedSave != null && !IsBusy;
        }

        [RelayCommand(CanExecute = nameof(CanMatchSave))]
        private void MatchSave()
        {
            if (_repository.GameRunning)
            {
                StatusText = "Close Farming Simulator first — FS22 is running and mods cannot be moved.";
                return;
            }

            int enabled = 0, disabled = 0, failed = 0;

            foreach (var mod in _all)
            {
                if (mod.InSave == mod.Enabled) continue;

                string message;
                if (_repository.TryMove(mod, mod.InSave, out message))
                {
                    if (mod.InSave) enabled++; else disabled++;
                }
                else
                {
                    failed++;
                }
            }

            ApplyFilter();
            StatusText = string.Format("Matched save \"{0}\": enabled {1}, disabled {2}{3}.",
                SelectedSave != null ? SelectedSave.Name : "?",
                enabled, disabled,
                failed > 0 ? ", " + failed + " failed" : "");
        }

        public void SetStatus(string message)
        {
            StatusText = message;
        }

        /// <summary>Recomputes the "Showing X of Y, N enabled" status-bar summary.</summary>
        public void RefreshListSummary()
        {
            UpdateListSummary();
        }

        /// <summary>
        /// Re-sorts after a checkbox toggle, but only for sorts that depend on the enabled
        /// state. Rebuilding immediately inside the click event made rows jump under the
        /// cursor and could make a fast second click act on a different mod.
        /// </summary>
        public void RefreshAfterToggle()
        {
            if (SelectedSort == "Enabled first" || SelectedSort == "Disabled first")
            {
                _refreshTimer.Stop();
                _refreshTimer.Start();
            }
        }

        /// <summary>Reloads both folders from disk after a move reported a state mismatch.</summary>
        public void RequestRescan()
        {
            if (IsBusy) return;
            _ = LoadAsync(true, false);
        }

        public void NotifyModStateChanged(ModEntry model)
        {
            if (SelectedMod != null && ReferenceEquals(SelectedMod.Model, model))
            {
                PreviewMeta = BuildMeta(model);
            }

            if (SelectedMod != null)
            {
                UpdateDependencyInfo(SelectedMod.Model);
            }
        }

        private static string BuildMeta(ModEntry model)
        {
            return string.Join("  ·  ",
                new[] { model.Author,
                        string.IsNullOrWhiteSpace(model.Version) ? null : "v" + model.Version,
                        model.SizeText,
                        model.CategoryLabel,
                        model.InSave ? "in save" : null,
                        model.Enabled ? null : "disabled" }
                    .Where(s => !string.IsNullOrWhiteSpace(s)));
        }

        [RelayCommand]
        private void EnableGiants()
        {
            SetGiants(true);
        }

        [RelayCommand]
        private void DisableGiants()
        {
            SetGiants(false);
        }

        [RelayCommand]
        private async Task NewProfile()
        {
            if (ProfileNameDialog == null) return;

            string suggested = "Profile " + (_profiles.Count + 1);
            string name = await ProfileNameDialog(suggested);
            if (string.IsNullOrWhiteSpace(name)) return;

            string message;
            if (!SaveProfileAs(name, out message)) StatusText = message;
        }

        [RelayCommand]
        private void SaveProfile()
        {
            if (string.IsNullOrEmpty(SelectedProfileName))
            {
                StatusText = "Select a profile first, or use New... to create one.";
                return;
            }

            string message;
            if (!SaveProfileAs(SelectedProfileName, out message)) StatusText = message;
        }

        public bool SaveProfileAs(string name, out string message)
        {
            name = (name ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                message = "A profile name is required.";
                return false;
            }

            var files = _all.Where(m => m.Enabled)
                            .Select(m => m.FileName)
                            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                            .ToList();

            var existing = FindProfile(name);
            if (existing == null)
            {
                existing = new ModProfile { Name = name };
                _profiles.Add(existing);
            }

            existing.Files = files;
            existing.SavedUtc = DateTime.UtcNow.ToString("o");

            ProfileStore.Save(_profiles);
            RefreshProfileNames();
            SelectedProfileName = existing.Name;

            _settings.LastProfile = existing.Name;
            _settings.Save();
            UpdateProfileStatus();

            StatusText = message = string.Format("Saved profile \"{0}\" with {1} enabled mods.",
                existing.Name, files.Count);
            return true;
        }

        [RelayCommand]
        private void LoadProfile()
        {
            if (string.IsNullOrEmpty(SelectedProfileName))
            {
                StatusText = "Select a profile first.";
                return;
            }

            string message;
            if (!LoadProfileByName(SelectedProfileName, out message)) StatusText = message;
        }

        public bool LoadProfileByName(string name, out string message)
        {
            var profile = FindProfile(name);
            if (profile == null)
            {
                message = "Profile not found.";
                return false;
            }

            if (_repository.GameRunning)
            {
                message = "Close Farming Simulator first — FS22 is running and mods cannot be moved.";
                StatusText = message;
                return false;
            }

            var files = new HashSet<string>(profile.Files ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            int enabled = 0, disabled = 0, failed = 0;

            foreach (var mod in _all)
            {
                bool desired = files.Contains(mod.FileName);
                if (desired == mod.Enabled) continue;

                string moveMessage;
                if (_repository.TryMove(mod, desired, out moveMessage))
                {
                    if (desired) enabled++; else disabled++;
                }
                else
                {
                    failed++;
                }
            }

            int present = _all.Count(m => files.Contains(m.FileName));
            int missing = files.Count - present;

            _settings.LastProfile = profile.Name;
            _settings.Save();

            ApplyFilter();
            StatusText = message = string.Format("Loaded profile \"{0}\": enabled {1}, disabled {2}{3}{4}.",
                profile.Name, enabled, disabled,
                missing > 0 ? ", " + missing + " missing" : string.Empty,
                failed > 0 ? ", " + failed + " failed" : string.Empty);

            return true;
        }

        [RelayCommand]
        private void DeleteProfile()
        {
            if (string.IsNullOrEmpty(SelectedProfileName))
            {
                StatusText = "Select a profile first.";
                return;
            }

            string message;
            if (!DeleteProfileByName(SelectedProfileName, out message)) StatusText = message;
        }

        public bool DeleteProfileByName(string name, out string message)
        {
            var profile = FindProfile(name);
            if (profile == null)
            {
                message = "Profile not found.";
                return false;
            }

            _profiles.Remove(profile);
            ProfileStore.Save(_profiles);
            RefreshProfileNames();

            if (string.Equals(SelectedProfileName, profile.Name, StringComparison.OrdinalIgnoreCase))
            {
                SelectedProfileName = null;
            }

            if (string.Equals(_settings.LastProfile, profile.Name, StringComparison.OrdinalIgnoreCase))
            {
                _settings.LastProfile = null;
                _settings.Save();
            }

            UpdateProfileStatus();
            StatusText = message = "Deleted profile \"" + profile.Name + "\".";
            return true;
        }

        private void SetGiants(bool enable)
        {
            if (_repository.GameRunning)
            {
                StatusText = "Close Farming Simulator first — FS22 is running and mods cannot be moved.";
                return;
            }

            int changed = 0, failed = 0;
            foreach (var mod in _all.Where(m => m.IsGiants && m.Enabled != enable).ToList())
            {
                string message;
                if (_repository.TryMove(mod, enable, out message)) changed++;
                else failed++;
            }

            ApplyFilter();
            StatusText = string.Format("{0} {1} GIANTS mod(s){2}.",
                enable ? "Enabled" : "Disabled", changed,
                failed > 0 ? ", " + failed + " failed" : "");
        }

        public bool TrySetEnabled(ModEntry entry, bool enable, out string message)
        {
            bool moved = _repository.TryMove(entry, enable, out message);

            if (moved && enable)
            {
                var status = GetDependencyStatus(entry);
                if (!status.IsEmpty)
                {
                    message += " — requires " + status.Describe();
                }
            }

            return moved;
        }

        /// <summary>Availability of a mod's declared dependencies in the current library.</summary>
        public DependencyStatus GetDependencyStatus(ModEntry mod)
        {
            var status = new DependencyStatus();
            if (mod == null || mod.Dependencies == null) return status;

            foreach (string dependency in mod.Dependencies)
            {
                var match = FindModByModName(dependency);

                if (match == null) status.Missing.Add(dependency);
                else if (!match.Enabled) status.Disabled.Add(dependency);
            }

            return status;
        }

        private ModEntry FindModByModName(string modName)
        {
            return _all.FirstOrDefault(m =>
                string.Equals(Path.GetFileNameWithoutExtension(m.FileName), modName,
                              StringComparison.OrdinalIgnoreCase));
        }

        private void UpdateDependencyInfo(ModEntry model)
        {
            DependencyText = string.Empty;
            DependencyWarning = string.Empty;
            HasDependencies = false;
            HasDependencyWarning = false;

            if (model == null || model.Dependencies == null || model.Dependencies.Count == 0) return;

            HasDependencies = true;
            DependencyText = "Requires: " + string.Join(", ", model.Dependencies);

            var status = GetDependencyStatus(model);
            if (status.HasIssues)
            {
                HasDependencyWarning = true;
                DependencyWarning = status.Describe();
            }
        }

        /// <summary>
        /// Enabled mods that (transitively) need this mod, so they break when it is disabled.
        /// </summary>
        public List<ModEntry> FindEnabledDependents(ModEntry mod)
        {
            var result = new List<ModEntry>();
            if (mod == null) return result;

            var visited = new HashSet<ModEntry> { mod };
            var queue = new Queue<ModEntry>();
            queue.Enqueue(mod);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                string modName = Path.GetFileNameWithoutExtension(current.FileName);

                foreach (var candidate in _all)
                {
                    if (!candidate.Enabled || visited.Contains(candidate)) continue;
                    if (candidate.Dependencies == null) continue;
                    if (!candidate.Dependencies.Any(d =>
                            string.Equals(d, modName, StringComparison.OrdinalIgnoreCase))) continue;

                    visited.Add(candidate);
                    result.Add(candidate);
                    queue.Enqueue(candidate);
                }
            }

            return result;
        }

        /// <summary>Enabled mods that this mod directly declares as dependencies.</summary>
        public List<ModEntry> FindEnabledDependencies(ModEntry mod)
        {
            var result = new List<ModEntry>();
            if (mod == null || mod.Dependencies == null) return result;

            foreach (string dependency in mod.Dependencies)
            {
                var match = FindModByModName(dependency);
                if (match != null && match.Enabled && match != mod && !result.Contains(match))
                {
                    result.Add(match);
                }
            }

            return result;
        }

        /// <summary>
        /// Disables a mod from the UI, asking first about dependent mods (they get disabled with
        /// it) and about its own dependencies (offer to disable those too).
        /// </summary>
        public async Task DisableWithDependentsAsync(ModItemViewModel item)
        {
            if (item == null || _disablePromptOpen) return;

            _disablePromptOpen = true;
            try
            {
                await DisableWithDependentsCoreAsync(item);
            }
            finally
            {
                _disablePromptOpen = false;
            }
        }

        private async Task DisableWithDependentsCoreAsync(ModItemViewModel item)
        {
            var mod = item.Model;
            var dependents = FindEnabledDependents(mod);
            var dependencies = FindEnabledDependencies(mod);
            bool alsoDisableDependencies = false;

            if (dependents.Count > 0 && ChoiceDialog != null)
            {
                string list = string.Join("\n", dependents.Select(d => "   • " + (d.Title ?? d.FileName)));
                var choice = await ChoiceDialog(
                    "Disable dependent mods?",
                    string.Format("\"{0}\" is required by {1} enabled mod(s):\n\n{2}\n\nThey will be disabled as well.",
                        item.Title, dependents.Count, list),
                    "Disable all", null);

                if (choice != DialogChoice.Primary)
                {
                    item.RefreshEnabledVisual();
                    return;
                }
            }

            if (dependencies.Count > 0 && ChoiceDialog != null)
            {
                string list = string.Join("\n", dependencies.Select(d => "   • " + (d.Title ?? d.FileName)));
                var choice = await ChoiceDialog(
                    "Disable required mods too?",
                    string.Format("\"{0}\" requires {1} enabled mod(s):\n\n{2}\n\nDo you also want to disable them?",
                        item.Title, dependencies.Count, list),
                    "Disable them too", "Keep them");

                if (choice == DialogChoice.Cancel)
                {
                    item.RefreshEnabledVisual();
                    return;
                }

                alsoDisableDependencies = choice == DialogChoice.Primary;
            }

            if (_repository.GameRunning)
            {
                item.RefreshEnabledVisual();
                SetStatus("Close Farming Simulator first — FS22 is running and mods cannot be moved.");
                return;
            }

            var targets = new List<ModEntry> { mod };
            foreach (var dependent in dependents)
            {
                if (!targets.Contains(dependent)) targets.Add(dependent);
            }

            if (alsoDisableDependencies)
            {
                foreach (var dependency in dependencies)
                {
                    if (!targets.Contains(dependency)) targets.Add(dependency);
                }
            }

            int disabled = 0, failed = 0;
            foreach (var target in targets)
            {
                if (!target.Enabled) continue;

                string moveMessage;
                if (_repository.TryMove(target, false, out moveMessage)) disabled++;
                else failed++;
            }

            // Do not rebuild the list inside the checkbox event: doing that moved rows
            // under the cursor and made a second click act on the wrong row. Update this
            // item in place and re-sort later if the sort depends on the enabled state.
            item.RefreshEnabledVisual();
            RefreshListSummary();
            NotifyModStateChanged(mod);
            RefreshAfterToggle();

            if (failed > 0)
            {
                RequestRescan();
            }

            var extras = new List<string>();
            if (dependents.Count > 0) extras.Add(dependents.Count + " dependent");
            if (alsoDisableDependencies) extras.Add(dependencies.Count + " required");
            string extraText = extras.Count > 0 ? ", including " + string.Join(" and ", extras) + " mod(s)" : string.Empty;

            SetStatus(string.Format("Disabled {0} mod(s){1}{2}.",
                disabled, extraText, failed > 0 ? ", " + failed + " failed" : string.Empty));
        }

        /// <summary>True while FarmingSimulator2022Game.exe is running (mods may not be moved).</summary>
        public bool GameRunning
        {
            get { return _repository.GameRunning; }
        }

        /// <summary>The complete mod library, independent of the active filters.</summary>
        public IReadOnlyList<ModEntry> AllMods
        {
            get { return _all; }
        }

        /// <summary>Rebuilds the visible list from the current filters.</summary>
        public void Refresh()
        {
            ApplyFilter();
        }

        /// <summary>Selects a row in the visible list so its preview pane loads.</summary>
        public bool SelectMod(string fileNameOrTitle)
        {
            if (string.IsNullOrWhiteSpace(fileNameOrTitle)) return false;

            var item = Mods.FirstOrDefault(m => string.Equals(m.FileName, fileNameOrTitle, StringComparison.OrdinalIgnoreCase))
                    ?? Mods.FirstOrDefault(m => string.Equals(m.Title, fileNameOrTitle, StringComparison.OrdinalIgnoreCase));

            if (item == null) return false;

            SelectedMod = item;
            return true;
        }

        /// <summary>Applies new folder settings (same work as the Settings dialog) and rescans.</summary>
        public void ApplySettings(AppSettings settings)
        {
            if (settings == null) return;

            settings.LastProfile = _settings.LastProfile;
            _settings = settings;
            _settings.Save();
            ApplyPaths();
            RefreshSaves();
            _ = LoadAsync(true, false);
        }

        private async Task LoadAsync(bool force, bool initial)
        {
            IsBusy = true;
            StatusText = initial ? "Scanning mods folder..." : "Rescanning mods folder...";

            bool fromCache = false;
            List<ModEntry> mods = null;

            await Task.Run(() =>
            {
                mods = _repository.LoadOrScan(out fromCache, text =>
                {
                    Dispatcher.UIThread.Post(() => StatusText = text);
                }, force);
            });

            _all = mods ?? new List<ModEntry>();

            Categories.Clear();
            Categories.Add(AllCategories);
            foreach (var category in _all.SelectMany(m => m.Categories ?? new List<string>())
                                         .Where(c => !string.IsNullOrWhiteSpace(c))
                                         .Distinct(StringComparer.OrdinalIgnoreCase)
                                         .OrderBy(c => c, StringComparer.OrdinalIgnoreCase))
            {
                Categories.Add(category);
            }

            SelectedCategory = AllCategories;
            ApplyFilter();

            IsBusy = false;
            StatusText = fromCache ? "Ready — loaded from cache" : "Ready — scanned mods folder";
        }

        private void ApplyFilter()
        {
            IEnumerable<ModEntry> query = _all;

            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                string needle = SearchText.Trim().ToLowerInvariant();
                query = query.Where(m => m.SearchBlob.Contains(needle));
            }

            if (!string.IsNullOrEmpty(SelectedCategory) && SelectedCategory != AllCategories)
            {
                query = query.Where(m => (m.Categories ?? new List<string>())
                    .Any(c => string.Equals(c, SelectedCategory, StringComparison.OrdinalIgnoreCase)));
            }

            if (OnlyInSave && SelectedSave != null)
            {
                query = query.Where(m => m.InSave);
            }

            if (HideGiants)
            {
                query = query.Where(m => !m.IsGiants);
            }

            if (HideMaps)
            {
                query = query.Where(m => !m.IsMap);
            }

            switch (SelectedSort)
            {
                case "Category":
                    query = query.OrderBy(m => m.CategoryLabel, StringComparer.OrdinalIgnoreCase)
                                 .ThenBy(m => m.Title, StringComparer.OrdinalIgnoreCase);
                    break;
                case "Save first":
                    query = query.OrderByDescending(m => m.InSave).ThenBy(m => m.Title, StringComparer.OrdinalIgnoreCase);
                    break;
                case "Enabled first":
                    query = query.OrderByDescending(m => m.Enabled).ThenBy(m => m.Title, StringComparer.OrdinalIgnoreCase);
                    break;
                case "Disabled first":
                    query = query.OrderBy(m => m.Enabled).ThenBy(m => m.Title, StringComparer.OrdinalIgnoreCase);
                    break;
                case "Size":
                    query = query.OrderByDescending(m => m.SizeBytes);
                    break;
                default:
                    query = query.OrderBy(m => m.Title, StringComparer.OrdinalIgnoreCase);
                    break;
            }

            Mods.Clear();
            foreach (var mod in query)
            {
                Mods.Add(new ModItemViewModel(mod, this));
            }

            UpdateListSummary();
        }

        private void UpdateListSummary()
        {
            int shown = Mods.Count;
            int enabled = Mods.Count(m => m.Model.Enabled);

            ListSummary = string.Format("Showing {0} of {1} · {2} enabled · {3} disabled",
                shown, _all.Count, enabled, shown - enabled);

            UpdateProfileStatus();
        }
    }
}
