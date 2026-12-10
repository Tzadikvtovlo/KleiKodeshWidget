namespace KleiKodeshWidget.Core.Contracts;

public enum LinkOpenMode
{
    OpenUrl,
    ProviderLaunch,
}

public enum ThemeMode
{
    FollowBoard,
    Light,
    Dark
}

public sealed class WidgetAppSettings
{
    public int SchemaVersion { get; set; } = 1;
    public string? InstallRootOverride { get; set; }
    public string? LibraryDbOverride { get; set; }
    public string? UserSettingsDbOverride { get; set; }
    public string? DailyLearningFolderOverride { get; set; }
    public LinkOpenMode LinkMode { get; set; } = LinkOpenMode.ProviderLaunch;
    public ThemeMode Theme { get; set; } = ThemeMode.FollowBoard;
    public string? ThemePresetOverride { get; set; }
    public string? AccentColor { get; set; }
    public string? CityOverride { get; set; }
    public List<string>? ZmanimOverride { get; set; }
    public bool TwelveHourClock { get; set; }
    public string DayTransition { get; set; } = "sunset";
    public bool ShowYerushalmiDaf { get; set; } = true;
    public bool HideSearches { get; set; }
    public bool SyncWordRecentDocs { get; set; } = true;
    public bool SyncWordKitveiBooks { get; set; } = true;
    public bool SyncStandaloneBooks { get; set; } = true;
}

public interface ISettingsStore
{
    WidgetAppSettings Load();
    void Save(WidgetAppSettings settings);
    string SettingsFilePath { get; }
    event EventHandler? Changed;
}
