namespace AntigravityTokenMonitor.Models;

public sealed class ModelPriceRule
{
    public string ModelPattern { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public decimal InputPricePerMillionUsd { get; set; }
    public decimal CacheReadPricePerMillionUsd { get; set; }
    public decimal OutputPricePerMillionUsd { get; set; }

    public ModelPriceRule Clone() => new()
    {
        ModelPattern = ModelPattern,
        DisplayName = DisplayName,
        InputPricePerMillionUsd = InputPricePerMillionUsd,
        CacheReadPricePerMillionUsd = CacheReadPricePerMillionUsd,
        OutputPricePerMillionUsd = OutputPricePerMillionUsd
    };
}

public sealed class PricingConfig
{
    public string CurrencySymbol { get; set; } = "¥";
    public decimal UsdToCnyRate { get; set; } = 6.70m;
    public decimal DefaultInputPricePerMillionUsd { get; set; } = 1.50m;
    public decimal DefaultCacheReadPricePerMillionUsd { get; set; } = 0.075m;
    public decimal DefaultOutputPricePerMillionUsd { get; set; } = 7.50m;
    public List<ModelPriceRule> Models { get; set; } = [];

    public static PricingConfig CreateDefault() => new()
    {
        CurrencySymbol = "¥",
        UsdToCnyRate = 6.70m,
        DefaultInputPricePerMillionUsd = 1.50m,
        DefaultCacheReadPricePerMillionUsd = 0.075m,
        DefaultOutputPricePerMillionUsd = 7.50m,
        Models =
        [
            new ModelPriceRule
            {
                ModelPattern = "gemini-4-hydrogen",
                DisplayName = "Gemini 4 Hydrogen",
                InputPricePerMillionUsd = 1.50m,
                CacheReadPricePerMillionUsd = 0.075m,
                OutputPricePerMillionUsd = 7.50m
            },
            new ModelPriceRule
            {
                ModelPattern = "gemini-4-neon",
                DisplayName = "Gemini 4 Neon",
                InputPricePerMillionUsd = 3.00m,
                CacheReadPricePerMillionUsd = 0.15m,
                OutputPricePerMillionUsd = 15.00m
            },
            new ModelPriceRule
            {
                ModelPattern = "gemini-4-carbon",
                DisplayName = "Gemini 4 Carbon",
                InputPricePerMillionUsd = 4.00m,
                CacheReadPricePerMillionUsd = 0.20m,
                OutputPricePerMillionUsd = 20.00m
            },
            new ModelPriceRule
            {
                ModelPattern = "gemini-4-argon",
                DisplayName = "Gemini 4 Argon (Carbon)",
                InputPricePerMillionUsd = 4.00m,
                CacheReadPricePerMillionUsd = 0.20m,
                OutputPricePerMillionUsd = 20.00m
            },
            new ModelPriceRule
            {
                ModelPattern = "gemini-3.8-flash",
                DisplayName = "Gemini 3.8 Flash",
                InputPricePerMillionUsd = 0.75m,
                CacheReadPricePerMillionUsd = 0.075m,
                OutputPricePerMillionUsd = 3.75m
            },
            new ModelPriceRule
            {
                ModelPattern = "gemini-3.7-flash",
                DisplayName = "Gemini 3.7 Flash",
                InputPricePerMillionUsd = 0.75m,
                CacheReadPricePerMillionUsd = 0.075m,
                OutputPricePerMillionUsd = 3.75m
            },
            new ModelPriceRule
            {
                ModelPattern = "gemini-3.1-pro",
                DisplayName = "Gemini 3.1 Pro",
                InputPricePerMillionUsd = 2.00m,
                CacheReadPricePerMillionUsd = 0.20m,
                OutputPricePerMillionUsd = 12.00m
            },
            new ModelPriceRule
            {
                ModelPattern = "flash-lite",
                DisplayName = "Flash Lite",
                InputPricePerMillionUsd = 0.30m,
                CacheReadPricePerMillionUsd = 0.03m,
                OutputPricePerMillionUsd = 1.50m
            }
        ]
    };

    public PricingConfig Clone() => new()
    {
        CurrencySymbol = CurrencySymbol,
        UsdToCnyRate = UsdToCnyRate,
        DefaultInputPricePerMillionUsd = DefaultInputPricePerMillionUsd,
        DefaultCacheReadPricePerMillionUsd = DefaultCacheReadPricePerMillionUsd,
        DefaultOutputPricePerMillionUsd = DefaultOutputPricePerMillionUsd,
        Models = Models.Select(m => m.Clone()).ToList()
    };
}

public readonly record struct CostBreakdown(
    decimal InputUsd,
    decimal CacheReadUsd,
    decimal OutputUsd,
    decimal CacheSavingsUsd,
    decimal UsdToCnyRate,
    string CurrencySymbol,
    string MatchedRuleName,
    bool UsedFallback)
{
    public decimal TotalUsd => InputUsd + CacheReadUsd + OutputUsd;
    public decimal TotalCny => TotalUsd * UsdToCnyRate;
    public decimal CacheSavingsCny => CacheSavingsUsd * UsdToCnyRate;
}
