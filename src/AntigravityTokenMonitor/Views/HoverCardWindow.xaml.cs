using System.Windows;
using System.Windows.Input;
using AntigravityTokenMonitor.Helpers;
using AntigravityTokenMonitor.Models;
using AntigravityTokenMonitor.Services;
using MediaBrush = System.Windows.Media.Brush;

namespace AntigravityTokenMonitor.Views;

public partial class HoverCardWindow : Window
{
    public sealed class HoverModelRow
    {
        public required string DisplayName { get; init; }
        public required string RightLabel { get; init; }
        public required double BarWidth { get; init; }
        public required MediaBrush BarBrush { get; init; }
    }

    private ThemeId _currentTheme = ThemeId.ObsidianGraphite;
    private TokenSummary? _lastSummary;

    public event Action? OpenDetailRequested;

    public HoverCardWindow(ThemeId initialTheme = ThemeId.ObsidianGraphite)
    {
        _currentTheme = initialTheme;
        InitializeComponent();
        SourceInitialized += (_, _) => NativeWindowHelper.ApplyToolWindowStyle(this);
    }

    public void RefreshTheme(ThemeId themeId)
    {
        _currentTheme = themeId;
        if (_lastSummary is not null)
            UpdateSummary(_lastSummary);
    }

    public void UpdateSummary(TokenSummary summary)
    {
        _lastSummary = summary;
        var theme = ThemeService.GetTheme(_currentTheme);

        if (!summary.DataPathExists)
        {
            HitRateText.Text = "未找到目录";
            HitRateText.Foreground = ThemeService.Freeze(theme.Output);
            CostBadge.Visibility = Visibility.Collapsed;
            SourceSummaryStrip.Visibility = Visibility.Collapsed;
            CacheValueText.Text = "--";
            InputValueText.Text = "--";
            OutputValueText.Text = "--";
            SetBarProportions(0, 0, 0);
            EmptyStateText.Text = $"未找到数据目录：\n{summary.ResolvedDataPath}\n点击悬浮条或卡片可配置数据源。";
            EmptyStateText.Foreground = ThemeService.Freeze(theme.Output);
            EmptyStateText.Visibility = Visibility.Visible;
            ModelListControl.ItemsSource = null;
            ExtraModelsText.Visibility = Visibility.Collapsed;
            FooterStatsText.Text = $"差量刷新: {summary.RefreshElapsedMs:0.0} ms";
            return;
        }

        string sym = string.IsNullOrWhiteSpace(summary.CurrencySymbol) ? "¥" : summary.CurrencySymbol;
        CostBadge.Visibility = Visibility.Visible;
        CostBadgeText.Text = $"≈ {TokenFormatter.FormatCurrency(summary.EstimatedCostCny, sym)}";

        HitRateText.Text = $"命中率 {TokenFormatter.FormatHitRate(summary.WeightedCacheHitRate, summary.TotalCalls)}";
        HitRateText.Foreground = GetHitRateBrush(theme, summary.WeightedCacheHitRate, summary.TotalCalls);

        CacheValueText.Text = TokenFormatter.FormatCompact(summary.CacheReadTokens);
        InputValueText.Text = TokenFormatter.FormatCompact(summary.InputTokens);
        OutputValueText.Text = TokenFormatter.FormatCompact(summary.OutputTokens);

        SetBarProportions(summary.CacheShare, summary.UncachedInputShare, summary.OutputShare);

        if (summary.Sources.Count > 1)
        {
            SourceSummaryText.Text = string.Join("  ·  ", summary.Sources.Select(s =>
                s.PathExists
                    ? $"{TokenFormatter.ShortSourceBadge(s.Kind, s.SourceName)} {TokenFormatter.FormatCompact(s.TotalTokens)} ({TokenFormatter.FormatCurrency(s.EstimatedCostCny, sym)})"
                    : $"{TokenFormatter.ShortSourceBadge(s.Kind, s.SourceName)} 离线"));
            SourceSummaryStrip.Visibility = Visibility.Visible;
        }
        else
        {
            SourceSummaryStrip.Visibility = Visibility.Collapsed;
        }

        if (summary.TotalCalls == 0)
        {
            EmptyStateText.Text = "近 5 小时暂无模型调用记录（点击查看全部历史）";
            EmptyStateText.Foreground = ThemeService.Freeze(theme.TextMuted);
            EmptyStateText.Visibility = Visibility.Visible;
            ModelListControl.ItemsSource = null;
            ExtraModelsText.Visibility = Visibility.Collapsed;
        }
        else
        {
            EmptyStateText.Visibility = Visibility.Collapsed;
            const double maxBarWidth = 300.0;
            const int maxRows = 5;

            var rows = new List<HoverModelRow>(Math.Min(maxRows, summary.Models.Count));
            for (int i = 0; i < summary.Models.Count && i < maxRows; i++)
            {
                var m = summary.Models[i];
                string hitText = TokenFormatter.FormatHitRate(m.CacheHitRate, m.CallCount, compact: true);
                string srcPrefix = summary.SourceMode == SourceCalculationMode.SplitBySource && m.SourceKind.HasValue
                    ? $"[{TokenFormatter.ShortSourceBadge(m.SourceKind.Value, m.SourceName)}] "
                    : string.Empty;
                rows.Add(new HoverModelRow
                {
                    DisplayName = $"{srcPrefix}{m.DisplayName}",
                    RightLabel = $"{TokenFormatter.FormatCompact(m.TotalTokens)} · {TokenFormatter.FormatCurrency(m.EstimatedCostCny, sym)} ({hitText})",
                    BarWidth = Math.Max(4.0, Math.Round(m.ShareOfTotal * maxBarWidth, 1)),
                    BarBrush = ThemeService.Freeze(theme.ModelSeries[i % theme.ModelSeries.Length])
                });
            }

            ModelListControl.ItemsSource = rows;

            if (summary.Models.Count > maxRows)
            {
                ExtraModelsText.Text = $"+{summary.Models.Count - maxRows} 个其他模型（点击查看全部）";
                ExtraModelsText.Visibility = Visibility.Visible;
            }
            else
            {
                ExtraModelsText.Visibility = Visibility.Collapsed;
            }
        }

        string modeTag = string.IsNullOrWhiteSpace(summary.ActiveSourceLabel) ? string.Empty : $" · {summary.ActiveSourceLabel}";
        FooterStatsText.Text = $"刷新: {summary.RefreshElapsedMs:0.0} ms · {summary.TotalCalls} 调用{modeTag}";
    }

