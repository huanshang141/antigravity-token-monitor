using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using AntigravityTokenMonitor.Models;
using AntigravityTokenMonitor.Services;
using WpfButton = System.Windows.Controls.Button;

namespace AntigravityTokenMonitor.Views;

public partial class DataSourceConfigWindow : Window
{
    public sealed class EditableDataSource
    {
        public required string Id { get; init; }
        public string Name { get; set; } = string.Empty;
        public DataSourceKind Kind { get; set; } = DataSourceKind.Wsl;
        public string Path { get; set; } = string.Empty;
        public bool Enabled { get; set; } = true;
        public string KindLabel => Kind switch
        {
            DataSourceKind.Wsl => "WSL",
            DataSourceKind.Windows => "Win",
            _ => "自定义"
        };
    }

    private readonly ObservableCollection<EditableDataSource> _extraSources = [];
    private readonly ThemeId _themeId;

    public bool ResultWindowsEnabled { get; private set; }
    public string? ResultWindowsCustomPath { get; private set; }
    public SourceCalculationMode ResultSourceMode { get; private set; }
    public List<TokenSourceConfig> ResultExtraSources { get; private set; } = [];

    public DataSourceConfigWindow(AppSettings settings)
    {
        _themeId = settings.Theme;
        InitializeComponent();

        ExtraSourcesControl.ItemsSource = _extraSources;

        WinEnabledCheck.IsChecked = settings.WindowsSourceEnabled;
        WinPathBox.Text = settings.CustomDataPath ?? string.Empty;

        switch (settings.SourceMode)
        {
            case SourceCalculationMode.SplitBySource:
                ModeSplitRadio.IsChecked = true;
                break;
            case SourceCalculationMode.WindowsOnly:
                ModeWinRadio.IsChecked = true;
                break;
            case SourceCalculationMode.WslOnly:
                ModeWslRadio.IsChecked = true;
                break;
            default:
                ModeCombinedRadio.IsChecked = true;
                break;
        }

        foreach (var src in settings.ExtraSources)
        {
            _extraSources.Add(new EditableDataSource
            {
                Id = string.IsNullOrWhiteSpace(src.Id) ? Guid.NewGuid().ToString("N") : src.Id,
                Name = src.Name,
                Kind = src.Kind,
                Path = src.Path,
                Enabled = src.Enabled
            });
        }

        UpdateWinStatusLabel();
        UpdateExtraEmptyHint();

        SourceInitialized += (_, _) =>
        {
            var theme = ThemeService.GetTheme(_themeId);
            NativeWindowHelper.ApplyDwmWindowStyling(this, theme.IsDark, ThemeService.GetDwmBorderColorRef(_themeId));
        };
    }

    private void UpdateWinStatusLabel()
    {
        string resolved = SettingsService.ResolveEffectiveDataPath(WinPathBox.Text);
        bool exists = Directory.Exists(resolved);
        var theme = ThemeService.GetTheme(_themeId);
        WinStatusText.Text = exists ? "有效" : "未找到";
        WinStatusText.Foreground = exists ? ThemeService.Freeze(theme.Cache) : ThemeService.Freeze(theme.Output);
        WinStatusText.ToolTip = resolved;
    }

