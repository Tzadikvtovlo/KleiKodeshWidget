namespace KleiKodeshWidget.Core.Models;

[Flags]
public enum SyncSourceKind
{
    None = 0,
    StandaloneApp = 1,
    WordAddin = 2,
    Both = StandaloneApp | WordAddin,
}

public enum DataHealth
{
    Ok,
    NotFound,
    Unreadable,
}

public sealed record SourceDiagnostic(
    string Name,
    string HebrewLabel,
    DataHealth Health,
    string? Path,
    string? Details);

public sealed record SyncedBookEntry
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public int? BookId { get; init; }
    public string Route { get; init; } = "/book-view";
    public string? TocPath { get; init; }
    public string? CategoryPath { get; init; }
    public string? LocalFilePath { get; init; }
    public string? LocalFileName { get; init; }
    public int? LineIndex { get; init; }
    public bool Pinned { get; init; }
    public long TimestampMs { get; init; }
    public SyncSourceKind Source { get; init; }
    public string SourceBadge => Source switch
    {
        SyncSourceKind.Both => "משותף · תוכנה + וורד",
        SyncSourceKind.WordAddin => "תוסף וורד",
        _ => "כתבי הקודש",
    };
    public required string DeepLink { get; init; }
}

public sealed record RecentSearchEntry(
    string Query,
    string Kind,
    SyncSourceKind Source);

public sealed record HebrewBooksHistoryItem(
    string Id,
    string Title,
    string? Author,
    string? FilePath,
    long TimestampMs,
    SyncSourceKind Source);

public sealed record AnnotationEntry
{
    public required string Kind { get; init; }
    public int BookId { get; init; }
    public string BookTitle { get; init; } = "";
    public string TitleOrQuote { get; init; } = "";
    public string? NoteText { get; init; }
    public int LineIndex { get; init; }
    public long TimestampMs { get; init; }
    public required string DeepLink { get; init; }
}

public sealed record WordDocumentEntry
{
    public required string FilePath { get; init; }
    public required string FileName { get; init; }
    public required string DirectoryName { get; init; }
    public bool Pinned { get; init; }
    public DateTimeOffset LastAccessed { get; init; }
    public bool ExistsOnDisk { get; init; }
}

public sealed record RibbonToolStatus(
    string Key,
    string HebrewTitle,
    string Description,
    bool Visible);

public sealed record DailyLearningCardItem
{
    public required string CycleKey { get; init; }
    public required string Label { get; init; }
    public required string Location { get; init; }
    public int TimesLearned { get; init; }
    public int[] Reviews { get; init; } = [0, 0, 0, 0];
    public required string DeepLink { get; init; }
}

public sealed record CatalogBookItem(
    int Id,
    string Title,
    string CategoryPath,
    string? ShortDesc,
    string SourceTag,
    string DeepLink);

public sealed record SyncedPreferences
{
    public string CityName { get; init; } = "ירושלים";
    public int? KitveiCityId { get; init; }
    public bool DarkMode { get; init; }
    public string AccentColor { get; init; } = "#7333FF";
    public string? ThemePreset { get; init; }
    public string? HebrewBooksFolder { get; init; }
    public string? MainDbPath { get; init; }
    public IReadOnlyList<string> AdditionalDbPaths { get; init; } = [];
    public string? DailyLearningLogPath { get; init; }
}

public sealed record KleiKodeshSnapshot
{
    public required DateTimeOffset ReadAt { get; init; }
    public string? InstallRoot { get; init; }
    public string? DesktopExePath { get; init; }
    public string? WordExePath { get; init; }
    public string? TypingTutorPath { get; init; }
    public bool HasWordVstoAddin { get; init; }
    public IReadOnlyList<SyncedBookEntry> RecentBooks { get; init; } = [];
    public IReadOnlyList<SyncedBookEntry> OpenTabs { get; init; } = [];
    public IReadOnlyList<RecentSearchEntry> RecentSearches { get; init; } = [];
    public IReadOnlyList<HebrewBooksHistoryItem> HebrewBooksHistory { get; init; } = [];
    public IReadOnlyList<AnnotationEntry> Bookmarks { get; init; } = [];
    public IReadOnlyList<AnnotationEntry> Notes { get; init; } = [];
    public IReadOnlyList<WordDocumentEntry> WordRecentDocs { get; init; } = [];
    public IReadOnlyList<RibbonToolStatus> WordRibbonTools { get; init; } = [];
    public SyncedPreferences Preferences { get; init; } = new();
    public int TotalBooksInCatalog { get; init; }
    public IReadOnlyList<SourceDiagnostic> Diagnostics { get; init; } = [];
}
