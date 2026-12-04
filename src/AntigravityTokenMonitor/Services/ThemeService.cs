using System.Windows.Media;
using AntigravityTokenMonitor.Models;
using MediaColor = System.Windows.Media.Color;

namespace AntigravityTokenMonitor.Services;

public sealed class ThemeDefinition
{
    public required ThemeId Id { get; init; }
    public required string DisplayName { get; init; }
    public required bool IsDark { get; init; }
    public required MediaColor BgWindow { get; init; }
    public required MediaColor BgSurface { get; init; }
    public required MediaColor BgElevated { get; init; }
    public required MediaColor BgHover { get; init; }
    public required MediaColor Border { get; init; }
    public required MediaColor Divider { get; init; }
    public required MediaColor TextPrimary { get; init; }
    public required MediaColor TextSecondary { get; init; }
    public required MediaColor TextMuted { get; init; }
    public required MediaColor Accent { get; init; }
    public required MediaColor AccentSubtle { get; init; }
    public required MediaColor Cache { get; init; }
    public required MediaColor Input { get; init; }
    public required MediaColor Output { get; init; }
    public required MediaColor Warn { get; init; }
    public required MediaColor PillBg { get; init; }
    public required MediaColor CardBg { get; init; }
    public required MediaColor[] ModelSeries { get; init; }
}

public static class ThemeService
{
    private static readonly IReadOnlyList<ThemeDefinition> Themes =
    [
        new ThemeDefinition
        {
            Id = ThemeId.ObsidianGraphite,
            DisplayName = "曜石深灰",
            IsDark = true,
            BgWindow = Hex("#111214"),
            BgSurface = Hex("#17181B"),
            BgElevated = Hex("#1D1F23"),
            BgHover = Hex("#25282E"),
            Border = Hex("#2B2E35"),
            Divider = Hex("#22252B"),
            TextPrimary = Hex("#ECEEF2"),
            TextSecondary = Hex("#989DA8"),
            TextMuted = Hex("#666C77"),
            Accent = Hex("#5E8BFF"),
            AccentSubtle = Hex("#1E2A45"),
            Cache = Hex("#34B88A"),
            Input = Hex("#5B9BF8"),
            Output = Hex("#D99B43"),
            Warn = Hex("#D9606C"),
            PillBg = Hex("#F0141518"),
            CardBg = Hex("#F515171A"),
            ModelSeries = [Hex("#5E8BFF"), Hex("#34B88A"), Hex("#8A7FF0"), Hex("#D99B43"), Hex("#5BA8D9")]
        },
        new ThemeDefinition
        {
            Id = ThemeId.AlabasterLight,
            DisplayName = "瓷白浅色",
            IsDark = false,
            BgWindow = Hex("#F6F7F9"),
            BgSurface = Hex("#FFFFFF"),
            BgElevated = Hex("#EFF1F5"),
            BgHover = Hex("#E5E9F0"),
            Border = Hex("#D8DDE6"),
            Divider = Hex("#E7EAF0"),
            TextPrimary = Hex("#14171F"),
            TextSecondary = Hex("#525B6B"),
            TextMuted = Hex("#848E9F"),
            Accent = Hex("#2358D8"),
            AccentSubtle = Hex("#E6EEFC"),
            Cache = Hex("#12805C"),
            Input = Hex("#2563C9"),
            Output = Hex("#B4690E"),
            Warn = Hex("#C23B4B"),
            PillBg = Hex("#F5FFFFFF"),
            CardBg = Hex("#FAFFFFFF"),
            ModelSeries = [Hex("#2358D8"), Hex("#12805C"), Hex("#6D4FC7"), Hex("#B4690E"), Hex("#1B849E")]
        },
        new ThemeDefinition
        {
            Id = ThemeId.MidnightNord,
            DisplayName = "极夜蓝灰",
            IsDark = true,
            BgWindow = Hex("#131820"),
            BgSurface = Hex("#19202B"),
            BgElevated = Hex("#202936"),
            BgHover = Hex("#283445"),
            Border = Hex("#2E3B4E"),
            Divider = Hex("#243040"),
            TextPrimary = Hex("#E5ECF4"),
            TextSecondary = Hex("#93A3B8"),
            TextMuted = Hex("#63748A"),
            Accent = Hex("#6FA8DC"),
            AccentSubtle = Hex("#1D3147"),
            Cache = Hex("#4FB89D"),
            Input = Hex("#78A9E6"),
            Output = Hex("#DFAB5B"),
            Warn = Hex("#D96B78"),
            PillBg = Hex("#F0161C26"),
            CardBg = Hex("#F5171E28"),
            ModelSeries = [Hex("#6FA8DC"), Hex("#4FB89D"), Hex("#8FA3E0"), Hex("#DFAB5B"), Hex("#6AC2D4")]
        },
        new ThemeDefinition
        {
            Id = ThemeId.WarmEspresso,
            DisplayName = "暖炭金",
            IsDark = true,
            BgWindow = Hex("#141312"),
            BgSurface = Hex("#1B1918"),
            BgElevated = Hex("#23201E"),
            BgHover = Hex("#2C2825"),
            Border = Hex("#342F2B"),
            Divider = Hex("#282421"),
            TextPrimary = Hex("#EFECE8"),
            TextSecondary = Hex("#A49D94"),
            TextMuted = Hex("#756E66"),
            Accent = Hex("#C9A25B"),
            AccentSubtle = Hex("#332A1B"),
            Cache = Hex("#47AD84"),
            Input = Hex("#72A1D4"),
            Output = Hex("#D49A4A"),
            Warn = Hex("#CF6666"),
            PillBg = Hex("#F0181615"),
            CardBg = Hex("#F5191716"),
            ModelSeries = [Hex("#C9A25B"), Hex("#47AD84"), Hex("#72A1D4"), Hex("#B87E62"), Hex("#9A8CC4")]
        }
    ];

