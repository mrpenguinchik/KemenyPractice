using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Kemeny.Core;

namespace Kemeny.Wpf;

internal sealed record MethodTiming(double? Found, double? Total, int Timeouts, int Unavailable, int Proofs)
{
    public static MethodTiming Combine(TimingSample[] runs)
    {
        int stopped = runs.Count(x => x.Status == TimingStatus.TimedOut);
        int unavailable = runs.Count(x => x.Status == TimingStatus.Unavailable);
        int proofs = runs.Count(x => x.Proven);
        // Не отбрасываем медленные наборы из медианы. При пропуске разрываем линию.
        if (stopped + unavailable > 0) return new(null, null, stopped, unavailable, proofs);

        static double Median(IEnumerable<TimeSpan?> values)
        {
            var times = values.Select(t => t!.Value.TotalMilliseconds).Order().ToArray();
            return (times[(times.Length - 1) / 2] + times[times.Length / 2]) / 2;
        }
        return new(Median(runs.Select(x => x.FoundAt)), Median(runs.Select(x => x.Elapsed)), 0, 0, proofs);
    }

    public string Label(bool found) => (found ? Found : Total) is double time
        ? time < 0.0001 ? "< 0,0001 мс" : $"{time:0.####} мс"
        : Timeouts > 0 ? "Лимит времени" : "Метод недоступен";
}

internal sealed record TimingPoint(int Objects, MethodTiming[] Methods);

// Малые и общий графики используют одну систему координат и одни измерения.
public sealed class TimingPlot : FrameworkElement
{
    internal static readonly string[] Names =
        ["Полный перебор", "Борда", "Переносы", "Ветви и границы", "Векторное ДП", "Повторные вставки",
            "Эксперимент · ухудшения"];
    internal static readonly Brush[] Colors = new[] { "#00766F", "#497BC7", "#8453B7", "#B56A13", "#137CA0", "#B53970",
            "#5B6B7F" }
        .Select(code => (Brush)new BrushConverter().ConvertFromString(code)!).ToArray();
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.FromRgb(224, 232, 240)), 1);
    private static readonly Pen Guide = new(Brushes.LightSlateGray, 1) { DashStyle = DashStyles.Dash };
    private static readonly Typeface Font = new("Segoe UI");
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
    private IReadOnlyList<TimingPoint> points = [];
    private int[] visible = [];
    private int last = -1;
    private bool log, found;
    private int? hover;
    private double left, width;
    internal event Action<TimingPoint?>? Selected;

    internal void Update(IReadOnlyList<TimingPoint> data, int[] methods, bool logarithmic, bool foundAt, bool overview = false)
    {
        points = data;
        visible = methods;
        log = logarithmic;
        found = foundAt;
        last = points.Count - 1;
        // В отдельной панели растягиваем измеренный участок на всю ширину.
        // В общем виде ось всегда включает все проверенные размеры.
        if (!overview && visible.Length == 1)
            while (last >= 0 && Value(last, visible[0]) == null) last--;
        if (hover > last) hover = null;
        NotifySelection();
    }

    private double? Value(int index, int method) =>
        found ? points[index].Methods[method].Found : points[index].Methods[method].Total;

    private void NotifySelection()
    {
        Selected?.Invoke(last < 0 ? null : points[hover ?? last]);
        InvalidateVisual();
    }

    private double X(int objects)
    {
        int start = points[0].Objects, end = points[last].Objects;
        return start == end ? left + width / 2 : left + width * (objects - start) / (end - start);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (last < 0) return;
        double x = e.GetPosition(this).X;
        int nearest = Enumerable.Range(0, last + 1).MinBy(i => Math.Abs(X(points[i].Objects) - x));
        if (nearest == hover) return;
        hover = nearest;
        NotifySelection();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        hover = null;
        NotifySelection();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (ActualWidth < 100 || ActualHeight < 46) return;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        void Text(string text, double x, double y, double align = 0.5)
        {
            var label = new FormattedText(text, Russian, FlowDirection.LeftToRight, Font, 12,
                (Brush)FindResource("Muted"), dpi);
            dc.DrawText(label, new Point(x - align * label.Width, y - label.Height / 2));
        }
        var values = points.SelectMany(p => visible.Select(m => found ? p.Methods[m].Found : p.Methods[m].Total))
            .OfType<double>().ToArray();
        left = 51;
        width = ActualWidth - left - 14;
        if (last < 0 || values.Length == 0)
        {
            Text(points.Count == 0 ? "Ожидаем первый замер…" : "Нет полных замеров", ActualWidth / 2, ActualHeight / 2);
            return;
        }

        double bottom = ActualHeight - 25, height = bottom - 13;
        double Transform(double v) => log ? Math.Log10(Math.Max(0.0001, v)) : v;
        double min = log ? Math.Floor(Transform(values.Min())) : 0;
        double max = log ? Math.Max(min + 1, Math.Ceiling(Transform(values.Max()))) : Math.Max(0.0001, values.Max()) * 1.06;
        int divisions = Math.Clamp((int)(height / 29), 1, 8);
        double step = log ? Math.Ceiling((max - min) / divisions) : (max - min) / divisions;
        if (!log)
        {
            double unit = Math.Pow(10, Math.Floor(Math.Log10(step)));
            step = Math.Ceiling(step / unit) * unit;
            max = Math.Ceiling(max / step) * step;
        }
        double Y(double v) => bottom - height * (v - min) / (max - min);
        for (double v = min; v <= max + step * 1e-6; v += step)
        {
            double y = Y(v);
            dc.DrawLine(GridPen, new Point(left, y), new Point(left + width, y));
            double tick = log ? Math.Pow(10, v) : v;
            string format = tick >= 100000 ? "0.#E+0" : step < 0.0001 ? "0.#####" : "0.####";
            Text(tick.ToString(format, Russian), left - 7, y, 1);
        }
        int stride = new[] { 1, 2, 5, 10, 20, 25, 50, 100 }
            .First(s => s * width / Math.Max(1, points[last].Objects - points[0].Objects) >= 43 || s == 100);
        int lo = points[0].Objects, hi = points[last].Objects;
        Text(lo.ToString(), X(lo), bottom + 14);
        for (int n = lo + stride - lo % stride; n < hi; n += stride)
        {
            if (X(n) - X(lo) < 28 || X(hi) - X(n) < 28) continue;
            Text(n.ToString(), X(n), bottom + 14);
        }
        if (hi != lo) Text(hi.ToString(), X(hi), bottom + 14);
        if (hover is int at)
        {
            double x = X(points[at].Objects);
            dc.DrawLine(Guide, new Point(x, 6), new Point(x, bottom));
        }

        foreach (int m in visible)
        {
            var pen = new Pen(Colors[m], 2);
            Point? previous = null;
            for (int i = 0; i <= last; i++)
            {
                if (Value(i, m) is not double value)
                {
                    previous = null;
                    continue;
                }
                var point = new Point(X(points[i].Objects), Y(Transform(value)));
                if (previous is Point from) dc.DrawLine(pen, from, point);
                double radius = hover == i ? 4.5 : last > 32 ? 1.5 : 2.7;
                dc.DrawEllipse(Brushes.White, pen, point, radius, radius);
                previous = point;
            }
        }
    }
}
