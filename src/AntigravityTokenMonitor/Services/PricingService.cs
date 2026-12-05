using System.IO;
using System.Text.Json;
using AntigravityTokenMonitor.Models;

namespace AntigravityTokenMonitor.Services;

public sealed class PricingService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly object _sync = new();
    private readonly string _pricingFilePath;
    private PricingConfig _current;
    private long _lastWriteUtcTicks;

    public PricingService(string? pricingFilePath = null)
    {
        _pricingFilePath = pricingFilePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AntigravityTokenMonitor",
            "pricing.json");
        _current = PricingConfig.CreateDefault();
    }

    public string PricingFilePath => _pricingFilePath;

    public PricingConfig Current
    {
        get
        {
            lock (_sync) return _current;
        }
    }

    public PricingConfig Load()
    {
        lock (_sync)
        {
            try
            {
                if (!File.Exists(_pricingFilePath))
                {
                    var def = PricingConfig.CreateDefault();
                    SaveInternal(def);
                    _current = def;
                    return _current;
                }

                string json = File.ReadAllText(_pricingFilePath);
                var loaded = JsonSerializer.Deserialize<PricingConfig>(json, JsonOptions);
                _current = Normalize(loaded ?? PricingConfig.CreateDefault());
                _lastWriteUtcTicks = File.GetLastWriteTimeUtc(_pricingFilePath).Ticks;
                return _current;
            }
            catch
            {
                _current = PricingConfig.CreateDefault();
                return _current;
            }
        }
    }

    public void Save(PricingConfig config)
    {
        lock (_sync)
        {
            var normalized = Normalize(config);
            SaveInternal(normalized);
            _current = normalized;
        }
    }

    public bool ReloadIfChanged()
    {
        lock (_sync)
        {
            try
            {
                if (!File.Exists(_pricingFilePath))
                    return false;

                long ticks = File.GetLastWriteTimeUtc(_pricingFilePath).Ticks;
                if (ticks == _lastWriteUtcTicks)
                    return false;

                string json = File.ReadAllText(_pricingFilePath);
                var loaded = JsonSerializer.Deserialize<PricingConfig>(json, JsonOptions);
                if (loaded is not null)
                {
                    _current = Normalize(loaded);
                    _lastWriteUtcTicks = ticks;
                    return true;
                }
            }
            catch
            {
                // Ignore transient file read/parse errors while user is editing
            }

            return false;
        }
    }

    public PricingConfig ResetToDefaults()
    {
        var def = PricingConfig.CreateDefault();
        Save(def);
        return def;
    }

    private void SaveInternal(PricingConfig config)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_pricingFilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string json = JsonSerializer.Serialize(config, JsonOptions);
            string tempPath = _pricingFilePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _pricingFilePath, overwrite: true);
            _lastWriteUtcTicks = File.GetLastWriteTimeUtc(_pricingFilePath).Ticks;
        }
        catch
        {
            // Avoid crashing UI on transient file lock
        }
    }

    private static PricingConfig Normalize(PricingConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.CurrencySymbol))
            config.CurrencySymbol = "¥";
        if (config.UsdToCnyRate <= 0)
            config.UsdToCnyRate = 6.70m;
        config.Models ??= [];
        return config;
    }

    public static CostBreakdown CalculateCost(
        string model,
        long inputTokens,
        long cacheReadTokens,
        long outputTokens,
        PricingConfig config)
    {
        ModelPriceRule? matched = FindBestRule(model, config.Models);

        decimal inPrice = matched?.InputPricePerMillionUsd ?? config.DefaultInputPricePerMillionUsd;
        decimal cachePrice = matched?.CacheReadPricePerMillionUsd ?? config.DefaultCacheReadPricePerMillionUsd;
        decimal outPrice = matched?.OutputPricePerMillionUsd ?? config.DefaultOutputPricePerMillionUsd;

        decimal inUsd = Math.Max(0, inputTokens) * inPrice / 1_000_000m;
        decimal cacheUsd = Math.Max(0, cacheReadTokens) * cachePrice / 1_000_000m;
        decimal outUsd = Math.Max(0, outputTokens) * outPrice / 1_000_000m;
        decimal savingsUsd = Math.Max(0, cacheReadTokens) * Math.Max(0m, inPrice - cachePrice) / 1_000_000m;

        string ruleName = matched is not null
            ? (string.IsNullOrWhiteSpace(matched.DisplayName) ? matched.ModelPattern : matched.DisplayName)
            : "默认费率";

        return new CostBreakdown(
            InputUsd: inUsd,
            CacheReadUsd: cacheUsd,
            OutputUsd: outUsd,
            CacheSavingsUsd: savingsUsd,
            UsdToCnyRate: config.UsdToCnyRate > 0 ? config.UsdToCnyRate : 6.70m,
            CurrencySymbol: string.IsNullOrWhiteSpace(config.CurrencySymbol) ? "¥" : config.CurrencySymbol,
            MatchedRuleName: ruleName,
            UsedFallback: matched is null);
    }

    private static ModelPriceRule? FindBestRule(string model, List<ModelPriceRule> rules)
    {
        if (string.IsNullOrWhiteSpace(model) || rules.Count == 0)
            return null;

        ModelPriceRule? bestPrefix = null;
        int bestPrefixLen = -1;
        ModelPriceRule? bestContains = null;
        int bestContainsLen = -1;

        foreach (var rule in rules)
        {
            if (string.IsNullOrWhiteSpace(rule.ModelPattern))
                continue;

            string pattern = rule.ModelPattern.Trim();

            if (string.Equals(model, pattern, StringComparison.OrdinalIgnoreCase))
                return rule;

            if (model.StartsWith(pattern, StringComparison.OrdinalIgnoreCase) && pattern.Length > bestPrefixLen)
            {
                bestPrefix = rule;
                bestPrefixLen = pattern.Length;
            }
            else if (model.Contains(pattern, StringComparison.OrdinalIgnoreCase) && pattern.Length > bestContainsLen)
            {
                bestContains = rule;
                bestContainsLen = pattern.Length;
            }
        }

        return bestPrefix ?? bestContains;
    }
}
