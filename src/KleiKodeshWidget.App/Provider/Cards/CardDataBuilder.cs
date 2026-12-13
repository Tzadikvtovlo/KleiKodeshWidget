using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using KleiKodeshWidget.App.Services;
using KleiKodeshWidget.Calendar;
using KleiKodeshWidget.Core.Models;
using KleiKodeshWidget.Core.Services;

using System.IO;
using KleiKodeshWidget.Calendar.Hebrew;
using KleiKodeshWidget.Core.Contracts;

namespace KleiKodeshWidget.App.Provider.Cards;

public sealed record WidgetState
{
    public string Filter { get; init; } = "all";
    public string? CityOverride { get; init; }
}

public sealed class CardDataBuilder
{
    private readonly SettingsStore _settingsStore = new();
    private readonly KleiKodeshDataService _dataService = new();
    private readonly CalendarService _calendar = new();
    private readonly ConcurrentDictionary<string, string> _templateCache = new(StringComparer.Ordinal);

    public WidgetState ParseState(string? customState)
    {
        if (string.IsNullOrWhiteSpace(customState)) return new WidgetState();
        try
        {
            return JsonSerializer.Deserialize<WidgetState>(customState) ?? new WidgetState();
        }
        catch
        {
            return new WidgetState();
        }
    }

    public string SerializeState(WidgetState state) => JsonSerializer.Serialize(state);

    public string LoadTemplate(string definitionId, bool customizing = false)
    {
        var key = customizing ? "Customize" : definitionId;
        return _templateCache.GetOrAdd(key, name =>
        {
            var baseDir = AppContext.BaseDirectory;
            var path = Path.Combine(baseDir, "Templates", $"{name}.json");
            if (File.Exists(path)) return File.ReadAllText(path);
            var fallback = Path.Combine(baseDir, "Templates", "Dashboard.json");
            return File.Exists(fallback)
                ? File.ReadAllText(fallback)
                : """{"type":"AdaptiveCard","version":"1.6","body":[{"type":"TextBlock","text":"כלי קודש · כתבי הקודש"}]}""";
        });
    }

    public static string ToLockScreenUri(string? target)
    {
        if (string.IsNullOrWhiteSpace(target))
            return "kitveihakodeshapp://open";
        if (target.StartsWith("kitveihakodeshapp://", StringComparison.OrdinalIgnoreCase) ||
            target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            target.StartsWith("kleikodesh-widget://", StringComparison.OrdinalIgnoreCase))
        {
            return target;
        }
        if (target.Equals("settings", StringComparison.OrdinalIgnoreCase))
            return "kleikodesh-widget://settings";
        return $"kleikodesh-widget://open?target={Uri.EscapeDataString(target)}";
    }

    private static object BuildExecuteOpenAction(string target) => new
    {
        type = "Action.Execute",
        verb = "open",
        data = new { target },
    };

    private static object BuildOpenUrlAction(string? target) => new
    {
        type = "Action.OpenUrl",
        url = ToLockScreenUri(target),
    };

