using System.Globalization;
using System.IO;
using System.Text;
using AntigravityTokenMonitor.Helpers;
using AntigravityTokenMonitor.Models;
using AntigravityTokenMonitor.Services;

namespace AntigravityTokenMonitor.Tests;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--capture-screenshots")
        {
            ScreenshotGenerator.GenerateAll(args[1]);
            return 0;
        }

        var tests = new (string Name, Action Run)[]
        {
            ("1. Basic Parsing & Weighted Hit Rate", TestBasicParsingAndWeightedHitRate),
            ("2. Incremental Offset Append & Partial EOF Line", TestIncrementalAppendAndPartialLine),
            ("3. File Truncation / Rewrite Recovery", TestFileTruncationRecovery),
            ("4. Duplicate step_index Deduplication", TestDuplicateStepIndexDeduplication),
            ("5. Rolling Time Window Filtering", TestRollingTimeWindowFiltering),
            ("6. Cross-Device Path Resolution & Settings Persistence", TestPathResolutionAndSettings),
            ("7. Live Local Brain Smoke Test & Latency Benchmark", TestLiveLocalBrain),
            ("8. Theme Palettes & Persistence", TestThemePalettesAndPersistence)
        };

        int passed = 0;
        foreach (var (name, run) in tests)
        {
            try
            {
                run();
                Console.WriteLine($"[PASS] {name}");
                passed++;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[FAIL] {name}: {ex.Message}");
                return 1;
            }
        }

        Console.WriteLine($"\nAll {passed}/{tests.Length} tests passed.");
        return 0;
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static string CreateTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "AgTokTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string WriteTranscript(string brainDir, string convId, string content)
    {
        string logDir = Path.Combine(brainDir, convId, ".system_generated", "logs");
        Directory.CreateDirectory(logDir);
        string path = Path.Combine(logDir, "transcript.jsonl");
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return path;
    }

    private static string MakeLine(int stepIndex, string type, DateTimeOffset ts, string model = "gemini-4-neon-high", long inp = 0, long cache = 0, long outTok = 0)
    {
        string iso = ts.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        if (type != "PLANNER_RESPONSE")
            return $"{{\"step_index\":{stepIndex},\"type\":\"{type}\",\"created_at\":\"{iso}\",\"content\":\"hi\"}}";

        return $"{{\"step_index\":{stepIndex},\"type\":\"PLANNER_RESPONSE\",\"status\":\"DONE\",\"created_at\":\"{iso}\",\"model\":\"{model}\",\"input_tokens\":{inp},\"cache_read_tokens\":{cache},\"output_tokens\":{outTok}}}";
    }

    private static void TestBasicParsingAndWeightedHitRate()
    {
        string dir = CreateTempDir();
        try
        {
            var now = DateTimeOffset.UtcNow;
            var sb = new StringBuilder();
            sb.AppendLine(MakeLine(0, "USER_INPUT", now.AddMinutes(-10)));
            sb.AppendLine(MakeLine(1, "PLANNER_RESPONSE", now.AddMinutes(-9), "gemini-4-neon-high", 1000, 3000, 200));
            sb.AppendLine(MakeLine(2, "GENERIC", now.AddMinutes(-8)));
            sb.AppendLine(MakeLine(3, "PLANNER_RESPONSE", now.AddMinutes(-7), "gemini-4-hydrogen-medium", 2000, 4000, 300));

            WriteTranscript(dir, "conv-1", sb.ToString());

            var svc = new TokenLogIndexService(dir);
            svc.RefreshIncremental();
            var summary = svc.GetSummary(TimeRange.FiveHours, nowOverride: now);

            Assert(summary.TotalCalls == 2, $"Expected 2 calls, got {summary.TotalCalls}");
            Assert(summary.ActiveSessionCount == 1, $"Expected 1 session, got {summary.ActiveSessionCount}");
            Assert(summary.InputTokens == 3000, $"Expected InputTokens=3000, got {summary.InputTokens}");
            Assert(summary.CacheReadTokens == 7000, $"Expected CacheReadTokens=7000, got {summary.CacheReadTokens}");
            Assert(summary.OutputTokens == 500, $"Expected OutputTokens=500, got {summary.OutputTokens}");
            Assert(summary.TotalTokens == 10500, $"Expected TotalTokens=10500, got {summary.TotalTokens}");
            Assert(Math.Abs(summary.WeightedCacheHitRate - 0.7) < 1e-6, $"Expected hit rate 0.7, got {summary.WeightedCacheHitRate}");
            Assert(TokenFormatter.FormatCompact(6_341_156) == "6.34M", "FormatCompact failed");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void TestIncrementalAppendAndPartialLine()
    {
        string dir = CreateTempDir();
        try
        {
            var now = DateTimeOffset.UtcNow;
            string line1 = MakeLine(1, "PLANNER_RESPONSE", now.AddMinutes(-5), "gemini-4-neon-high", 100, 900, 50) + "\n";
            string line2 = MakeLine(2, "PLANNER_RESPONSE", now.AddMinutes(-4), "gemini-4-neon-high", 200, 800, 60) + "\n";
            int split = line2.Length / 2;

            string path = WriteTranscript(dir, "conv-inc", line1 + line2[..split]);

            var svc = new TokenLogIndexService(dir);
            svc.RefreshIncremental();
            var s1 = svc.GetSummary(TimeRange.FiveHours, nowOverride: now);
            Assert(s1.TotalCalls == 1 && s1.TotalTokens == 1050, $"Expected 1 call / 1050 tokens before newline, got {s1.TotalCalls} / {s1.TotalTokens}");

            // Append second half of line2
            File.AppendAllText(path, line2[split..], new UTF8Encoding(false));
            svc.RefreshIncremental();
            var s2 = svc.GetSummary(TimeRange.FiveHours, nowOverride: now);
            Assert(s2.TotalCalls == 2, $"Expected 2 calls after completing line2, got {s2.TotalCalls}");
            Assert(s2.InputTokens == 300 && s2.CacheReadTokens == 1700 && s2.OutputTokens == 110, "Incremental totals mismatch");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void TestFileTruncationRecovery()
    {
        string dir = CreateTempDir();
        try
        {
            var now = DateTimeOffset.UtcNow;
            string longContent =
                MakeLine(1, "PLANNER_RESPONSE", now.AddMinutes(-5), "gemini-4-neon-high", 1000, 2000, 100) + "\n" +
                MakeLine(2, "PLANNER_RESPONSE", now.AddMinutes(-4), "gemini-4-neon-high", 1000, 2000, 100) + "\n";
            string path = WriteTranscript(dir, "conv-trunc", longContent);

            var svc = new TokenLogIndexService(dir);
            svc.RefreshIncremental();
            Assert(svc.GetSummary(TimeRange.FiveHours, nowOverride: now).TotalCalls == 2, "Expected 2 calls initially");

            // Rewrite with shorter file
            string shortContent = MakeLine(1, "PLANNER_RESPONSE", now.AddMinutes(-1), "gemini-4-neon-high", 50, 150, 10) + "\n";
            File.WriteAllText(path, shortContent, new UTF8Encoding(false));
            svc.RefreshIncremental();

            var s = svc.GetSummary(TimeRange.FiveHours, nowOverride: now);
            Assert(s.TotalCalls == 1 && s.TotalTokens == 210, $"Expected 1 call / 210 tokens after truncation, got {s.TotalCalls} / {s.TotalTokens}");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void TestDuplicateStepIndexDeduplication()
    {
        string dir = CreateTempDir();
        try
        {
            var now = DateTimeOffset.UtcNow;
            string content =
                MakeLine(5, "PLANNER_RESPONSE", now.AddMinutes(-3), "gemini-4-neon-high", 100, 200, 30) + "\n" +
                MakeLine(5, "PLANNER_RESPONSE", now.AddMinutes(-2), "gemini-4-neon-high", 400, 600, 80) + "\n";
            WriteTranscript(dir, "conv-dup", content);

            var svc = new TokenLogIndexService(dir);
            svc.RefreshIncremental();
            var s = svc.GetSummary(TimeRange.FiveHours, nowOverride: now);
            Assert(s.TotalCalls == 1 && s.TotalTokens == 1080, $"Expected deduped 1 call / 1080 tokens, got {s.TotalCalls} / {s.TotalTokens}");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void TestRollingTimeWindowFiltering()
    {
        string dir = CreateTempDir();
        try
        {
            var now = DateTimeOffset.UtcNow;
            var sb = new StringBuilder();
            sb.AppendLine(MakeLine(1, "PLANNER_RESPONSE", now.AddHours(-1), "m", 10, 0, 0));
            sb.AppendLine(MakeLine(2, "PLANNER_RESPONSE", now.AddHours(-4).AddMinutes(-59), "m", 20, 0, 0));
            sb.AppendLine(MakeLine(3, "PLANNER_RESPONSE", now.AddHours(-5).AddMinutes(-1), "m", 40, 0, 0));
            sb.AppendLine(MakeLine(4, "PLANNER_RESPONSE", now.AddHours(-20), "m", 80, 0, 0));
            sb.AppendLine(MakeLine(5, "PLANNER_RESPONSE", now.AddDays(-3), "m", 160, 0, 0));
            sb.AppendLine(MakeLine(6, "PLANNER_RESPONSE", now.AddDays(-30), "m", 320, 0, 0));
            WriteTranscript(dir, "conv-win", sb.ToString());

            var svc = new TokenLogIndexService(dir);
            svc.RefreshIncremental();

            Assert(svc.GetSummary(TimeRange.FiveHours, nowOverride: now).InputTokens == 30, "5h window mismatch");
            Assert(svc.GetSummary(TimeRange.TwentyFourHours, nowOverride: now).InputTokens == 150, "24h window mismatch");
            Assert(svc.GetSummary(TimeRange.SevenDays, nowOverride: now).InputTokens == 310, "7d window mismatch");
            Assert(svc.GetSummary(TimeRange.AllTime, nowOverride: now).InputTokens == 630, "AllTime window mismatch");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void TestPathResolutionAndSettings()
    {
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string def = SettingsService.GetDefaultBrainPath();
        Assert(def.StartsWith(userProfile, StringComparison.OrdinalIgnoreCase), "Default path must start with UserProfile");
        Assert(SettingsService.ResolveEffectiveDataPath(null) == def, "Null custom path should resolve to default");
        Assert(SettingsService.ResolveEffectiveDataPath("~/.gemini/antigravity/brain") == def, "Tilde expansion failed");
        Assert(SettingsService.ResolveEffectiveDataPath(@"%USERPROFILE%\.gemini\antigravity\brain") == def, "Env var expansion failed");

        // Auto-resolve parent ".gemini\antigravity" to ".gemini\antigravity\brain" if it exists
        string parentDir = Path.GetDirectoryName(def)!;
        if (Directory.Exists(def))
            Assert(SettingsService.ResolveEffectiveDataPath(parentDir) == def, "Parent dir auto-resolve to brain failed");

        // Nonexistent path should not throw in indexer
        string missing = Path.Combine(Path.GetTempPath(), "NonExistent_" + Guid.NewGuid().ToString("N"));
        var idx = new TokenLogIndexService(missing);
        idx.RefreshIncremental();
        var s = idx.GetSummary(TimeRange.AllTime);
        Assert(!s.DataPathExists && s.TotalCalls == 0, "Missing directory should report DataPathExists=false and 0 calls");

        // Settings save/load roundtrip
        string tempSettings = Path.Combine(Path.GetTempPath(), "ag_settings_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var ss = new SettingsService(tempSettings);
            ss.Save(new AppSettings
            {
                CustomDataPath = @"D:\Custom\Brain",
                WindowLeft = 1234.5,
                WindowTop = 567.5,
                DockEdge = DockEdge.Left,
                AutoHideEnabled = false,
                Topmost = false
            });
            var loaded = ss.Load();
            Assert(loaded.CustomDataPath == @"D:\Custom\Brain" && loaded.DockEdge == DockEdge.Left && !loaded.AutoHideEnabled, "Settings roundtrip mismatch");
        }
        finally
        {
            if (File.Exists(tempSettings)) File.Delete(tempSettings);
        }
    }

    private static void TestLiveLocalBrain()
    {
        string brainDir = SettingsService.GetDefaultBrainPath();
        if (!Directory.Exists(brainDir))
        {
            Console.WriteLine("  [SKIP] Local brain directory not found (CI/clean environment).");
            return;
        }

        var svc = new TokenLogIndexService(brainDir);
        double firstMs = svc.RefreshIncremental();
        double secondMs = svc.RefreshIncremental();
        var s = svc.GetSummary(TimeRange.AllTime, secondMs);

        Console.WriteLine($"  Live stats: {s.ActiveSessionCount} sessions, {s.TotalCalls} calls, Total={TokenFormatter.FormatExact(s.TotalTokens)} ({TokenFormatter.FormatCompact(s.TotalTokens)}), HitRate={TokenFormatter.FormatHitRate(s.WeightedCacheHitRate, s.TotalCalls)}");
        Console.WriteLine($"  Latency: initial={firstMs:0.00} ms, incremental_idle={secondMs:0.00} ms");

        Assert(s.TotalCalls >= 101, $"Expected >= 101 calls in local brain, got {s.TotalCalls}");
        Assert(s.WeightedCacheHitRate > 0.5, $"Expected > 50% hit rate, got {s.WeightedCacheHitRate:P1}");
        Assert(secondMs < 50.0, $"Expected incremental idle refresh < 50ms, got {secondMs:0.00}ms");
    }

    private static void TestThemePalettesAndPersistence()
    {
        var allIds = Enum.GetValues<ThemeId>();
        Assert(ThemeService.AllThemes.Count == allIds.Length, "AllThemes count mismatch with ThemeId enum");

        var names = new HashSet<string>();
        foreach (var id in allIds)
        {
            var t = ThemeService.GetTheme(id);
            Assert(t.Id == id, $"Theme lookup mismatch for {id}");
            Assert(names.Add(t.DisplayName), $"Duplicate theme DisplayName: {t.DisplayName}");
            Assert(t.ModelSeries.Length == 5, $"Expected 5 model series colors for {id}");
            Assert(ThemeService.GetDwmBorderColorRef(id) != 0 || id == ThemeId.ObsidianGraphite, "Invalid DWM border color");
        }

        string tempSettings = Path.Combine(Path.GetTempPath(), "ag_theme_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var ss = new SettingsService(tempSettings);
            ss.Save(new AppSettings { Theme = ThemeId.AlabasterLight });
            var loaded = ss.Load();
            Assert(loaded.Theme == ThemeId.AlabasterLight, $"Expected AlabasterLight, got {loaded.Theme}");
        }
        finally
        {
            if (File.Exists(tempSettings)) File.Delete(tempSettings);
        }
    }
}
