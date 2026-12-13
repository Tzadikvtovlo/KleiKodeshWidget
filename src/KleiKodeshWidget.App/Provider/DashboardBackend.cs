using KleiKodeshWidget.App.Services;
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
    private static readonly string KleiKodeshSvg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 500 500\" width=\"256\" height=\"256\">\n  <!-- Klei Kodesh logo: toolbox with a wrench and a quill, redrawn from the old 500px\n       KleiKodesh_Main.png. Box and wrench are exact shapes; the quill is smooth fitted curves\n       (slim feathered side, fuller plain side). -->\n  <defs>\n    <!-- Same gradient as the app sidebar icons: lighter top-left, darker bottom-right,\n         one gradient across box, handle and quill outline -->\n    <linearGradient id=\"kk\" gradientUnits=\"userSpaceOnUse\" x1=\"433\" y1=\"415\" x2=\"67\" y2=\"61\">\n      <stop offset=\"0\" stop-color=\"#6E31F2\"/>\n      <stop offset=\"1\" stop-color=\"#947EFF\"/>\n    </linearGradient>\n    <mask id=\"slots\"><rect width=\"500\" height=\"500\" fill=\"#fff\"/><path fill=\"#000\" d=\"M60 231H91.5A6.5 6.5 0 0 1 91.5 244H60ZM440 231H394.5A6.5 6.5 0 0 0 394.5 244H440Z\"/></mask>\n    <mask id=\"jaws\"><rect x=\"-100\" y=\"-100\" width=\"700\" height=\"700\" fill=\"#fff\"/><g fill=\"#000\"><g transform=\"translate(0 0) rotate(-2.2)\"><rect x=\"-55.2\" y=\"-19.4\" width=\"46.3\" height=\"38.9\"/><circle cx=\"-8.9\" r=\"19.5\"/></g><g transform=\"translate(239.8 0) rotate(-2.1)\"><rect x=\"8.9\" y=\"-19.4\" width=\"46.3\" height=\"38.9\"/><circle cx=\"8.9\" r=\"19.5\"/></g></g></mask>\n    <clipPath id=\"inBox\"><rect x=\"75\" y=\"123\" width=\"350\" height=\"284\" rx=\"22\"/></clipPath>\n    <clipPath id=\"edge\"><path d=\"M97 115H403A30 30 0 0 1 433 145V385A30 30 0 0 1 403 415H97A30 30 0 0 1 67 385V145A30 30 0 0 1 97 115ZM100 380H215V470H100Z\"/></clipPath>\n    <path id=\"quill\" d=\"M157.8,426.9c24.7,-11.7 46.2,-55.2 60.5,-79c24.6,-41.2 52.1,-80 85,-115c12.7,-13.6 25.7,-28.7 41,-39.4c-8.7,16.6 -24.2,31 -35.8,45.6c-20.8,25.5 -40.1,52.1 -58.6,79l-20.6,30.5c-2.4,3.7 -7,9.7 -7.5,13.5c10,-9.7 18.1,-23.4 26,-34.7c23.8,-12.1 65.9,-31.6 78.8,-57.2l-26.9,2.7c29.8,-11.3 60.8,-37.4 74.6,-65.9l-26.5,1.5c10,-3.2 37.3,-30.9 45.1,-52.1c2.3,-6.3 5.6,-14.7 5,-20.6c-13.7,3.7 -35.4,14.3 -48.8,23.1c-42.8,27.7 -79.2,69 -102.8,114.1c-9.6,18.4 -13.1,39.4 -24.5,56.9l-43.4,61.3c-7.4,10.6 -15.9,24.2 -20.4,35.9z\"/>\n  </defs>\n  <path fill=\"url(#kk)\" mask=\"url(#slots)\" d=\"M97 115H403A30 30 0 0 1 433 145V385A30 30 0 0 1 403 415H97A30 30 0 0 1 67 385V145A30 30 0 0 1 97 115ZM189 61H312A25 25 0 0 1 337 86V118H311V92A6 6 0 0 0 305 86H195A6 6 0 0 0 189 92V118H164V86A25 25 0 0 1 189 61Z\"/>\n  <g clip-path=\"url(#inBox)\"><g fill=\"#FFFFFF\" transform=\"translate(141.2 192.9) rotate(44.5)\" mask=\"url(#jaws)\">\n    <circle r=\"45.2\"/><circle cx=\"239.8\" r=\"45.2\"/><rect y=\"-21.9\" width=\"239.8\" height=\"43.9\"/>\n  </g></g>\n  <use href=\"#quill\" fill=\"none\" stroke=\"url(#kk)\" stroke-width=\"18\" stroke-linejoin=\"round\" clip-path=\"url(#edge)\"/>\n  <use href=\"#quill\" fill=\"#FFFFFF\"/>\n</svg>\n";
    private static readonly string KitveiSvg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 800 800\" width=\"48\" height=\"48\">\n  <!-- Kitvei Hakodesh logo as vectors (same shapes and colours as kitvei-logo.png),\n       so it stays sharp at icon sizes. -->\n  <path d=\"M400 165 C340 135 250 100 165 95 C125 95 100 125 100 160 L100 615 C185 625 270 655 350 692 C368 698 385 700 400 700 Z\" fill=\"#DDD6FB\"/>\n  <path d=\"M400 165 C460 135 550 100 635 95 C675 95 700 125 700 160 L700 615 C615 625 530 655 450 692 C432 698 415 700 400 700 Z\" fill=\"#7B3BEB\"/>\n  <path d=\"M250 110 L350 140 L350 375 L300 335 L250 360 Z\" fill=\"#5F58C0\"/>\n</svg>\n";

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

            if (path.EndsWith("/api/update/install", StringComparison.OrdinalIgnoreCase))
                return JsonResponse(JsonSerializer.Serialize(UpdateService.StartInstall(), JsonOpts));

            if (path.EndsWith("/api/update", StringComparison.OrdinalIgnoreCase))
            {
                if (qs["force"] == "1")
                    UpdateService.CheckForUpdateAsync(force: true).GetAwaiter().GetResult();
                return JsonResponse(JsonSerializer.Serialize(UpdateService.GetStatus(), JsonOpts));
            }

            if (path.EndsWith("/assets/kleikodesh.svg", StringComparison.OrdinalIgnoreCase))
                return (Encoding.UTF8.GetBytes(KleiKodeshSvg), "image/svg+xml; charset=utf-8", 200);

            if (path.EndsWith("/assets/kitvei.svg", StringComparison.OrdinalIgnoreCase))
                return (Encoding.UTF8.GetBytes(KitveiSvg), "image/svg+xml; charset=utf-8", 200);

            if (path.EndsWith("/favicon.ico", StringComparison.OrdinalIgnoreCase))
            {
                var icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
                if (File.Exists(icoPath))
                    return (File.ReadAllBytes(icoPath), "image/x-icon", 200);
                return (Encoding.UTF8.GetBytes(KleiKodeshSvg), "image/svg+xml; charset=utf-8", 200);
            }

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
        UpdateService.EnsureBackgroundCheck();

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
                b.TocPath,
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
            update = UpdateService.GetStatus(),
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
                themePreset = settings.ThemePresetOverride ?? "__auto__",
                syncedThemePreset = snap.Preferences.ThemePreset,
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
        if (qs["themePreset"] is { Length: > 0 } tp) s.ThemePresetOverride = tp == "__auto__" ? null : tp;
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
            "typing" => LauncherService.LaunchTypingTutor(snap.TypingTutorPath),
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
