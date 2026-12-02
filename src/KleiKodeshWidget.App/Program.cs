using KleiKodeshWidget.App.Provider;
using KleiKodeshWidget.App.SettingsUi;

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

        int exitCode = 0;
        var ui = new Thread(() => exitCode = SettingsApplication.Run(args));
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        return exitCode;
    }
}
