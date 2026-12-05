using System.Globalization;
using AntigravityTokenMonitor.Models;

namespace AntigravityTokenMonitor.Helpers;

public static class TokenFormatter
{
    public static string FormatCompact(long tokens)
    {
        if (tokens < 0) tokens = 0;

        if (tokens >= 1_000_000_000)
        {
            double b = tokens / 1_000_000_000.0;
            return b >= 100
                ? string.Create(CultureInfo.InvariantCulture, $"{b:0.0}B")
                : string.Create(CultureInfo.InvariantCulture, $"{b:0.00}B");
        }

        if (tokens >= 1_000_000)
        {
            double m = tokens / 1_000_000.0;
            return m >= 100
                ? string.Create(CultureInfo.InvariantCulture, $"{m:0.0}M")
                : string.Create(CultureInfo.InvariantCulture, $"{m:0.00}M");
        }

        if (tokens >= 1_000)
        {
            double k = tokens / 1_000.0;
            return string.Create(CultureInfo.InvariantCulture, $"{k:0.0}K");
        }

        return tokens.ToString(CultureInfo.InvariantCulture);
    }

    public static string FormatExact(long tokens)
        => tokens.ToString("N0", CultureInfo.InvariantCulture);

    public static string FormatHitRate(double rate, int totalCalls, bool compact = false)
    {
        if (totalCalls <= 0)
            return "--";

        double pct = Math.Clamp(rate * 100.0, 0.0, 100.0);
        return compact
            ? string.Create(CultureInfo.InvariantCulture, $"{Math.Round(pct):0}%")
            : string.Create(CultureInfo.InvariantCulture, $"{pct:0.0}%");
    }

    public static string ShortModelName(string model)
    {
        if (string.IsNullOrWhiteSpace(model))
            return "unknown";

        if (model.StartsWith("gemini-4-", StringComparison.OrdinalIgnoreCase))
            return model["gemini-4-".Length..];

        if (model.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase))
            return model["gemini-".Length..];

        return model;
    }

    public static string FormatCurrency(decimal amount, string symbol = "¥", bool compact = false)
    {
        if (amount <= 0m)
            return $"{symbol}0.00";

        if (amount < 0.001m)
            return $"<{symbol}0.001";

        if (amount < 0.01m)
            return string.Create(CultureInfo.InvariantCulture, $"{symbol}{amount:0.000}");

        if (compact && amount >= 10_000m)
            return string.Create(CultureInfo.InvariantCulture, $"{symbol}{amount / 10_000m:0.00}万");

        if (amount >= 1_000m)
            return string.Create(CultureInfo.InvariantCulture, $"{symbol}{amount:N2}");

        return string.Create(CultureInfo.InvariantCulture, $"{symbol}{amount:0.00}");
    }

    public static string FormatUsd(decimal amount) => FormatCurrency(amount, "$", compact: false);

    public static string ShortSourceBadge(DataSourceKind kind, string? sourceName = null) => kind switch
    {
        DataSourceKind.Windows => "Win",
        DataSourceKind.Wsl => "WSL",
        _ => string.IsNullOrWhiteSpace(sourceName) ? "自定义" : sourceName
    };

    public static string SourceModeDisplayName(SourceCalculationMode mode) => mode switch
    {
        SourceCalculationMode.Combined => "叠加合并",
        SourceCalculationMode.SplitBySource => "分开统计",
        SourceCalculationMode.WindowsOnly => "仅 Windows",
        SourceCalculationMode.WslOnly => "仅 WSL",
        _ => "叠加合并"
    };
}
