using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Kemeny.Core;
using Microsoft.Win32;

namespace Kemeny.Wpf;

public partial class TimingWindow : Window
{
    private sealed record Settings(int Experts, int FirstSeed, int Repeats, int Limit,
        Accuracy Accuracy, int[] Sizes);
    private sealed record RunData(int Objects, int Seed, TimingSample[] Methods);
    private sealed record PanelParts(TimingPlot Plot, TextBlock Caption, TextBlock Detail,
        CheckBox Toggle, TextBlock LegendValue);

    private readonly List<PanelParts> charts = [];
    private readonly List<RunData> samples = [];
    private readonly List<TimingPoint> points = [];
    private Settings? settings;
    private CancellationTokenSource? running;
    private bool closed;
    private bool Found => Metric.SelectedIndex == 1;

    public TimingWindow()
    {
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        for (int i = 0; i < TimingPlot.Names.Length; i++) AddPanel(i);
        Overview.Selected += ShowPosition;
        Status.Text = "Готово к замеру. Лимиты в этом окне действуют только на новую серию графиков.";
        RefreshPlots();
    }

    private void AddPanel(int index)
    {
        string name = TimingPlot.Names[index];
        var color = TimingPlot.Colors[index];
        var panel = new DockPanel();
        var title = new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, Foreground = color, FontSize = 16 };
        var caption = new TextBlock { FontSize = 13, Margin = new Thickness(0, 2, 0, 0) };
        var detail = new TextBlock { FontSize = 12, Foreground = (Brush)FindResource("Muted"),
            Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        var plot = new TimingPlot { Cursor = Cursors.Cross, MinHeight = 125 };
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(caption, Dock.Top);
        DockPanel.SetDock(detail, Dock.Bottom);
        panel.Children.Add(title);
        panel.Children.Add(caption);
        panel.Children.Add(detail);
        panel.Children.Add(plot);
        var card = new Border
        {
            Style = (Style)FindResource("Card"), Padding = new Thickness(12, 9, 12, 8),
            Margin = new Thickness(5), Child = panel
        };
        Panels.Children.Add(card);

        var toggle = new CheckBox { IsChecked = true, Content = name, Foreground = color,
            FontWeight = FontWeights.SemiBold, VerticalContentAlignment = VerticalAlignment.Center };
        var value = new TextBlock { Margin = new Thickness(20, 2, 0, 0), FontSize = 13 };
        var legendRow = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        legendRow.Children.Add(toggle);
        legendRow.Children.Add(value);
        Legend.Children.Add(legendRow);
        charts.Add(new(plot, caption, detail, toggle, value));
        plot.Selected += point => caption.Text = point == null ? "—" :
            $"n = {point.Objects}    ·    {point.Methods[index].Label(Found)}";
        plot.MouseLeftButtonUp += (_, _) =>
        {
            for (int i = 0; i < charts.Count; i++) charts[i].Toggle.IsChecked = i == index;
            Together.IsChecked = true;
        };
        toggle.Click += (_, _) =>
        {
            if (!charts.Any(c => c.Toggle.IsChecked == true)) toggle.IsChecked = true;
            RefreshPlots();
        };
    }

    private void ShowPosition(TimingPoint? point)
    {
        Position.Text = point == null ? "Время, мс" : $"Объектов — {point.Objects}";
        for (int i = 0; i < charts.Count; i++)
        {
            var label = charts[i].LegendValue;
            if (point == null || charts[i].Toggle.IsChecked != true)
            {
                label.Text = "—";
                continue;
            }
            var m = point.Methods[i];
            label.Text = m.Label(Found);
            if (i == 5 && m.Total.HasValue) label.Text += $"  ·  доказано {m.Proofs}/{settings!.Repeats}";
        }
    }

    private void ChangeView(object sender, RoutedEventArgs e)
    {
        if (IsInitialized) RefreshPlots();
    }

    private void ShowAll(object sender, RoutedEventArgs e)
    {
        foreach (var chart in charts) chart.Toggle.IsChecked = true;
        RefreshPlots();
    }