    public string BuildDataJson(string definitionId, string size, WidgetState widgetState, bool customizing = false)
    {
        var settings = _settingsStore.Load();
        var snap = _dataService.ReadSnapshot(settings);
        UpdateService.EnsureBackgroundCheck();
        var upd = UpdateService.GetStatus();

        var cityName = widgetState.CityOverride ?? snap.Preferences.CityName;
        var city = _calendar.FindCity(cityName) ?? _calendar.FindCity("ירושלים") ?? _calendar.Cities[0];
        var now = DateTimeOffset.Now;
        var effectiveToday = _calendar.GetEffectiveDate(now, city, settings.DayTransition);
        var dayInfo = _calendar.GetDayInfo(effectiveToday, city);
        var zmanIds = settings.ZmanimOverride is { Count: > 0 } ? settings.ZmanimOverride : _calendar.DefaultEnabledZmanim;
        var zmanim = _calendar.GetZmanim(effectiveToday, city, zmanIds);
        var daily = DailyLearningService.ComputeAll(effectiveToday, city, snap.Preferences.DailyLearningLogPath);

        if (customizing)
        {
            var customObj = new
            {
                definitionId,
                city = city.Name,
                filter = widgetState.Filter,
                cities = _calendar.Cities.Take(35).Select(c => new { title = c.Name, value = c.Name }).ToList(),
            };
            return JsonSerializer.Serialize(customObj);
        }

        int maxItems = size switch
        {
            "Small" or "small" => 2,
            "Large" or "large" => 6,
            _ => 4,
        };

        var booksFiltered = snap.RecentBooks.Where(b => widgetState.Filter switch
        {
            "app" => b.Source.HasFlag(SyncSourceKind.StandaloneApp),
            "word" => b.Source.HasFlag(SyncSourceKind.WordAddin),
            "both" => b.Source == SyncSourceKind.Both,
            _ => true,
        }).Take(maxItems).Select(b => new
        {
            title = b.Title,
            meta = !string.IsNullOrWhiteSpace(b.TocPath) ? $"{b.TocPath} · {b.SourceBadge}" : (!string.IsNullOrWhiteSpace(b.CategoryPath) ? $"{b.CategoryPath} · {b.SourceBadge}" : b.SourceBadge),
            sourceBadge = b.SourceBadge,
            pinned = b.Pinned ? "★ " : "",
            deepLink = b.DeepLink,
            action = BuildExecuteOpenAction(b.DeepLink),
            urlAction = BuildOpenUrlAction(b.DeepLink),
        }).ToList();

        var wordDocs = snap.WordRecentDocs.Take(maxItems).Select(d => new
        {
            title = d.FileName,
            meta = d.LastAccessed > DateTimeOffset.MinValue
                ? $"{d.DirectoryName} · {d.LastAccessed.ToLocalTime():dd/MM HH:mm}"
                : d.DirectoryName,
            path = d.FilePath,
            action = BuildExecuteOpenAction(d.FilePath),
            urlAction = BuildOpenUrlAction(d.FilePath),
        }).ToList();

        var nextZman = zmanim.FirstOrDefault(z => z.Time is not null && z.Time.Value > now);
        var zmanRows = zmanim.Take(maxItems + 1).Select(z => new
        {
            title = z.Title,
            time = z.Time?.ToString(settings.TwelveHourClock ? "h:mm tt" : "HH:mm", CultureInfo.InvariantCulture) ?? (z.DisplayText ?? "--:--"),
            isNext = nextZman is not null && z.Id == nextZman.Id ? "◂ " : "",
        }).ToList();

        var learningItems = daily.Take(maxItems + 1).Select(l => new
        {
            label = l.Label,
            location = l.Location,
            done = l.TimesLearned > 0 ? "✓ " : "",
            deepLink = l.DeepLink,
            action = BuildExecuteOpenAction(l.DeepLink),
            urlAction = BuildOpenUrlAction(l.DeepLink),
        }).ToList();

        var annotations = snap.Bookmarks.Concat(snap.Notes)
            .OrderByDescending(a => a.TimestampMs)
            .Take(maxItems)
            .Select(a => new
            {
                title = $"{a.BookTitle} · {a.TitleOrQuote}",
                meta = string.IsNullOrWhiteSpace(a.NoteText) ? (a.Kind == "bookmark" ? "סימניה" : "הערה") : a.NoteText!,
                deepLink = a.DeepLink,
                action = BuildExecuteOpenAction(a.DeepLink),
                urlAction = BuildOpenUrlAction(a.DeepLink),
            }).ToList();

        var defaultTarget = definitionId switch
        {
            "Zmanim" or "HebrewCalendar" or "DailyLearning" => "kitveihakodeshapp://calendar",
            "WordAddin" => "word",
            _ => "kitveihakodeshapp://open",
        };

        var root = new
        {
            size,
            isSmall = size.Equals("Small", StringComparison.OrdinalIgnoreCase),
            isMedium = size.Equals("Medium", StringComparison.OrdinalIgnoreCase),
            isLarge = size.Equals("Large", StringComparison.OrdinalIgnoreCase),
            filter = widgetState.Filter,
            city = city.Name,
            hebrewDate = dayInfo.HebrewDate,
            dow = dayInfo.HebrewDayOfWeek,
            gregorianDate = dayInfo.GregorianDate,
            parasha = dayInfo.Parasha ?? "",
            holiday = dayInfo.Holidays.Count > 0 ? string.Join(" · ", dayInfo.Holidays) : "",
            omer = dayInfo.Omer ?? "",
            dafBavli = dayInfo.DafYomiBavli,
            dafYerushalmi = dayInfo.DafYomiYerushalmi ?? "",
            candleLighting = dayInfo.CandleLighting?.ToString("HH:mm") ?? "",
            havdalah = dayInfo.Havdalah?.ToString("HH:mm") ?? "",
            nextZmanTitle = nextZman?.Title ?? "סוף היום",
            nextZmanTime = nextZman?.Time?.ToString(settings.TwelveHourClock ? "h:mm tt" : "HH:mm", CultureInfo.InvariantCulture) ?? "--:--",
            books = booksFiltered,
            hasBooks = booksFiltered.Count > 0,
            wordDocs,
            hasWordDocs = wordDocs.Count > 0,
            hasVsto = snap.HasWordVstoAddin ? "תוסף Word פעיל" : "Word",
            zmanim = zmanRows,
            learning = learningItems,
            annotations,
            hasAnnotations = annotations.Count > 0,
            totalBooks = snap.TotalBooksInCatalog,
            hasUpdate = upd.HasUpdate,
            latestVersion = upd.LatestVersion ?? "",
            currentVersion = upd.CurrentVersion,
            syncedStats = $"{snap.RecentBooks.Count} ספרים · {snap.WordRecentDocs.Count} מסמכי Word",
            action = BuildExecuteOpenAction(defaultTarget),
            urlAction = BuildOpenUrlAction(defaultTarget),
        };

        return JsonSerializer.Serialize(root);
    }

