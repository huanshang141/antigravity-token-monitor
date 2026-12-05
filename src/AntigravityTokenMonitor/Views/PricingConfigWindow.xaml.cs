using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using AntigravityTokenMonitor.Models;
using AntigravityTokenMonitor.Services;
using WpfButton = System.Windows.Controls.Button;

namespace AntigravityTokenMonitor.Views;

public partial class PricingConfigWindow : Window
{
    public sealed class EditablePriceRule
    {
        public string ModelPattern { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string InputPriceText { get; set; } = "0";
        public string CacheReadPriceText { get; set; } = "0";
        public string OutputPriceText { get; set; } = "0";
    }

    private readonly string _pricingFilePath;
    private readonly ObservableCollection<EditablePriceRule> _rules = [];

    public PricingConfig? ResultConfig { get; private set; }

    public PricingConfigWindow(PricingConfig currentConfig, string pricingFilePath, ThemeId themeId)
    {
        _pricingFilePath = pricingFilePath;
        InitializeComponent();

        PricingFilePathText.Text = pricingFilePath;
        PricingFilePathText.ToolTip = pricingFilePath;
        RulesListControl.ItemsSource = _rules;

        LoadIntoUi(currentConfig);
        SourceInitialized += (_, _) =>
        {
            var theme = ThemeService.GetTheme(themeId);
            NativeWindowHelper.ApplyDwmWindowStyling(this, theme.IsDark, ThemeService.GetDwmBorderColorRef(themeId));
        };
    }

    private void LoadIntoUi(PricingConfig config)
    {
        CurrencySymbolBox.Text = string.IsNullOrWhiteSpace(config.CurrencySymbol) ? "¥" : config.CurrencySymbol;
        ExchangeRateBox.Text = config.UsdToCnyRate.ToString("0.####", CultureInfo.InvariantCulture);
        DefaultInBox.Text = config.DefaultInputPricePerMillionUsd.ToString("0.####", CultureInfo.InvariantCulture);
        DefaultCacheBox.Text = config.DefaultCacheReadPricePerMillionUsd.ToString("0.####", CultureInfo.InvariantCulture);
        DefaultOutBox.Text = config.DefaultOutputPricePerMillionUsd.ToString("0.####", CultureInfo.InvariantCulture);

        _rules.Clear();
        foreach (var m in config.Models)
        {
            _rules.Add(new EditablePriceRule
            {
                ModelPattern = m.ModelPattern,
                DisplayName = m.DisplayName,
                InputPriceText = m.InputPricePerMillionUsd.ToString("0.####", CultureInfo.InvariantCulture),
                CacheReadPriceText = m.CacheReadPricePerMillionUsd.ToString("0.####", CultureInfo.InvariantCulture),
                OutputPriceText = m.OutputPricePerMillionUsd.ToString("0.####", CultureInfo.InvariantCulture)
            });
        }

        ErrorText.Visibility = Visibility.Collapsed;
    }

    private void AddRule_Click(object sender, RoutedEventArgs e)
    {
        _rules.Add(new EditablePriceRule
        {
            ModelPattern = "gemini-4-",
            DisplayName = "新模型",
            InputPriceText = "1.50",
            CacheReadPriceText = "0.075",
            OutputPriceText = "7.50"
        });
    }

    private void DeleteRule_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton btn && btn.Tag is EditablePriceRule rule)
            _rules.Remove(rule);
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        LoadIntoUi(PricingConfig.CreateDefault());
    }

    private void OpenConfigFile_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(_pricingFilePath))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _pricingFilePath,
                UseShellExecute = true
            });
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParsePositiveDecimal(ExchangeRateBox.Text, out decimal rate) || rate <= 0)
        {
            ShowError("USD → CNY 汇率必须为大于 0 的数字。");
            return;
        }

        if (!TryParseNonNegativeDecimal(DefaultInBox.Text, out decimal defIn) ||
            !TryParseNonNegativeDecimal(DefaultCacheBox.Text, out decimal defCache) ||
            !TryParseNonNegativeDecimal(DefaultOutBox.Text, out decimal defOut))
        {
            ShowError("默认费率必须为大于等于 0 的数字。");
            return;
        }

        var parsedModels = new List<ModelPriceRule>(_rules.Count);
        for (int i = 0; i < _rules.Count; i++)
        {
            var r = _rules[i];
            string pattern = r.ModelPattern.Trim();
            if (string.IsNullOrWhiteSpace(pattern))
            {
                ShowError($"第 {i + 1} 行“模型匹配前缀 / ID”不能为空。");
                return;
            }

            if (!TryParseNonNegativeDecimal(r.InputPriceText, out decimal pIn) ||
                !TryParseNonNegativeDecimal(r.CacheReadPriceText, out decimal pCache) ||
                !TryParseNonNegativeDecimal(r.OutputPriceText, out decimal pOut))
            {
                ShowError($"模型 “{pattern}” 的价格必须为大于等于 0 的数字。");
                return;
            }

            parsedModels.Add(new ModelPriceRule
            {
                ModelPattern = pattern,
                DisplayName = string.IsNullOrWhiteSpace(r.DisplayName) ? pattern : r.DisplayName.Trim(),
                InputPricePerMillionUsd = pIn,
                CacheReadPricePerMillionUsd = pCache,
                OutputPricePerMillionUsd = pOut
            });
        }

        string sym = string.IsNullOrWhiteSpace(CurrencySymbolBox.Text) ? "¥" : CurrencySymbolBox.Text.Trim();
        ResultConfig = new PricingConfig
        {
            CurrencySymbol = sym,
            UsdToCnyRate = rate,
            DefaultInputPricePerMillionUsd = defIn,
            DefaultCacheReadPricePerMillionUsd = defCache,
            DefaultOutputPricePerMillionUsd = defOut,
            Models = parsedModels
        };

        DialogResult = true;
        Close();
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private static bool TryParseNonNegativeDecimal(string? text, out decimal value)
        => decimal.TryParse(text?.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value >= 0m;

    private static bool TryParsePositiveDecimal(string? text, out decimal value)
        => decimal.TryParse(text?.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value > 0m;
}
