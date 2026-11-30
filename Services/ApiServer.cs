using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using FS22ModSorter.ViewModels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FS22ModSorter
{
    /// <summary>
    /// Embedded loopback HTTP server. Lets local tools and AI agents read state and drive the
    /// UI (filters, selection, mod moves, profiles, saves) without touching mouse or keyboard.
    /// Bound to <see cref="BaseUrl"/> only; no authentication is used.
    /// </summary>
    public sealed class ApiServer
    {
        public const string BaseUrl = "http://127.0.0.1:5123";

        private readonly MainWindowViewModel _viewModel;
        private WebApplication _app;

        public ApiServer(MainWindowViewModel viewModel)
        {
            _viewModel = viewModel;
        }

        public async Task StartAsync()
        {
            var builder = WebApplication.CreateSlimBuilder();

            builder.WebHost.UseUrls(BaseUrl);
            builder.Logging.SetMinimumLevel(LogLevel.Warning);

            builder.Services.ConfigureHttpJsonOptions(options =>
            {
                options.SerializerOptions.WriteIndented = true;
                options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            });

            builder.Services.AddOpenApi();

            var app = builder.Build();

            app.MapOpenApi();
            MapGuide(app);
            MapState(app);
            MapMods(app);
            MapAction(app);

            await app.StartAsync();
            _app = app;
        }

        public void Stop()
        {
            var app = _app;
            _app = null;
            if (app == null) return;

            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
                {
                    app.StopAsync(cts.Token).GetAwaiter().GetResult();
                }
            }
            catch { }

            try { app.DisposeAsync().AsTask().GetAwaiter().GetResult(); } catch { }
        }

        // ---------------------------------------------------------------- routes

        private void MapGuide(WebApplication app)
        {
            app.MapGet("/llms.txt", () => Results.Text(LlmsText, "text/plain; charset=utf-8"))
               .WithSummary("Plain-text guide for local AI agents.")
               .WithDescription("Describes the app, every endpoint and every POST /action verb, " +
                                "and points at /openapi/v1.json.");
        }

        private void MapState(WebApplication app)
        {
            app.MapGet("/state", async () =>
            {
                var state = await Dispatcher.UIThread.InvokeAsync(BuildState);
                return Results.Json(state);
            })
            .WithSummary("Current app state.")
            .WithDescription("Counts, active filters, the selected row and its preview, save games, " +
                             "profiles and the configured folders. Read from the same ViewModel the UI uses.");
        }

        private void MapMods(WebApplication app)
        {
            app.MapGet("/mods", async (
                    [Description("Free-text filter over title, author, file name and categories.")] string search,
                    [Description("Store category filter, e.g. 'tractorsS'. 'All categories' or empty = any.")] string category,
                    [Description("true = only enabled mods, false = only disabled mods, omitted = all.")] bool? enabled,
                    [Description("true = only mods used by the imported save, false = only others, omitted = all.")] bool? inSave,
                    [Description("Page size (default 100, max 1000).")] int? limit,
                    [Description("Number of matching mods to skip (default 0).")] int? offset) =>
                {
                    int take = Math.Clamp(limit ?? 100, 1, 1000);
                    int skip = Math.Max(offset ?? 0, 0);

                    var payload = await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        var query = _viewModel.AllMods.AsEnumerable();

                        if (!string.IsNullOrWhiteSpace(search))
                        {
                            string needle = search.Trim().ToLowerInvariant();
                            query = query.Where(m => m.SearchBlob.Contains(needle));
                        }

                        if (!string.IsNullOrWhiteSpace(category) &&
                            !string.Equals(category, MainWindowViewModel.AllCategories, StringComparison.OrdinalIgnoreCase))
                        {
                            query = query.Where(m => (m.Categories ?? new List<string>())
                                .Any(c => string.Equals(c, category, StringComparison.OrdinalIgnoreCase)));
                        }

                        if (enabled.HasValue) query = query.Where(m => m.Enabled == enabled.Value);
                        if (inSave.HasValue) query = query.Where(m => m.InSave == inSave.Value);

                        var ordered = query.OrderBy(m => m.Title ?? m.FileName, StringComparer.OrdinalIgnoreCase)
                                           .ToList();
                        var page = ordered.Skip(skip).Take(take).ToList();

                        return new
                        {
                            total = ordered.Count,
                            offset = skip,
                            limit = take,
                            items = page.Select(m => new
                            {
                                m.FileName,
                                m.Title,
                                m.Author,
                                m.Version,
                                m.Kind,
                                categories = m.Categories,
                                m.Enabled,
                                m.InSave,
                                giants = m.IsGiants,
                                m.SizeBytes,
                                size = m.SizeText,
                                hasImage = m.HasImage,
                                dependencies = m.Dependencies
                            })
                        };
                    });

                    return Results.Json(payload);
                })
                .WithSummary("List and filter the whole mod library.")
                .WithDescription("Independent of the UI filters; use /action set-search etc. to change the " +
                                 "window. Sorted by title.");

            app.MapGet("/mods/{fileName}", async (string fileName) =>
            {
                var payload = await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    var mod = FindMod(fileName);
                    if (mod == null) return null;

                    var dependencyStatus = _viewModel.GetDependencyStatus(mod);

                    return new
                    {
                        mod.FileName,
                        mod.FilePath,
                        mod.Title,
                        mod.Author,
                        mod.Version,
                        mod.Kind,
                        categories = mod.Categories,
                        mod.Enabled,
                        mod.InSave,
                        giants = mod.IsGiants,
                        mod.SizeBytes,
                        size = mod.SizeText,
                        mod.Description,
                        image = mod.ImageEntry,
                        hasImage = mod.HasImage,
                        dependencies = mod.Dependencies,
                        missingDependencies = dependencyStatus.Missing,
                        disabledDependencies = dependencyStatus.Disabled
                    };
                });

                return payload == null
                    ? Results.NotFound(new { error = "No mod with that file name or title." })
                    : Results.Json(payload);
            })
            .WithSummary("Details for one mod, including its description.")
            .WithDescription("Accepts the zip file name or the mod title, case-insensitive.");

            app.MapGet("/mods/{fileName}/image", async (string fileName) =>
            {
                var mod = await Dispatcher.UIThread.InvokeAsync(() => FindMod(fileName));
                if (mod == null) return Results.NotFound(new { error = "No mod with that file name or title." });
                if (!mod.HasImage) return Results.NotFound(new { error = "This mod has no image." });

                byte[] png = await Task.Run(() => RenderPng(mod));
                if (png == null) return Results.NotFound(new { error = "The image could not be decoded." });
                return Results.File(png, "image/png", Path.GetFileNameWithoutExtension(mod.FileName) + ".png");
            })
            .WithSummary("Shop image or icon of one mod, as PNG.")
            .WithDescription("Extracted from the mod zip and decoded in-process (DDS BC1-BC7 or PNG/JPG).");
        }

        private void MapAction(WebApplication app)
        {
            app.MapPost("/action", async (ApiActionRequest request) =>
            {
                if (request == null || string.IsNullOrWhiteSpace(request.Action))
                {
                    return Results.BadRequest(new { error = "action is required; see /llms.txt" });
                }

                var outcome = await Dispatcher.UIThread.InvokeAsync(() => ExecuteAction(request));

                return Results.Json(new
                {
                    action = request.Action,
                    outcome.Success,
                    outcome.Message,
                    outcome.Status,
                    outcome.Counts
                });
            })
            .WithSummary("Run a UI action.")
            .WithDescription("Runs on the Avalonia UI thread through the same ViewModel/commands the " +
                             "buttons use, so the window updates as if you clicked. See /llms.txt for verbs " +
                             "and required fields.");
        }

        // ---------------------------------------------------------------- state

        private object BuildState()
        {
            var mods = _viewModel.AllMods;
            var selected = _viewModel.SelectedMod;
            var save = _viewModel.SelectedSave;
            var selectedDependencyStatus = selected == null ? null : _viewModel.GetDependencyStatus(selected.Model);

            return new
            {
                app = "FS22 Mod Sorter",
                api = BaseUrl,
                openapi = BaseUrl + "/openapi/v1.json",
                guide = BaseUrl + "/llms.txt",
                status = _viewModel.StatusText,
                busy = _viewModel.IsBusy,
                gameRunning = _viewModel.GameRunning,
                counts = new
                {
                    total = mods.Count,
                    enabled = mods.Count(m => m.Enabled),
                    disabled = mods.Count(m => !m.Enabled),
                    visible = _viewModel.Mods.Count,
                    visibleEnabled = _viewModel.Mods.Count(m => m.Model.Enabled),
                    visibleDisabled = _viewModel.Mods.Count(m => !m.Model.Enabled)
                },
                filters = new
                {
                    search = _viewModel.SearchText,
                    category = _viewModel.SelectedCategory,
                    sort = _viewModel.SelectedSort,
                    onlyInSave = _viewModel.OnlyInSave,
                    hideGiants = _viewModel.HideGiants,
                    hideMaps = _viewModel.HideMaps
                },
                categories = _viewModel.Categories,
                sortOptions = _viewModel.SortOptions,
                selectedSave = save == null ? null : new
                {
                    save.Name,
                    save.MapTitle,
                    save.SaveDate,
                    save.Folder,
                    modCount = save.ModCount
                },
                selectedMod = selected == null ? null : new
                {
                    selected.Model.FileName,
                    selected.Model.Title,
                    selected.Model.Author,
                    selected.Model.Version,
                    selected.Model.Kind,
                    categories = selected.Model.Categories,
                    selected.Model.Enabled,
                    selected.Model.InSave,
                    selected.Model.SizeText,
                    description = selected.Model.Description,
                    hasImage = selected.Model.HasImage,
                    dependencies = selected.Model.Dependencies,
                    missingDependencies = selectedDependencyStatus.Missing,
                    disabledDependencies = selectedDependencyStatus.Disabled,
                    imageUrl = BaseUrl + "/mods/" + Uri.EscapeDataString(selected.Model.FileName) + "/image"
                },
                saves = _viewModel.Saves.Select(s => new
                {
                    s.Name,
                    s.MapTitle,
                    s.SaveDate,
                    s.Folder,
                    modCount = s.ModCount
                }),
                profiles = _viewModel.Profiles,
                loadedProfile = new
                {
                    name = _viewModel.Settings.LastProfile,
                    loaded = _viewModel.IsProfileLoaded,
                    changedSinceLoad = _viewModel.IsProfileModified,
                    label = _viewModel.ProfileStatusText
                },
                settings = new
                {
                    gameFolder = _viewModel.Settings.GameFolder,
                    modsFolder = _viewModel.Settings.ModsFolder,
                    disabledModsFolder = _viewModel.Settings.DisabledModsFolder
                }
            };
        }

        // ---------------------------------------------------------------- actions

        private ActionOutcome ExecuteAction(ApiActionRequest request)
        {
            string action = request.Action.Trim().ToLowerInvariant();

            switch (action)
            {
                case "enable":
                case "disable":
                {
                    bool enable = action == "enable";
                    var targets = ResolveMods(request.Mods);
                    if (targets.Count == 0) return Fail("No matching mods; pass mods[] with zip file names from GET /mods.");
                    if (_viewModel.GameRunning) return Fail("Close Farming Simulator first - FS22 is running.");

                    int dependents = 0;

                    if (!enable)
                    {
                        var extra = new List<ModEntry>();
                        foreach (var mod in targets.ToList())
                        {
                            foreach (var dependent in _viewModel.FindEnabledDependents(mod))
                            {
                                if (!targets.Contains(dependent) && !extra.Contains(dependent))
                                {
                                    extra.Add(dependent);
                                }
                            }
                        }

                        targets.AddRange(extra);
                        dependents = extra.Count;
                    }

                    int changed = 0, skipped = 0;
                    foreach (var mod in targets)
                    {
                        if (mod.Enabled == enable) { skipped++; continue; }

                        string message;
                        if (!_viewModel.TrySetEnabled(mod, enable, out message))
                        {
                            _viewModel.Refresh();
                            _viewModel.SetStatus(message);
                            return Fail(message);
                        }
                        changed++;
                    }

                    _viewModel.Refresh();
                    string text = string.Format("{0} {1} mod(s){2}{3}.",
                        enable ? "Enabled" : "Disabled", changed,
                        skipped > 0 ? ", " + skipped + " already " + (enable ? "enabled" : "disabled") : "",
                        dependents > 0 ? ", including " + dependents + " dependent(s)" : "");
                    _viewModel.SetStatus(text);
                    return Done(text);
                }

                case "select":
                {
                    if (string.IsNullOrWhiteSpace(request.Value)) return Fail("value must be a mod file name or title.");
                    if (!_viewModel.SelectMod(request.Value.Trim()))
                        return Fail("Mod is not in the visible list; adjust the filters first (set-search / set-category).");

                    var selected = _viewModel.SelectedMod;
                    string text = "Selected " + (selected != null ? selected.Title : request.Value) + ".";
                    return Done(text);
                }

                case "set-search":
                    _viewModel.SearchText = request.Value ?? string.Empty;
                    return Done("Search set to \"" + _viewModel.SearchText + "\".");

                case "set-category":
                {
                    string wanted = string.IsNullOrWhiteSpace(request.Value)
                        ? MainWindowViewModel.AllCategories
                        : request.Value.Trim();

                    string match = _viewModel.Categories
                        .FirstOrDefault(c => string.Equals(c, wanted, StringComparison.OrdinalIgnoreCase));

                    if (match == null)
                        return Fail("Unknown category \"" + wanted + "\"; see /state categories.");

                    _viewModel.SelectedCategory = match;
                    return Done("Category set to \"" + match + "\".");
                }

                case "set-sort":
                {
                    string wanted = (request.Value ?? string.Empty).Trim();
                    string match = _viewModel.SortOptions
                        .FirstOrDefault(s => string.Equals(s, wanted, StringComparison.OrdinalIgnoreCase));

                    if (match == null)
                        return Fail("Unknown sort \"" + wanted + "\"; use one of: " + string.Join(", ", _viewModel.SortOptions) + ".");

                    _viewModel.SelectedSort = match;
                    return Done("Sort set to \"" + match + "\".");
                }

                case "set-hide-giants":
                case "set-hide-maps":
                case "set-only-in-save":
                {
                    bool? flag = ParseBool(request.Value);
                    if (!flag.HasValue) return Fail("value must be true or false.");

                    if (action == "set-hide-giants") _viewModel.HideGiants = flag.Value;
                    else if (action == "set-hide-maps") _viewModel.HideMaps = flag.Value;
                    else _viewModel.OnlyInSave = flag.Value;

                    string label = action == "set-hide-giants" ? "Hide GIANTS"
                                 : action == "set-hide-maps" ? "Hide maps"
                                 : "Only in save";

                    return Done(label + " set to " + (flag.Value ? "true" : "false") + ".");
                }

                case "import-save":
                {
                    var save = FindSave(request.SaveName);
                    if (save == null) return Fail("Unknown save \"" + request.SaveName + "\"; see /state saves.");

                    _viewModel.SelectedSave = save;
                    _viewModel.ImportSaveCommand.Execute(null);
                    return Done(_viewModel.StatusText);
                }

                case "match-save":
                {
                    var save = FindSave(request.SaveName);
                    if (save == null) return Fail("Unknown save \"" + request.SaveName + "\"; see /state saves.");
                    if (_viewModel.GameRunning) return Fail("Close Farming Simulator first - FS22 is running.");

                    _viewModel.SelectedSave = save;
                    _viewModel.AllowMatch = true;
                    _viewModel.MatchSaveCommand.Execute(null);
                    return Done(_viewModel.StatusText);
                }

                case "enable-giants":
                case "disable-giants":
                {
                    if (_viewModel.GameRunning) return Fail("Close Farming Simulator first - FS22 is running.");
                    if (action == "enable-giants") _viewModel.EnableGiantsCommand.Execute(null);
                    else _viewModel.DisableGiantsCommand.Execute(null);
                    return Done(_viewModel.StatusText);
                }

                case "save-profile":
                {
                    if (string.IsNullOrWhiteSpace(request.ProfileName)) return Fail("profileName is required.");
                    string message;
                    if (!_viewModel.SaveProfileAs(request.ProfileName, out message)) return Fail(message);
                    return Done(message);
                }

                case "load-profile":
                case "delete-profile":
                {
                    if (string.IsNullOrWhiteSpace(request.ProfileName)) return Fail("profileName is required.");
                    if (action == "load-profile" && _viewModel.GameRunning)
                        return Fail("Close Farming Simulator first - FS22 is running.");

                    string message;
                    bool ok = action == "load-profile"
                        ? _viewModel.LoadProfileByName(request.ProfileName, out message)
                        : _viewModel.DeleteProfileByName(request.ProfileName, out message);

                    if (!ok) return Fail(message);
                    return Done(message);
                }

                case "rescan":
                    _viewModel.RescanCommand.Execute(null);
                    return Done("Rescan started.");

                case "set-paths":
                {
                    string game = (request.GameFolder ?? string.Empty).Trim();
                    string disabled = (request.DisabledModsFolder ?? string.Empty).Trim();

                    if (game.Length == 0) return Fail("gameFolder is required.");
                    if (!Directory.Exists(Path.Combine(game, "mods")))
                        return Fail("No 'mods' folder under " + game + ".");

                    if (disabled.Length == 0) disabled = Path.Combine(game, "mods_disabled");

                    try { Directory.CreateDirectory(disabled); }
                    catch (Exception ex) { return Fail("Cannot create disabled folder: " + ex.Message); }

                    _viewModel.ApplySettings(new AppSettings
                    {
                        GameFolder = game,
                        DisabledModsFolder = disabled
                    });

                    return Done("Paths updated; rescanning " + game + ".");
                }

                default:
                    return Fail("Unknown action \"" + request.Action + "\"; see /llms.txt.");
            }
        }

        private ActionOutcome Done(string message)
        {
            return new ActionOutcome(true, message, _viewModel.StatusText, Counts());
        }

        private ActionOutcome Fail(string message)
        {
            return new ActionOutcome(false, message, _viewModel.StatusText, Counts());
        }

        private object Counts()
        {
            var mods = _viewModel.AllMods;
            return new
            {
                total = mods.Count,
                enabled = mods.Count(m => m.Enabled),
                disabled = mods.Count(m => !m.Enabled),
                visible = _viewModel.Mods.Count,
                visibleEnabled = _viewModel.Mods.Count(m => m.Model.Enabled),
                visibleDisabled = _viewModel.Mods.Count(m => !m.Model.Enabled)
            };
        }

        private List<ModEntry> ResolveMods(List<string> names)
        {
            var result = new List<ModEntry>();
            if (names == null) return result;

            foreach (string name in names.Where(n => !string.IsNullOrWhiteSpace(n)))
            {
                var mod = FindMod(name);
                if (mod != null && !result.Contains(mod)) result.Add(mod);
            }

            return result;
        }

        private ModEntry FindMod(string nameOrTitle)
        {
            if (string.IsNullOrWhiteSpace(nameOrTitle)) return null;

            string value = nameOrTitle.Trim();
            var mods = _viewModel.AllMods;

            return mods.FirstOrDefault(m => string.Equals(m.FileName, value, StringComparison.OrdinalIgnoreCase))
                ?? mods.FirstOrDefault(m => string.Equals(Path.GetFileNameWithoutExtension(m.FileName), value, StringComparison.OrdinalIgnoreCase))
                ?? mods.FirstOrDefault(m => string.Equals(m.Title, value, StringComparison.OrdinalIgnoreCase));
        }

        private SaveInfo FindSave(string nameOrFolder)
        {
            if (string.IsNullOrWhiteSpace(nameOrFolder)) return null;

            string value = nameOrFolder.Trim();
            return _viewModel.Saves.FirstOrDefault(s => string.Equals(s.Name, value, StringComparison.OrdinalIgnoreCase))
                ?? _viewModel.Saves.FirstOrDefault(s =>
                       string.Equals(Path.GetFileName(s.Folder), value, StringComparison.OrdinalIgnoreCase))
                ?? _viewModel.Saves.FirstOrDefault(s =>
                       s.Name != null && s.Name.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool? ParseBool(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;

            switch (value.Trim().ToLowerInvariant())
            {
                case "true": case "1": case "yes": case "on": return true;
                case "false": case "0": case "no": case "off": return false;
                default: return null;
            }
        }

        private static byte[] RenderPng(ModEntry mod)
        {
            try
            {
                byte[] data = ImagePreview.ExtractEntry(mod.FilePath, mod.ImageEntry);
                if (data == null) return null;

                using (var bitmap = ImagePreview.ToBitmap(data, mod.ImageEntry))
                {
                    if (bitmap == null) return null;

                    using (var stream = new MemoryStream())
                    {
                        bitmap.Save(stream);
                        return stream.ToArray();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private sealed record ActionOutcome(bool Success, string Message, string Status, object Counts);

        private const string LlmsText = """
FS22 Mod Sorter - local control API
===================================

FS22 Mod Sorter is a Windows desktop app (Avalonia + MVVM) for managing a large Farming
Simulator 22 mods folder. It scans mods\ and a disabled folder, indexes every zip by the
store category found in modDesc.xml / the store XMLs, and enables or disables mods by
moving the zip between the two folders. Nothing is deleted, and moves are refused while
FarmingSimulator2022Game.exe is running.

This HTTP server is embedded in the running app and bound to http://127.0.0.1:5123
(loopback only, no authentication). It exists so local scripts and AI agents can inspect
and drive the app without using the mouse or keyboard. Every action runs on the Avalonia
UI thread, so the window updates exactly as if you clicked.

OpenAPI document generated from the code:
  GET /openapi/v1.json

Endpoints
  GET /llms.txt                  this guide
  GET /state                     status, counts, filters, selection, saves, profiles, paths
  GET /mods?search=&category=&enabled=&inSave=&limit=&offset=
                                 list/filter the whole library (not only the visible rows)
  GET /mods/{fileName}           full details for one mod, including its description
  GET /mods/{fileName}/image     the mod's shop image or icon, as PNG
  POST /action                   run a command (JSON body)

POST /action body (all fields optional; required ones depend on the action)
  { "action": "disable",
    "mods": ["FS22_Claas_Xerion.zip"],
    "value": "...",
    "saveName": "Gold Rush",
    "profileName": "Dredge",
    "gameFolder": "Q:\Games\FarmingSimulator2022",
    "disabledModsFolder": "Q:\Games\FarmingSimulator2022\mods_disabled" }

Actions
  enable | disable            move the listed mods in/out of mods\        mods[]
                              (disable also disables enabled mods that depend on them)
  select                      select a row; loads image + description      value
  set-search                  set the search box                          value
  set-category                set the category filter ("All categories" clears)   value
  set-sort                    Title | Category | Save first | Enabled first |
                              Disabled first | Size                       value
  set-hide-giants             hide/show GIANTS-authored mods              value = true|false
  set-hide-maps               hide/show map mods                           value = true|false
  set-only-in-save            list only mods used by the imported save    value = true|false
  import-save                 mark the mods used by a save game           saveName
  match-save                  enable exactly that save's mods, park the rest   saveName
  enable-giants | disable-giants   bulk toggle GIANTS-authored mods
  save-profile                snapshot the current enabled set            profileName
  load-profile | delete-profile   apply or remove a profile               profileName
  rescan                      rescan both mod folders
  set-paths                   change game + disabled folders, then rescan
                              gameFolder, disabledModsFolder

Examples
  curl http://127.0.0.1:5123/state
  curl "http://127.0.0.1:5123/mods?search=xerion&limit=5"
  curl http://127.0.0.1:5123/mods/FS22_Claas_Xerion.zip/image -o xerion.png
  curl -X POST http://127.0.0.1:5123/action -H "Content-Type: application/json" -d "{\"action\":\"select\",\"value\":\"FS22_Claas_Xerion.zip\"}"
  curl -X POST http://127.0.0.1:5123/action -H "Content-Type: application/json" -d "{\"action\":\"disable\",\"mods\":[\"FS22_Claas_Xerion.zip\"]}"

Safety
  - Disabling a mod that the current save lists will make FS22 report it missing on load.
  - match-save moves every other zip out of mods\ (reversible; nothing is deleted).
  - Files are never edited; save games are only read for their mod list.
""";
    }
}
