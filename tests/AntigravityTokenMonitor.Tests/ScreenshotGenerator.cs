using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AntigravityTokenMonitor.Models;
using AntigravityTokenMonitor.Services;
using AntigravityTokenMonitor.Views;
using MediaColor = System.Windows.Media.Color;

namespace AntigravityTokenMonitor.Tests;

internal static class ScreenshotGenerator
{
    public static void GenerateAll(string outputDir)
    {
        Directory.CreateDirectory(outputDir);

        if (System.Windows.Application.Current is null)
            _ = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        var demoSummary = CreateDemoSummary();

        // 1. DetailWindow (Obsidian Graphite - Dark)
        RenderDetailWindow(demoSummary, ThemeId.ObsidianGraphite, Path.Combine(outputDir, "detail-dark.png"));

        // 2. DetailWindow (Alabaster Light)
        RenderDetailWindow(demoSummary, ThemeId.AlabasterLight, Path.Combine(outputDir, "detail-light.png"));

        // 3. Pill + HoverCard studio composite
        RenderPillAndHoverComposite(demoSummary, ThemeId.ObsidianGraphite, Path.Combine(outputDir, "pill-and-hover.png"));

        // 4. TrayMenu studio composite
        RenderTrayMenuComposite(demoSummary, ThemeId.ObsidianGraphite, Path.Combine(outputDir, "tray-menu.png"));
    }

    private static TokenSummary CreateDemoSummary()
    {
        var models = new List<ModelTokenSummary>
        {
            new()
            {
                Model = "gemini-4-hydrogen-medium",
                DisplayName = "hydrogen-medium",
                CallCount = 84,
                InputTokens = 1_190_000,
                CacheReadTokens = 6_420_000,
                OutputTokens = 148_200,
                ShareOfTotal = 7_758_200.0 / 16_480_000.0
            },
            new()
            {
                Model = "gemini-4-neon-high",
                DisplayName = "neon-high",
                CallCount = 46,
                InputTokens = 820_000,
                CacheReadTokens = 4_610_000,
                OutputTokens = 112_800,
                ShareOfTotal = 5_542_800.0 / 16_480_000.0
            },
            new()
            {
                Model = "gemini-4-hydrogen-tiered-high",
                DisplayName = "hydrogen-tiered-high",
                CallCount = 38,
                InputTokens = 430_000,
                CacheReadTokens = 1_960_000,
                OutputTokens = 49_000,
                ShareOfTotal = 2_439_000.0 / 16_480_000.0
            },
            new()
            {
                Model = "gemini-4-flash-lite",
                DisplayName = "flash-lite",
                CallCount = 18,
                InputTokens = 210_000,
                CacheReadTokens = 510_000,
                OutputTokens = 20_000,
                ShareOfTotal = 740_000.0 / 16_480_000.0
            }
        };

        return new TokenSummary
        {
            Range = TimeRange.FiveHours,
            ComputedAt = DateTimeOffset.UtcNow,
            RefreshElapsedMs = 0.72,
            TotalCalls = 186,
            ActiveSessionCount = 14,
            InputTokens = 2_650_000,
            CacheReadTokens = 13_500_000,
            OutputTokens = 330_000,
            Models = models,
            ResolvedDataPath = @"C:\Users\Demo\.gemini\antigravity\brain",
            DataPathExists = true
        };
    }

    private static void RenderDetailWindow(TokenSummary summary, ThemeId themeId, string outputPath)
    {
        ThemeService.ApplyTheme(themeId);
        var settings = new AppSettings
        {
            Theme = themeId,
            AutoHideEnabled = true,
            Topmost = true,
            AutoStartEnabled = false
        };

        var win = new DetailWindow(settings)
        {
            Left = -10000,
            Top = -10000,
            ShowInTaskbar = false,
            ShowActivated = false
        };
        win.UpdateSummary(summary);
        win.Show();
        FlushRender();

        SaveVisualToPng((Visual)win.Content, win.ActualWidth, win.ActualHeight, outputPath, dpi: 192);

        win.AllowShutdown();
        win.Close();
    }

