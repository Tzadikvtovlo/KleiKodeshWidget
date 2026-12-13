using Microsoft.Win32;
using KleiKodeshWidget.Core.Contracts;
using KleiKodeshWidget.Core.Models;

namespace KleiKodeshWidget.Core.Services;

public sealed class KleiKodeshDataService
{
    public KleiKodeshSnapshot ReadSnapshot(WidgetAppSettings settings)
    {
        var diagnostics = new List<SourceDiagnostic>();
        string? installRoot = ResolveInstallRoot(settings.InstallRootOverride);
        string? desktopExe = installRoot is not null
            ? new[] { Path.Combine(installRoot, "כתבי הקודש.exe"), Path.Combine(installRoot, "KitveiHakodesh.exe") }.FirstOrDefault(File.Exists)
            : null;
        string? vstoPath = installRoot is not null ? Path.Combine(installRoot, "KleiKodesh.vsto") : null;
        bool hasVsto = vstoPath is not null && File.Exists(vstoPath);
        string? typingTutor = installRoot is not null ? Path.Combine(installRoot, "TypingTutor", "index.html") : null;
        if (typingTutor is not null && !File.Exists(typingTutor)) typingTutor = null;

        diagnostics.Add(new SourceDiagnostic(
            "InstallRoot",
            "תיקיית כלי קודש / כתבי הקודש",
            installRoot is not null ? DataHealth.Ok : DataHealth.NotFound,
            installRoot,
            desktopExe is not null ? $"נמצא קובץ הפעלה: {Path.GetFileName(desktopExe)}" : "לא נמצאה התקנה מקומית"));

        var standaloneProf = installRoot is not null && settings.SyncStandaloneBooks
            ? KitveiStateReader.ReadProfile(installRoot, "webcache-standalone", SyncSourceKind.StandaloneApp)
            : new KitveiStateReader.ProfileResult([], [], [], [], null, null, false);

        var wordProf = installRoot is not null && settings.SyncWordKitveiBooks
            ? KitveiStateReader.ReadProfile(installRoot, "webcache", SyncSourceKind.WordAddin)
            : new KitveiStateReader.ProfileResult([], [], [], [], null, null, false);

        diagnostics.Add(new SourceDiagnostic(
            "StandaloneProfile",
            "פרופיל כתבי הקודש (תוכנה)",
            standaloneProf.Found ? DataHealth.Ok : DataHealth.NotFound,
            installRoot is null ? null : Path.Combine(installRoot, "KitveiHakodesh", "webcache-standalone"),
            $"{standaloneProf.RecentBooks.Count} ספרים אחרונים"));

        diagnostics.Add(new SourceDiagnostic(
            "WordAddinProfile",
            "פרופיל כתבי הקודש (תוסף וורד)",
            wordProf.Found ? DataHealth.Ok : DataHealth.NotFound,
            installRoot is null ? null : Path.Combine(installRoot, "KitveiHakodesh", "webcache"),
            $"{wordProf.RecentBooks.Count} ספרים אחרונים"));

        var mergedRecent = KitveiStateReader.MergeRecentBooks(standaloneProf.RecentBooks, wordProf.RecentBooks);
        var openTabs = standaloneProf.OpenTabs.Concat(wordProf.OpenTabs)
            .GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Aggregate((a, b) => a with { Source = a.Source | b.Source }))
            .ToList();

        var searches = settings.HideSearches
            ? new List<RecentSearchEntry>()
            : standaloneProf.Searches.Concat(wordProf.Searches)
                .GroupBy(s => $"{s.Kind}:{s.Query}", StringComparer.Ordinal)
                .Select(g => new RecentSearchEntry(g.First().Query, g.First().Kind, g.Aggregate(SyncSourceKind.None, (acc, x) => acc | x.Source)))
                .Take(12)
                .ToList();

        var hbHistory = standaloneProf.HbHistory.Concat(wordProf.HbHistory)
            .OrderByDescending(x => x.TimestampMs)
            .Take(15)
            .ToList();

        var (mainDb, slottedExtraDbs, extraDbs, hbFolder, darkMode, accentColor) = ReadKitveiRegistry(settings);

        var catalog = new SeforimCatalogService(mainDb, slottedExtraDbs, extraDbs);
        mergedRecent = EnrichBookLocations(mergedRecent, catalog);
        openTabs = EnrichBookLocations(openTabs, catalog);

