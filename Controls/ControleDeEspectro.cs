using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Netgatewaysaver.Converters;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Controls;

public sealed class ControleDeEspectro : FrameworkElement
{
    public static readonly DependencyProperty NetworksProperty = DependencyProperty.Register(
        nameof(Networks), typeof(IReadOnlyList<RedeWifi>), typeof(ControleDeEspectro),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BandProperty = DependencyProperty.Register(
        nameof(Band), typeof(FaixaWifi), typeof(ControleDeEspectro),
        new FrameworkPropertyMetadata(FaixaWifi.Ghz24, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<RedeWifi>? Networks
    {
        get => (IReadOnlyList<RedeWifi>?)GetValue(NetworksProperty);
        set => SetValue(NetworksProperty, value);
    }

    public FaixaWifi Band
    {
        get => (FaixaWifi)GetValue(BandProperty);
        set => SetValue(BandProperty, value);
    }

    private static readonly Color[] Hues =
    [
        Color.FromRgb(0x6F, 0xA8, 0xDC), Color.FromRgb(0xB5, 0x8C, 0xE6),
        Color.FromRgb(0xE2, 0x7A, 0xA6), Color.FromRgb(0x5F, 0xD0, 0xD8),
        Color.FromRgb(0x9B, 0xD1, 0x6F), Color.FromRgb(0xE3, 0xA0, 0x6B),
        Color.FromRgb(0x8C, 0x9E, 0xFF), Color.FromRgb(0xD6, 0xD2, 0x6B)
    ];

    protected override void OnRender(DrawingContext drawingContext)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 120 || h < 120) return;

        const double left = 44, right = 16, top = 26, bottom = 32;
        var plot = new Rect(left, top, w - left - right, h - top - bottom);
        var nets = Networks ?? [];
        var (f0, f1) = FrequencyRange(nets);

        double X(double mhz) => plot.Left + (mhz - f0) / (f1 - f0) * plot.Width;
        double Y(double dbm) => plot.Bottom - (Math.Clamp(dbm, -100, -30) + 100) / 70.0 * plot.Height;

        var mute = PaletaDeCores.ObterPincel("MuteBrush");
        var text = PaletaDeCores.ObterPincel("TextBrush");
        var gridPen = new Pen(PaletaDeCores.ObterPincel("LineBrush"), 1);

        Label(drawingContext, "dBm", mute, 11, new Point(plot.Left - 8, top - 16), TextAlignment.Right);
        foreach (int dbm in new[] { -90, -70, -50, -30 })
        {
            double y = Y(dbm);
            drawingContext.DrawLine(gridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            Label(drawingContext, dbm.ToString(CultureInfo.CurrentUICulture), mute, 11, new Point(plot.Left - 8, y), TextAlignment.Right);
        }
        drawingContext.DrawLine(gridPen, new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));

        foreach (var (channel, mhz) in Ticks(nets))
            Label(drawingContext, channel.ToString(CultureInfo.CurrentUICulture), mute, 11, new Point(X(mhz), plot.Bottom + 16), TextAlignment.Center);

        if (nets.Count == 0)
        {
            Label(drawingContext, "Nenhuma rede detectada nesta faixa", mute, 13,
                new Point(plot.Left + plot.Width / 2, plot.Top + plot.Height / 2), TextAlignment.Center);
            return;
        }

        double halfMhz = Band == FaixaWifi.Ghz24 ? 11 : 10;
        var accent = PaletaDeCores.ObterCor("AccentBrush");

        foreach (var n in nets.OrderBy(n => n.IsConnected).ThenBy(n => n.Rssi))
        {
            double cx = X(n.FrequencyMhz);
            double hw = Math.Max(10, X(n.FrequencyMhz + halfMhz) - cx);
            double yTop = Y(n.Rssi), yBase = plot.Bottom;

            var color = n.IsConnected ? accent : HueFor(n.Ssid);
            var fill = new SolidColorBrush(Color.FromArgb(n.IsConnected ? (byte)90 : (byte)38, color.R, color.G, color.B));
            var pen = new Pen(new SolidColorBrush(color), n.IsConnected ? 2.5 : 1.25) { LineJoin = PenLineJoin.Round };

            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(new Point(cx - hw, yBase), true, true);
                ctx.BezierTo(new Point(cx - hw * 0.55, yBase), new Point(cx - hw * 0.45, yTop), new Point(cx, yTop), true, false);
                ctx.BezierTo(new Point(cx + hw * 0.45, yTop), new Point(cx + hw * 0.55, yBase), new Point(cx + hw, yBase), true, false);
            }
            geometry.Freeze();
            drawingContext.DrawGeometry(fill, pen, geometry);
        }

        var labeled = nets.OrderByDescending(n => n.Rssi).Take(8).Concat(nets.Where(n => n.IsConnected)).Distinct();
        foreach (var n in labeled)
        {
            string name = n.DisplaySsid.Length > 18 ? n.DisplaySsid[..17] + "…" : n.DisplaySsid;
            Label(drawingContext, name, n.IsConnected ? PaletaDeCores.ObterPincel("AccentBrush") : text, 11,
                new Point(X(n.FrequencyMhz), Y(n.Rssi) - 10), TextAlignment.Center);
        }
    }

    private (double, double) FrequencyRange(IReadOnlyList<RedeWifi> nets)
    {
        if (Band == FaixaWifi.Ghz24) return (2397, 2487);
        if (nets.Count == 0) return Band == FaixaWifi.Ghz5 ? (5170, 5330) : (5925, 6125);

        double lo = nets.Min(n => n.FrequencyMhz) - 50;
        double hi = nets.Max(n => n.FrequencyMhz) + 50;
        if (hi - lo < 240)
        {
            double mid = (lo + hi) / 2;
            (lo, hi) = (mid - 120, mid + 120);
        }
        return (lo, hi);
    }

    private IEnumerable<(int Channel, double Mhz)> Ticks(IReadOnlyList<RedeWifi> nets)
    {
        if (Band == FaixaWifi.Ghz24)
            return Enumerable.Range(1, 13).Select(c => (c, 2407.0 + 5 * c));

        return nets.Select(n => (n.Channel, (double)n.FrequencyMhz)).Distinct();
    }

    private static Color HueFor(string ssid)
    {
        int hash = 17;
        foreach (char c in ssid) hash = unchecked(hash * 31 + c);
        return Hues[(hash & int.MaxValue) % Hues.Length];
    }

    private void Label(DrawingContext dc, string value, Brush brush, double size, Point at, TextAlignment align)
    {
        var ft = new FormattedText(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double x = align switch
        {
            TextAlignment.Center => at.X - ft.Width / 2,
            TextAlignment.Right => at.X - ft.Width,
            _ => at.X
        };
        dc.DrawText(ft, new Point(x, at.Y - ft.Height / 2));
    }
}
