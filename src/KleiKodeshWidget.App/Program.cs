using KleiKodeshWidget.App.Provider;
using KleiKodeshWidget.App.SettingsUi;
using KleiKodeshWidget.Core.Services;

namespace KleiKodeshWidget.App;

public static class Program
{
    // Must stay MTA by default for -RegisterProcessAsComServer COM activation.
    public static int Main(string[] args)
    {
        if (args.Any(a => a.Equals("-RegisterProcessAsComServer", StringComparison.OrdinalIgnoreCase)))
        {
            return ProviderHost.Run(args);
        }

        if (args.Any(a => a.Equals("--preview", StringComparison.OrdinalIgnoreCase)))
        {
            int port = 5187;
            var idx = Array.FindIndex(args, a => a.Equals("--preview", StringComparison.OrdinalIgnoreCase));
            if (idx >= 0 && idx + 1 < args.Length && int.TryParse(args[idx + 1], out int parsed))
                port = parsed;
            return SettingsApplication.RunPreviewServer(port);
        }

        var protocolArg = args.FirstOrDefault(a =>
            a.StartsWith("kleikodesh-widget:", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(protocolArg) && TryHandleProtocolLaunch(protocolArg))
        {
            return 0;
        }

        return SettingsApplication.Run(args);
    }

    private static bool TryHandleProtocolLaunch(string rawUri)
    {
        if (!Uri.TryCreate(rawUri, UriKind.Absolute, out var uri))
            return false;

        var route = $"{uri.Host}{uri.AbsolutePath}".Trim('/');
        if (!route.StartsWith("open", StringComparison.OrdinalIgnoreCase))
            return false;

        var target = ExtractQueryParam(uri.Query, "target");
        if (string.IsNullOrWhiteSpace(target))
            target = "kitveihakodeshapp://open";

        try
        {
            var settings = new SettingsStore().Load();
            var snap = new KleiKodeshDataService().ReadSnapshot(settings);
            LauncherService.Launch(target, snap.DesktopExePath, snap.WordExePath);
            return true;
        }
        catch (Exception ex)
        {
            ProviderLog.Error($"TryHandleProtocolLaunch({rawUri})", ex);
            return false;
        }
    }

    private static string? ExtractQueryParam(string query, string key)
    {
        if (string.IsNullOrWhiteSpace(query)) return null;
        var trimmed = query.TrimStart('?');
        foreach (var pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            if (eq <= 0) continue;
            var k = Uri.UnescapeDataString(pair[..eq].Replace('+', ' '));
            if (!k.Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
            return Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
        }
        return null;
    }
}
