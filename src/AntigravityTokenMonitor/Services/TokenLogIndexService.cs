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
        public required string ConversationId { get; init; }
        public long LastWriteTimeUtcTicks { get; set; }
        public long LastLength { get; set; }
        public long ParsedOffset { get; set; }
        public Dictionary<int, TokenRecord> RecordsByStep { get; } = [];
        public List<TokenRecord> UnindexedRecords { get; } = [];
    }

    private sealed class ModelAccumulator
    {
        public int CallCount;
        public long InputTokens;
        public long CacheReadTokens;
        public long OutputTokens;
    }

    private readonly object _sync = new();
    private readonly Dictionary<string, CachedTranscriptFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private string _dataPath;
    private double _lastRefreshMs;

    public TokenLogIndexService(string dataPath)
    {
        _dataPath = dataPath;
    }

    public string DataPath
    {
        get
        {
            lock (_sync) return _dataPath;
        }
    }

    public void SetDataPath(string path)
    {
        lock (_sync)
        {
            if (string.Equals(_dataPath, path, StringComparison.OrdinalIgnoreCase))
                return;

            _dataPath = path;
            _files.Clear();
            _lastRefreshMs = 0;
        }
    }

    public double RefreshIncremental()
    {
        var sw = Stopwatch.StartNew();

        lock (_sync)
        {
            if (string.IsNullOrWhiteSpace(_dataPath) || !Directory.Exists(_dataPath))
            {
                _files.Clear();
                sw.Stop();
                _lastRefreshMs = sw.Elapsed.TotalMilliseconds;
                return _lastRefreshMs;
            }

            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IEnumerable<string> conversationDirs;
            try
            {
                conversationDirs = Directory.EnumerateDirectories(_dataPath);
            }
            catch
            {
                sw.Stop();
                _lastRefreshMs = sw.Elapsed.TotalMilliseconds;
                return _lastRefreshMs;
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
                RefreshSingleFile(transcriptPath, convId);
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

    private void RefreshSingleFile(string filePath, string conversationId)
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
            cached = new CachedTranscriptFile { ConversationId = conversationId };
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
    {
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
            var byModel = new Dictionary<string, ModelAccumulator>(StringComparer.OrdinalIgnoreCase);
            int totalCalls = 0;
            int activeSessions = 0;
            long totalIn = 0;
            long totalCache = 0;
            long totalOut = 0;

            foreach (var file in _files.Values)
            {
                bool sessionMatched = false;

                foreach (var rec in file.RecordsByStep.Values)
                {
                    if (cutoffUnixMs.HasValue && rec.TimestampUnixMs < cutoffUnixMs.Value)
                        continue;

                    sessionMatched = true;
                    Accumulate(rec, byModel, ref totalCalls, ref totalIn, ref totalCache, ref totalOut);
                }

                foreach (var rec in file.UnindexedRecords)
                {
                    if (cutoffUnixMs.HasValue && rec.TimestampUnixMs < cutoffUnixMs.Value)
                        continue;

                    sessionMatched = true;
                    Accumulate(rec, byModel, ref totalCalls, ref totalIn, ref totalCache, ref totalOut);
                }

                if (sessionMatched)
                    activeSessions++;
            }

            long grandTotal = totalIn + totalCache + totalOut;
            var models = new List<ModelTokenSummary>(byModel.Count);
            foreach (var kv in byModel)
            {
                long mTotal = kv.Value.InputTokens + kv.Value.CacheReadTokens + kv.Value.OutputTokens;
                models.Add(new ModelTokenSummary
                {
                    Model = kv.Key,
                    DisplayName = TokenFormatter.ShortModelName(kv.Key),
                    CallCount = kv.Value.CallCount,
                    InputTokens = kv.Value.InputTokens,
                    CacheReadTokens = kv.Value.CacheReadTokens,
                    OutputTokens = kv.Value.OutputTokens,
                    ShareOfTotal = grandTotal > 0 ? (double)mTotal / grandTotal : 0.0
                });
            }

            models.Sort((a, b) => b.TotalTokens.CompareTo(a.TotalTokens));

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
                ResolvedDataPath = _dataPath,
                DataPathExists = !string.IsNullOrWhiteSpace(_dataPath) && Directory.Exists(_dataPath)
            };
        }
    }

    private static void Accumulate(
        in TokenRecord rec,
        Dictionary<string, ModelAccumulator> byModel,
        ref int totalCalls,
        ref long totalIn,
        ref long totalCache,
        ref long totalOut)
    {
        totalCalls++;
        totalIn += rec.InputTokens;
        totalCache += rec.CacheReadTokens;
        totalOut += rec.OutputTokens;

        if (!byModel.TryGetValue(rec.Model, out var acc))
        {
            acc = new ModelAccumulator();
            byModel[rec.Model] = acc;
        }

        acc.CallCount++;
        acc.InputTokens += rec.InputTokens;
        acc.CacheReadTokens += rec.CacheReadTokens;
        acc.OutputTokens += rec.OutputTokens;
    }
}
