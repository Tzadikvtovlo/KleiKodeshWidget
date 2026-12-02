using System.IO;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Web;
using KleiKodeshWidget.Calendar;
using KleiKodeshWidget.Calendar.Hebrew;
using KleiKodeshWidget.Core.Contracts;
using KleiKodeshWidget.Core.Models;
using KleiKodeshWidget.Core.Services;

namespace KleiKodeshWidget.App.Provider;

public sealed class DashboardBackend
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly SettingsStore _settingsStore = new();
    private readonly KleiKodeshDataService _dataService = new();
    private readonly CalendarService _calendar = new();
    private readonly string _feedHtml;

    public DashboardBackend()
    {
        using var stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream("KleiKodeshWidget.App.Provider.feed.html");
        if (stream is not null)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            _feedHtml = reader.ReadToEnd();
        }
        else
        {
            _feedHtml = "<!doctype html><html dir='rtl'><body style='font-family:Segoe UI;padding:24px'><h1>כלי קודש</h1><p>קובץ התצוגה לא נמצא.</p></body></html>";
        }
    }

    public SettingsStore SettingsStore => _settingsStore;
    public KleiKodeshDataService DataService => _dataService;
    public CalendarService Calendar => _calendar;

    public (byte[] Body, string ContentType, int StatusCode) HandleRequest(string rawUri)
    {
        try
        {
            var uri = new Uri(rawUri, UriKind.RelativeOrAbsolute);
            var path = uri.IsAbsoluteUri ? uri.AbsolutePath : uri.OriginalString.Split('?')[0];
            var query = uri.IsAbsoluteUri ? uri.Query : (uri.OriginalString.Contains('?') ? uri.OriginalString[uri.OriginalString.IndexOf('?')..] : "");
            var qs = HttpUtility.ParseQueryString(query);

            if (path.EndsWith("/api/dashboard", StringComparison.OrdinalIgnoreCase))
                return JsonResponse(BuildDashboardJson(qs));

            if (path.EndsWith("/api/search", StringComparison.OrdinalIgnoreCase))
                return JsonResponse(BuildSearchJson(qs["q"] ?? ""));

            if (path.EndsWith("/api/open", StringComparison.OrdinalIgnoreCase))
            {
                var target = qs["target"] ?? "";
                var snap = _dataService.ReadSnapshot(_settingsStore.Load());
                bool ok = LauncherService.Launch(target, snap.DesktopExePath, snap.WordExePath);
                return JsonResponse(JsonSerializer.Serialize(new { ok, target }, JsonOpts));
            }

            if (path.EndsWith("/api/settings", StringComparison.OrdinalIgnoreCase))
                return JsonResponse(SaveSettingsFromQuery(qs));

            if (path.EndsWith("/api/app", StringComparison.OrdinalIgnoreCase))
                return JsonResponse(RunAppCommand(qs["cmd"] ?? ""));

            return (Encoding.UTF8.GetBytes(_feedHtml), "text/html; charset=utf-8", 200);
        }
        catch (Exception ex)
        {
            ProviderLog.Error("DashboardBackend.HandleRequest", ex);
            return JsonResponse(JsonSerializer.Serialize(new { error = ex.Message }, JsonOpts), 500);
        }
    }

    public string BuildDashboardJson(NameValueCollection? qs = null)
    {
        var settings = _settingsStore.Load();
        var snap = _dataService.ReadSnapshot(settings);

        var requestedCityName = qs?["city"];
        var cityName = !string.IsNullOrWhiteSpace(requestedCityName)
            ? requestedCityName
            : snap.Preferences.CityName;
        var city = _calendar.FindCity(cityName) ?? _calendar.FindCity("ירושלים") ?? _calendar.Cities[0];

        var now = DateTimeOffset.Now;
        var effectiveToday = _calendar.GetEffectiveDate(now, city, settings.DayTransition);
        DateOnly date = effectiveToday;
        if (DateOnly.TryParseExact(qs?["date"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
            date = parsedDate;

        var dayInfo = _calendar.GetDayInfo(date, city);
        var zmanIds = settings.ZmanimOverride is { Count: > 0 }
            ? settings.ZmanimOverride
            : _calendar.DefaultEnabledZmanim;
        var zmanim = _calendar.GetZmanim(date, city, zmanIds);

        ZmanTime? nextZman = null;
        if (date == effectiveToday)
        {
            nextZman = zmanim.FirstOrDefault(z => z.Time is not null && z.Time.Value > now);
        }

        int? nextCountdownMinutes = nextZman?.Time is not null
            ? Math.Max(0, (int)Math.Ceiling((nextZman.Time.Value - now).TotalMinutes))
            : null;

        var dailyLearning = DailyLearningService.ComputeAll(date, city, snap.Preferences.DailyLearningLogPath);

        int standaloneCount = snap.RecentBooks.Count(b => b.Source.HasFlag(SyncSourceKind.StandaloneApp));
        int wordBookCount = snap.RecentBooks.Count(b => b.Source.HasFlag(SyncSourceKind.WordAddin));
        int sharedBookCount = snap.RecentBooks.Count(b => b.Source == SyncSourceKind.Both);

        var payload = new
        {
            generatedAt = now,
            city = new { city.Name, city.Country, city.IsInIsrael, city.CandleLightingMinutes },
            today = new
            {
                dateIso = date.ToString("yyyy-MM-dd"),
                isToday = date == effectiveToday,
                dayInfo.HebrewDate,
                dayInfo.HebrewDayOfWeek,
                dayInfo.GregorianDate,
                dayInfo.Parasha,
                dayInfo.Holidays,
                dayInfo.Omer,
                dayInfo.DafYomiBavli,
                dayInfo.DafYomiYerushalmi,
                candleLighting = dayInfo.CandleLighting?.ToString("HH:mm"),
                havdalah = dayInfo.Havdalah?.ToString("HH:mm"),
                dayInfo.IsShabbat,
                dayInfo.IsYomTov,
            },
            nextZman = nextZman is null ? null : new
            {
                nextZman.Id,
                nextZman.Title,
                timeText = FormatZmanTime(nextZman, settings.TwelveHourClock),
                countdownMinutes = nextCountdownMinutes,
            },
            zmanim = zmanim.Select(z => new
            {
                z.Id,
                z.Title,
                timeText = FormatZmanTime(z, settings.TwelveHourClock),
                passed = date == effectiveToday && z.Time is not null && z.Time.Value <= now,
                isNext = nextZman is not null && z.Id == nextZman.Id,
            }),
            cities = _calendar.Cities
                .GroupBy(c => c.Country)
                .Select(g => new { country = g.Key, names = g.Select(c => c.Name).ToList() }),
            recentBooks = snap.RecentBooks.Take(32).Select(b => new
            {
                b.Key,
                b.Title,
                b.BookId,
                b.Route,
                b.CategoryPath,
                b.LocalFileName,
                b.LineIndex,
                b.Pinned,
                b.TimestampMs,
                sourceKind = (int)b.Source,
                sourceBadge = b.SourceBadge,
                hasApp = b.Source.HasFlag(SyncSourceKind.StandaloneApp),
                hasWord = b.Source.HasFlag(SyncSourceKind.WordAddin),
                b.DeepLink,
            }),
            openTabs = snap.OpenTabs.Take(16).Select(t => new
            {
                t.Key,
                t.Title,
                t.BookId,
                sourceBadge = t.SourceBadge,
                t.DeepLink,
            }),
            dailyLearning = dailyLearning.Select(d => new
            {
                d.CycleKey,
                d.Label,
                d.Location,
                d.TimesLearned,
                d.Reviews,
                d.DeepLink,
            }),
            word = new
            {
                installed = snap.WordExePath is not null,
                hasVstoAddin = snap.HasWordVstoAddin,
                recentDocs = snap.WordRecentDocs.Select(d => new
                {
                    d.FileName,
                    d.FilePath,
                    d.DirectoryName,
                    d.Pinned,
                    d.ExistsOnDisk,
                    lastAccessedText = d.LastAccessed > DateTimeOffset.MinValue
                        ? d.LastAccessed.ToLocalTime().ToString("dd/MM/yy HH:mm")
                        : "",
                }),
                ribbonTools = snap.WordRibbonTools,
            },
            annotations = new
            {
                bookmarks = snap.Bookmarks,
                notes = snap.Notes,
            },
            hbHistory = snap.HebrewBooksHistory.Select(h => new
            {
                h.Id,
                h.Title,
                h.Author,
                h.FilePath,
                sourceBadge = h.Source.HasFlag(SyncSourceKind.WordAddin) ? "תוסף וורד" : "כתבי הקודש",
            }),
            recentSearches = snap.RecentSearches.Select(s => new
            {
                s.Query,
                s.Kind,
                sourceBadge = s.Source switch
                {
                    SyncSourceKind.Both => "משותף",
                    SyncSourceKind.WordAddin => "וורד",
                    _ => "תוכנה",
                },
            }),
            stats = new
            {
                snap.TotalBooksInCatalog,
                standaloneBooks = standaloneCount,
                wordBooks = wordBookCount,
                sharedBooks = sharedBookCount,
                wordDocs = snap.WordRecentDocs.Count,
                hasTypingTutor = snap.TypingTutorPath is not null,
            },
            diagnostics = snap.Diagnostics.Select(d => new
            {
                d.Name,
                d.HebrewLabel,
                health = d.Health.ToString(),
                d.Path,
                d.Details,
            }),
            settings = new
            {
                cityName = city.Name,
                theme = settings.Theme.ToString(),
                darkMode = settings.Theme switch
                {
                    ThemeMode.Dark => true,
                    ThemeMode.Light => false,
                    _ => snap.Preferences.DarkMode,
                },
                accentColor = snap.Preferences.AccentColor,
                settings.TwelveHourClock,
                settings.ShowYerushalmiDaf,
                settings.SyncStandaloneBooks,
                settings.SyncWordKitveiBooks,
                settings.SyncWordRecentDocs,
                settings.HideSearches,
                linkMode = settings.LinkMode.ToString(),
            },
        };

        return JsonSerializer.Serialize(payload, JsonOpts);
    }

    private string BuildSearchJson(string query)
    {
        var settings = _settingsStore.Load();
        var catalog = _dataService.CreateCatalogService(settings);
        var items = catalog.SearchBooks(query, 28);
        return JsonSerializer.Serialize(new { query, items }, JsonOpts);
    }

    private string SaveSettingsFromQuery(NameValueCollection qs)
    {
        var s = _settingsStore.Load();
        if (qs["city"] is { Length: > 0 } c) s.CityOverride = c == "__auto__" ? null : c;
        if (qs["theme"] is { Length: > 0 } th && Enum.TryParse<ThemeMode>(th, true, out var tm)) s.Theme = tm;
        if (bool.TryParse(qs["twelveHour"], out bool h12)) s.TwelveHourClock = h12;
        if (bool.TryParse(qs["syncStandalone"], out bool sa)) s.SyncStandaloneBooks = sa;
        if (bool.TryParse(qs["syncWordBooks"], out bool swb)) s.SyncWordKitveiBooks = swb;
        if (bool.TryParse(qs["syncWordDocs"], out bool swd)) s.SyncWordRecentDocs = swd;
        if (bool.TryParse(qs["hideSearches"], out bool hs)) s.HideSearches = hs;
        _settingsStore.Save(s);
        WidgetProvider.RefreshAllWidgets();
        return JsonSerializer.Serialize(new { ok = true }, JsonOpts);
    }

    private string RunAppCommand(string cmd)
    {
        var snap = _dataService.ReadSnapshot(_settingsStore.Load());
        bool ok = cmd.ToLowerInvariant() switch
        {
            "settings" => LaunchSelf("--settings"),
            "kitvei" => LauncherService.Launch("kitveihakodeshapp://open", snap.DesktopExePath, snap.WordExePath),
            "calendar" => LauncherService.Launch("kitveihakodeshapp://calendar", snap.DesktopExePath, snap.WordExePath),
            "word" => LauncherService.Launch("word", snap.DesktopExePath, snap.WordExePath),
            "typing" => snap.TypingTutorPath is not null && LauncherService.Launch(snap.TypingTutorPath, snap.DesktopExePath, snap.WordExePath),
            _ => false,
        };
        return JsonSerializer.Serialize(new { ok, cmd }, JsonOpts);
    }

    private static bool LaunchSelf(string args)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe)) return false;
            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
            return true;
        }
        catch { return false; }
    }

    private static string FormatZmanTime(ZmanTime z, bool twelveHour)
    {
        if (z.Time is null) return z.DisplayText ?? "--:--";
        if (!twelveHour && !string.IsNullOrWhiteSpace(z.DisplayText)) return z.DisplayText;
        return twelveHour ? z.Time.Value.ToString("h:mm tt", CultureInfo.InvariantCulture) : z.Time.Value.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    private static (byte[] Body, string ContentType, int StatusCode) JsonResponse(string json, int status = 200) =>
        (Encoding.UTF8.GetBytes(json), "application/json; charset=utf-8", status);
}
