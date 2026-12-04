using System.Globalization;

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
}
