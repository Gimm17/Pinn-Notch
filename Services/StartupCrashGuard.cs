using System;
using System.IO;
using System.Text.Json;
using VNotch.Models;

namespace VNotch.Services;

internal sealed class StartupCrashGuard
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    internal sealed class StartupGuardState
    {
        public bool Pending { get; set; }
        public int ConsecutiveFailures { get; set; }
        public string LastNotchStyle { get; set; } = "default";
        public int LastTargetFps { get; set; }
        public int LastAnimationFps { get; set; }
        public bool LastUseGpuRefraction { get; set; }
        public DateTime StartedUtc { get; set; }
    }

    internal readonly record struct StartupRecoveryResult(bool Recovered, int ConsecutiveFailures, string? Reason);

    private readonly string _guardFilePath;

    public StartupCrashGuard()
        : this(Path.Combine(AppPaths.RoamingAppDataRoot, "startup-guard.json"))
    {
    }

    internal StartupCrashGuard(string guardFilePath)
    {
        _guardFilePath = guardFilePath ?? throw new ArgumentNullException(nameof(guardFilePath));
    }

    public StartupRecoveryResult BeginStartup(NotchSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        StartupGuardState? prior = ReadStateBestEffort();
        bool recovered = false;
        string? reason = null;
        int failures = 0;

        if (prior is { Pending: true })
        {
            failures = Math.Max(0, prior.ConsecutiveFailures) + 1;

            if (string.Equals(settings.NotchStyle, "liquidglass", StringComparison.OrdinalIgnoreCase))
            {
                settings.NotchStyle = "default";
                settings.LiquidGlass ??= new LiquidGlassConfig();
                settings.LiquidGlass.UseGpuRefraction = false;
                settings.LiquidGlass.TargetFps = 0;
                if (!settings.AutoAnimationFps && settings.AnimationFps > 120)
                {
                    settings.AutoAnimationFps = true;
                    settings.AnimationFps = 60;
                }

                recovered = true;
                reason = "Previous startup crashed with Liquid Glass enabled; automatically reverted to Default skin and safe FPS.";
            }
            else if (failures >= 2)
            {
                settings.NotchStyle = "default";
                settings.AutoAnimationFps = true;
                settings.AnimationFps = 60;
                settings.EnableBlurEffects = false;

                recovered = true;
                reason = "Repeated startup crashes detected; automatically reverted to safe visual defaults.";
            }
        }

        WriteStateBestEffort(new StartupGuardState
        {
            Pending = true,
            ConsecutiveFailures = failures,
            LastNotchStyle = settings.NotchStyle ?? "default",
            LastTargetFps = settings.LiquidGlass?.TargetFps ?? 0,
            LastAnimationFps = settings.AnimationFps,
            LastUseGpuRefraction = settings.LiquidGlass?.UseGpuRefraction ?? false,
            StartedUtc = DateTime.UtcNow
        });

        return new StartupRecoveryResult(recovered, failures, reason);
    }

    public void MarkHealthy()
    {
        StartupGuardState? current = ReadStateBestEffort();
        WriteStateBestEffort(new StartupGuardState
        {
            Pending = false,
            ConsecutiveFailures = 0,
            LastNotchStyle = current?.LastNotchStyle ?? "default",
            LastTargetFps = current?.LastTargetFps ?? 0,
            LastAnimationFps = current?.LastAnimationFps ?? 60,
            LastUseGpuRefraction = current?.LastUseGpuRefraction ?? false,
            StartedUtc = current?.StartedUtc ?? DateTime.UtcNow
        });
    }

    public void MarkCleanExit() => MarkHealthy();

    private StartupGuardState? ReadStateBestEffort()
    {
        try
        {
            if (!File.Exists(_guardFilePath))
                return null;

            string raw = File.ReadAllText(_guardFilePath);
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            return JsonSerializer.Deserialize<StartupGuardState>(raw);
        }
        catch
        {
            return null;
        }
    }

    private void WriteStateBestEffort(StartupGuardState state)
    {
        string tempPath = _guardFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            string? dir = Path.GetDirectoryName(_guardFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string json = JsonSerializer.Serialize(state, JsonOptions);
            File.WriteAllText(tempPath, json);

            if (File.Exists(_guardFilePath))
                File.Replace(tempPath, _guardFilePath, destinationBackupFileName: null);
            else
                File.Move(tempPath, _guardFilePath);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch
            {
                // Best effort cleanup.
            }
        }
    }
}
