namespace AntigravityTokenMonitor.Models;

public readonly record struct TokenRecord(
    long TimestampUnixMs,
    int StepIndex,
    string Model,
    long InputTokens,
    long CacheReadTokens,
    long OutputTokens);