    private void RefreshPlots()
    {
        bool ready = running != null || points.Count != 0;
        StartGuide.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        ViewOptions.IsEnabled = ready;
        bool separate = Separate.IsChecked == true;
        PanelScroll.Visibility = ready && separate ? Visibility.Visible : Visibility.Collapsed;
        Combined.Visibility = ready && !separate ? Visibility.Visible : Visibility.Collapsed;
        Hint.Text = !ready ? "" : separate ? "Нажмите на график для увеличения" : "Наведите курсор на график";
        Note.Text = (Found ? "«Найдено» — когда приложение получило порядок с итоговой суммой." : "«Всего» включает поиск и проверку результата.") +
            " Медиана показана только для полностью завершённых серий. Повторные вставки и эксперимент — эвристики.";
        bool log = Log.IsChecked == true;
        for (int i = 0; i < charts.Count; i++)
        {
            var chart = charts[i];
            chart.Plot.Update(points, [i], log, Found);
            int timeouts = points.Sum(p => p.Methods[i].Timeouts);
            int unavailable = points.Sum(p => p.Methods[i].Unavailable);
            int count = points.Count(p => p.Methods[i].Total != null);
            string info = $"Точек {count}/{points.Count}";
            if (timeouts > 0) info += $"   ·   Тайм-аутов {timeouts}";
            if (unavailable > 0) info += $"   ·   Недоступно {unavailable}";
            if (i == 5 && points.Count > 0)
                info += $"   ·   Доказано {points.Sum(p => p.Methods[i].Proofs)}/{points.Count * settings!.Repeats}";
            chart.Detail.Text = info;
            chart.Detail.ToolTip = unavailable == 0 ? info : info + Environment.NewLine +
                samples.Last(s => s.Methods[i].Status == TimingStatus.Unavailable).Methods[i].Reason;
        }
        int[] visible = Enumerable.Range(0, charts.Count).Where(i => charts[i].Toggle.IsChecked == true).ToArray();
        Overview.Update(points, visible, log, Found, overview: true);
    }

    private Settings? ReadSettings()
    {
        Settings? Invalid(TextBox input, string message)
        {
            Status.Text = message;
            Status.Foreground = Brushes.Firebrick;
            input.Focus();
            input.SelectAll();
            return null;
        }
        if (!int.TryParse(Experts.Text, out int experts) || experts is < 1 or > Rankings.MaxExperts)
            return Invalid(Experts, $"Число экспертов должно быть от 1 до {Rankings.MaxExperts}.");
        if (!int.TryParse(Repeats.Text, out int repeats) || repeats is < 1 or > 100)
            return Invalid(Repeats, "Укажите от 1 до 100 наборов для каждого размера.");
        if (!int.TryParse(Seed.Text, out int seed) || seed < 0 || seed > int.MaxValue - (repeats - 1))
            return Invalid(Seed, $"Первое зерно должно быть от 0 до {int.MaxValue - (repeats - 1)}.");
        if (!int.TryParse(Limit.Text, out int limit) || limit < 1)
            return Invalid(Limit, "Лимит поиска — целое число миллисекунд от 1.");
        int[] sizes = Sizes.SelectedIndex switch
        {
            1 => Enumerable.Range(1, 10).Select(i => i * 10).ToArray(),
            2 => Enumerable.Range(1, 20).Select(i => i * 5).ToArray(),
            3 => Enumerable.Range(2, 24).ToArray(),
            4 => Enumerable.Range(2, 99).ToArray(),
            5 => [100],
            _ => [4, 6, 8, 9, 10, 11, 12, 15, 18, 20, 22, 25, 30, 40, 50, 60, 70, 80, 90, 100]
        };
        return new(experts, seed, repeats, limit, (Accuracy)((ComboBoxItem)Tolerance.SelectedItem).Tag, sizes);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        closed = true;
        running?.Cancel();
    }

    private async void RunClick(object sender, RoutedEventArgs e)
    {
        if (running == null) await RunStudy();
        else
        {
            running.Cancel();
            Run.IsEnabled = false;
            Status.Text = "Останавливаем замеры…";
        }
    }