    public bool HandleAction(string verb, string? dataJson, ref WidgetState state, out bool enterCustomizing)
    {
        enterCustomizing = false;
        var settings = _settingsStore.Load();
        var snap = _dataService.ReadSnapshot(settings);
        JsonNode? node = null;
        if (!string.IsNullOrWhiteSpace(dataJson))
        {
            try { node = JsonNode.Parse(dataJson); } catch { }
        }

        switch (verb)
        {
            case "open":
            {
                var target = node?["target"]?.GetValue<string>() ?? "kitveihakodeshapp://open";
                LauncherService.Launch(target, snap.DesktopExePath, snap.WordExePath);
                return false;
            }
            case "filter":
            {
                var f = node?["filter"]?.GetValue<string>() ?? "all";
                state = state with { Filter = f };
                return true;
            }
            case "saveCustom":
            {
                var city = node?["city"]?.GetValue<string>();
                var f = node?["filter"]?.GetValue<string>();
                state = state with
                {
                    CityOverride = string.IsNullOrWhiteSpace(city) ? null : city,
                    Filter = string.IsNullOrWhiteSpace(f) ? state.Filter : f,
                };
                return true;
            }
            case "cancelCustom":
                return true;
            case "settings":
            {
                try
                {
                    var exe = Environment.ProcessPath;
                    if (!string.IsNullOrWhiteSpace(exe))
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "--settings") { UseShellExecute = true });
                }
                catch { }
                return false;
            }
            case "update":
            {
                UpdateService.StartInstall();
                return true;
            }
            case "refresh":
                return true;
            default:
                return true;
        }
    }
}
