namespace AntigravityTokenMonitor.Models;

public sealed class SourceTokenSummary
{
    public required string SourceId { get; init; }
    public required string SourceName { get; init; }
    public required DataSourceKind Kind { get; init; }
    public required string ResolvedPath { get; init; }
    public required bool PathExists { get; init; }
    public required int ActiveSessionCount { get; init; }
    public required int CallCount { get; init; }
    public required long InputTokens { get; init; }
    public required long CacheReadTokens { get; init; }
    public required long OutputTokens { get; init; }
    public long TotalInputTokens => InputTokens + CacheReadTokens;
    public long TotalTokens => InputTokens + CacheReadTokens + OutputTokens;
    public double WeightedCacheHitRate => TotalInputTokens > 0 ? (double)CacheReadTokens / TotalInputTokens : 0.0;
    public decimal EstimatedCostUsd { get; init; }
    public decimal EstimatedCostCny { get; init; }
    public decimal CacheSavingsCny { get; init; }
}

public sealed class ModelTokenSummary
{
    public required string Model { get; init; }
    public required string DisplayName { get; init; }
    public required int CallCount { get; init; }
    public required long InputTokens { get; init; }
    public required long CacheReadTokens { get; init; }
    public required long OutputTokens { get; init; }
    public long TotalInputTokens => InputTokens + CacheReadTokens;
    public long TotalTokens => InputTokens + CacheReadTokens + OutputTokens;
    public double CacheHitRate => TotalInputTokens > 0 ? (double)CacheReadTokens / TotalInputTokens : 0.0;
    public double ShareOfTotal { get; init; }
    public string? SourceId { get; init; }
    public string? SourceName { get; init; }
    public DataSourceKind? SourceKind { get; init; }
    public decimal EstimatedCostUsd { get; init; }
    public decimal EstimatedCostCny { get; init; }
    public decimal CacheSavingsCny { get; init; }
    public string MatchedPriceRule { get; init; } = string.Empty;
    public bool UsedFallbackPrice { get; init; }
}

public sealed class TokenSummary
{
    public required TimeRange Range { get; init; }
    public required DateTimeOffset ComputedAt { get; init; }
    public required double RefreshElapsedMs { get; init; }
    public required int TotalCalls { get; init; }
    public required int ActiveSessionCount { get; init; }
    public required long InputTokens { get; init; }
    public required long CacheReadTokens { get; init; }
    public required long OutputTokens { get; init; }
    public long TotalInputTokens => InputTokens + CacheReadTokens;
    public long TotalTokens => InputTokens + CacheReadTokens + OutputTokens;
    public double WeightedCacheHitRate => TotalInputTokens > 0 ? (double)CacheReadTokens / TotalInputTokens : 0.0;
    public double CacheShare => TotalTokens > 0 ? (double)CacheReadTokens / TotalTokens : 0.0;
    public double UncachedInputShare => TotalTokens > 0 ? (double)InputTokens / TotalTokens : 0.0;
    public double OutputShare => TotalTokens > 0 ? (double)OutputTokens / TotalTokens : 0.0;
    public required IReadOnlyList<ModelTokenSummary> Models { get; init; }
    public required string ResolvedDataPath { get; init; }
    public required bool DataPathExists { get; init; }
    public SourceCalculationMode SourceMode { get; init; } = SourceCalculationMode.Combined;
    public string CurrencySymbol { get; init; } = "¥";
    public decimal UsdToCnyRate { get; init; } = 6.70m;
    public decimal EstimatedCostUsd { get; init; }
    public decimal EstimatedCostCny { get; init; }
    public decimal CacheSavingsUsd { get; init; }
    public decimal CacheSavingsCny { get; init; }
    public IReadOnlyList<SourceTokenSummary> Sources { get; init; } = [];
    public string ActiveSourceLabel { get; init; } = string.Empty;
}
