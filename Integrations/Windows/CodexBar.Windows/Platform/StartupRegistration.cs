using System;
using Microsoft.Win32;

namespace CodexBar.Windows.Platform;

/// "Start at login" through the per-user Run key (the Windows counterpart of SMAppService).
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "CodexBar";

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
            {
                var executable = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(executable))
                {
                    key.SetValue(ValueName, $"\"{executable}\"");
                }
            }
            else if (key.GetValue(ValueName) != null)
            {
                key.DeleteValue(ValueName);
            }
        }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException)
        {
        }
    }
}
