using System.Diagnostics;
using Microsoft.Win32;

namespace KleiKodeshWidget.Core.Services;

/// <summary>
/// Launches KitveiHakodesh books/cycles, local documents, Word documents, and Klei Kodesh tools.
/// Opens TypingTutor as a dedicated standalone app window (--app=), matching KleiKodesh installer behavior.
/// </summary>
public static class LauncherService
{
    public static bool Launch(string target, string? desktopExePath = null, string? wordExePath = null)
    {
        if (string.IsNullOrWhiteSpace(target)) return false;
        target = target.Trim();

        try
        {
            if (target.Equals("typing", StringComparison.OrdinalIgnoreCase) ||
                target.Equals("kitveihakodeshapp://typing", StringComparison.OrdinalIgnoreCase) ||
                target.EndsWith(@"TypingTutor\index.html", StringComparison.OrdinalIgnoreCase) ||
                target.EndsWith("TypingTutor/index.html", StringComparison.OrdinalIgnoreCase))
            {
                string? htmlPath = File.Exists(target) ? target : null;
                return LaunchTypingTutor(htmlPath);
            }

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

    public static bool LaunchTypingTutor(string? typingHtmlPath = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(typingHtmlPath) || !File.Exists(typingHtmlPath))
            {
                var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var candidate = Path.Combine(localApp, "KleiKodesh", "TypingTutor", "index.html");
                if (File.Exists(candidate)) typingHtmlPath = candidate;
            }

            if (!string.IsNullOrWhiteSpace(typingHtmlPath) && File.Exists(typingHtmlPath))
            {
                var fileUri = new Uri(Path.GetFullPath(typingHtmlPath)).AbsoluteUri;
                var appHost = FindEdgeExe() ?? FindChromeExe();
                if (!string.IsNullOrWhiteSpace(appHost))
                {
                    Process.Start(new ProcessStartInfo(appHost, $"--app=\"{fileUri}\"")
                    {
                        UseShellExecute = false,
                        WorkingDirectory = Path.GetDirectoryName(typingHtmlPath) ?? "",
                    });
                    return true;
                }
            }

            // Fallback to Start Menu shortcut if created by KleiKodesh setup
            var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            if (Directory.Exists(programs))
            {
                foreach (var name in new[] { "לימוד הקלדה.lnk", "הקלדה עיוורת.lnk", "Touch Typing.lnk" })
                {
                    var found = Directory.GetFiles(programs, name, SearchOption.AllDirectories).FirstOrDefault();
                    if (found is not null)
                    {
                        Process.Start(new ProcessStartInfo(found) { UseShellExecute = true });
                        return true;
                    }
                }
            }
        }
        catch { }
        return false;
    }

    private static string? FindEdgeExe()
    {
        foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            try
            {
                using var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe");
                var val = k?.GetValue(null)?.ToString();
                if (!string.IsNullOrWhiteSpace(val) && File.Exists(val)) return val;
            }
            catch { }
        }
        foreach (var path in new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Edge", "Application", "msedge.exe"),
        })
        {
            if (File.Exists(path)) return path;
        }
        return null;
    }

    private static string? FindChromeExe()
    {
        foreach (var path in new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "Application", "chrome.exe"),
        })
        {
            if (File.Exists(path)) return path;
        }
        return null;
    }
}