using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AntigravityTokenMonitor.Helpers;
using AntigravityTokenMonitor.Models;
using AntigravityTokenMonitor.Services;
using WpfBorder = System.Windows.Controls.Border;
using WpfButton = System.Windows.Controls.Button;
using WpfEllipse = System.Windows.Shapes.Ellipse;

namespace AntigravityTokenMonitor.Views;

public partial class TrayMenuWindow : Window
{
    private bool _isShuttingDown;
    private AppSettings? _currentSettings;

    public event Action? OpenDetailRequested;
    public event Action? RefreshRequested;
    public event Action? ConfigureSourcesRequested;
    public event Action? ConfigurePricingRequested;
    public event Action<SourceCalculationMode>? SourceModeSelected;
    public event Action<ThemeId>? ThemeSelected;
    public event Action<bool>? AutoHideToggled;
    public event Action<bool>? TopmostToggled;
    public event Action<bool>? AutoStartToggled;
    public event Action? ResetPositionRequested;
    public event Action? ExitRequested;

    public TrayMenuWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => NativeWindowHelper.ApplyToolWindowStyle(this);
        Deactivated += (_, _) => Hide();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Hide();
        };
    }

    public void AllowShutdown() => _isShuttingDown = true;

    public void SyncState(AppSettings settings, TokenSummary? latestSummary)
    {
        _currentSettings = settings;
        var theme = ThemeService.GetTheme(settings.Theme);

        if (latestSummary is null || !latestSummary.DataPathExists)
        {
            LiveBadgeText.Text = "未配置";
            LiveBadgeText.Foreground = ThemeService.Freeze(theme.Output);
        }
        else if (latestSummary.TotalCalls == 0)
        {
            LiveBadgeText.Text = "0 · --";
            LiveBadgeText.Foreground = ThemeService.Freeze(theme.TextMuted);
        }
        else
        {
            LiveBadgeText.Text = $"{TokenFormatter.FormatCompact(latestSummary.TotalTokens)} · {TokenFormatter.FormatHitRate(latestSummary.WeightedCacheHitRate, latestSummary.TotalCalls, compact: true)}";
            LiveBadgeText.Foreground = latestSummary.WeightedCacheHitRate >= 0.70
                ? ThemeService.Freeze(theme.Cache)
                : latestSummary.WeightedCacheHitRate >= 0.40
                    ? ThemeService.Freeze(theme.Output)
                    : ThemeService.Freeze(theme.Warn);
        }

        UpdateThemeChip(ThemeBtn0, ThemeId.ObsidianGraphite, settings.Theme, theme);
        UpdateThemeChip(ThemeBtn1, ThemeId.AlabasterLight, settings.Theme, theme);
        UpdateThemeChip(ThemeBtn2, ThemeId.MidnightNord, settings.Theme, theme);
        UpdateThemeChip(ThemeBtn3, ThemeId.WarmEspresso, settings.Theme, theme);

        UpdateSourceModeChip(SourceBtnCombined, SourceCalculationMode.Combined, settings.SourceMode, theme);
        UpdateSourceModeChip(SourceBtnSplit, SourceCalculationMode.SplitBySource, settings.SourceMode, theme);
        UpdateSourceModeChip(SourceBtnWin, SourceCalculationMode.WindowsOnly, settings.SourceMode, theme);
        UpdateSourceModeChip(SourceBtnWsl, SourceCalculationMode.WslOnly, settings.SourceMode, theme);

        UpdateToggleSwitch(AutoHideTrack, AutoHideThumb, settings.AutoHideEnabled, theme);
        UpdateToggleSwitch(TopmostTrack, TopmostThumb, settings.Topmost, theme);
        UpdateToggleSwitch(AutoStartTrack, AutoStartThumb, settings.AutoStartEnabled, theme);
    }

    private static void UpdateSourceModeChip(WpfButton btn, SourceCalculationMode chipMode, SourceCalculationMode activeMode, ThemeDefinition theme)
    {
        bool active = chipMode == activeMode;
        btn.Background = active ? ThemeService.Freeze(theme.AccentSubtle) : ThemeService.Freeze(theme.BgSurface);
        btn.BorderBrush = active ? ThemeService.Freeze(theme.Accent) : ThemeService.Freeze(theme.Border);
        btn.Foreground = active ? ThemeService.Freeze(theme.TextPrimary) : ThemeService.Freeze(theme.TextSecondary);
    }

    private static void UpdateThemeChip(WpfButton btn, ThemeId chipId, ThemeId activeId, ThemeDefinition theme)
    {
        bool active = chipId == activeId;
        btn.Background = active ? ThemeService.Freeze(theme.AccentSubtle) : ThemeService.Freeze(theme.BgSurface);
        btn.BorderBrush = active ? ThemeService.Freeze(theme.Accent) : ThemeService.Freeze(theme.Border);
        btn.Foreground = active ? ThemeService.Freeze(theme.TextPrimary) : ThemeService.Freeze(theme.TextSecondary);
    }

    private static void UpdateToggleSwitch(WpfBorder track, WpfEllipse thumb, bool isOn, ThemeDefinition theme)
    {
        track.Background = isOn ? ThemeService.Freeze(theme.Accent) : ThemeService.Freeze(theme.Border);
        thumb.HorizontalAlignment = isOn ? System.Windows.HorizontalAlignment.Right : System.Windows.HorizontalAlignment.Left;
    }

    public void ShowAtCursor(AppSettings settings, TokenSummary? latestSummary)
    {
        SyncState(settings, latestSummary);

        Show();
        UpdateLayout();

        var physicalPt = System.Windows.Forms.Control.MousePosition;
        var (scaleX, scaleY) = NativeWindowHelper.GetDpiScale(this);
        double cursorX = physicalPt.X / scaleX;
        double cursorY = physicalPt.Y / scaleY;

        Rect wa = NativeWindowHelper.GetMonitorWorkingAreaDips(this, cursorX, cursorY);
        double w = ActualWidth > 0 ? ActualWidth : 264;
        double h = ActualHeight > 0 ? ActualHeight : 380;

        double left = cursorX - w / 2.0;
        if (left < wa.Left) left = wa.Left;
        if (left + w > wa.Right) left = wa.Right - w;

        // Prefer opening upward from taskbar/cursor; flip downward if near top
        double top = cursorY - h + 6;
        if (top < wa.Top)
            top = cursorY - 6;
        if (top + h > wa.Bottom)
            top = Math.Max(wa.Top, wa.Bottom - h);

        Left = left;
        Top = top;

        NativeWindowHelper.BringToForeground(this);
        Activate();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_isShuttingDown)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    private void OpenDetail_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        OpenDetailRequested?.Invoke();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        RefreshRequested?.Invoke();
    }

    private void ConfigureSources_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        ConfigureSourcesRequested?.Invoke();
    }

    private void ConfigurePricing_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        ConfigurePricingRequested?.Invoke();
    }

    private void SourceModeChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton btn && btn.Tag is string tag && Enum.TryParse<SourceCalculationMode>(tag, out var mode))
            SourceModeSelected?.Invoke(mode);
    }

    private void ThemeChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton btn && btn.Tag is string tag && Enum.TryParse<ThemeId>(tag, out var themeId))
            ThemeSelected?.Invoke(themeId);
    }

    private void ToggleAutoHide_Click(object sender, RoutedEventArgs e)
    {
        if (_currentSettings is null) return;
        AutoHideToggled?.Invoke(!_currentSettings.AutoHideEnabled);
    }

    private void ToggleTopmost_Click(object sender, RoutedEventArgs e)
    {
        if (_currentSettings is null) return;
        TopmostToggled?.Invoke(!_currentSettings.Topmost);
    }

    private void ToggleAutoStart_Click(object sender, RoutedEventArgs e)
    {
        if (_currentSettings is null) return;
        AutoStartToggled?.Invoke(!_currentSettings.AutoStartEnabled);
    }

    private void ResetPosition_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        ResetPositionRequested?.Invoke();
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        ExitRequested?.Invoke();
    }
}
