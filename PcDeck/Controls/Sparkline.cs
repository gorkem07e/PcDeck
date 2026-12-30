using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace PcDeck.Controls
{
    /// <summary>Small line chart showing the last N values.</summary>
    public sealed class Sparkline : FrameworkElement
    {
        readonly List<double> _values = new();
        public int Capacity { get; set; } = 60;
        public double Max { get; set; } = 100;
        public bool AutoScale { get; set; }

        public static readonly DependencyProperty StrokeProperty =
            DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(Sparkline),
                new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

        public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

        public void Push(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) v = 0;
            _values.Add(v);
            while (_values.Count > Capacity) _values.RemoveAt(0);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (_values.Count < 2 || w <= 0 || h <= 0) return;
            double max = Max;
            if (AutoScale) { max = 1; foreach (var v in _values) max = Math.Max(max, v * 1.2); }

            double step = w / (Capacity - 1);
            double x0 = w - (_values.Count - 1) * step;
            var line = new StreamGeometry();
            var fill = new StreamGeometry();
            using (var lc = line.Open())
            using (var fc = fill.Open())
            {
                for (int i = 0; i < _values.Count; i++)
                {
                    var p = new Point(x0 + i * step, h - Math.Clamp(_values[i] / max, 0, 1) * (h - 2) - 1);
                    if (i == 0) { lc.BeginFigure(p, false, false); fc.BeginFigure(new Point(p.X, h), true, true); fc.LineTo(p, false, false); }
                    else { lc.LineTo(p, true, true); fc.LineTo(p, false, false); }
                }
                fc.LineTo(new Point(w, h), false, false);
            }
            line.Freeze(); fill.Freeze();

            var color = (Stroke as SolidColorBrush)?.Color ?? Colors.White;
            var grad = new LinearGradientBrush(Color.FromArgb(70, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B), 90);
            grad.Freeze();
            dc.DrawGeometry(grad, null, fill);
            var pen = new Pen(Stroke, 2) { LineJoin = PenLineJoin.Round };
            pen.Freeze();
            dc.DrawGeometry(null, pen, line);
        }
    }
}
