namespace KleiKodeshWidget.App.Provider;

public static class ProviderIds
{
    // Must stay in exact sync with packaging/Package.appxmanifest (verified by unit tests).
    public static readonly Guid FeedClsid = new("A4E8D120-9F53-4B7A-8E11-7D20C45F1001");
    public static readonly Guid WidgetClsid = new("A4E8D120-9F53-4B7A-8E11-7D20C45F1002");

    public const string FeedDefinitionId = "kleikodesh";

    public const string RecentBooksWidget = "RecentBooks";
    public const string WordAddinWidget = "WordAddin";
    public const string DailyLearningWidget = "DailyLearning";
    public const string ZmanimWidget = "Zmanim";
    public const string HebrewCalendarWidget = "HebrewCalendar";
    public const string AnnotationsWidget = "Annotations";
    public const string DashboardWidget = "Dashboard";

    public static readonly string[] AllWidgetDefinitionIds =
    [
        RecentBooksWidget,
        WordAddinWidget,
        DailyLearningWidget,
        ZmanimWidget,
        HebrewCalendarWidget,
        AnnotationsWidget,
        DashboardWidget,
    ];
}
