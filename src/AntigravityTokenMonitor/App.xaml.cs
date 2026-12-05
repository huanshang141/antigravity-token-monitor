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
    private PricingService? _pricingService;
    private AppSettings? _settings;
    private TokenLogIndexService? _indexService;
    private TrayIconService? _trayService;
    private TrayMenuWindow? _trayMenu;
    private HoverCardWindow? _hoverCard;
    private FloatingPillWindow? _pillWindow;
    private DetailWindow? _detailWindow;
    private DispatcherTimer? _autoRefreshTimer;
    private TokenSummary? _latestFiveHourSummary;
    private double _lastRefreshElapsedMs;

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

        _pricingService = new PricingService();
        _pricingService.Load();

        var initialSources = SettingsService.BuildSourceDescriptors(_settings);
        _indexService = new TokenLogIndexService(initialSources);

        _hoverCard = new HoverCardWindow(_settings.Theme);
        _hoverCard.OpenDetailRequested += OpenOrActivateDetailWindow;

        _trayMenu = new TrayMenuWindow();
        _trayMenu.OpenDetailRequested += OpenOrActivateDetailWindow;
        _trayMenu.RefreshRequested += async () => await RefreshAndUpdateUiAsync();
        _trayMenu.ConfigureSourcesRequested += OpenDataSourcesDialog;
        _trayMenu.ConfigurePricingRequested += OpenPricingConfigDialog;
        _trayMenu.SourceModeSelected += OnSourceModeChanged;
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

        if (!_settings.WslInitialDiscoveryDone)
        {
            List<TokenSourceConfig> discovered = await Task.Run(WslDiscoveryService.DiscoverWslSources);
            MergeDiscoveredWslSources(_settings, discovered);
            _settings.WslInitialDiscoveryDone = true;
            _settingsService.Save(_settings);
            _indexService.SetSources(SettingsService.BuildSourceDescriptors(_settings));
        }

        await RefreshAndUpdateUiAsync();

        int intervalSec = Math.Clamp(_settings.AutoRefreshSeconds, 10, 3600);
        _autoRefreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(intervalSec)
        };
        _autoRefreshTimer.Tick += async (_, _) => await RefreshAndUpdateUiAsync();
        _autoRefreshTimer.Start();
    }

    private static void MergeDiscoveredWslSources(AppSettings settings, List<TokenSourceConfig> discovered)
    {
        if (discovered.Count == 0)
            return;

        var existingPaths = new HashSet<string>(
            settings.ExtraSources
                .Where(s => !string.IsNullOrWhiteSpace(s.Path))
                .Select(s => SettingsService.ResolveEffectiveDataPath(s.Path)),
            StringComparer.OrdinalIgnoreCase);

        foreach (var src in discovered)
        {
            string resolved = SettingsService.ResolveEffectiveDataPath(src.Path);
            if (existingPaths.Add(resolved))
                settings.ExtraSources.Add(src);
        }
    }

    private void ShowTrayMenuAtCursor()
    {
        if (_trayMenu is null || _settings is null)
            return;

        _trayMenu.ShowAtCursor(_settings, _latestFiveHourSummary);
    }

    private async Task RefreshAndUpdateUiAsync()
    {
        if (_indexService is null || _pillWindow is null || _trayService is null || _settings is null || _pricingService is null)
            return;

        _pricingService.ReloadIfChanged();
        double elapsedMs = await Task.Run(() => _indexService.RefreshIncremental());
        _lastRefreshElapsedMs = elapsedMs;
        RecomputeAndPushSummaries(elapsedMs);
    }

    private void RecomputeAndPushSummaries(double? overrideElapsedMs = null)
    {
        if (_indexService is null || _pillWindow is null || _trayService is null || _settings is null || _pricingService is null)
            return;

        double ms = overrideElapsedMs ?? _lastRefreshElapsedMs;
        PricingConfig pricing = _pricingService.Current;

        TokenSummary fiveHourSummary = _indexService.GetSummary(TimeRange.FiveHours, _settings.SourceMode, pricing, ms);
        _latestFiveHourSummary = fiveHourSummary;

        _pillWindow.UpdateSummary(fiveHourSummary);
        _trayService.UpdateSummary(fiveHourSummary);

        if (_trayMenu is not null && _trayMenu.IsVisible)
            _trayMenu.SyncState(_settings, _latestFiveHourSummary);

        if (_detailWindow is not null && _detailWindow.IsVisible)
        {
            TokenSummary detailSummary = _detailWindow.SelectedRange == TimeRange.FiveHours
                ? fiveHourSummary
                : _indexService.GetSummary(_detailWindow.SelectedRange, _settings.SourceMode, pricing, ms);
            _detailWindow.UpdateSummary(detailSummary);
        }
    }

    private void OpenOrActivateDetailWindow()
    {
        if (_settings is null || _indexService is null || _pricingService is null)
            return;

        if (_detailWindow is null)
        {
            _detailWindow = new DetailWindow(_settings);
            _detailWindow.RangeChanged += range =>
            {
                if (_indexService is not null && _settings is not null && _pricingService is not null)
                    _detailWindow.UpdateSummary(_indexService.GetSummary(range, _settings.SourceMode, _pricingService.Current, _lastRefreshElapsedMs));
            };
            _detailWindow.RefreshRequested += async () => await RefreshAndUpdateUiAsync();
            _detailWindow.SourceModeChanged += OnSourceModeChanged;
            _detailWindow.OpenDataSourcesRequested += OpenDataSourcesDialog;
            _detailWindow.OpenPricingConfigRequested += OpenPricingConfigDialog;
            _detailWindow.SettingsChanged += OnSettingsChanged;
            _detailWindow.AutoStartToggled += OnAutoStartToggled;
            _detailWindow.ThemeSelected += OnThemeChanged;
            _detailWindow.ResetPositionRequested += () => _pillWindow?.ResetToDefaultPosition();
        }

        _detailWindow.SyncSettingsUi();
        _detailWindow.UpdateSummary(_indexService.GetSummary(_detailWindow.SelectedRange, _settings.SourceMode, _pricingService.Current, _lastRefreshElapsedMs));
        _detailWindow.Show();
        if (_detailWindow.WindowState == WindowState.Minimized)
            _detailWindow.WindowState = WindowState.Normal;
        _detailWindow.Activate();
    }

    private async void OpenDataSourcesDialog()
    {
        if (_settings is null || _settingsService is null || _indexService is null)
            return;

        var dlg = new DataSourceConfigWindow(_settings);
        if (_detailWindow is not null && _detailWindow.IsVisible)
            dlg.Owner = _detailWindow;

        if (dlg.ShowDialog() == true)
        {
            _settings.WindowsSourceEnabled = dlg.ResultWindowsEnabled;
            _settings.CustomDataPath = dlg.ResultWindowsCustomPath;
            _settings.SourceMode = dlg.ResultSourceMode;
            _settings.ExtraSources = dlg.ResultExtraSources;
            _settingsService.Save(_settings);

            _indexService.SetSources(SettingsService.BuildSourceDescriptors(_settings));
            _detailWindow?.SyncSettingsUi();
            _trayMenu?.SyncState(_settings, _latestFiveHourSummary);
            await RefreshAndUpdateUiAsync();
        }
    }

    private void OpenPricingConfigDialog()
    {
        if (_settings is null || _pricingService is null)
            return;

        var dlg = new PricingConfigWindow(_pricingService.Current.Clone(), _pricingService.PricingFilePath, _settings.Theme);
        if (_detailWindow is not null && _detailWindow.IsVisible)
            dlg.Owner = _detailWindow;

        if (dlg.ShowDialog() == true && dlg.ResultConfig is not null)
        {
            _pricingService.Save(dlg.ResultConfig);
            RecomputeAndPushSummaries();
        }
    }

    private void OnSourceModeChanged(SourceCalculationMode mode)
    {
        if (_settings is null || _settingsService is null)
            return;

        if (_settings.SourceMode == mode)
            return;

        _settings.SourceMode = mode;
        _settingsService.Save(_settings);
        _detailWindow?.SyncSettingsUi();
        RecomputeAndPushSummaries();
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
