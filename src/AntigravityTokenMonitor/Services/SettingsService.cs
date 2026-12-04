using System.IO;
using System.Text.Json;
using AntigravityTokenMonitor.Models;

namespace AntigravityTokenMonitor.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly object _sync = new();
    private readonly string _settingsFilePath;

    public SettingsService(string? settingsFilePath = null)
    {
        _settingsFilePath = settingsFilePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AntigravityTokenMonitor",
            "settings.json");
    }

    public string SettingsFilePath => _settingsFilePath;

    public static string GetDefaultBrainPath()
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".gemini",
            "antigravity",
            "brain");

    public static string ResolveEffectiveDataPath(string? customPath)
    {
        if (string.IsNullOrWhiteSpace(customPath))
            return GetDefaultBrainPath();

        string trimmed = customPath.Trim();
        if (trimmed.StartsWith('~'))
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (trimmed.Length == 1)
                trimmed = userProfile;
            else if (trimmed[1] is '\\' or '/')
                trimmed = Path.Combine(userProfile, trimmed[2..]);
        }

        string expanded = Environment.ExpandEnvironmentVariables(trimmed);
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(expanded);
        }
        catch
        {
            return expanded;
        }

        // If user selected ".gemini\antigravity" instead of ".gemini\antigravity\brain", auto-resolve to brain.
        if (Directory.Exists(fullPath))
        {
            string candidateBrain = Path.Combine(fullPath, "brain");
            if (Directory.Exists(candidateBrain) && !HasDirectTranscriptLogs(fullPath))
                return candidateBrain;
        }

        return fullPath;
    }

    private static bool HasDirectTranscriptLogs(string dir)
    {
        try
        {
            foreach (string sub in Directory.EnumerateDirectories(dir))
            {
                if (File.Exists(Path.Combine(sub, ".system_generated", "logs", "transcript.jsonl")))
                    return true;
            }
        }
        catch
        {
            // Ignore IO errors during probe
        }

        return false;
    }

    public AppSettings Load()
    {
        lock (_sync)
        {
            try
            {
                if (!File.Exists(_settingsFilePath))
                    return new AppSettings();

                string json = File.ReadAllText(_settingsFilePath);
                return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
            catch
            {
                return new AppSettings();
            }
        }
    }

    public void Save(AppSettings settings)
    {
        lock (_sync)
        {
            try
            {
                string? dir = Path.GetDirectoryName(_settingsFilePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                string json = JsonSerializer.Serialize(settings, JsonOptions);
                string tempPath = _settingsFilePath + ".tmp";
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, _settingsFilePath, overwrite: true);
            }
            catch
            {
                // Avoid crashing UI on transient file lock
            }
        }
    }
}
