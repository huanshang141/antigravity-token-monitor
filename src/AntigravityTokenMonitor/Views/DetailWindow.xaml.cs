using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AntigravityTokenMonitor.Helpers;
using AntigravityTokenMonitor.Models;
using AntigravityTokenMonitor.Services;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;

namespace AntigravityTokenMonitor.Views;

public partial class DetailWindow : Window
{
    public sealed class DetailModelRow
    {
        public required string Model { get; init; }
        public required int CallCount { get; init; }
        public required string InputText { get; init; }
        public required string CacheText { get; init; }
        public required string OutputText { get; init; }
        public required string TotalText { get; init; }
        public required string CostText { get; init; }
        public required string CostToolTip { get; init; }
        public required string HitRateText { get; init; }
        public required double HitBarWidth { get; init; }
        public required MediaBrush HitRateBrush { get; init; }
        public required MediaBrush ModelDotBrush { get; init; }
        public required Visibility SourceBadgeVisibility { get; init; }
        public required string SourceBadgeText { get; init; }
        public required MediaBrush SourceBadgeBg { get; init; }
        public required MediaBrush SourceBadgeFg { get; init; }
    }

    public sealed class SourceChipRow
    {
        public required string SourceName { get; init; }
        public required string StatsText { get; init; }
        public required string CostText { get; init; }
        public required string ToolTipText { get; init; }
        public required MediaBrush StatusBrush { get; init; }
    }

    private sealed class ThemeOption
    {
        public required ThemeId Id { get; init; }
        public required string DisplayName { get; init; }
        public override string ToString() => DisplayName;
    }

    private sealed class SourceModeOption
    {
        public required SourceCalculationMode Mode { get; init; }
        public required string DisplayName { get; init; }
        public override string ToString() => DisplayName;
    }

    private readonly AppSettings _settings;
    private TimeRange _selectedRange = TimeRange.FiveHours;
    private TokenSummary? _lastSummary;
    private bool _isShuttingDown;
    private bool _suppressThemeComboEvent;
    private bool _suppressSourceModeComboEvent;
    private string _currentDataPath = string.Empty;

    public event Action<TimeRange>? RangeChanged;
    public event Action? RefreshRequested;
    public event Action<SourceCalculationMode>? SourceModeChanged;
    public event Action? OpenDataSourcesRequested;
    public event Action? OpenPricingConfigRequested;
    public event Action? SettingsChanged;
    public event Action<bool>? AutoStartToggled;
    public event Action<ThemeId>? ThemeSelected;
    public event Action? ResetPositionRequested;

    public DetailWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        PopulateThemeCombo();
        PopulateSourceModeCombo();
        SyncSettingsUi();