    private async Task RunStudy()
    {
        if (ReadSettings() is not { } config) return;
        settings = config;
        using var source = new CancellationTokenSource();
        running = source;
        Run.Content = "Остановить";
        Options.IsEnabled = Export.IsEnabled = false;
        points.Clear();
        samples.Clear();
        Bar.Value = 0;
        Bar.Maximum = config.Sizes.Length * config.Repeats;
        Status.Foreground = (Brush)FindResource("Ink");
        Status.Text = "Прогреваем методы…";
        RefreshPlots();
        string summary = $"{config.Experts} экспертов · зерно {config.FirstSeed}" +
            (config.Repeats == 1 ? "" : $"–{config.FirstSeed + config.Repeats - 1}") +
            $" · поиск {config.Limit} мс · допуск {((ComboBoxItem)Tolerance.SelectedItem).Content}";
        try
        {
            // Прогреваем также повторные вызовы коротких методов. Первый
            // запуск JIT может быть на порядки длиннее самого измерения.
            await Task.Run(() =>
            {
                int warmupLimit = Math.Min(300, config.Limit);
                for (int i = 0; i < 36; i++)
                    TimingStudy.Measure(config.Experts, 6 + i % 3, i, warmupLimit, config.Accuracy, source.Token);
                // Коротких серий недостаточно для оптимизации рекурсивного перебора.
                TimingStudy.Measure(config.Experts, 10, 0, warmupLimit, config.Accuracy, source.Token);
                TimingStudy.Measure(config.Experts, 18, 0, warmupLimit, config.Accuracy, source.Token);
            });
            foreach (var n in config.Sizes)
            {
                var group = new TimingSample[config.Repeats][];
                for (int i = 0; i < config.Repeats; i++)
                {
                    source.Token.ThrowIfCancellationRequested();
                    int seed = config.FirstSeed + i;
                    Status.Text = $"Объектов — {n}   ·   Зерно {seed}   ·   Набор {samples.Count + 1} из {Bar.Maximum}";
                    var result = await Task.Run(() => TimingStudy.Measure(config.Experts, n, seed, config.Limit,
                        config.Accuracy, source.Token));
                    source.Token.ThrowIfCancellationRequested();
                    group[i] = result;
                    samples.Add(new(n, seed, result));
                    Bar.Value = samples.Count;
                }
                points.Add(new(n, Enumerable.Range(0, charts.Count)
                    .Select(i => MethodTiming.Combine(group.Select(g => g[i]).ToArray())).ToArray()));
                RefreshPlots();
            }
            Status.Text = $"Готово   ·   {points.Count} размеров   ·   {summary}";
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            Status.Text = $"Остановлено   ·   Завершено размеров {points.Count}/{config.Sizes.Length}   ·   {summary}";
        }
        catch (Exception error)
        {
            Status.Text = $"Ошибка замера. {error.Message}";
            Status.Foreground = Brushes.Firebrick;
        }
        finally
        {
            running = null;
            if (!closed)
            {
                Run.Content = "Измерить";
                Options.IsEnabled = Run.IsEnabled = true;
                Export.IsEnabled = samples.Count > 0;
                if (points.Count == 0) RefreshPlots();
            }
        }
    }

    private void SaveCsv(object sender, RoutedEventArgs e)
    {
        if (settings == null || samples.Count == 0) return;
        var dialog = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = $"Kemeny-{settings.Experts}-experts.csv" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            using var writer = new StreamWriter(dialog.FileName, false, new UTF8Encoding(true));
            WriteCsv(writer);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, error.Message, "Не удалось сохранить CSV", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    internal void WriteCsv(TextWriter writer)
    {
        var config = settings!;
        writer.WriteLine("Эксперты;Объекты;Зерно;Метод;Найдено мс;Всего мс;Сумма;Минимум доказан методом;Статус;Лимит поиска мс;Допуск повторных вставок %;Нижняя граница метода;Остановка, мс");
        foreach (var sample in samples)
        for (int i = 0; i < sample.Methods.Length; i++)
        {
            var m = sample.Methods[i];
            string status = m.Reason ?? (m.Status switch
            {
                TimingStatus.TimedOut => "Истёк лимит времени",
                TimingStatus.Unavailable => "Метод недоступен",
                _ => "Завершено"
            });
            if (status.IndexOfAny([';', '"', '\r', '\n']) >= 0)
                status = "\"" + status.Replace("\"", "\"\"") + "\"";
            int? limit = i switch
            {
                0 or 3 or 4 or 6 => config.Limit,
                _ => null
            };
            decimal? accuracy = i == 5 ? (int)config.Accuracy / 100m : null;
            writer.WriteLine($"{config.Experts};{sample.Objects};{sample.Seed};{TimingPlot.Names[i]};" +
                $"{m.FoundAt?.TotalMilliseconds:F4};{m.Elapsed?.TotalMilliseconds:F4};{m.Total};" +
                $"{(m.Proven ? "Да" : "Нет")};{status};{limit};{accuracy};{m.LowerBound};{m.StoppedAt?.TotalMilliseconds:F4}");
        }
    }
}