        int totalBooks = catalog.GetTotalBookCount();
        diagnostics.Add(new SourceDiagnostic(
            "SeforimDb",
            "מסד הנתונים (seforim.db)",
            catalog.DatabasePaths.Count > 0 ? DataHealth.Ok : DataHealth.NotFound,
            mainDb,
            catalog.DatabasePaths.Count > 0 ? $"{totalBooks:N0} ספרים ({catalog.DatabasePaths.Count} מאגרים)" : "לא נמצא"));

        var userSettingsDb = ResolveUserSettingsDb(settings.UserSettingsDbOverride, mainDb);
        var (bookmarks, notes, annHealth) = AnnotationsReader.Read(userSettingsDb, catalog);
        diagnostics.Add(new SourceDiagnostic(
            "UserSettingsDb",
            "סימניות והערות משותפות",
            annHealth,
            userSettingsDb,
            annHealth == DataHealth.Ok ? $"{bookmarks.Count} סימניות · {notes.Count} הערות" : "לא זמין"));

        var wordDocs = settings.SyncWordRecentDocs ? WordIntegrationService.ReadRecentWordDocs(15) : [];
        var wordExe = WordIntegrationService.FindWinWordExe();
        var ribbonTools = WordIntegrationService.ReadRibbonTools();
        diagnostics.Add(new SourceDiagnostic(
            "WordIntegration",
            "Microsoft Word וכלי קודש",
            wordExe is not null || hasVsto ? DataHealth.Ok : DataHealth.NotFound,
            vstoPath ?? wordExe,
            $"{wordDocs.Count} מסמכים אחרונים · {(hasVsto ? "תוסף כלי קודש ב־Word מותקן" : "ללא תוסף Word")}"));

        var cityName = !string.IsNullOrWhiteSpace(settings.CityOverride)
            ? settings.CityOverride!
            : standaloneProf.CityName ?? wordProf.CityName ?? "ירושלים";

        var dlCsv = DailyLearningLogReader.ResolveCsvPath(settings.DailyLearningFolderOverride);

