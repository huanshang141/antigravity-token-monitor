using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using AntigravityTokenMonitor.Helpers;
using AntigravityTokenMonitor.Models;

namespace AntigravityTokenMonitor.Services;

public sealed class TokenLogIndexService
{
    private sealed class CachedTranscriptFile
    {
        public required string SourceId { get; init; }
        public required string SourceName { get; init; }
        public required DataSourceKind SourceKind { get; init; }
        public required string ConversationId { get; init; }
        public long LastWriteTimeUtcTicks { get; set; }
        public long LastLength { get; set; }
        public long ParsedOffset { get; set; }
        public Dictionary<int, TokenRecord> RecordsByStep { get; } = [];
        public List<TokenRecord> UnindexedRecords { get; } = [];
    }

    private sealed class SourceRuntimeState
    {
        public required TokenSourceDescriptor Descriptor { get; set; }
        public bool PathExists { get; set; }
    }

    private sealed class ModelAccumulator
    {
        public string? SourceId;
        public string? SourceName;
        public DataSourceKind? SourceKind;
        public required string Model;
        public int CallCount;
        public long InputTokens;
        public long CacheReadTokens;
        public long OutputTokens;
    }

    private sealed class SourceAccumulator
    {
        public int ActiveSessions;
        public int CallCount;
        public long InputTokens;
        public long CacheReadTokens;
        public long OutputTokens;
        public decimal CostUsd;
        public decimal CostCny;
        public decimal CacheSavingsCny;
    }

    private readonly object _sync = new();
    private readonly Dictionary<string, CachedTranscriptFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private List<SourceRuntimeState> _sources = [];
    private double _lastRefreshMs;

    public TokenLogIndexService(string dataPath)
    {
        SetDataPath(dataPath);
    }

    public TokenLogIndexService(IReadOnlyList<TokenSourceDescriptor> sources)
    {
        SetSources(sources);
    }

    public string DataPath
    {
        get
        {
            lock (_sync)
                return _sources.Count > 0 ? _sources[0].Descriptor.ResolvedPath : string.Empty;
        }
    }

    public void SetDataPath(string path)
    {
        SetSources(
        [
            new TokenSourceDescriptor(
                Id: "windows",
                Name: "Windows 本机",
                Kind: DataSourceKind.Windows,
                ResolvedPath: path,
                Enabled: true)
        ]);
    }

    public void SetSources(IReadOnlyList<TokenSourceDescriptor> sources)
    {
        lock (_sync)
        {
            var newStates = new List<SourceRuntimeState>(sources.Count);
            var activePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var src in sources)
            {
                newStates.Add(new SourceRuntimeState
                {
                    Descriptor = src,
                    PathExists = !string.IsNullOrWhiteSpace(src.ResolvedPath) && Directory.Exists(src.ResolvedPath)
                });

                if (src.Enabled && !string.IsNullOrWhiteSpace(src.ResolvedPath))
                    activePaths.Add(src.ResolvedPath);
            }

            // Drop cached files belonging to removed or disabled source roots while preserving active ones
            var toRemove = new List<string>();
            foreach (var kv in _files)
            {
                bool belongsToActive = false;
                foreach (string root in activePaths)
                {
                    if (kv.Key.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    {
                        belongsToActive = true;
                        break;
                    }
                }

                if (!belongsToActive)
                    toRemove.Add(kv.Key);
            }

            foreach (string key in toRemove)
                _files.Remove(key);

            // Update source metadata on retained files in case user renamed a source
            var byRoot = newStates
                .Where(s => s.Descriptor.Enabled && !string.IsNullOrWhiteSpace(s.Descriptor.ResolvedPath))
                .ToList();

            foreach (var kv in _files.ToList())
            {
                foreach (var state in byRoot)
                {
                    if (kv.Key.StartsWith(state.Descriptor.ResolvedPath, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.Equals(kv.Value.SourceId, state.Descriptor.Id, StringComparison.Ordinal) ||
                            !string.Equals(kv.Value.SourceName, state.Descriptor.Name, StringComparison.Ordinal) ||
                            kv.Value.SourceKind != state.Descriptor.Kind)
                        {
                            // Force re-index metadata cleanly if source identity changed
                            _files.Remove(kv.Key);
                        }
                        break;
                    }
                }
            }

            _sources = newStates;
        }
    }

