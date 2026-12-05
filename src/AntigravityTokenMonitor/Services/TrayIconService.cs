using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using AntigravityTokenMonitor.Helpers;
using AntigravityTokenMonitor.Models;

namespace AntigravityTokenMonitor.Services;

public sealed class TrayIconService : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private readonly IntPtr _hIcon;

    public event Action? OpenDetailRequested;
    public event Action? ContextMenuRequested;

    public TrayIconService()
    {
        (_trayIcon, _hIcon) = CreateProgrammaticIcon();

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "Antigravity Token 监控",
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => OpenDetailRequested?.Invoke();
        _notifyIcon.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                ContextMenuRequested?.Invoke();
        };
    }

    public void UpdateSummary(TokenSummary summary)
    {
        string sym = string.IsNullOrWhiteSpace(summary.CurrencySymbol) ? "¥" : summary.CurrencySymbol;
        string text = summary.DataPathExists
            ? $"Antigravity 5h: {TokenFormatter.FormatCompact(summary.TotalTokens)} | {TokenFormatter.FormatCurrency(summary.EstimatedCostCny, sym)} | {TokenFormatter.FormatHitRate(summary.WeightedCacheHitRate, summary.TotalCalls, compact: true)}"
            : "Antigravity Token 监控 (未找到数据目录)";

        _notifyIcon.Text = text.Length > 63 ? text[..63] : text;
    }

    private static (Icon icon, IntPtr handle) CreateProgrammaticIcon()
    {
        // Draw at 64x64 and downsample to 32x32 for crisp anti-aliased edges
        using var hires = new Bitmap(64, 64);
        using (var g = Graphics.FromImage(hires))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            using var bgBrush = new SolidBrush(Color.FromArgb(255, 18, 22, 31));
            g.FillEllipse(bgBrush, 4, 4, 56, 56);

            using var trackPen = new Pen(Color.FromArgb(90, 148, 163, 184), 5.0f);
            g.DrawEllipse(trackPen, 10, 10, 44, 44);

            using var arcPen = new Pen(Color.FromArgb(255, 52, 211, 153), 5.5f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            g.DrawArc(arcPen, 10, 10, 44, 44, -90f, 295f);

            using var boltBrush = new SolidBrush(Color.FromArgb(255, 94, 139, 255));
            PointF[] bolt =
            [
                new(34f, 18f),
                new(23f, 34f),
                new(31f, 34f),
                new(29f, 46f),
                new(41f, 30f),
                new(33f, 30f)
            ];
            g.FillPolygon(boltBrush, bolt);
        }

        using var finalBmp = new Bitmap(32, 32);
        using (var g2 = Graphics.FromImage(finalBmp))
        {
            g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g2.SmoothingMode = SmoothingMode.AntiAlias;
            g2.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g2.DrawImage(hires, 0, 0, 32, 32);
        }

        IntPtr hIcon = finalBmp.GetHicon();
        return (Icon.FromHandle(hIcon), hIcon);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
        if (_hIcon != IntPtr.Zero)
            DestroyIcon(_hIcon);
    }
}
