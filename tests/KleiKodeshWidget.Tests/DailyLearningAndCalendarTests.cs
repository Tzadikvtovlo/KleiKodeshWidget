using KleiKodeshWidget.Calendar;
using KleiKodeshWidget.Calendar.Hebrew;
using Xunit;

namespace KleiKodeshWidget.Tests;

public sealed class DailyLearningAndCalendarTests
{
    [Fact]
    public void CalendarService_ComputesJerusalemDayAndZmanim()
    {
        var svc = new CalendarService();
        var jlm = svc.FindCity("ירושלים");
        Assert.NotNull(jlm);

        var date = new DateOnly(2026, 12, 2);
        var day = svc.GetDayInfo(date, jlm!);
        Assert.False(string.IsNullOrWhiteSpace(day.HebrewDate));
        Assert.False(string.IsNullOrWhiteSpace(day.DafYomiBavli));

        var zmanim = svc.GetZmanim(date, jlm!, svc.DefaultEnabledZmanim);
        Assert.NotEmpty(zmanim);
        Assert.All(zmanim, z => Assert.False(string.IsNullOrWhiteSpace(z.Title)));
    }

    [Fact]
    public void DailyLearningService_ProducesValidDeepLinks()
    {
        var svc = new CalendarService();
        var city = svc.FindCity("ירושלים")!;
        var items = DailyLearningService.ComputeAll(new DateOnly(2026, 12, 2), city);

        Assert.True(items.Count >= 9);
        Assert.Contains(items, i => i.CycleKey == "daf-yomi");
        Assert.Contains(items, i => i.CycleKey == "rambam-1");
        Assert.Contains(items, i => i.CycleKey == "rambam-3");
        Assert.Contains(items, i => i.CycleKey == "daily-psalms");
        Assert.All(items, i => Assert.StartsWith("kitveihakodeshapp://daily-learning/", i.DeepLink));
    }
}