    private void SetBarProportions(double cacheShare, double inputShare, double outputShare)
    {
        if (cacheShare <= 0 && inputShare <= 0 && outputShare <= 0)
        {
            CacheCol.Width = new GridLength(0, GridUnitType.Star);
            InputCol.Width = new GridLength(0, GridUnitType.Star);
            OutputCol.Width = new GridLength(1, GridUnitType.Star);
            return;
        }

        CacheCol.Width = new GridLength(Math.Max(0.001, cacheShare), GridUnitType.Star);
        InputCol.Width = new GridLength(Math.Max(0.001, inputShare), GridUnitType.Star);
        OutputCol.Width = new GridLength(Math.Max(0.001, outputShare), GridUnitType.Star);
    }

    private static MediaBrush GetHitRateBrush(ThemeDefinition theme, double rate, int totalCalls)
    {
        if (totalCalls <= 0) return ThemeService.Freeze(theme.TextMuted);
        if (rate >= 0.70) return ThemeService.Freeze(theme.Cache);
        if (rate >= 0.40) return ThemeService.Freeze(theme.Output);
        return ThemeService.Freeze(theme.Warn);
    }

    public void PositionNearPill(Rect pillBoundsDips, Rect monitorWorkAreaDips)
    {
        UpdateLayout();

        double cardW = ActualWidth > 0 ? ActualWidth : 328;
        double cardH = ActualHeight > 0 ? ActualHeight : 250;

        double targetLeft = pillBoundsDips.Right - cardW;
        if (targetLeft < monitorWorkAreaDips.Left)
            targetLeft = monitorWorkAreaDips.Left;
        if (targetLeft + cardW > monitorWorkAreaDips.Right)
            targetLeft = monitorWorkAreaDips.Right - cardW;

        double targetTop = pillBoundsDips.Top - cardH + 6;
        if (targetTop < monitorWorkAreaDips.Top)
            targetTop = pillBoundsDips.Bottom - 6;

        if (targetTop + cardH > monitorWorkAreaDips.Bottom)
            targetTop = Math.Max(monitorWorkAreaDips.Top, monitorWorkAreaDips.Bottom - cardH);

        Left = targetLeft;
        Top = targetTop;
    }

    private void CardRoot_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        OpenDetailRequested?.Invoke();
    }
}