        return new KleiKodeshSnapshot
        {
            ReadAt = DateTimeOffset.Now,
            InstallRoot = installRoot,
            DesktopExePath = desktopExe,
            WordExePath = wordExe,
            TypingTutorPath = typingTutor,
            HasWordVstoAddin = hasVsto,
            RecentBooks = mergedRecent,
            OpenTabs = openTabs,
            RecentSearches = searches,
            HebrewBooksHistory = hbHistory,
            Bookmarks = bookmarks,
            Notes = notes,
            WordRecentDocs = wordDocs,
            WordRibbonTools = ribbonTools,
            Preferences = new SyncedPreferences
            {
                CityName = cityName,
                KitveiCityId = standaloneProf.CityId ?? wordProf.CityId,
                DarkMode = darkMode,
                AccentColor = settings.AccentColor ?? accentColor ?? "#7333FF",
                ThemePreset = standaloneProf.ThemePreset ?? wordProf.ThemePreset,
                HebrewBooksFolder = hbFolder,
                MainDbPath = mainDb,
                AdditionalDbPaths = catalog.DatabasePaths.Where(p => !string.Equals(p, mainDb, StringComparison.OrdinalIgnoreCase)).ToList(),
                DailyLearningLogPath = dlCsv,
            },
            TotalBooksInCatalog = totalBooks,
            Diagnostics = diagnostics,
        };
    }

    public SeforimCatalogService CreateCatalogService(WidgetAppSettings settings)
    {
        var (mainDb, slottedExtraDbs, extraDbs, _, _, _) = ReadKitveiRegistry(settings);
        return new SeforimCatalogService(mainDb, slottedExtraDbs, extraDbs);
    }

    private static List<SyncedBookEntry> EnrichBookLocations(
        List<SyncedBookEntry> entries,
        SeforimCatalogService catalog)
    {
        var needsResolution = entries
            .Where(b => b.BookId is int bid && bid > 0 &&
                string.IsNullOrWhiteSpace(SeforimCatalogService.CleanExistingTocPath(b.TocPath, b.Title)))
            .Select(b => (b.BookId!.Value, b.LineIndex ?? 0, (string?)b.Title))
            .ToList();

        var resolved = needsResolution.Count > 0
            ? catalog.ResolveBookLocationLabels(needsResolution)
            : new Dictionary<(int BookId, int LineIndex), string>();

        return entries.Select(b =>
        {
            var cleaned = SeforimCatalogService.CleanExistingTocPath(b.TocPath, b.Title);
            if (!string.IsNullOrWhiteSpace(cleaned))
                return cleaned == b.TocPath ? b : b with { TocPath = cleaned };

            if (b.BookId is int bid && bid > 0 && resolved.TryGetValue((bid, b.LineIndex ?? 0), out var loc))
                return b with { TocPath = loc };

            return b;
        }).ToList();
    }

    private static string? ResolveInstallRoot(string? overridePath)
    {
        if (!string.IsNullOrWhiteSpace(overridePath) && Directory.Exists(overridePath))
            return overridePath;

        string[] candidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KleiKodesh"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "KleiKodesh"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "KleiKodesh"),
        ];
        return candidates.FirstOrDefault(Directory.Exists);
    }

    private static (string? MainDb, Dictionary<int, string> SlottedExtraDbs, List<string> ExtraDbs, string? HbFolder, bool DarkMode, string? Accent) ReadKitveiRegistry(WidgetAppSettings settings)
    {
        string? mainDb = settings.LibraryDbOverride;
        var slottedExtra = new Dictionary<int, string>();
        var extra = new List<string>();
        string? hbFolder = null;
        bool darkMode = false;
        string? accent = null;

        try
        {
            using var dbKey = Registry.CurrentUser.OpenSubKey(@"Software\VB and VBA Program Settings\KitveiHakodesh\Database");
            if (dbKey is not null)
            {
                mainDb ??= dbKey.GetValue("Path")?.ToString();
                var rawExtra = dbKey.GetValue("AdditionalPaths")?.ToString();
                if (!string.IsNullOrWhiteSpace(rawExtra))
                {
                    foreach (var line in rawExtra.Split(['\r', '\n', ';'], StringSplitOptions.RemoveEmptyEntries))
                    {
                        int pipe = line.IndexOf('|');
                        var p = pipe >= 0 ? line[(pipe + 1)..].Trim() : line.Trim();
                        if (!string.IsNullOrWhiteSpace(p)) extra.Add(p);
                    }
                }
            }

            using var libKey = Registry.CurrentUser.OpenSubKey(@"Software\VB and VBA Program Settings\KitveiHakodesh\Library");
            var rawLibs = libKey?.GetValue("AdditionalLibraries")?.ToString();
            if (!string.IsNullOrWhiteSpace(rawLibs))
            {
                foreach (var line in rawLibs.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
                {
                    var cols = line.Split('\t');
                    if (cols.Length >= 3 && int.TryParse(cols[0].Trim(), out int slot) && slot > 0)
                    {
                        var path = cols[2].Trim();
                        if (!string.IsNullOrWhiteSpace(path))
                            slottedExtra[slot] = path;
                    }
                    else if (cols.Length == 2 && int.TryParse(cols[0].Trim(), out int slot2) && slot2 > 0)
                    {
                        var path = cols[1].Trim();
                        if (!string.IsNullOrWhiteSpace(path))
                            slottedExtra[slot2] = path;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(mainDb))
            {
                var common = @"C:\ProgramData\otzaria\books\seforim.db";
                if (File.Exists(common)) mainDb = common;
            }

            using var hbKey = Registry.CurrentUser.OpenSubKey(@"Software\VB and VBA Program Settings\KitveiHakodesh\HebrewBooks");
            hbFolder = hbKey?.GetValue("LocalFolder")?.ToString();

            using var appKey = Registry.CurrentUser.OpenSubKey(@"Software\VB and VBA Program Settings\KitveiHakodesh\Appearance");
            if (appKey is not null)
            {
                darkMode = appKey.GetValue("DarkMode")?.ToString() == "1";
                accent = appKey.GetValue("AccentColor")?.ToString();
            }
        }
        catch { }

        return (mainDb, slottedExtra, extra, hbFolder, darkMode, accent);
    }

    private static string? ResolveUserSettingsDb(string? overridePath, string? mainDbPath)
    {
        if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath))
            return overridePath;

        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(mainDbPath))
        {
            var dir = Path.GetDirectoryName(mainDbPath);
            if (!string.IsNullOrWhiteSpace(dir))
                candidates.Add(Path.Combine(dir, "Settings", "user_settings.db"));
        }
        candidates.Add(@"C:\ProgramData\otzaria\books\Settings\user_settings.db");
        return candidates.FirstOrDefault(File.Exists);
    }
}
