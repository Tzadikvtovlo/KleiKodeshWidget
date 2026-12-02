using System.Diagnostics;

namespace KleiKodeshWidget.Core.Services;

/// <summary>
/// Launches KitveiHakodesh books/cycles, local documents, Word documents, and Klei Kodesh tools.
/// Prefers direct kitveihakodeshapp:// protocol or direct executable launch when inside packaged widgets.
/// </summary>
public static class LauncherService
{
    public static bool Launch(string target, string? desktopExePath = null, string? wordExePath = null)
    {
        if (string.IsNullOrWhiteSpace(target)) return false;
        target = target.Trim();

        try
        {
            if (target.Equals("kitveihakodeshapp://open", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(desktopExePath) && File.Exists(desktopExePath))
                {
                    Process.Start(new ProcessStartInfo(desktopExePath) { UseShellExecute = true });
                    return true;
                }
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                return true;
            }

            if (target.StartsWith("kitveihakodeshapp://", StringComparison.OrdinalIgnoreCase) ||
                target.StartsWith("otzaria://", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(desktopExePath) && File.Exists(desktopExePath))
                {
                    Process.Start(new ProcessStartInfo(desktopExePath, $"\"{target}\"") { UseShellExecute = true });
                    return true;
                }
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                return true;
            }

            if (target.Equals("word", StringComparison.OrdinalIgnoreCase))
            {
                var exe = wordExePath ?? WordIntegrationService.FindWinWordExe() ?? "winword.exe";
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                return true;
            }

            if (File.Exists(target) &&
                (target.EndsWith(".doc", StringComparison.OrdinalIgnoreCase) ||
                 target.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) ||
                 target.EndsWith(".rtf", StringComparison.OrdinalIgnoreCase)))
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                return true;
            }

            if (File.Exists(target) &&
                (target.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ||
                 target.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)))
            {
                if (!string.IsNullOrWhiteSpace(desktopExePath) && File.Exists(desktopExePath))
                {
                    Process.Start(new ProcessStartInfo(desktopExePath, $"\"{target}\"") { UseShellExecute = true });
                    return true;
                }
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                return true;
            }

            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return true;
        }
        catch
        {
            return false;
        }
    }
}
