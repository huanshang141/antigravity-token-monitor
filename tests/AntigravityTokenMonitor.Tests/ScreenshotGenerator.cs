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
        var pricing = PricingConfig.CreateDefault();
        var models = new List<ModelTokenSummary>
        {
            CreateDemoModel("gemini-4-hydrogen-medium", "hydrogen-medium", 84, 1_190_000, 6_420_000, 148_200, 16_480_000.0, pricing),
            CreateDemoModel("gemini-4-neon-high", "neon-high", 46, 820_000, 4_610_000, 112_800, 16_480_000.0, pricing),
            CreateDemoModel("gemini-4-hydrogen-tiered-high", "hydrogen-tiered-high", 38, 430_000, 1_960_000, 49_000, 16_480_000.0, pricing),
            CreateDemoModel("gemini-4-flash-lite", "flash-lite", 18, 210_000, 510_000, 20_000, 16_480_000.0, pricing)
        };

        decimal totalUsd = models.Sum(m => m.EstimatedCostUsd);
        decimal totalCny = models.Sum(m => m.EstimatedCostCny);
        decimal savingsCny = models.Sum(m => m.CacheSavingsCny);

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
            ResolvedDataPath = @"2 个数据源 (Win + WSL)",
            DataPathExists = true,
            SourceMode = SourceCalculationMode.Combined,
            CurrencySymbol = pricing.CurrencySymbol,
            UsdToCnyRate = pricing.UsdToCnyRate,
            EstimatedCostUsd = totalUsd,
            EstimatedCostCny = totalCny,
            CacheSavingsCny = savingsCny,
            ActiveSourceLabel = "叠加合并",
            Sources =
            [
                new SourceTokenSummary
                {
                    SourceId = "windows",
                    SourceName = "Windows 本机",
                    Kind = DataSourceKind.Windows,
                    ResolvedPath = @"C:\Users\Demo\.gemini\antigravity\brain",
                    PathExists = true,
                    ActiveSessionCount = 9,
                    CallCount = 124,
                    InputTokens = 1_850_000,
                    CacheReadTokens = 9_600_000,
                    OutputTokens = 220_000,
                    EstimatedCostUsd = totalUsd * 0.68m,
                    EstimatedCostCny = totalCny * 0.68m,
                    CacheSavingsCny = savingsCny * 0.68m
                },
                new SourceTokenSummary
                {
                    SourceId = "wsl:Ubuntu-24.04:demo",
                    SourceName = "WSL · Ubuntu-24.04",
                    Kind = DataSourceKind.Wsl,
                    ResolvedPath = @"\\wsl.localhost\Ubuntu-24.04\home\demo\.gemini\antigravity\brain",
                    PathExists = true,
                    ActiveSessionCount = 5,
                    CallCount = 62,
                    InputTokens = 800_000,
                    CacheReadTokens = 3_900_000,
                    OutputTokens = 110_000,
                    EstimatedCostUsd = totalUsd * 0.32m,
                    EstimatedCostCny = totalCny * 0.32m,
                    CacheSavingsCny = savingsCny * 0.32m
                }
            ]
        };
    }

    private static ModelTokenSummary CreateDemoModel(
        string model,
        string displayName,
        int calls,
        long input,
        long cache,
        long output,
        double grandTotal,
        PricingConfig pricing)
    {
        var cost = PricingService.CalculateCost(model, input, cache, output, pricing);
        return new ModelTokenSummary
        {
            Model = model,
            DisplayName = displayName,
            CallCount = calls,
            InputTokens = input,
            CacheReadTokens = cache,
            OutputTokens = output,
            ShareOfTotal = (input + cache + output) / grandTotal,
            EstimatedCostUsd = cost.TotalUsd,
            EstimatedCostCny = cost.TotalCny,
            CacheSavingsCny = cost.CacheSavingsCny,
            MatchedPriceRule = cost.MatchedRuleName,
            UsedFallbackPrice = cost.UsedFallback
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