        SourceInitialized += (_, _) => ApplyDwmForTheme(_settings.Theme);
        StateChanged += (_, _) =>
        {
            bool maximized = WindowState == WindowState.Maximized;
            RootGrid.Margin = maximized ? new Thickness(7) : new Thickness(0);
            MaxRestoreButton.Content = maximized ? "❐" : "□";
        };
    }

    public TimeRange SelectedRange => _selectedRange;

    public void AllowShutdown() => _isShuttingDown = true;

    private void PopulateThemeCombo()
    {
        _suppressThemeComboEvent = true;
        ThemeCombo.Items.Clear();
        foreach (var t in ThemeService.AllThemes)
            ThemeCombo.Items.Add(new ThemeOption { Id = t.Id, DisplayName = t.DisplayName });
        SelectThemeInCombo(_settings.Theme);
        _suppressThemeComboEvent = false;
    }

    private void SelectThemeInCombo(ThemeId id)
    {
        for (int i = 0; i < ThemeCombo.Items.Count; i++)
        {
            if (ThemeCombo.Items[i] is ThemeOption opt && opt.Id == id)
            {
                ThemeCombo.SelectedIndex = i;
                break;
            }
        }
    }

    private void PopulateSourceModeCombo()
    {
        _suppressSourceModeComboEvent = true;
        SourceModeCombo.Items.Clear();
        foreach (var mode in Enum.GetValues<SourceCalculationMode>())
        {
            SourceModeCombo.Items.Add(new SourceModeOption
            {
                Mode = mode,
                DisplayName = TokenFormatter.SourceModeDisplayName(mode)
            });
        }
        SelectSourceModeInCombo(_settings.SourceMode);
        _suppressSourceModeComboEvent = false;
    }

    private void SelectSourceModeInCombo(SourceCalculationMode mode)
    {
        for (int i = 0; i < SourceModeCombo.Items.Count; i++)
        {
            if (SourceModeCombo.Items[i] is SourceModeOption opt && opt.Mode == mode)
            {
                SourceModeCombo.SelectedIndex = i;
                break;
            }
        }
    }

    private void ApplyDwmForTheme(ThemeId themeId)
    {
        var theme = ThemeService.GetTheme(themeId);
        NativeWindowHelper.ApplyDwmWindowStyling(this, theme.IsDark, ThemeService.GetDwmBorderColorRef(themeId));
    }

    public void RefreshTheme(ThemeId themeId)
    {
        ApplyDwmForTheme(themeId);
        SyncSettingsUi();
        if (_lastSummary is not null)
            UpdateSummary(_lastSummary);
    }

    public void SyncSettingsUi()
    {
        AutoHideCheck.IsChecked = _settings.AutoHideEnabled;
        TopmostCheck.IsChecked = _settings.Topmost;
        AutoStartCheck.IsChecked = _settings.AutoStartEnabled;

        _suppressThemeComboEvent = true;
        SelectThemeInCombo(_settings.Theme);
        _suppressThemeComboEvent = false;

        _suppressSourceModeComboEvent = true;
        SelectSourceModeInCombo(_settings.SourceMode);
        _suppressSourceModeComboEvent = false;
    }

    public void UpdateSummary(TokenSummary summary)
    {
        _lastSummary = summary;
        _currentDataPath = summary.Sources.FirstOrDefault(s => s.PathExists)?.ResolvedPath ?? summary.ResolvedDataPath;
        var theme = ThemeService.GetTheme(_settings.Theme);

        DataPathText.Text = string.IsNullOrWhiteSpace(summary.ResolvedDataPath) ? "未配置数据源" : summary.ResolvedDataPath;
        if (summary.Sources.Count > 1)
        {
            var lines = summary.Sources.Select(s =>
                $"{s.SourceName} [{(s.PathExists ? "正常" : "未找到")}]: {s.ResolvedPath}");
            DataPathText.ToolTip = string.Join("\n", lines);
        }
        else
        {
            DataPathText.ToolTip = DataPathText.Text;
        }

        PathStatusDot.Fill = summary.DataPathExists
            ? ThemeService.Freeze(theme.Cache)
            : ThemeService.Freeze(theme.Output);

        CostChipBg.Background = ThemeService.Freeze(MediaColor.FromArgb(32, theme.Accent.R, theme.Accent.G, theme.Accent.B));
        InputChipBg.Background = ThemeService.Freeze(MediaColor.FromArgb(32, theme.Input.R, theme.Input.G, theme.Input.B));
        CacheChipBg.Background = ThemeService.Freeze(MediaColor.FromArgb(32, theme.Cache.R, theme.Cache.G, theme.Cache.B));
        OutputChipBg.Background = ThemeService.Freeze(MediaColor.FromArgb(32, theme.Output.R, theme.Output.G, theme.Output.B));

        TelemetryText.Text = $"刷新: {summary.RefreshElapsedMs:0.0} ms · {summary.ActiveSessionCount} 会话 · {summary.TotalCalls} 调用";

        KpiTotalText.Text = TokenFormatter.FormatCompact(summary.TotalTokens);
        KpiTotalSubText.Text = $"{TokenFormatter.FormatExact(summary.TotalTokens)} tokens";

        string sym = string.IsNullOrWhiteSpace(summary.CurrencySymbol) ? "¥" : summary.CurrencySymbol;
        KpiCostText.Text = TokenFormatter.FormatCurrency(summary.EstimatedCostCny, sym);
        KpiCostSubText.Text = $"≈ {TokenFormatter.FormatUsd(summary.EstimatedCostUsd)} · 缓存省 {TokenFormatter.FormatCurrency(summary.CacheSavingsCny, sym)}";

        KpiInputText.Text = TokenFormatter.FormatCompact(summary.InputTokens);
        KpiInputSubText.Text = string.Create(CultureInfo.InvariantCulture, $"占比 {summary.UncachedInputShare * 100:0.0}%");

        KpiCacheText.Text = TokenFormatter.FormatCompact(summary.CacheReadTokens);
        KpiCacheSubText.Text = $"加权命中率 {TokenFormatter.FormatHitRate(summary.WeightedCacheHitRate, summary.TotalCalls)}";

        KpiOutputText.Text = TokenFormatter.FormatCompact(summary.OutputTokens);
        KpiOutputSubText.Text = string.Create(CultureInfo.InvariantCulture, $"占比 {summary.OutputShare * 100:0.0}%");

        if (summary.Sources.Count > 1 || summary.SourceMode == SourceCalculationMode.SplitBySource)
        {
            var chips = new List<SourceChipRow>(summary.Sources.Count);
            foreach (var src in summary.Sources)
            {
                string hit = TokenFormatter.FormatHitRate(src.WeightedCacheHitRate, src.CallCount, compact: true);
                chips.Add(new SourceChipRow
                {
                    SourceName = src.SourceName,
                    StatsText = src.PathExists
                        ? $"{TokenFormatter.FormatCompact(src.TotalTokens)} · {hit}"
                        : "目录不存在",
                    CostText = src.PathExists ? TokenFormatter.FormatCurrency(src.EstimatedCostCny, sym) : "--",
                    ToolTipText = $"{src.SourceName}\n路径: {src.ResolvedPath}\n会话: {src.ActiveSessionCount} · 调用: {src.CallCount} · 约 {TokenFormatter.FormatUsd(src.EstimatedCostUsd)}",
                    StatusBrush = src.PathExists ? ThemeService.Freeze(theme.Cache) : ThemeService.Freeze(theme.Output)
                });
            }
            SourceBreakdownControl.ItemsSource = chips;
            SourceBreakdownBar.Visibility = Visibility.Visible;
        }
        else
        {
            SourceBreakdownControl.ItemsSource = null;
            SourceBreakdownBar.Visibility = Visibility.Collapsed;
        }

        SetKpiBarProportions(summary.CacheShare, summary.UncachedInputShare, summary.OutputShare);

        if (summary.Models.Count == 0)
        {
            ModelTableControl.ItemsSource = null;
            EmptyTableText.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyTableText.Visibility = Visibility.Collapsed;
            MediaBrush cacheBrush = ThemeService.Freeze(theme.Cache);
            MediaBrush outputBrush = ThemeService.Freeze(theme.Output);
            MediaBrush warnBrush = ThemeService.Freeze(theme.Warn);
            MediaBrush winBadgeBg = ThemeService.Freeze(MediaColor.FromArgb(36, theme.Input.R, theme.Input.G, theme.Input.B));
            MediaBrush wslBadgeBg = ThemeService.Freeze(MediaColor.FromArgb(36, theme.Cache.R, theme.Cache.G, theme.Cache.B));
            MediaBrush customBadgeBg = ThemeService.Freeze(MediaColor.FromArgb(36, theme.Accent.R, theme.Accent.G, theme.Accent.B));
            MediaBrush winBadgeFg = ThemeService.Freeze(theme.Input);
            MediaBrush customBadgeFg = ThemeService.Freeze(theme.Accent);

            var rows = new List<DetailModelRow>(summary.Models.Count);
            for (int i = 0; i < summary.Models.Count; i++)
            {
                var m = summary.Models[i];
                bool showBadge = summary.SourceMode == SourceCalculationMode.SplitBySource && m.SourceKind.HasValue;
                var kind = m.SourceKind ?? DataSourceKind.Windows;

                string ruleNote = m.UsedFallbackPrice ? $"{m.MatchedPriceRule} (未匹配到专属规则)" : m.MatchedPriceRule;
                string costTip = $"等价费用: {TokenFormatter.FormatCurrency(m.EstimatedCostCny, sym)} (≈ {TokenFormatter.FormatUsd(m.EstimatedCostUsd)})\n" +
                                 $"匹配定价: {ruleNote}\n" +
                                 $"缓存节省: {TokenFormatter.FormatCurrency(m.CacheSavingsCny, sym)}";

                rows.Add(new DetailModelRow
                {
                    Model = m.Model,
                    CallCount = m.CallCount,
                    InputText = TokenFormatter.FormatExact(m.InputTokens),
                    CacheText = TokenFormatter.FormatExact(m.CacheReadTokens),
                    OutputText = TokenFormatter.FormatExact(m.OutputTokens),
                    TotalText = TokenFormatter.FormatCompact(m.TotalTokens),
                    CostText = TokenFormatter.FormatCurrency(m.EstimatedCostCny, sym),
                    CostToolTip = costTip,
                    HitRateText = TokenFormatter.FormatHitRate(m.CacheHitRate, m.CallCount),
                    HitBarWidth = Math.Max(2.0, Math.Round(Math.Clamp(m.CacheHitRate, 0.0, 1.0) * 44.0, 1)),
                    HitRateBrush = m.CacheHitRate >= 0.70 ? cacheBrush : m.CacheHitRate >= 0.40 ? outputBrush : warnBrush,
                    ModelDotBrush = ThemeService.Freeze(theme.ModelSeries[i % theme.ModelSeries.Length]),
                    SourceBadgeVisibility = showBadge ? Visibility.Visible : Visibility.Collapsed,
                    SourceBadgeText = showBadge ? TokenFormatter.ShortSourceBadge(kind, m.SourceName) : string.Empty,
                    SourceBadgeBg = kind == DataSourceKind.Wsl ? wslBadgeBg : kind == DataSourceKind.Windows ? winBadgeBg : customBadgeBg,
                    SourceBadgeFg = kind == DataSourceKind.Wsl ? cacheBrush : kind == DataSourceKind.Windows ? winBadgeFg : customBadgeFg
                });
            }

            ModelTableControl.ItemsSource = rows;
        }
    }

    private void SetKpiBarProportions(double cacheShare, double inputShare, double outputShare)
    {
        if (cacheShare <= 0 && inputShare <= 0 && outputShare <= 0)
        {
            BarCacheCol.Width = new GridLength(0, GridUnitType.Star);
            BarInputCol.Width = new GridLength(0, GridUnitType.Star);
            BarOutputCol.Width = new GridLength(1, GridUnitType.Star);
            return;
        }

        BarCacheCol.Width = new GridLength(Math.Max(0.001, cacheShare), GridUnitType.Star);
        BarInputCol.Width = new GridLength(Math.Max(0.001, inputShare), GridUnitType.Star);
        BarOutputCol.Width = new GridLength(Math.Max(0.001, outputShare), GridUnitType.Star);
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

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressThemeComboEvent)
            return;

        if (ThemeCombo.SelectedItem is ThemeOption opt)
            ThemeSelected?.Invoke(opt.Id);
    }

    private void SourceModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSourceModeComboEvent)
            return;

        if (SourceModeCombo.SelectedItem is SourceModeOption opt)
            SourceModeChanged?.Invoke(opt.Mode);
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaxRestore_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Hide();

    private void RangeTab_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
            return;

        if (sender is System.Windows.Controls.RadioButton rb && rb.Tag is string tag)
        {
            _selectedRange = tag switch
            {
                "5h" => TimeRange.FiveHours,
                "24h" => TimeRange.TwentyFourHours,
                "7d" => TimeRange.SevenDays,
                "all" => TimeRange.AllTime,
                _ => TimeRange.FiveHours
            };

            RangeChanged?.Invoke(_selectedRange);
        }
    }

    private void OpenDataSources_Click(object sender, RoutedEventArgs e) => OpenDataSourcesRequested?.Invoke();

    private void OpenPricingConfig_Click(object sender, RoutedEventArgs e) => OpenPricingConfigRequested?.Invoke();

    private void KpiCostCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => OpenPricingConfigRequested?.Invoke();

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_currentDataPath) && Directory.Exists(_currentDataPath))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _currentDataPath,
                UseShellExecute = true
            });
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshRequested?.Invoke();

    private void SettingCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.AutoHideEnabled = AutoHideCheck.IsChecked == true;
        _settings.Topmost = TopmostCheck.IsChecked == true;
        SettingsChanged?.Invoke();
    }

    private void AutoStartCheck_Click(object sender, RoutedEventArgs e)
        => AutoStartToggled?.Invoke(AutoStartCheck.IsChecked == true);

    private void ResetPosition_Click(object sender, RoutedEventArgs e) => ResetPositionRequested?.Invoke();
}
