namespace AntigravityTokenMonitor.Models;

public enum DataSourceKind
{
    Windows,
    Wsl,
    Custom
}

public enum SourceCalculationMode
{
    Combined,
    SplitBySource,
    WindowsOnly,
    WslOnly
}

public sealed class TokenSourceConfig
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DataSourceKind Kind { get; set; } = DataSourceKind.Wsl;
    public string Path { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
}

public sealed record TokenSourceDescriptor(
    string Id,
    string Name,
    DataSourceKind Kind,
    string ResolvedPath,
    bool Enabled);
