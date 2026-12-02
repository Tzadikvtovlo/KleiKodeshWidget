using System.Text.Json;
using System.Xml.Linq;
using KleiKodeshWidget.App.Provider;
using Xunit;

namespace KleiKodeshWidget.Tests;

public sealed class ManifestParityTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "KleiKodeshWidget.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not find KleiKodeshWidget.sln above test output");
    }

    [Fact]
    public void Manifest_And_ProviderIds_And_Templates_AreInSync()
    {
        var root = FindRepoRoot();
        var manifestPath = Path.Combine(root, "packaging", "Package.appxmanifest");
        Assert.True(File.Exists(manifestPath), $"Missing {manifestPath}");

        var xml = File.ReadAllText(manifestPath);
        Assert.Contains(ProviderIds.FeedClsid.ToString(), xml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(ProviderIds.WidgetClsid.ToString(), xml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"Id=\"{ProviderIds.FeedDefinitionId}\"", xml, StringComparison.Ordinal);

        var doc = XDocument.Parse(xml);
        var widgetDefs = doc.Descendants()
            .Where(e => e.Name.LocalName == "WidgetProvider")
            .SelectMany(wp => wp.Descendants().Where(d => d.Name.LocalName == "Definition"))
            .Select(d => d.Attribute("Id")?.Value)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var id in ProviderIds.AllWidgetDefinitionIds)
        {
            Assert.Contains(id, widgetDefs);
            var tplPath = Path.Combine(root, "src", "KleiKodeshWidget.App", "Templates", $"{id}.json");
            Assert.True(File.Exists(tplPath), $"Missing template {tplPath}");
            using var parsed = JsonDocument.Parse(File.ReadAllText(tplPath));
            Assert.Equal("AdaptiveCard", parsed.RootElement.GetProperty("type").GetString());
        }
    }
}
