using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Netgatewaysaver.Converters;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Controls;

public sealed class ControleDeGrafico : FrameworkElement
{
    public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(
        nameof(Series), typeof(IReadOnlyList<SerieDoGrafico>), typeof(ControleDeGrafico),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
        nameof(Unit), typeof(string), typeof(ControleDeGrafico),
        new FrameworkPropertyMetadata("bps", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CapacityProperty = DependencyProperty.Register(
        nameof(Capacity), typeof(int), typeof(ControleDeGrafico),
        new FrameworkPropertyMetadata(60, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<SerieDoGrafico>? Series
    {
        get => (IReadOnlyList<SerieDoGrafico>?)GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    public string Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public int Capacity
    {
        get => (int)GetValue(CapacityProperty);
        set => SetValue(CapacityProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 120 || h < 70) return;

        const double left = 64, right = 12, top = 24, bottom = 10;
        var plot = new Rect(left, top, w - left - right, h - top - bottom);

        var mute = PaletaDeCores.ObterPincel("MuteBrush");
        var grid = new Pen(PaletaDeCores.ObterPincel("LineBrush"), 1);
        var series = Series ?? [];

        double max = series.SelectMany(s => s.Values).Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Max();
        max = Unit == "%" ? 100 : NiceCeiling(max <= 0 ? 1 : max);

        double Y(double value) => plot.Bottom - Math.Clamp(value / max, 0, 1) * plot.Height;

        for (int i = 0; i <= 4; i++)
        {
            double value = max * i / 4;
            double y = Y(value);
            dc.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
            Label(dc, FormatarValor(value), mute, 11, new Point(plot.Left - 8, y), true);
        }

        double step = plot.Width / Math.Max(1, Capacity - 1);

        foreach (var s in series)
        {
            var values = s.Values;
            if (values.Length < 2) continue;

            var brush = PaletaDeCores.ObterPincel(s.BrushKey);
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                bool open = false;
                for (int i = 0; i < values.Length; i++)
                {
                    if (double.IsNaN(values[i])) { open = false; continue; }

                    var point = new Point(plot.Right - (values.Length - 1 - i) * step, Y(values[i]));
                    if (!open) { ctx.BeginFigure(point, false, false); open = true; }
                    else ctx.LineTo(point, true, true);
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(null, new Pen(brush, 1.8) { LineJoin = PenLineJoin.Round }, geometry);
        }

        double x = plot.Right;
        foreach (var s in series.Reverse())
        {
            var text = MedirTexto(s.Name, 11);
            x -= text.Width + 22;
            dc.DrawRectangle(PaletaDeCores.ObterPincel(s.BrushKey), null, new Rect(x, 8, 10, 3));
            dc.DrawText(text, new Point(x + 14, 2));
            x -= 8;
        }

        if (series.All(s => s.Values.Length == 0))
            Label(dc, "Aguardando dados…", mute, 12, new Point(plot.Left + plot.Width / 2, plot.Top + plot.Height / 2), false);
    }

    private string FormatarValor(double value) => Unit == "%" ? $"{value:0}%" : FormatadorDeBytes.FormatarTaxa(value);

    private static double NiceCeiling(double value)
    {
        double exponent = Math.Pow(10, Math.Floor(Math.Log10(value)));
        double fraction = value / exponent;
        double nice = fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 2.5 ? 2.5 : fraction <= 5 ? 5 : 10;
        return nice * exponent;
    }

    private FormattedText MedirTexto(string text, double size) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size,
            PaletaDeCores.ObterPincel("MuteBrush"), VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void Label(DrawingContext dc, string text, Brush brush, double size, Point at, bool rightAligned)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double x = rightAligned ? at.X - ft.Width : at.X - ft.Width / 2;
        dc.DrawText(ft, new Point(x, at.Y - ft.Height / 2));
    }
}
