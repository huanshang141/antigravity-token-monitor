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
}