    private void UpdateExtraEmptyHint()
    {
        EmptyExtraText.Visibility = _extraSources.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void WinPathBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateWinStatusLabel();

    private void BrowseWinPath_Click(object sender, RoutedEventArgs e)
    {
        string current = SettingsService.ResolveEffectiveDataPath(WinPathBox.Text);
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择 Windows 本机 Antigravity 的 brain（或 .gemini）目录",
            UseDescriptionForTitle = true,
            InitialDirectory = Directory.Exists(current)
                ? current
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
            WinPathBox.Text = dialog.SelectedPath;
    }

    private void ResetWinPath_Click(object sender, RoutedEventArgs e) => WinPathBox.Text = string.Empty;

    private async void DiscoverWsl_Click(object sender, RoutedEventArgs e)
    {
        DiscoverWslBtn.IsEnabled = false;
        StatusNoticeText.Text = "正在扫描本机 WSL 发行版...";

        try
        {
            List<TokenSourceConfig> discovered = await Task.Run(WslDiscoveryService.DiscoverWslSources);
            var existingPaths = new HashSet<string>(
                _extraSources
                    .Where(x => !string.IsNullOrWhiteSpace(x.Path))
                    .Select(x => SettingsService.ResolveEffectiveDataPath(x.Path)),
                StringComparer.OrdinalIgnoreCase);

            int added = 0;
            foreach (var src in discovered)
            {
                string resolved = SettingsService.ResolveEffectiveDataPath(src.Path);
                if (!existingPaths.Add(resolved))
                    continue;

                _extraSources.Add(new EditableDataSource
                {
                    Id = src.Id,
                    Name = src.Name,
                    Kind = src.Kind,
                    Path = src.Path,
                    Enabled = src.Enabled
                });
                added++;
            }

            UpdateExtraEmptyHint();
            StatusNoticeText.Text = discovered.Count == 0
                ? "未在 \\\\wsl.localhost 中发现包含 .gemini 记录的 WSL 发行版。"
                : added > 0
                    ? $"已新增 {added} 个 WSL 数据源（共发现 {discovered.Count} 个）。"
                    : $"已存在全部 {discovered.Count} 个已发现的 WSL 数据源。";
        }
        finally
        {
            DiscoverWslBtn.IsEnabled = true;
        }
    }

    private void AddCustomSource_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择 WSL 或其他目录（如 \\\\wsl.localhost\\Ubuntu-24.04\\home\\user\\.gemini）",
            UseDescriptionForTitle = true
        };

        string selectedPath = string.Empty;
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
            selectedPath = dialog.SelectedPath;
        else
            return;

        bool isWsl = selectedPath.Contains("wsl.localhost", StringComparison.OrdinalIgnoreCase) ||
                     selectedPath.Contains("wsl$", StringComparison.OrdinalIgnoreCase);

        _extraSources.Add(new EditableDataSource
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = isWsl ? "WSL 数据源" : "自定义目录",
            Kind = isWsl ? DataSourceKind.Wsl : DataSourceKind.Custom,
            Path = selectedPath,
            Enabled = true
        });
        UpdateExtraEmptyHint();
    }

    private void BrowseExtra_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton btn || btn.Tag is not EditableDataSource item)
            return;

        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择数据源目录（brain 或 .gemini）",
            UseDescriptionForTitle = true,
            InitialDirectory = Directory.Exists(item.Path) ? item.Path : string.Empty
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
        {
            item.Path = dialog.SelectedPath;
            ExtraSourcesControl.Items.Refresh();
        }
    }

    private void DeleteExtra_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton btn && btn.Tag is EditableDataSource item)
        {
            _extraSources.Remove(item);
            UpdateExtraEmptyHint();
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ResultWindowsEnabled = WinEnabledCheck.IsChecked == true;
        ResultWindowsCustomPath = string.IsNullOrWhiteSpace(WinPathBox.Text) ? null : WinPathBox.Text.Trim();
        ResultSourceMode = ModeSplitRadio.IsChecked == true ? SourceCalculationMode.SplitBySource
            : ModeWinRadio.IsChecked == true ? SourceCalculationMode.WindowsOnly
            : ModeWslRadio.IsChecked == true ? SourceCalculationMode.WslOnly
            : SourceCalculationMode.Combined;

        ResultExtraSources = _extraSources
            .Where(s => !string.IsNullOrWhiteSpace(s.Path))
            .Select(s => new TokenSourceConfig
            {
                Id = s.Id,
                Name = string.IsNullOrWhiteSpace(s.Name) ? s.Path.Trim() : s.Name.Trim(),
                Kind = s.Kind,
                Path = s.Path.Trim(),
                Enabled = s.Enabled
            })
            .ToList();

        DialogResult = true;
        Close();
    }
}