    public static IReadOnlyList<ThemeDefinition> AllThemes => Themes;

    public static ThemeDefinition GetTheme(ThemeId id)
    {
        foreach (var t in Themes)
        {
            if (t.Id == id)
                return t;
        }

        return Themes[0];
    }

    public static uint GetDwmBorderColorRef(ThemeId id)
    {
        var c = GetTheme(id).Border;
        return (uint)((c.B << 16) | (c.G << 8) | c.R);
    }

    public static void ApplyTheme(ThemeId id)
    {
        var app = System.Windows.Application.Current;
        if (app is null)
            return;

        var t = GetTheme(id);
        var res = app.Resources;

        res["BgWindowBrush"] = Freeze(t.BgWindow);
        res["BgSurfaceBrush"] = Freeze(t.BgSurface);
        res["BgElevatedBrush"] = Freeze(t.BgElevated);
        res["BgHoverBrush"] = Freeze(t.BgHover);
        res["BorderBrush"] = Freeze(t.Border);
        res["DividerBrush"] = Freeze(t.Divider);
        res["TextPrimaryBrush"] = Freeze(t.TextPrimary);
        res["TextSecondaryBrush"] = Freeze(t.TextSecondary);
        res["TextMutedBrush"] = Freeze(t.TextMuted);
        res["AccentBrush"] = Freeze(t.Accent);
        res["AccentSubtleBrush"] = Freeze(t.AccentSubtle);
        res["CacheBrush"] = Freeze(t.Cache);
        res["InputBrush"] = Freeze(t.Input);
        res["OutputBrush"] = Freeze(t.Output);
        res["WarnBrush"] = Freeze(t.Warn);
        res["PillBgBrush"] = Freeze(t.PillBg);
        res["CardBgBrush"] = Freeze(t.CardBg);
    }

    public static SolidColorBrush Freeze(MediaColor color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static MediaColor Hex(string hex)
        => (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex);
}
