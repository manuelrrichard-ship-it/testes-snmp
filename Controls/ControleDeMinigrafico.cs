using System.Windows;
using System.Windows.Media;
using Netgatewaysaver.Converters;

namespace Netgatewaysaver.Controls;

public sealed class ControleDeMinigrafico : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(ControleDeMinigrafico),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(ControleDeMinigrafico),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ZeroBasedProperty = DependencyProperty.Register(
        nameof(ZeroBased), typeof(bool), typeof(ControleDeMinigrafico),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CapacityProperty = DependencyProperty.Register(
        nameof(Capacity), typeof(int), typeof(ControleDeMinigrafico),
        new FrameworkPropertyMetadata(60, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush? Stroke
    {
        get => (Brush?)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public bool ZeroBased
    {
        get => (bool)GetValue(ZeroBasedProperty);
        set => SetValue(ZeroBasedProperty, value);
    }

    public int Capacity
    {
        get => (int)GetValue(CapacityProperty);
        set => SetValue(CapacityProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 8 || h < 8) return;

        dc.DrawLine(new Pen(PaletaDeCores.ObterPincel("LineBrush"), 1), new Point(0, h - 0.5), new Point(w, h - 0.5));

        var values = Values;
        if (values is null || values.Count < 2) return;

        var finite = values.Where(v => !double.IsNaN(v)).ToArray();
        double min = ZeroBased ? 0 : (finite.Length > 0 ? finite.Min() : 0);
        double max = finite.Length > 0 ? finite.Max() : 1;
        if (max - min < 1e-6) max = min + 1;
        double pad = (max - min) * 0.12;
        if (!ZeroBased) min -= pad;
        max += pad;

        double step = w / Math.Max(1, Capacity - 1);
        double X(int i) => w - (values.Count - 1 - i) * step;
        double Y(double v) => h - 4 - (v - min) / (max - min) * (h - 8);

        var stroke = Stroke ?? PaletaDeCores.ObterPincel("AccentBrush");
        var lossPen = new Pen(PaletaDeCores.ObterPincel("BadBrush"), 2);

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            bool open = false;
            for (int i = 0; i < values.Count; i++)
            {
                if (double.IsNaN(values[i]))
                {
                    open = false;
                    dc.DrawLine(lossPen, new Point(X(i), h - 10), new Point(X(i), h - 1));
                    continue;
                }

                var point = new Point(X(i), Y(values[i]));
                if (!open)
                {
                    ctx.BeginFigure(point, false, false);
                    open = true;
                }
                else
                {
                    ctx.LineTo(point, true, true);
                }
            }
        }
        geometry.Freeze();
        dc.DrawGeometry(null, new Pen(stroke, 1.6) { LineJoin = PenLineJoin.Round }, geometry);

        double last = values[^1];
        if (!double.IsNaN(last))
            dc.DrawEllipse(stroke, null, new Point(X(values.Count - 1), Y(last)), 3, 3);
    }
}
