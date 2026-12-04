using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AntigravityTokenMonitor.Helpers;
using AntigravityTokenMonitor.Models;
using AntigravityTokenMonitor.Services;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;

namespace AntigravityTokenMonitor.Views;

public partial class FloatingPillWindow : Window
{
    private const double EdgeSnapThresholdDips = 24.0;
    private const double DragThresholdPixels = 5.0;

    private readonly AppSettings _settings;
    private readonly HoverCardWindow _hoverCard;
    private readonly DispatcherTimer _hideCardTimer;
    private readonly DispatcherTimer _autoHideDockTimer;

    private TokenSummary? _lastSummary;
    private bool _isDragging;
    private bool _didMoveDuringDrag;
    private System.Windows.Point _dragStartScreenDip;
    private double _dragStartWinLeft;
    private double _dragStartWinTop;
    private bool _isPillHovered;
    private bool _isCardHovered;
    private bool _isRefreshingHover;

    public event Action? OpenDetailRequested;
    public event Func<Task>? HoverRefreshRequested;
    public event Action? ContextMenuRequested;
    public event Action? SettingsChanged;

    public FloatingPillWindow(AppSettings settings, HoverCardWindow hoverCard)
    {
        _settings = settings;
        _hoverCard = hoverCard;

        InitializeComponent();

        Topmost = _settings.Topmost;
        _hoverCard.Topmost = _settings.Topmost;

        _hideCardTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _hideCardTimer.Tick += (_, _) =>
        {
            _hideCardTimer.Stop();
            if (!_isPillHovered && !_isCardHovered)
            {
                _hoverCard.Hide();
                ScheduleEdgeAutoHide();
            }
        };

        _autoHideDockTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(240) };
        _autoHideDockTimer.Tick += (_, _) =>
        {
            _autoHideDockTimer.Stop();
            ApplyEdgeAutoHideState();
        };

        _hoverCard.MouseEnter += (_, _) =>
        {
            _isCardHovered = true;
            _hideCardTimer.Stop();
            _autoHideDockTimer.Stop();
        };

        _hoverCard.MouseLeave += (_, _) =>
        {
            _isCardHovered = false;
            _hideCardTimer.Start();
        };

