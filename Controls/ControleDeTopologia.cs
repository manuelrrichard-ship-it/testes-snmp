using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Netgatewaysaver.Converters;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Controls;

public sealed class ControleDeTopologia : FrameworkElement
{
    public static readonly DependencyProperty GraphProperty = DependencyProperty.Register(
        nameof(Graph), typeof(GrafoDeTopologia), typeof(ControleDeTopologia),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, AoAlterarGrafo));

    public GrafoDeTopologia? Graph
    {
        get => (GrafoDeTopologia?)GetValue(GraphProperty);
        set => SetValue(GraphProperty, value);
    }

    private const double NodeRadius = 17;

    private readonly Dictionary<string, Point> _positions = new();
    private string _signature = "";
    private string? _dragging;

    public ControleDeTopologia()
    {
        ClipToBounds = true;
        Focusable = false;
    }

    private static void AoAlterarGrafo(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ControleDeTopologia)d).Relayout();

    private void Relayout()
    {
        var graph = Graph;
        if (graph is null || graph.Nodes.Count == 0) return;

        string signature = string.Join(';', graph.Nodes.Select(n => n.Id).Order())
                           + "#" + string.Join(';', graph.Edges.Select(e => $"{e.From}>{e.To}").Order());
        if (signature == _signature) return;
        _signature = signature;

        var ids = graph.Nodes.Select(n => n.Id).ToHashSet();
        foreach (var gone in _positions.Keys.Where(k => !ids.Contains(k)).ToList()) _positions.Remove(gone);

        bool firstLayout = _positions.Count == 0;
        foreach (var node in graph.Nodes.Where(n => !_positions.ContainsKey(n.Id)))
            _positions[node.Id] = Seed(node);

        AplicarForcas(graph, firstLayout ? 220 : 80);
    }

    private static Point Seed(NoTopologico node)
    {
        if (node.Kind == TipoDeNoTopologico.Local) return new Point(0.08, 0.5);
        if (node.Kind == TipoDeNoTopologico.Internet) return new Point(0.92, 0.5);

        int hash = 17;
        foreach (char c in node.Id) hash = unchecked(hash * 31 + c);
        double a = (hash & 0xFFFF) / 65535.0;
        double b = ((hash >> 16) & 0x7FFF) / 32767.0;
        return new Point(0.2 + a * 0.6, 0.12 + b * 0.76);
    }

    private void AplicarForcas(GrafoDeTopologia graph, int iterations)
    {
        var nodes = graph.Nodes;
        int n = nodes.Count;
        if (n < 2) return;

        var index = new Dictionary<string, int>();
        for (int i = 0; i < n; i++) index[nodes[i].Id] = i;

        var p = nodes.Select(x => _positions[x.Id]).ToArray();
        bool[] pinned = nodes.Select(x => x.Kind is TipoDeNoTopologico.Local or TipoDeNoTopologico.Internet).ToArray();
        double k = Math.Sqrt(1.0 / n) * 0.85;

        for (int iteration = 0; iteration < iterations; iteration++)
        {
            double temperature = 0.08 * (1 - (double)iteration / iterations) + 0.002;
            var dx = new double[n];
            var dy = new double[n];

            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    double vx = p[i].X - p[j].X, vy = p[i].Y - p[j].Y;
                    double dist = Math.Max(Math.Sqrt(vx * vx + vy * vy), 0.001);
                    double force = k * k / dist;
                    dx[i] += vx / dist * force; dy[i] += vy / dist * force;
                    dx[j] -= vx / dist * force; dy[j] -= vy / dist * force;
                }
            }

            foreach (var edge in graph.Edges)
            {
                if (!index.TryGetValue(edge.From, out int a) || !index.TryGetValue(edge.To, out int b)) continue;
                double vx = p[a].X - p[b].X, vy = p[a].Y - p[b].Y;
                double dist = Math.Max(Math.Sqrt(vx * vx + vy * vy), 0.001);
                double force = dist * dist / k;
                dx[a] -= vx / dist * force; dy[a] -= vy / dist * force;
                dx[b] += vx / dist * force; dy[b] += vy / dist * force;
            }

            for (int i = 0; i < n; i++)
            {
                if (pinned[i]) continue;

                dx[i] += (0.5 - p[i].X) * 0.15;
                dy[i] += (0.5 - p[i].Y) * 0.15;

                double length = Math.Max(Math.Sqrt(dx[i] * dx[i] + dy[i] * dy[i]), 1e-9);
                double move = Math.Min(length, temperature);
                p[i] = new Point(
                    Math.Clamp(p[i].X + dx[i] / length * move, 0.06, 0.94),
                    Math.Clamp(p[i].Y + dy[i] / length * move, 0.08, 0.92));
            }
        }

        for (int i = 0; i < n; i++) _positions[nodes[i].Id] = p[i];
    }

    private Rect Area => new(46, 34, Math.Max(10, ActualWidth - 92), Math.Max(10, ActualHeight - 84));

    private Point ConverterParaPixels(Point normalized) =>
        new(Area.Left + normalized.X * Area.Width, Area.Top + normalized.Y * Area.Height);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var mouse = e.GetPosition(this);
        foreach (var node in Graph?.Nodes ?? [])
        {
            if (!_positions.TryGetValue(node.Id, out var pos)) continue;
            if ((ConverterParaPixels(pos) - mouse).Length <= NodeRadius + 4)
            {
                _dragging = node.Id;
                CaptureMouse();
                e.Handled = true;
                return;
            }
        }
        base.OnMouseLeftButtonDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging is null) return;

        var mouse = e.GetPosition(this);
        _positions[_dragging] = new Point(
            Math.Clamp((mouse.X - Area.Left) / Area.Width, 0.02, 0.98),
            Math.Clamp((mouse.Y - Area.Top) / Area.Height, 0.02, 0.98));
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_dragging is null) return;
        _dragging = null;
        ReleaseMouseCapture();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 160 || h < 120) return;

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        var graph = Graph;
        var mute = PaletaDeCores.ObterPincel("MuteBrush");
        if (graph is null || graph.Nodes.Count == 0)
        {
            Text(dc, "Nenhum dispositivo para mostrar ainda.", mute, 13, new Point(w / 2, h / 2), TextAlignment.Center);
            return;
        }

        var accent = PaletaDeCores.ObterCor("AccentBrush");
        var good = PaletaDeCores.ObterCor("GoodBrush");
        var ink = PaletaDeCores.ObterCor("InkBrush");

        foreach (var edge in graph.Edges)
        {
            if (!_positions.TryGetValue(edge.From, out var a) || !_positions.TryGetValue(edge.To, out var b)) continue;
            Point pa = ConverterParaPixels(a), pb = ConverterParaPixels(b);

            Pen pen;
            if (edge.IsLink)
            {
                pen = new Pen(new SolidColorBrush(good), 1.6) { DashStyle = new DashStyle([4, 3], 0) };
            }
            else
            {
                double thickness = 1.2 + 6 * Math.Clamp(Math.Log10(1 + edge.Weight) / 9.0, 0, 1);
                pen = new Pen(new SolidColorBrush(Color.FromArgb(190, accent.R, accent.G, accent.B)), thickness);
            }
            dc.DrawLine(pen, pa, pb);

            if (edge.Label.Length > 0)
            {
                var mid = new Point((pa.X + pb.X) / 2, (pa.Y + pb.Y) / 2);
                var ft = MedirTexto(edge.Label, 10.5, edge.IsLink ? PaletaDeCores.ObterPincel("GoodBrush") : PaletaDeCores.ObterPincel("TextBrush"));
                var box = new Rect(mid.X - ft.Width / 2 - 4, mid.Y - ft.Height / 2 - 1, ft.Width + 8, ft.Height + 2);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(220, ink.R, ink.G, ink.B)), null, box, 3, 3);
                dc.DrawText(ft, new Point(box.X + 4, box.Y + 1));
            }
        }

        foreach (var node in graph.Nodes)
        {
            if (!_positions.TryGetValue(node.Id, out var pos)) continue;
            var center = ConverterParaPixels(pos);
            var color = ObterCor(node.Kind);

            if (node.Alarm)
                dc.DrawEllipse(null, new Pen(PaletaDeCores.ObterPincel("BadBrush"), 3), center, NodeRadius + 5, NodeRadius + 5);

            var fill = new SolidColorBrush(Color.FromArgb(70, color.R, color.G, color.B));
            var stroke = new Pen(new SolidColorBrush(color), 2);
            if (node.Kind == TipoDeNoTopologico.Internet) stroke.DashStyle = new DashStyle([3, 2], 0);
            dc.DrawEllipse(fill, stroke, center, NodeRadius, NodeRadius);

            var letter = MedirTexto(ObterLetra(node.Kind), 13, new SolidColorBrush(color));
            dc.DrawText(letter, new Point(center.X - letter.Width / 2, center.Y - letter.Height / 2));

            string label = node.Label.Length > 22 ? node.Label[..21] + "…" : node.Label;
            Text(dc, label, PaletaDeCores.ObterPincel("TextBrush"), 12, new Point(center.X, center.Y + NodeRadius + 10), TextAlignment.Center);
            if (node.Sub.Length > 0)
                Text(dc, node.Sub, mute, 10.5, new Point(center.X, center.Y + NodeRadius + 24), TextAlignment.Center);
        }

        DesenharLegenda(dc, h);
    }

    private void DesenharLegenda(DrawingContext dc, double h)
    {
        var items = new (string Name, TipoDeNoTopologico Kind)[]
        {
            ("Este PC", TipoDeNoTopologico.Local), ("Gateway/roteador", TipoDeNoTopologico.Gateway), ("Switch", TipoDeNoTopologico.Switch),
            ("Equipamento", TipoDeNoTopologico.Device), ("Host", TipoDeNoTopologico.Host), ("Internet", TipoDeNoTopologico.Internet)
        };

        double x = 16, y = h - 18;
        foreach (var (name, kind) in items)
        {
            var color = ObterCor(kind);
            dc.DrawEllipse(new SolidColorBrush(color), null, new Point(x + 5, y), 5, 5);
            var ft = MedirTexto(name, 11, PaletaDeCores.ObterPincel("MuteBrush"));
            dc.DrawText(ft, new Point(x + 14, y - ft.Height / 2));
            x += ft.Width + 34;
        }
    }

    private static Color ObterCor(TipoDeNoTopologico kind) => kind switch
    {
        TipoDeNoTopologico.Local => PaletaDeCores.ObterCor("AccentBrush"),
        TipoDeNoTopologico.Gateway => PaletaDeCores.ObterCor("InfoBrush"),
        TipoDeNoTopologico.Switch => PaletaDeCores.ObterCor("GoodBrush"),
        TipoDeNoTopologico.Device => Color.FromRgb(0xB5, 0x8C, 0xE6),
        TipoDeNoTopologico.Internet => PaletaDeCores.ObterCor("TextBrush"),
        _ => PaletaDeCores.ObterCor("MuteBrush")
    };

    private static string ObterLetra(TipoDeNoTopologico kind) => kind switch
    {
        TipoDeNoTopologico.Local => "PC",
        TipoDeNoTopologico.Gateway => "R",
        TipoDeNoTopologico.Switch => "S",
        TipoDeNoTopologico.Device => "D",
        TipoDeNoTopologico.Internet => "◌",
        _ => "H"
    };

    private FormattedText MedirTexto(string text, double size, Brush brush) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size,
            brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void Text(DrawingContext dc, string text, Brush brush, double size, Point at, TextAlignment align)
    {
        var ft = MedirTexto(text, size, brush);
        double x = align == TextAlignment.Center ? at.X - ft.Width / 2 : at.X;
        dc.DrawText(ft, new Point(x, at.Y - ft.Height / 2));
    }
}
