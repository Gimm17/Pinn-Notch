using System.ComponentModel;
using System.IO;
using Microsoft.Win32;

namespace VNotch.Services;

public static class StartupManager
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string RunValueName = "Pinn-Notch";

    public static bool IsAutoStartEnabled()
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            return runKey?.GetValue(RunValueName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public static void SetAutoStart(bool enable)
    {
        try
        {
            using var runKey = Registry.CurrentUser.CreateSubKey(RunRegistryPath);
            if (runKey == null)
            {
                throw new Win32Exception(5, "Unable to open Windows startup registry key.");
            }

            if (enable)
            {
                string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Pinn-Notch.exe");
                runKey.SetValue(RunValueName, $"\"{exePath}\"");
            }
            else
            {
                runKey.DeleteValue(RunValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(Loc.Get("error.startupChange", ex.Message),
                Loc.Get("error.title"), System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }
}

public sealed class WindowsStartupManager : IStartupManager
{
    public bool IsAutoStartEnabled() => StartupManager.IsAutoStartEnabled();
    public void SetAutoStart(bool enable) => StartupManager.SetAutoStart(enable);
}
