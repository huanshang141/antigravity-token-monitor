namespace AntigravityTokenMonitor.Models;

public sealed class AppSettings
{
    public string? CustomDataPath { get; set; }
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public DockEdge DockEdge { get; set; } = DockEdge.Right;
    public bool AutoHideEnabled { get; set; } = true;
    public bool AutoStartEnabled { get; set; } = false;
    public bool Topmost { get; set; } = true;
    public int AutoRefreshSeconds { get; set; } = 60;
    public ThemeId Theme { get; set; } = ThemeId.ObsidianGraphite;
    public bool WindowsSourceEnabled { get; set; } = true;
    public List<TokenSourceConfig> ExtraSources { get; set; } = [];
    public SourceCalculationMode SourceMode { get; set; } = SourceCalculationMode.Combined;
    public bool WslInitialDiscoveryDone { get; set; } = false;
}
