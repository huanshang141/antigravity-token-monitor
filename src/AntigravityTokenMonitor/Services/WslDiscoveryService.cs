using System.IO;
using AntigravityTokenMonitor.Models;
using Microsoft.Win32;

namespace AntigravityTokenMonitor.Services;

public static class WslDiscoveryService
{
    private const string LxssRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Lxss";

    public static List<TokenSourceConfig> DiscoverWslSources()
    {
        var found = new List<TokenSourceConfig>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string distro in GetInstalledDistros())
        {
            if (string.IsNullOrWhiteSpace(distro) ||
                distro.StartsWith("docker-desktop", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var distroUsers = new List<(string User, string BrainPath)>();

            string homeRoot = $@"\\wsl.localhost\{distro}\home";
            try
            {
                if (Directory.Exists(homeRoot))
                {
                    foreach (string userDir in Directory.EnumerateDirectories(homeRoot))
                    {
                        string user = Path.GetFileName(userDir);
                        string brainPath = Path.Combine(userDir, ".gemini", "antigravity", "brain");
                        if (Directory.Exists(brainPath))
                        {
                            distroUsers.Add((user, brainPath));
                        }
                        else
                        {
                            string geminiDir = Path.Combine(userDir, ".gemini");
                            if (Directory.Exists(geminiDir))
                            {
                                string resolved = SettingsService.ResolveEffectiveDataPath(geminiDir);
                                if (Directory.Exists(resolved))
                                    distroUsers.Add((user, resolved));
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore unreachable WSL distro UNC shares
            }

            string rootBrain = $@"\\wsl.localhost\{distro}\root\.gemini\antigravity\brain";
            try
            {
                if (Directory.Exists(rootBrain))
                    distroUsers.Add(("root", rootBrain));
            }
            catch
            {
                // Ignore unreachable root path
            }

            bool multipleUsers = distroUsers.Count > 1;
            foreach (var (user, brainPath) in distroUsers)
            {
                if (!seenPaths.Add(brainPath))
                    continue;

                found.Add(new TokenSourceConfig
                {
                    Id = $"wsl:{distro}:{user}",
                    Name = multipleUsers ? $"WSL · {distro} ({user})" : $"WSL · {distro}",
                    Kind = DataSourceKind.Wsl,
                    Path = brainPath,
                    Enabled = true
                });
            }
        }

        return found;
    }

    private static List<string> GetInstalledDistros()
    {
        var distros = new List<string>();
        try
        {
            using RegistryKey? lxss = Registry.CurrentUser.OpenSubKey(LxssRegistryPath);
            if (lxss is null)
                return distros;

            foreach (string subKeyName in lxss.GetSubKeyNames())
            {
                using RegistryKey? sub = lxss.OpenSubKey(subKeyName);
                if (sub?.GetValue("DistributionName") is string name && !string.IsNullOrWhiteSpace(name))
                    distros.Add(name);
            }
        }
        catch
        {
            // Registry unavailable or non-WSL environment
        }

        return distros;
    }
}
