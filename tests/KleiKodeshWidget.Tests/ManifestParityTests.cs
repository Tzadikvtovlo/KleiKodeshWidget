using System.Text.Json;
using System.Xml.Linq;
using KleiKodeshWidget.App.Provider;
using KleiKodeshWidget.App.Provider.Cards;
using KleiKodeshWidget.App.Services;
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
            var raw = File.ReadAllText(tplPath);
            using var parsed = JsonDocument.Parse(raw);
            Assert.Equal("AdaptiveCard", parsed.RootElement.GetProperty("type").GetString());
            Assert.Equal("1.6", parsed.RootElement.GetProperty("version").GetString());
            Assert.Contains("isUserContextAuthenticated", raw, StringComparison.Ordinal);
            Assert.Contains("Action.OpenUrl", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("\"style\": \"emphasis\"", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("\"style\": \"accent\"", raw, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void LockScreenUri_MapsProtocolAndLocalTargets()
    {
        Assert.Equal("kitveihakodeshapp://book/6230?index=619", CardDataBuilder.ToLockScreenUri("kitveihakodeshapp://book/6230?index=619"));
        Assert.Equal("kleikodesh-widget://settings", CardDataBuilder.ToLockScreenUri("settings"));
        Assert.Equal("kleikodesh-widget://open?target=word", CardDataBuilder.ToLockScreenUri("word"));
        Assert.Equal("kleikodesh-widget://open?target=typing", CardDataBuilder.ToLockScreenUri("typing"));
        Assert.Equal(
            "kleikodesh-widget://open?target=C%3A%5CDocs%5Cshiur.docx",
            CardDataBuilder.ToLockScreenUri(@"C:\Docs\shiur.docx"));
    }

    [Fact]
    public void Installer_Enforces_64BitMode_And_Sysnative_PolicyPatch()
    {
        var root = FindRepoRoot();
        var iss = File.ReadAllText(Path.Combine(root, "packaging", "installer.iss"));
        Assert.Contains("ArchitecturesInstallIn64BitMode=x64", iss, StringComparison.OrdinalIgnoreCase);

        var policyScript = File.ReadAllText(Path.Combine(root, "packaging", "patch-policy.ps1"));
        Assert.Contains("Sysnative", policyScript, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("16d2b50e-fa7c-4bb1-ab17-01d766530b3b", policyScript, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UpdateService_Parses_And_Compares_Sequential_SemVer_Cleanly()
    {
        Assert.Equal("1.0.0", UpdateService.NormalizeVersionTag("v1.0.0"));
        Assert.Equal("1.0.0", UpdateService.NormalizeVersionTag("1.0.0.0"));
        Assert.Equal("1.2.10", UpdateService.NormalizeVersionTag("v1.2.10.0"));
        Assert.True(UpdateService.IsNewerVersion("1.0.1", "1.0.0"));
        Assert.True(UpdateService.IsNewerVersion("1.0.10", "1.0.2"));
        Assert.True(UpdateService.IsNewerVersion("1.1.0", "1.0.9"));
        Assert.True(UpdateService.IsNewerVersion("2.0.0", "1.9.9"));
        Assert.False(UpdateService.IsNewerVersion("1.0.0", "1.0.0"));
        Assert.False(UpdateService.IsNewerVersion("1.0.1", "1.0.2"));

        var versionFile = Path.Combine(FindRepoRoot(), "VERSION");
        if (File.Exists(versionFile))
        {
            var raw = File.ReadAllText(versionFile).Trim();
            Assert.Matches(@"^\d+\.\d+\.\d+$", raw);
        }
    }
}
