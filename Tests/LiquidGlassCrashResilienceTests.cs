using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using VNotch.Controllers;
using VNotch.Models;
using VNotch.Services;
using Xunit;

namespace VNotch.Tests;

[Collection("Localization")]
public sealed class LiquidGlassCrashResilienceTests
{
    [Fact]
    public void StartupCrashGuard_RevertsLiquidGlassAnd165Fps_AfterStartupCrash()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"vnotch-guard-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string guardPath = Path.Combine(tempDir, "startup-guard.json");
            var guard = new StartupCrashGuard(guardPath);

            var settings = new NotchSettings
            {
                NotchStyle = "liquidglass",
                AnimationFps = 165,
                AutoAnimationFps = false,
                LiquidGlass = new LiquidGlassConfig
                {
                    TargetFps = 165,
                    UseGpuRefraction = true
                }
            };

            // First launch starts cleanly -> guard marks Pending = true, no recovery needed.
            var first = guard.BeginStartup(settings);
            Assert.False(first.Recovered);
            Assert.Equal(0, first.ConsecutiveFailures);
            Assert.Equal("liquidglass", settings.NotchStyle);

            // Simulate process force close (no MarkHealthy / MarkCleanExit called).
            var secondGuard = new StartupCrashGuard(guardPath);
            var second = secondGuard.BeginStartup(settings);
            Assert.True(second.Recovered);
            Assert.Equal(1, second.ConsecutiveFailures);
            Assert.Equal("default", settings.NotchStyle);
            Assert.False(settings.LiquidGlass.UseGpuRefraction);
            Assert.Equal(0, settings.LiquidGlass.TargetFps);
            Assert.True(settings.AutoAnimationFps);
            Assert.Equal(60, settings.AnimationFps);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void StartupCrashGuard_PreservesLiquidGlass165Fps_WhenPreviousRunWasHealthy()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"vnotch-guard-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string guardPath = Path.Combine(tempDir, "startup-guard.json");
            var guard = new StartupCrashGuard(guardPath);

            var settings = new NotchSettings
            {
                NotchStyle = "liquidglass",
                AnimationFps = 165,
                AutoAnimationFps = false,
                LiquidGlass = new LiquidGlassConfig
                {
                    TargetFps = 165,
                    UseGpuRefraction = true
                }
            };

            Assert.False(guard.BeginStartup(settings).Recovered);
            guard.MarkHealthy();

            var next = new StartupCrashGuard(guardPath).BeginStartup(settings);
            Assert.False(next.Recovered);
            Assert.Equal(0, next.ConsecutiveFailures);
            Assert.Equal("liquidglass", settings.NotchStyle);
            Assert.Equal(165, settings.LiquidGlass.TargetFps);
            Assert.Equal(165, settings.AnimationFps);
            Assert.False(settings.AutoAnimationFps);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void StartupCrashGuard_RevertsVisualDefaults_AfterTwoConsecutiveDefaultCrashes()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"vnotch-guard-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string guardPath = Path.Combine(tempDir, "startup-guard.json");
            var guard = new StartupCrashGuard(guardPath);

            var settings = new NotchSettings
            {
                NotchStyle = "default",
                AnimationFps = 240,
                AutoAnimationFps = false,
                EnableBlurEffects = true
            };

            Assert.False(guard.BeginStartup(settings).Recovered);

            // 1st crash on default skin: increments failure count, gives one retry.
            var crash1 = new StartupCrashGuard(guardPath).BeginStartup(settings);
            Assert.False(crash1.Recovered);
            Assert.Equal(1, crash1.ConsecutiveFailures);
            Assert.True(settings.EnableBlurEffects);

            // 2nd consecutive crash: reverts high custom FPS & blur.
            var crash2 = new StartupCrashGuard(guardPath).BeginStartup(settings);
            Assert.True(crash2.Recovered);
            Assert.Equal(2, crash2.ConsecutiveFailures);
            Assert.True(settings.AutoAnimationFps);
            Assert.Equal(60, settings.AnimationFps);
            Assert.False(settings.EnableBlurEffects);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void StartupCrashGuard_HandlesCorruptGuardFile_WithoutThrowing()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"vnotch-guard-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string guardPath = Path.Combine(tempDir, "startup-guard.json");
            File.WriteAllText(guardPath, "{ invalid json !!!");

            var guard = new StartupCrashGuard(guardPath);
            var settings = new NotchSettings { NotchStyle = "liquidglass" };
            var result = guard.BeginStartup(settings);

            Assert.False(result.Recovered);
            Assert.Equal(0, result.ConsecutiveFailures);
            Assert.Equal("liquidglass", settings.NotchStyle);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData(0, 0, 500, 300, 100, 100, 0, 0, 100, 100)]
    [InlineData(-10, -5, 50, 40, 100, 100, 0, 0, 40, 35)]
    [InlineData(80, 90, 50, 50, 100, 100, 80, 90, 20, 10)]
    [InlineData(120, 10, 20, 20, 100, 100, 0, 0, 0, 0)]
    [InlineData(0, 0, 50, 50, 0, 100, 0, 0, 0, 0)]
    [InlineData(0, 0, 0, 50, 100, 100, 0, 0, 0, 0)]
    public void ClampDirtyRect_ConstrainsDirtyRectToBackBufferBounds(
        int x, int y, int w, int h, int pxW, int pxH,
        int expectedX, int expectedY, int expectedW, int expectedH)
    {
        var clamped = D3DImageFramePresenter.ClampDirtyRect(new Int32Rect(x, y, w, h), pxW, pxH);
        if (expectedW <= 0 || expectedH <= 0)
        {
            Assert.True(clamped.IsEmpty);
        }
        else
        {
            Assert.Equal(new Int32Rect(expectedX, expectedY, expectedW, expectedH), clamped);
        }
    }

    [Fact]
    public void ComputeSafeBackdropImageSize_ClampsDegenerateScalesAndNonFiniteValues()
    {
        var tinyScale = MainWindow.ComputeSafeBackdropImageSize(1920, 800, 1.0, 0.001, 0.001);
        Assert.InRange(tinyScale.Width, 1.0, 8192.0);
        Assert.InRange(tinyScale.Height, 1.0, 8192.0);

        var zeroScale = MainWindow.ComputeSafeBackdropImageSize(1920, 800, 0.0, 0.0, double.NaN);
        Assert.InRange(zeroScale.Width, 1.0, 8192.0);
        Assert.InRange(zeroScale.Height, 1.0, 8192.0);

        var infSource = MainWindow.ComputeSafeBackdropImageSize(double.PositiveInfinity, double.NegativeInfinity, 1.5, 1.0, 1.0);
        Assert.True(double.IsFinite(infSource.Width) && infSource.Width >= 1.0);
        Assert.True(double.IsFinite(infSource.Height) && infSource.Height >= 1.0);
    }

    [Fact]
    public void LiquidGlassController_UpdateFps165_AndRapidLiveRegionUpdates_StayStable() => SharedStaTestRunner.Run(() =>
    {
        var controller = new LiquidGlassController(new Image(), () => IntPtr.Zero, () => null, activeFps: 165);
        try
        {
            controller.UpdateFps(165);
            controller.SetAnimating(true);
            for (int i = 0; i < 60; i++)
            {
                controller.SetLiveRegion(new LiquidGlassController.CaptureRegion(100 + i, 0, 220, 32));
            }
            controller.ClearLiveRegion();
            controller.Stop();
        }
        finally
        {
            controller.Dispose();
        }
    });
}
