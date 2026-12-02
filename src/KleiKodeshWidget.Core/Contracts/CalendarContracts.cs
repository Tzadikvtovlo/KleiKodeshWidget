namespace KleiKodeshWidget.Core.Contracts;

public sealed record CityInfo
{
    public required string Name { get; init; }
    public required string Country { get; init; }
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public double Elevation { get; init; }
    public required string TimeZoneId { get; init; }
    public bool IsInIsrael { get; init; }
    public int CandleLightingMinutes { get; init; } = 30;
}

public sealed record ZmanDefinition(string Id, string Title, string? Description);

public sealed record ZmanTime(string Id, string Title, DateTimeOffset? Time)
{
    public string? DisplayText { get; init; }
}

public sealed record DayInfo
{
    public required DateOnly Date { get; init; }
    public string HebrewDate { get; init; } = "";
    public string HebrewDayOfWeek { get; init; } = "";
    public string GregorianDate { get; init; } = "";
    public string? Parasha { get; init; }
    public IReadOnlyList<string> Holidays { get; init; } = [];
    public string DafYomiBavli { get; init; } = "";
    public string? DafYomiYerushalmi { get; init; }
    public string? Omer { get; init; }
    public DateTimeOffset? CandleLighting { get; init; }
    public DateTimeOffset? Havdalah { get; init; }
    public bool IsShabbat { get; init; }
    public bool IsYomTov { get; init; }
}

public interface ICalendarService
{
    IReadOnlyList<CityInfo> Cities { get; }
    CityInfo? FindCity(string name);
    IReadOnlyList<ZmanDefinition> ZmanimRegistry { get; }
    IReadOnlyList<string> DefaultEnabledZmanim { get; }
    DayInfo GetDayInfo(DateOnly date, CityInfo city);
    IReadOnlyList<ZmanTime> GetZmanim(DateOnly date, CityInfo city, IReadOnlyList<string> ids);
    DateOnly GetEffectiveDate(DateTimeOffset now, CityInfo city, string dayTransition);
    DateTimeOffset? GetDayTransitionInstant(DateOnly civilDate, CityInfo city, string dayTransition);
}
