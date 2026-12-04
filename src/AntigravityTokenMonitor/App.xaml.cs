using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using AntigravityTokenMonitor.Models;
using AntigravityTokenMonitor.Services;
using AntigravityTokenMonitor.Views;

namespace AntigravityTokenMonitor;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Local\AntigravityTokenMonitor_SingleInstance_v1";

    private Mutex? _instanceMutex;
    private SettingsService? _settingsService;
    private AppSettings? _settings;
    private TokenLogIndexService? _indexService;
    private TrayIconService? _trayService;
    private TrayMenuWindow? _trayMenu;
    private HoverCardWindow? _hoverCard;
    private FloatingPillWindow? _pillWindow;
    private DetailWindow? _detailWindow;
    private DispatcherTimer? _autoRefreshTimer;
    private TokenSummary? _latestFiveHourSummary;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _instanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _settingsService = new SettingsService();
        _settings = _settingsService.Load();
        _settings.AutoStartEnabled = AutoStartService.IsEnabled();
        ThemeService.ApplyTheme(_settings.Theme);

        string effectivePath = SettingsService.ResolveEffectiveDataPath(_settings.CustomDataPath);
        _indexService = new TokenLogIndexService(effectivePath);

        _hoverCard = new HoverCardWindow(_settings.Theme);
        _hoverCard.OpenDetailRequested += OpenOrActivateDetailWindow;

        _trayMenu = new TrayMenuWindow();
        _trayMenu.OpenDetailRequested += OpenOrActivateDetailWindow;
        _trayMenu.RefreshRequested += async () => await RefreshAndUpdateUiAsync();
        _trayMenu.ConfigurePathRequested += PromptConfigureDataPath;
        _trayMenu.ThemeSelected += OnThemeChanged;
        _trayMenu.AutoHideToggled += enabled =>
        {
            _settings.AutoHideEnabled = enabled;
            OnSettingsChanged();
        };
        _trayMenu.TopmostToggled += enabled =>
        {
            _settings.Topmost = enabled;
            OnSettingsChanged();
        };
        _trayMenu.AutoStartToggled += OnAutoStartToggled;
        _trayMenu.ResetPositionRequested += () => _pillWindow?.ResetToDefaultPosition();
        _trayMenu.ExitRequested += ExitApplication;

        _pillWindow = new FloatingPillWindow(_settings, _hoverCard);
        _pillWindow.OpenDetailRequested += OpenOrActivateDetailWindow;
        _pillWindow.HoverRefreshRequested += RefreshAndUpdateUiAsync;
        _pillWindow.ContextMenuRequested += ShowTrayMenuAtCursor;
        _pillWindow.SettingsChanged += OnSettingsChanged;

        _trayService = new TrayIconService();
        _trayService.OpenDetailRequested += OpenOrActivateDetailWindow;
        _trayService.ContextMenuRequested += () => Dispatcher.Invoke(ShowTrayMenuAtCursor);

        _pillWindow.Show();

        await RefreshAndUpdateUiAsync();

        int intervalSec = Math.Clamp(_settings.AutoRefreshSeconds, 10, 3600);
        _autoRefreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(intervalSec)
        };
        _autoRefreshTimer.Tick += async (_, _) => await RefreshAndUpdateUiAsync();
        _autoRefreshTimer.Start();
    }

    private void ShowTrayMenuAtCursor()
    {
        if (_trayMenu is null || _settings is null)
            return;

        _trayMenu.ShowAtCursor(_settings, _latestFiveHourSummary);
    }

    private async Task RefreshAndUpdateUiAsync()
    {
        if (_indexService is null || _pillWindow is null || _trayService is null)
            return;

        double elapsedMs = await Task.Run(() => _indexService.RefreshIncremental());
        TokenSummary fiveHourSummary = _indexService.GetSummary(TimeRange.FiveHours, elapsedMs);
        _latestFiveHourSummary = fiveHourSummary;

        _pillWindow.UpdateSummary(fiveHourSummary);
        _trayService.UpdateSummary(fiveHourSummary);

        if (_trayMenu is not null && _trayMenu.IsVisible && _settings is not null)
            _trayMenu.SyncState(_settings, _latestFiveHourSummary);

        if (_detailWindow is not null && _detailWindow.IsVisible)
        {
            TokenSummary detailSummary = _detailWindow.SelectedRange == TimeRange.FiveHours
                ? fiveHourSummary
                : _indexService.GetSummary(_detailWindow.SelectedRange, elapsedMs);
            _detailWindow.UpdateSummary(detailSummary);
        }
    }

    private void OpenOrActivateDetailWindow()
    {
        if (_settings is null || _indexService is null)
            return;

        if (_detailWindow is null)
        {
            _detailWindow = new DetailWindow(_settings);
            _detailWindow.RangeChanged += range =>
            {
                if (_indexService is not null)
                    _detailWindow.UpdateSummary(_indexService.GetSummary(range));
            };
            _detailWindow.RefreshRequested += async () => await RefreshAndUpdateUiAsync();
            _detailWindow.DataPathChangeRequested += async newPath => await UpdateDataPathAsync(newPath);
            _detailWindow.SettingsChanged += OnSettingsChanged;
            _detailWindow.AutoStartToggled += OnAutoStartToggled;
            _detailWindow.ThemeSelected += OnThemeChanged;
            _detailWindow.ResetPositionRequested += () => _pillWindow?.ResetToDefaultPosition();
        }

        _detailWindow.SyncSettingsUi();
        _detailWindow.UpdateSummary(_indexService.GetSummary(_detailWindow.SelectedRange));
        _detailWindow.Show();
        if (_detailWindow.WindowState == WindowState.Minimized)
            _detailWindow.WindowState = WindowState.Normal;
        _detailWindow.Activate();
    }

    private async void PromptConfigureDataPath()
    {
        if (_indexService is null)
            return;

        string currentPath = _indexService.DataPath;
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择 Antigravity 的 brain 数据目录（或 .gemini\\antigravity 目录）",
            UseDescriptionForTitle = true,
            InitialDirectory = Directory.Exists(currentPath)
                ? currentPath
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
            await UpdateDataPathAsync(dialog.SelectedPath);
    }

    private async Task UpdateDataPathAsync(string? customPath)
    {
        if (_settings is null || _settingsService is null || _indexService is null)
            return;

        _settings.CustomDataPath = string.IsNullOrWhiteSpace(customPath) ? null : customPath.Trim();
        _settingsService.Save(_settings);

        string resolved = SettingsService.ResolveEffectiveDataPath(_settings.CustomDataPath);
        _indexService.SetDataPath(resolved);
        await RefreshAndUpdateUiAsync();
    }

    private void OnAutoStartToggled(bool enabled)
    {
        if (_settings is null)
            return;

        AutoStartService.SetEnabled(enabled);
        _settings.AutoStartEnabled = AutoStartService.IsEnabled();
        OnSettingsChanged();
    }

    private void OnThemeChanged(ThemeId themeId)
    {
        if (_settings is null || _settingsService is null)
            return;

        _settings.Theme = themeId;
        _settingsService.Save(_settings);

        ThemeService.ApplyTheme(themeId);
        _pillWindow?.RefreshTheme(themeId);
        _hoverCard?.RefreshTheme(themeId);
        _detailWindow?.RefreshTheme(themeId);
        _trayMenu?.SyncState(_settings, _latestFiveHourSummary);
    }

    private void OnSettingsChanged()
    {
        if (_settings is null || _settingsService is null)
            return;

        _settingsService.Save(_settings);
        _pillWindow?.SyncSettingsState();
        _pillWindow?.RefreshAutoHideState();
        _detailWindow?.SyncSettingsUi();
        _trayMenu?.SyncState(_settings, _latestFiveHourSummary);
    }

    private void ExitApplication()
    {
        _autoRefreshTimer?.Stop();
        _trayMenu?.AllowShutdown();
        _trayMenu?.Close();
        _detailWindow?.AllowShutdown();
        _detailWindow?.Close();
        _hoverCard?.Close();
        _pillWindow?.Close();
        _trayService?.Dispose();

        if (_instanceMutex is not null)
        {
            try { _instanceMutex.ReleaseMutex(); } catch { }
            _instanceMutex.Dispose();
        }

        Shutdown();
    }
}