    private static void RenderPillAndHoverComposite(TokenSummary summary, ThemeId themeId, string outputPath)
    {
        ThemeService.ApplyTheme(themeId);
        var settings = new AppSettings
        {
            Theme = themeId,
            DockEdge = DockEdge.None,
            AutoHideEnabled = false,
            Topmost = false
        };

        var hover = new HoverCardWindow(themeId)
        {
            Left = -10000,
            Top = -10000,
            ShowInTaskbar = false,
            ShowActivated = false
        };
        hover.UpdateSummary(summary);
        hover.Show();
        FlushRender();

        var pill = new FloatingPillWindow(settings, hover)
        {
            Left = -10000,
            Top = -10000,
            ShowInTaskbar = false,
            ShowActivated = false
        };
        pill.UpdateSummary(summary);
        pill.Show();
        FlushRender();

        var hoverBmp = CaptureVisualBitmap((Visual)hover.Content, hover.ActualWidth, hover.ActualHeight, 192);
        var pillBmp = CaptureVisualBitmap((Visual)pill.Content, pill.ActualWidth, pill.ActualHeight, 192);

        pill.Close();
        hover.Close();

        // Composite onto a sleek dark studio canvas
        var canvas = new Border
        {
            Width = 390,
            Height = 365,
            Background = new LinearGradientBrush(
                MediaColor.FromRgb(17, 22, 33),
                MediaColor.FromRgb(10, 12, 18),
                45.0)
        };
        var stack = new StackPanel
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        stack.Children.Add(new System.Windows.Controls.Image
        {
            Source = hoverBmp,
            Width = hover.ActualWidth,
            Height = hover.ActualHeight,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        });
        stack.Children.Add(new System.Windows.Controls.Image
        {
            Source = pillBmp,
            Width = pill.ActualWidth,
            Height = pill.ActualHeight,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, -4, 6, 0)
        });
        canvas.Child = stack;

        RenderControlToPng(canvas, 390, 365, outputPath, 192);
    }

    private static void RenderTrayMenuComposite(TokenSummary summary, ThemeId themeId, string outputPath)
    {
        ThemeService.ApplyTheme(themeId);
        var settings = new AppSettings
        {
            Theme = themeId,
            AutoHideEnabled = true,
            Topmost = true,
            AutoStartEnabled = false
        };

        var menu = new TrayMenuWindow
        {
            Left = -10000,
            Top = -10000,
            ShowInTaskbar = false,
            ShowActivated = false
        };
        menu.SyncState(settings, summary);
        menu.Show();
        FlushRender();

        var menuBmp = CaptureVisualBitmap((Visual)menu.Content, menu.ActualWidth, menu.ActualHeight, 192);
        double mw = menu.ActualWidth;
        double mh = menu.ActualHeight;

        menu.AllowShutdown();
        menu.Close();

        var canvas = new Border
        {
            Width = 340,
            Height = Math.Ceiling(mh + 44),
            Background = new LinearGradientBrush(
                MediaColor.FromRgb(17, 22, 33),
                MediaColor.FromRgb(10, 12, 18),
                45.0)
        };
        canvas.Child = new System.Windows.Controls.Image
        {
            Source = menuBmp,
            Width = mw,
            Height = mh,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        RenderControlToPng(canvas, canvas.Width, canvas.Height, outputPath, 192);
    }

    private static void FlushRender()
    {
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Render);
    }

    private static BitmapSource CaptureVisualBitmap(Visual visual, double width, double height, int dpi)
    {
        double scale = dpi / 96.0;
        var rtb = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(width * scale)),
            Math.Max(1, (int)Math.Ceiling(height * scale)),
            dpi,
            dpi,
            PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }

    private static void SaveVisualToPng(Visual visual, double width, double height, string outputPath, int dpi)
    {
        var bmp = CaptureVisualBitmap(visual, width, height, dpi);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
        encoder.Save(fs);
    }

    private static void RenderControlToPng(FrameworkElement element, double width, double height, string outputPath, int dpi)
    {
        element.Measure(new System.Windows.Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
        SaveVisualToPng(element, width, height, outputPath, dpi);
    }
}