        SourceInitialized += (_, _) => NativeWindowHelper.ApplyToolWindowStyle(this);
        Loaded += (_, _) =>
        {
            RestoreOrDefaultPosition();
            ApplyDockGeometry();
            ApplyEdgeAutoHideState(immediate: true);
        };
    }

    public void SyncSettingsState()
    {
        Topmost = _settings.Topmost;
        _hoverCard.Topmost = _settings.Topmost;
    }

    public void RefreshTheme(ThemeId themeId)
    {
        SyncSettingsState();
        if (_lastSummary is not null)
            UpdateSummary(_lastSummary);
    }

    public void UpdateSummary(TokenSummary summary)
    {
        _lastSummary = summary;
        var theme = ThemeService.GetTheme(_settings.Theme);

        if (!summary.DataPathExists)
        {
            SetStatusVisual(theme.Output);
            TotalTokensText.Text = "未配置";
            HitRateText.Text = "!";
            HitRateText.Foreground = ThemeService.Freeze(theme.Output);
        }
        else if (summary.TotalCalls == 0)
        {
            SetStatusVisual(theme.TextMuted);
            TotalTokensText.Text = "0";
            HitRateText.Text = "--";
            HitRateText.Foreground = ThemeService.Freeze(theme.TextMuted);
        }
        else
        {
            MediaColor statusColor = summary.WeightedCacheHitRate >= 0.70
                ? theme.Cache
                : summary.WeightedCacheHitRate >= 0.40
                    ? theme.Output
                    : theme.Warn;

            SetStatusVisual(statusColor);
            TotalTokensText.Text = TokenFormatter.FormatCompact(summary.TotalTokens);
            HitRateText.Text = TokenFormatter.FormatHitRate(summary.WeightedCacheHitRate, summary.TotalCalls, compact: true);
            HitRateText.Foreground = ThemeService.Freeze(statusColor);
        }

        if (IsLoaded && _settings.DockEdge == DockEdge.Right && !_isDragging)
        {
            UpdateLayout();
            double w = ActualWidth > 0 ? ActualWidth : 120;
            Rect wa = NativeWindowHelper.GetMonitorWorkingAreaDips(this, Left + w / 2.0, Top + 20);
            Left = wa.Right - w;
            _settings.WindowLeft = Left;
            ApplyEdgeAutoHideState(immediate: true);
        }

        _hoverCard.UpdateSummary(summary);
        if (_hoverCard.IsVisible)
            PositionHoverCard();
    }

    private void SetStatusVisual(MediaColor color)
    {
        StatusSpark.Fill = ThemeService.Freeze(color);
        StatusHalo.Background = ThemeService.Freeze(MediaColor.FromArgb(36, color.R, color.G, color.B));
    }

    public void RestoreOrDefaultPosition()
    {
        UpdateLayout();
        double w = ActualWidth > 0 ? ActualWidth : 120;
        double h = ActualHeight > 0 ? ActualHeight : 40;

        if (_settings.WindowLeft.HasValue && _settings.WindowTop.HasValue &&
            NativeWindowHelper.IsRectVisibleOnAnyScreen(this, _settings.WindowLeft.Value, _settings.WindowTop.Value, w, h))
        {
            Left = _settings.WindowLeft.Value;
            Top = _settings.WindowTop.Value;
            ClampAndDetectDock(saveSettings: false);
        }
        else
        {
            ResetToDefaultPosition();
        }
    }

    public void ResetToDefaultPosition()
    {
        UpdateLayout();
        double w = ActualWidth > 0 ? ActualWidth : 120;
        double h = ActualHeight > 0 ? ActualHeight : 40;
        Rect wa = NativeWindowHelper.GetPrimaryWorkingAreaDips(this);

        Left = wa.Right - w;
        Top = wa.Bottom - h - 72;
        _settings.DockEdge = DockEdge.Right;
        _settings.WindowLeft = Left;
        _settings.WindowTop = Top;
        SettingsChanged?.Invoke();
        ApplyDockGeometry();
        ApplyEdgeAutoHideState(immediate: true);
    }

    public void RefreshAutoHideState()
    {
        ApplyDockGeometry();
        ApplyEdgeAutoHideState();
    }

    private void ApplyDockGeometry()
    {
        if (_settings.DockEdge == DockEdge.Left)
        {
            Grid.SetColumn(SecondaryGroup, 0);
            Grid.SetColumn(PrimaryGroup, 1);

            SecondaryGroup.Children.Clear();
            SecondaryGroup.Children.Add(HitRateText);
            SecondaryGroup.Children.Add(SecondaryDivider);

            PillBorder.CornerRadius = new CornerRadius(0, 16, 16, 0);
            PillBorder.BorderThickness = new Thickness(0, 1, 1, 1);
        }
        else if (_settings.DockEdge == DockEdge.Right)
        {
            Grid.SetColumn(PrimaryGroup, 0);
            Grid.SetColumn(SecondaryGroup, 1);

            SecondaryGroup.Children.Clear();
            SecondaryGroup.Children.Add(SecondaryDivider);
            SecondaryGroup.Children.Add(HitRateText);

            PillBorder.CornerRadius = new CornerRadius(16, 0, 0, 16);
            PillBorder.BorderThickness = new Thickness(1, 1, 0, 1);
        }
        else
        {
            Grid.SetColumn(PrimaryGroup, 0);
            Grid.SetColumn(SecondaryGroup, 1);

            SecondaryGroup.Children.Clear();
            SecondaryGroup.Children.Add(SecondaryDivider);
            SecondaryGroup.Children.Add(HitRateText);

            PillBorder.CornerRadius = new CornerRadius(16);
            PillBorder.BorderThickness = new Thickness(1);
        }
    }

    private void ApplyEdgeAutoHideState(bool immediate = false)
    {
        UpdateLayout();

        double targetX = 0;
        double targetOpacity = 1.0;

        if (_settings.AutoHideEnabled &&
            _settings.DockEdge != DockEdge.None &&
            !_isPillHovered &&
            !_isCardHovered &&
            !_isDragging &&
            !_hoverCard.IsVisible)
        {
            double tuck = Math.Max(0, SecondaryGroup.ActualWidth + 2);
            targetX = _settings.DockEdge == DockEdge.Right ? tuck : -tuck;
            targetOpacity = 0.92;
        }

        PillBorder.Opacity = targetOpacity;
        AnimateSlide(targetX, immediate ? 0 : 180);
    }

    private void ScheduleEdgeAutoHide()
    {
        if (_settings.AutoHideEnabled && _settings.DockEdge != DockEdge.None)
        {
            _autoHideDockTimer.Stop();
            _autoHideDockTimer.Start();
        }
    }

    private void AnimateSlide(double toX, int durationMs)
    {
        if (durationMs <= 0)
        {
            SlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
            SlideTransform.X = toX;
            return;
        }

        var anim = new DoubleAnimation(toX, TimeSpan.FromMilliseconds(durationMs))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        SlideTransform.BeginAnimation(TranslateTransform.XProperty, anim);
    }

    private async void OuterClipGrid_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _isPillHovered = true;
        _hideCardTimer.Stop();
        _autoHideDockTimer.Stop();
        PillBorder.Opacity = 1.0;
        AnimateSlide(0, 150);

        if (_isDragging)
            return;

        PositionHoverCard();
        if (!_hoverCard.IsVisible)
            _hoverCard.Show();

        if (!_isRefreshingHover && HoverRefreshRequested is not null)
        {
            _isRefreshingHover = true;
            try
            {
                await HoverRefreshRequested.Invoke();
            }
            finally
            {
                _isRefreshingHover = false;
            }
        }
    }

    private void OuterClipGrid_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _isPillHovered = false;
        _hideCardTimer.Start();
    }

    private void OuterClipGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        _isDragging = true;
        _didMoveDuringDrag = false;
        _hideCardTimer.Stop();
        _autoHideDockTimer.Stop();
        _hoverCard.Hide();
        PillBorder.Opacity = 1.0;
        AnimateSlide(0, 0);

        _dragStartScreenDip = GetMouseScreenPositionDip();
        _dragStartWinLeft = Left;
        _dragStartWinTop = Top;
        OuterClipGrid.CaptureMouse();
    }

    private void OuterClipGrid_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragging)
            return;

        var current = GetMouseScreenPositionDip();
        double dx = current.X - _dragStartScreenDip.X;
        double dy = current.Y - _dragStartScreenDip.Y;

        if (!_didMoveDuringDrag && (Math.Abs(dx) >= DragThresholdPixels || Math.Abs(dy) >= DragThresholdPixels))
            _didMoveDuringDrag = true;

        if (_didMoveDuringDrag)
        {
            Left = _dragStartWinLeft + dx;
            Top = _dragStartWinTop + dy;
        }
    }

    private void OuterClipGrid_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        OuterClipGrid.ReleaseMouseCapture();

        if (_didMoveDuringDrag)
        {
            ClampAndDetectDock(saveSettings: true);
            ApplyDockGeometry();
        }
        else
        {
            _hoverCard.Hide();
            OpenDetailRequested?.Invoke();
        }
    }

    private void OuterClipGrid_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        _hoverCard.Hide();
        ContextMenuRequested?.Invoke();
        e.Handled = true;
    }

    private System.Windows.Point GetMouseScreenPositionDip()
    {
        var physicalPt = System.Windows.Forms.Control.MousePosition;
        var (scaleX, scaleY) = NativeWindowHelper.GetDpiScale(this);
        return new System.Windows.Point(physicalPt.X / scaleX, physicalPt.Y / scaleY);
    }

    private void ClampAndDetectDock(bool saveSettings)
    {
        UpdateLayout();
        double w = ActualWidth > 0 ? ActualWidth : 120;
        double h = ActualHeight > 0 ? ActualHeight : 40;

        Rect wa = NativeWindowHelper.GetMonitorWorkingAreaDips(this, Left + w / 2.0, Top + h / 2.0);

        double clampedTop = Math.Clamp(Top, wa.Top, Math.Max(wa.Top, wa.Bottom - h));
        double clampedLeft = Math.Clamp(Left, wa.Left, Math.Max(wa.Left, wa.Right - w));

        DockEdge edge = DockEdge.None;
        if (Math.Abs(clampedLeft - wa.Left) <= EdgeSnapThresholdDips)
        {
            clampedLeft = wa.Left;
            edge = DockEdge.Left;
        }
        else if (Math.Abs((wa.Right - w) - clampedLeft) <= EdgeSnapThresholdDips)
        {
            clampedLeft = wa.Right - w;
            edge = DockEdge.Right;
        }

        Left = clampedLeft;
        Top = clampedTop;
        _settings.WindowLeft = Left;
        _settings.WindowTop = Top;
        _settings.DockEdge = edge;

        if (saveSettings)
            SettingsChanged?.Invoke();
    }

    private void PositionHoverCard()
    {
        UpdateLayout();
        double w = ActualWidth > 0 ? ActualWidth : 120;
        double h = ActualHeight > 0 ? ActualHeight : 40;
        var pillRect = new Rect(Left, Top, w, h);
        var wa = NativeWindowHelper.GetMonitorWorkingAreaDips(this, Left + w / 2.0, Top + h / 2.0);
        _hoverCard.PositionNearPill(pillRect, wa);
    }
}