    public double RefreshIncremental()
    {
        var sw = Stopwatch.StartNew();

        lock (_sync)
        {
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var source in _sources)
            {
                var desc = source.Descriptor;
                if (!desc.Enabled || string.IsNullOrWhiteSpace(desc.ResolvedPath))
                {
                    source.PathExists = false;
                    continue;
                }

                bool exists;
                try
                {
                    exists = Directory.Exists(desc.ResolvedPath);
                }
                catch
                {
                    exists = false;
                }

                source.PathExists = exists;
                if (!exists)
                    continue;

                IEnumerable<string> conversationDirs;
                try
                {
                    conversationDirs = Directory.EnumerateDirectories(desc.ResolvedPath);
                }
                catch
                {
                    continue;
                }

                foreach (string convDir in conversationDirs)
                {
                    string transcriptPath;
                    try
                    {
                        transcriptPath = Path.Combine(convDir, ".system_generated", "logs", "transcript.jsonl");
                        if (!File.Exists(transcriptPath))
                            continue;
                    }
                    catch
                    {
                        continue;
                    }

                    seenPaths.Add(transcriptPath);
                    string convId = Path.GetFileName(convDir);
                    RefreshSingleFile(transcriptPath, convId, desc);
                }
            }

            // Remove deleted transcript files
            if (_files.Count > seenPaths.Count)
            {
                var toRemove = new List<string>();
                foreach (string key in _files.Keys)
                {
                    if (!seenPaths.Contains(key))
                        toRemove.Add(key);
                }

                foreach (string key in toRemove)
                    _files.Remove(key);
            }

            sw.Stop();
            _lastRefreshMs = sw.Elapsed.TotalMilliseconds;
            return _lastRefreshMs;
        }
    }

    private void RefreshSingleFile(string filePath, string conversationId, TokenSourceDescriptor source)
    {
        FileInfo info;
        long ticks;
        long length;
        try
        {
            info = new FileInfo(filePath);
            if (!info.Exists)
                return;

            ticks = info.LastWriteTimeUtc.Ticks;
            length = info.Length;
        }
        catch
        {
            return;
        }

        if (!_files.TryGetValue(filePath, out var cached))
        {
            cached = new CachedTranscriptFile
            {
                SourceId = source.Id,
                SourceName = source.Name,
                SourceKind = source.Kind,
                ConversationId = conversationId
            };
            _files[filePath] = cached;
        }

        // Fast skip: neither mtime nor size changed
        if (cached.LastWriteTimeUtcTicks == ticks && cached.LastLength == length && cached.ParsedOffset == length)
            return;

        // File truncated or rewritten
        if (length < cached.ParsedOffset)
        {
            cached.ParsedOffset = 0;
            cached.RecordsByStep.Clear();
            cached.UnindexedRecords.Clear();
        }

        long toRead = length - cached.ParsedOffset;
        if (toRead <= 0)
        {
            cached.LastWriteTimeUtcTicks = ticks;
            cached.LastLength = length;
            return;
        }

        byte[] buffer;
        int bytesRead;
        try
        {
            using var fs = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);

            if (fs.Length < cached.ParsedOffset)
            {
                cached.ParsedOffset = 0;
                cached.RecordsByStep.Clear();
                cached.UnindexedRecords.Clear();
                toRead = fs.Length;
            }

            fs.Seek(cached.ParsedOffset, SeekOrigin.Begin);
            buffer = new byte[toRead];
            bytesRead = 0;
            while (bytesRead < buffer.Length)
            {
                int n = fs.Read(buffer, bytesRead, buffer.Length - bytesRead);
                if (n <= 0) break;
                bytesRead += n;
            }
        }
        catch
        {
            return;
        }

        if (bytesRead <= 0)
            return;

        ReadOnlySpan<byte> span = buffer.AsSpan(0, bytesRead);
        int lastNewline = span.LastIndexOf((byte)'\n');

        if (lastNewline >= 0)
        {
            ParseLinesSpan(span[..(lastNewline + 1)], cached);
            cached.ParsedOffset += lastNewline + 1;
        }

        // Handle trailing bytes without '\n' only if the file has been idle for >5s and JSON parses cleanly
        int trailingStart = lastNewline >= 0 ? lastNewline + 1 : 0;
        if (trailingStart < bytesRead)
        {
            bool fileSettled = (DateTime.UtcNow - info.LastWriteTimeUtc) > TimeSpan.FromSeconds(5);
            if (fileSettled)
            {
                ReadOnlySpan<byte> trailing = TrimAsciiWhitespace(span[trailingStart..]);
                if (!trailing.IsEmpty && TryParseLine(trailing, out var rec))
                {
                    AddRecord(cached, rec);
                    cached.ParsedOffset += (bytesRead - trailingStart);
                }
            }
        }

        cached.LastWriteTimeUtcTicks = ticks;
        cached.LastLength = length;
    }

    private static void ParseLinesSpan(ReadOnlySpan<byte> data, CachedTranscriptFile cached)
    {
        int start = 0;
        while (start < data.Length)
        {
            int relEnd = data[start..].IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = relEnd >= 0 ? data.Slice(start, relEnd) : data[start..];
            start += relEnd >= 0 ? relEnd + 1 : data.Length - start;

            line = TrimAsciiWhitespace(line);
            if (line.IsEmpty)
                continue;

            if (TryParseLine(line, out var record))
                AddRecord(cached, record);
        }
    }

    private static void AddRecord(CachedTranscriptFile cached, TokenRecord record)
    {
        if (record.StepIndex >= 0)
            cached.RecordsByStep[record.StepIndex] = record;
        else
            cached.UnindexedRecords.Add(record);
    }

    private static ReadOnlySpan<byte> TrimAsciiWhitespace(ReadOnlySpan<byte> span)
    {
        int s = 0;
        int e = span.Length - 1;
        while (s <= e && (span[s] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')) s++;
        while (e >= s && (span[e] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')) e--;
        return s > e ? ReadOnlySpan<byte>.Empty : span[s..(e + 1)];
    }

    public static bool TryParseLine(ReadOnlySpan<byte> lineUtf8, out TokenRecord record)
    {
        record = default;

        // Fast pre-filter: skip USER_INPUT / GENERIC / SYSTEM_MESSAGE without JSON parsing
        if (lineUtf8.IndexOf("PLANNER_RESPONSE"u8) < 0)
            return false;

        try
        {
            var reader = new Utf8JsonReader(lineUtf8);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return false;

            string? type = null;
            string? model = null;
            int stepIndex = -1;
            long inputTokens = 0;
            long cacheReadTokens = 0;
            long outputTokens = 0;
            bool hasTokenField = false;
            long timestampUnixMs = 0;

            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject)
                    break;

                if (reader.TokenType != JsonTokenType.PropertyName)
                    continue;

                if (reader.ValueTextEquals("type"u8))
                {
                    reader.Read();
                    type = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
                }
                else if (reader.ValueTextEquals("step_index"u8))
                {
                    reader.Read();
                    if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int si))
                        stepIndex = si;
                }
                else if (reader.ValueTextEquals("model"u8))
                {
                    reader.Read();
                    model = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
                }
                else if (reader.ValueTextEquals("input_tokens"u8))
                {
                    reader.Read();
                    if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out long v))
                    {
                        inputTokens = v;
                        hasTokenField = true;
                    }
                }
                else if (reader.ValueTextEquals("cache_read_tokens"u8))
                {
                    reader.Read();
                    if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out long v))
                    {
                        cacheReadTokens = v;
                        hasTokenField = true;
                    }
                }
                else if (reader.ValueTextEquals("output_tokens"u8))
                {
                    reader.Read();
                    if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out long v))
                    {
                        outputTokens = v;
                        hasTokenField = true;
                    }
                }
                else if (reader.ValueTextEquals("created_at"u8))
                {
                    reader.Read();
                    if (reader.TokenType == JsonTokenType.String)
                    {
                        string? ts = reader.GetString();
                        if (!string.IsNullOrEmpty(ts) && DateTimeOffset.TryParse(
                                ts,
                                CultureInfo.InvariantCulture,
                                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                                out var dto))
                        {
                            timestampUnixMs = dto.ToUnixTimeMilliseconds();
                        }
                    }
                }
                else
                {
                    reader.Read();
                    if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                        reader.Skip();
                }
            }

            if (!string.Equals(type, "PLANNER_RESPONSE", StringComparison.Ordinal))
                return false;

            if (!hasTokenField)
                return false;

            record = new TokenRecord(
                TimestampUnixMs: timestampUnixMs,
                StepIndex: stepIndex,
                Model: string.IsNullOrWhiteSpace(model) ? "unknown" : model,
                InputTokens: Math.Max(0, inputTokens),
                CacheReadTokens: Math.Max(0, cacheReadTokens),
                OutputTokens: Math.Max(0, outputTokens));

            return true;
        }
        catch
        {
            return false;
        }
    }

    public TokenSummary GetSummary(TimeRange range, double? overrideRefreshMs = null, DateTimeOffset? nowOverride = null)
        => GetSummary(range, SourceCalculationMode.Combined, PricingConfig.CreateDefault(), overrideRefreshMs, nowOverride);

    public TokenSummary GetSummary(
        TimeRange range,
        SourceCalculationMode mode,
        PricingConfig? pricing,
        double? overrideRefreshMs = null,
        DateTimeOffset? nowOverride = null)
    {
        PricingConfig activePricing = pricing ?? PricingConfig.CreateDefault();
        string currencySymbol = string.IsNullOrWhiteSpace(activePricing.CurrencySymbol) ? "¥" : activePricing.CurrencySymbol;
        decimal fxRate = activePricing.UsdToCnyRate > 0 ? activePricing.UsdToCnyRate : 6.70m;

        DateTimeOffset now = nowOverride ?? DateTimeOffset.UtcNow;
        long? cutoffUnixMs = range switch
        {
            TimeRange.FiveHours => now.AddHours(-5).ToUnixTimeMilliseconds(),
            TimeRange.TwentyFourHours => now.AddHours(-24).ToUnixTimeMilliseconds(),
            TimeRange.SevenDays => now.AddDays(-7).ToUnixTimeMilliseconds(),
            TimeRange.AllTime => null,
            _ => now.AddHours(-5).ToUnixTimeMilliseconds()
        };

        lock (_sync)
        {
            var includedSources = _sources
                .Where(s => s.Descriptor.Enabled && MatchesMode(s.Descriptor.Kind, mode))
                .ToList();

            var includedSourceIds = new HashSet<string>(includedSources.Select(s => s.Descriptor.Id), StringComparer.Ordinal);
            var sourceAccumulators = new Dictionary<string, SourceAccumulator>(StringComparer.Ordinal);
            foreach (var src in includedSources)
                sourceAccumulators[src.Descriptor.Id] = new SourceAccumulator();

            var byModel = new Dictionary<string, ModelAccumulator>(StringComparer.OrdinalIgnoreCase);
            int totalCalls = 0;
            int activeSessions = 0;
            long totalIn = 0;
            long totalCache = 0;
            long totalOut = 0;

            foreach (var file in _files.Values)
            {
                if (!includedSourceIds.Contains(file.SourceId))
                    continue;

                bool sessionMatched = false;
                var srcAcc = sourceAccumulators[file.SourceId];

                foreach (var rec in file.RecordsByStep.Values)
                {
                    if (cutoffUnixMs.HasValue && rec.TimestampUnixMs < cutoffUnixMs.Value)
                        continue;

                    sessionMatched = true;
                    AccumulateRecord(rec, file, mode, byModel, srcAcc, activePricing, ref totalCalls, ref totalIn, ref totalCache, ref totalOut);
                }

                foreach (var rec in file.UnindexedRecords)
                {
                    if (cutoffUnixMs.HasValue && rec.TimestampUnixMs < cutoffUnixMs.Value)
                        continue;

                    sessionMatched = true;
                    AccumulateRecord(rec, file, mode, byModel, srcAcc, activePricing, ref totalCalls, ref totalIn, ref totalCache, ref totalOut);
                }

                if (sessionMatched)
                {
                    activeSessions++;
                    srcAcc.ActiveSessions++;
                }
            }

            long grandTotal = totalIn + totalCache + totalOut;
            var models = new List<ModelTokenSummary>(byModel.Count);
            decimal totalCostUsd = 0m;
            decimal totalCostCny = 0m;
            decimal totalSavingsUsd = 0m;
            decimal totalSavingsCny = 0m;

            foreach (var acc in byModel.Values)
            {
                long mTotal = acc.InputTokens + acc.CacheReadTokens + acc.OutputTokens;
                var cost = PricingService.CalculateCost(acc.Model, acc.InputTokens, acc.CacheReadTokens, acc.OutputTokens, activePricing);
                totalCostUsd += cost.TotalUsd;
                totalCostCny += cost.TotalCny;
                totalSavingsUsd += cost.CacheSavingsUsd;
                totalSavingsCny += cost.CacheSavingsCny;

                models.Add(new ModelTokenSummary
                {
                    Model = acc.Model,
                    DisplayName = TokenFormatter.ShortModelName(acc.Model),
                    CallCount = acc.CallCount,
                    InputTokens = acc.InputTokens,
                    CacheReadTokens = acc.CacheReadTokens,
                    OutputTokens = acc.OutputTokens,
                    ShareOfTotal = grandTotal > 0 ? (double)mTotal / grandTotal : 0.0,
                    SourceId = acc.SourceId,
                    SourceName = acc.SourceName,
                    SourceKind = acc.SourceKind,
                    EstimatedCostUsd = cost.TotalUsd,
                    EstimatedCostCny = cost.TotalCny,
                    CacheSavingsCny = cost.CacheSavingsCny,
                    MatchedPriceRule = cost.MatchedRuleName,
                    UsedFallbackPrice = cost.UsedFallback
                });
            }

            models.Sort((a, b) => b.TotalTokens.CompareTo(a.TotalTokens));

            var sourceSummaries = new List<SourceTokenSummary>(includedSources.Count);
            foreach (var src in includedSources)
            {
                var acc = sourceAccumulators[src.Descriptor.Id];
                sourceSummaries.Add(new SourceTokenSummary
                {
                    SourceId = src.Descriptor.Id,
                    SourceName = src.Descriptor.Name,
                    Kind = src.Descriptor.Kind,
                    ResolvedPath = src.Descriptor.ResolvedPath,
                    PathExists = src.PathExists,
                    ActiveSessionCount = acc.ActiveSessions,
                    CallCount = acc.CallCount,
                    InputTokens = acc.InputTokens,
                    CacheReadTokens = acc.CacheReadTokens,
                    OutputTokens = acc.OutputTokens,
                    EstimatedCostUsd = acc.CostUsd,
                    EstimatedCostCny = acc.CostCny,
                    CacheSavingsCny = acc.CacheSavingsCny
                });
            }

            bool anyPathExists = includedSources.Any(s => s.PathExists);
            string resolvedSummaryPath = includedSources.Count switch
            {
                0 => string.Empty,
                1 => includedSources[0].Descriptor.ResolvedPath,
                _ => $"{includedSources.Count} 个数据源 ({string.Join(" + ", includedSources.Select(s => TokenFormatter.ShortSourceBadge(s.Descriptor.Kind, s.Descriptor.Name)).Distinct())})"
            };

            return new TokenSummary
            {
                Range = range,
                ComputedAt = now,
                RefreshElapsedMs = overrideRefreshMs ?? _lastRefreshMs,
                TotalCalls = totalCalls,
                ActiveSessionCount = activeSessions,
                InputTokens = totalIn,
                CacheReadTokens = totalCache,
                OutputTokens = totalOut,
                Models = models,
                ResolvedDataPath = resolvedSummaryPath,
                DataPathExists = anyPathExists,
                SourceMode = mode,
                CurrencySymbol = currencySymbol,
                UsdToCnyRate = fxRate,
                EstimatedCostUsd = totalCostUsd,
                EstimatedCostCny = totalCostCny,
                CacheSavingsUsd = totalSavingsUsd,
                CacheSavingsCny = totalSavingsCny,
                Sources = sourceSummaries,
                ActiveSourceLabel = TokenFormatter.SourceModeDisplayName(mode)
            };
        }
    }

    private static bool MatchesMode(DataSourceKind kind, SourceCalculationMode mode) => mode switch
    {
        SourceCalculationMode.WindowsOnly => kind == DataSourceKind.Windows,
        SourceCalculationMode.WslOnly => kind == DataSourceKind.Wsl,
        _ => true
    };

    private static void AccumulateRecord(
        in TokenRecord rec,
        CachedTranscriptFile file,
        SourceCalculationMode mode,
        Dictionary<string, ModelAccumulator> byModel,
        SourceAccumulator srcAcc,
        PricingConfig pricing,
        ref int totalCalls,
        ref long totalIn,
        ref long totalCache,
        ref long totalOut)
    {
        totalCalls++;
        totalIn += rec.InputTokens;
        totalCache += rec.CacheReadTokens;
        totalOut += rec.OutputTokens;

        srcAcc.CallCount++;
        srcAcc.InputTokens += rec.InputTokens;
        srcAcc.CacheReadTokens += rec.CacheReadTokens;
        srcAcc.OutputTokens += rec.OutputTokens;

        var recCost = PricingService.CalculateCost(rec.Model, rec.InputTokens, rec.CacheReadTokens, rec.OutputTokens, pricing);
        srcAcc.CostUsd += recCost.TotalUsd;
        srcAcc.CostCny += recCost.TotalCny;
        srcAcc.CacheSavingsCny += recCost.CacheSavingsCny;

        string key = mode == SourceCalculationMode.SplitBySource
            ? $"{file.SourceId}\u001F{rec.Model}"
            : rec.Model;

        if (!byModel.TryGetValue(key, out var acc))
        {
            acc = new ModelAccumulator
            {
                Model = rec.Model,
                SourceId = mode == SourceCalculationMode.SplitBySource ? file.SourceId : null,
                SourceName = mode == SourceCalculationMode.SplitBySource ? file.SourceName : null,
                SourceKind = mode == SourceCalculationMode.SplitBySource ? file.SourceKind : null
            };
            byModel[key] = acc;
        }

        acc.CallCount++;
        acc.InputTokens += rec.InputTokens;
        acc.CacheReadTokens += rec.CacheReadTokens;
        acc.OutputTokens += rec.OutputTokens;
    }
}
