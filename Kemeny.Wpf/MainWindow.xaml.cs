using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Kemeny.Core;

namespace Kemeny.Wpf;

public partial class MainWindow : Window
{
    private DataTable input = new();
    private CancellationTokenSource? calculation;
    private CancellationTokenSource? enumeration;
    private CancellationTokenSource? precisionChange;
    private CancellationTokenSource? proofRun;
    private readonly Dictionary<Accuracy, (Solution Solution, ReinsertionDetails Details)> precisionRuns = new();
    private Comparison? latestSnapshot;
    private int[,]? displayedRanks;
    private Accuracy SelectedAccuracy => (Accuracy)((ComboBoxItem)AccuracyPicker.SelectedItem).Tag;
    private bool hasResults;
    private bool showIntroduction = true;
    private bool showVectorExample;
    private TimingWindow? graphs;
    private SearchSettings settings = SearchSettings.Load();
    private SearchSettings activeSettings = new();
    private int proofSeconds;
    private bool proofTimedOut;
    private int ExpertCount => input.Rows.Count - 1;
    private int ObjectCount => input.Columns.Count - 1;

    public MainWindow()
    {
        InitializeComponent();
        UpdateLimits();
        AccuracyPicker.SelectionChanged += ChangeAccuracy;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
    }

    private static string NameOf(int index) =>
        index < 26 ? ((char)('A' + index)).ToString()
            : $"{(char)('A' + index / 26 - 1)}{(char)('A' + index % 26)}";

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        LoadTrap(sender, e);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        proofRun?.Cancel();
        precisionChange?.Cancel();
        calculation?.Cancel();
    }

    private void LayoutSizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Оставляем место для вкладок и таблиц даже при минимальной высоте окна.
        ResultsScroll.MaxHeight = Math.Max(140, e.NewSize.Height - 445);
        Results.Resources["MethodDetailsVisibility"] = e.NewSize.Height < 905
            ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        var dialog = new SearchSettingsWindow(settings) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        settings = dialog.Value;
        UpdateLimits();
    }

    private void UpdateLimits() => Limits.Content = settings.Seconds == 0
        ? "Лимиты · без таймера" : $"Лимиты · {settings.Seconds} с";

    private void OpenGraphs(object sender, RoutedEventArgs e)
    {
        if (graphs == null)
        {
            graphs = new TimingWindow { Owner = this };
            graphs.Closed += (_, _) => graphs = null;
            graphs.Show();
        }
        if (graphs.WindowState == WindowState.Minimized) graphs.WindowState = WindowState.Normal;
        graphs.Activate();
    }

    private void OpenExamples(object sender, RoutedEventArgs e)
    {
        Examples.ContextMenu.PlacementTarget = Examples;
        Examples.ContextMenu.IsOpen = true;
    }

    private void LoadTrap(object sender, RoutedEventArgs e) => LoadExample("Перенос через соседей", new int[,]
    {
        { 3, 1, 5, 2, 4 }, { 1, 2, 3, 5, 4 }, { 5, 1, 4, 2, 3 }, { 1, 2, 3, 4, 5 },
        { 2, 4, 3, 5, 1 }, { 4, 5, 1, 2, 3 }, { 4, 3, 5, 1, 2 }
    });

    private void LoadSample(object sender, RoutedEventArgs e) => LoadExample("Пример A–D", new int[,]
    {
        { 1, 2, 3, 4 }, { 2, 1, 4, 3 }, { 1, 3, 2, 4 }
    });

    private void LoadTies(object sender, RoutedEventArgs e) => LoadExample("Равные места", new int[,]
    {
        { 1, 1, 3, 4 }, { 2, 1, 2, 4 }, { 1, 2, 3, 3 }
    });

    private void LoadCycle(object sender, RoutedEventArgs e) => LoadExample("Цикл Кондорсе", new int[,]
    {
        { 1, 2, 3 }, { 3, 1, 2 }, { 2, 3, 1 }
    });

    private void LoadTiming(object sender, RoutedEventArgs e) => LoadGeneratedExample("Сравнение времени", 12);
    private void LoadLong(object sender, RoutedEventArgs e) => LoadGeneratedExample("Долгий перебор", 21);
    private void LoadLocalMinimum(object sender, RoutedEventArgs e) =>
        LoadGeneratedExample("Локальный минимум", 8, 26, showVector: true);
    private void LoadReinsertion(object sender, RoutedEventArgs e) =>
        LoadGeneratedExample("Повторные вставки", 21, 2334, showVector: true);
    private void LoadPrecision(object sender, RoutedEventArgs e) =>
        LoadGeneratedExample("Проверка точности", 50, 651150144, showVector: true, experts: 100);
    private void LoadPair12(object sender, RoutedEventArgs e) => LoadGeneratedExample("Доказательство по паре", 12, 39, true);
    private void LoadPair16(object sender, RoutedEventArgs e) => LoadGeneratedExample("Доказательство по паре", 16, 63, true);
    private void LoadPair21A(object sender, RoutedEventArgs e) => LoadGeneratedExample("Доказательство по паре", 21, 3, true);
    private void LoadPair21B(object sender, RoutedEventArgs e) => LoadGeneratedExample("Доказательство по паре", 21, 52, true);
    private void LoadRank19(object sender, RoutedEventArgs e) => LoadGeneratedExample("Проверка по местам", 50, 19, true, 100);
    private void LoadRank31(object sender, RoutedEventArgs e) => LoadGeneratedExample("Проверка по местам", 50, 31, true, 100);
    private void LoadRank90(object sender, RoutedEventArgs e) => LoadGeneratedExample("Проверка по местам", 50, 90, true, 100);
    private void LoadWide69(object sender, RoutedEventArgs e) => LoadGeneratedExample("Проверка по местам", 100, 69, true, 100);
    private void LoadWide97(object sender, RoutedEventArgs e) => LoadGeneratedExample("Проверка по местам", 100, 97, true, 100);
    private void LoadWide87(object sender, RoutedEventArgs e) => LoadGeneratedExample("Проверка по местам", 100, 87, true, 100);
    private void LoadWide7(object sender, RoutedEventArgs e) => LoadGeneratedExample("Проверка по местам", 100, 7, true, 100);

    private async void LoadGeneratedExample(string title, int objects, int seed = 22, bool showVector = false,
        int experts = 11)
    {
        Seed.Text = seed.ToString();
        showVectorExample = showVector;
        await ReplaceInput($"{title}   ·   Зерно {seed}", Rankings.Generate(experts, objects, seed));
    }

    private async void LoadExample(string label, int[,] ranks)
    {
        Seed.Clear();
        await ReplaceInput(label, ranks);
    }

    private async void GenerateClick(object sender, RoutedEventArgs e) => await GenerateInput(false);

    private async void GenerateTiesClick(object sender, RoutedEventArgs e) => await GenerateInput(true);

    private async Task GenerateInput(bool withTies)
    {
        if (!TryReadDimensions(out int m, out int n)) return;
        int seed = Random.Shared.Next();
        if (!string.IsNullOrWhiteSpace(Seed.Text) && !int.TryParse(Seed.Text, out seed))
        {
            InvalidParameter(Seed, "Введите целое число от −2147483648 до 2147483647 или оставьте поле пустым.");
            return;
        }
        var ranks = withTies ? Rankings.GenerateWithTies(m, n, seed) : Rankings.Generate(m, n, seed);
        string label = withTies ? "Случайный набор с равенствами" : "Случайный набор";
        await ReplaceInput($"{label}   ·   Зерно {seed}", ranks);
    }

    private void ManualInputClick(object sender, RoutedEventArgs e)
    {
        if (!TryReadDimensions(out int m, out int n)) return;
        Seed.Clear();
        SourceLabel.Text = $"Ручной ввод   ·   {m} × {n}";
        Hint.Text = $"Введите места от 1 до {n}, начиная с 1. Равным объектам дайте одинаковое место. Нажмите «Сравнить».";
        Details.SelectedIndex = 0;
        input.ColumnChanged -= RankChanged;
        Results.ItemsSource = null;
        input = NewTable(["Эксперт", .. Enumerable.Range(0, n).Select(NameOf)]);
        for (int expert = 0; expert < m; expert++)
        {
            var row = input.NewRow();
            row[0] = $"Эксперт {expert + 1}";
            input.Rows.Add(row);
        }
        input.Rows.Add("Среднее");
        input.ColumnChanged += RankChanged;
        ShowTable(Ranks, input);
        ClearResults("Таблица пустая. Заполните ранги и нажмите «Сравнить».");
        if (input.Rows.Count > 0)
        {
            var row = input.DefaultView[0];
            var column = Ranks.Columns[1];
            Ranks.CurrentCell = new DataGridCellInfo(row, column);
            Ranks.ScrollIntoView(row, column);
            Ranks.Focus();
        }
    }

    private bool TryReadDimensions(out int experts, out int objects)
    {
        objects = 0;
        if (!int.TryParse(Experts.Text, out experts) || experts is < 1 or > Rankings.MaxExperts)
        {
            InvalidParameter(Experts, $"Введите число экспертов от 1 до {Rankings.MaxExperts}.");
            return false;
        }
        if (!int.TryParse(Objects.Text, out objects) || objects is < 2 or > Rankings.MaxObjects)
        {
            InvalidParameter(Objects, $"Введите число объектов от 2 до {Rankings.MaxObjects}.");
            return false;
        }
        return true;
    }

    private void InvalidParameter(TextBox field, string message)
    {
        MessageBox.Show(this, message, "Параметры генерации", MessageBoxButton.OK, MessageBoxImage.Information);
        field.Focus();
        field.SelectAll();
    }

    private async Task ReplaceInput(string label, int[,] ranks)
    {
        int m = ranks.GetLength(0), n = ranks.GetLength(1);
        Experts.Text = m.ToString();
        Objects.Text = n.ToString();
        SourceLabel.Text = $"{label}   ·   {m} × {n}";
        Hint.Text = $"Места от 1 до {n}. Одинаковые числа означают равенство. В строке «Среднее» учтены разделённые места.";
        Details.SelectedIndex = 0;
        input.ColumnChanged -= RankChanged;
        Results.ItemsSource = null;
        input = NewTable(["Эксперт", .. Enumerable.Range(0, n).Select(NameOf)]);
        for (int e = 0; e < m; e++)
        {
            var row = input.NewRow();
            row[0] = $"Эксперт {e + 1}";
            for (int i = 0; i < n; i++) row[i + 1] = ranks[e, i].ToString();
            input.Rows.Add(row);
        }
        input.Rows.Add("Среднее");
        input.ColumnChanged += RankChanged;
        ShowTable(Ranks, input);
        await Calculate(ranks);
    }

    private void BeginRankEdit(object sender, DataGridBeginningEditEventArgs e)
    {
        if (((DataRowView)e.Row.Item).Row == input.Rows[ExpertCount]) e.Cancel = true;
    }

    private void RankChanged(object sender, DataColumnChangeEventArgs e)
    {
        if (e.Row == input.Rows[ExpertCount]) return;
        SourceLabel.Text = $"Ручной ввод   ·   {ExpertCount} × {ObjectCount}";
        ClearResults("Ранги изменены. Нажмите «Сравнить», чтобы обновить результаты.");
    }

    private async void CompareClick(object sender, RoutedEventArgs e)
    {
        if (calculation != null)
        {
            proofRun?.Cancel();
            calculation.Cancel();
            return;
        }

        if (!Ranks.CommitEdit(DataGridEditingUnit.Cell, true) ||
            !Ranks.CommitEdit(DataGridEditingUnit.Row, true)) return;
        var ranks = new int[ExpertCount, ObjectCount];
        for (int expert = 0; expert < ExpertCount; expert++)
        {
            bool hasFirst = false;
            for (int i = 0; i < ObjectCount; i++)
            {
                bool parsed = int.TryParse(input.Rows[expert][i + 1].ToString(), out int rank);
                if (!parsed || rank < 1 || rank > ObjectCount)
                {
                    Details.SelectedIndex = 0;
                    var problem = $"нужно целое число от 1 до {ObjectCount}";
                    ClearResults($"Эксперт {expert + 1}, объект {NameOf(i)} — {problem}.", error: true);
                    var row = input.DefaultView[expert];
                    var column = Ranks.Columns[i + 1];
                    Ranks.CurrentCell = new DataGridCellInfo(row, column);
                    Ranks.ScrollIntoView(row, column);
                    Ranks.Focus();
                    return;
                }
                hasFirst |= rank == 1;
                ranks[expert, i] = rank;
            }
            if (!hasFirst)
            {
                Details.SelectedIndex = 0;
                ClearResults($"Эксперт {expert + 1} — укажите первое место хотя бы для одного объекта.", error: true);
                Ranks.ScrollIntoView(input.DefaultView[expert]);
                return;
            }
        }
        await Calculate(ranks);
    }

    private void StopEnumerationClick(object sender, RoutedEventArgs e)
    {
        StopEnumeration.IsEnabled = false;
        enumeration?.Cancel();
    }

    private async void ChangeAccuracy(object sender, SelectionChangedEventArgs e)
    {
        ProofStatus.Text = "";
        if (latestSnapshot is not { } snapshot || displayedRanks is not { } ranks) return;
        var accuracy = SelectedAccuracy;
        if (!precisionRuns.ContainsKey(accuracy))
        {
            using var change = new CancellationTokenSource();
            precisionChange = change;
            AccuracyPicker.IsEnabled = false;
            AccuracyStatus.Text = "Проверяем допуск…";
            try
            {
                var run = await Task.Run(() =>
                    Rankings.Refine(ranks, snapshot.Local, snapshot.Votes, accuracy, change.Token));
                if (change.IsCancellationRequested) return;
                precisionRuns[accuracy] = run;
            }
            catch (OperationCanceledException) when (change.IsCancellationRequested) { return; }
            finally
            {
                if (precisionChange == change)
                {
                    precisionChange = null;
                    AccuracyPicker.IsEnabled = true;
                }
            }
        }
        // Пока считался новый допуск, могли обновиться результаты других методов.
        DisplayResults(ranks, latestSnapshot!, calculation != null);
    }

    private async void ProveClick(object sender, RoutedEventArgs e)
    {
        if (proofRun != null)
        {
            proofRun.Cancel();
            return;
        }
        await RunProof(0);
    }

    private async Task RunProof(int seconds, bool automatic = false)
    {
        if (latestSnapshot is not { } snapshot || displayedRanks is not { } ranks ||
            SelectedAccuracy != Accuracy.Exact || precisionChange != null) return;

        using var source = new CancellationTokenSource();
        using var deadline = new CancellationTokenSource();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(source.Token, deadline.Token);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        if (seconds > 0) deadline.CancelAfter(seconds * 1000);
        proofSeconds = seconds;
        proofTimedOut = false;
        proofRun = source;
        AccuracyPicker.IsEnabled = false;
        ProveButton.Content = "Остановить доказательство";
        ProofStatus.Text = "Уточняем нижнюю границу…";
        DisplayResults(ranks, snapshot, calculation != null);
        var progress = new Progress<ProofProgress>(p =>
        {
            if (proofRun != source || linked.IsCancellationRequested) return;
            string stage = p.States == 0 ? $"Проходов по тройкам — {p.Passes}"
                : $"Обработано состояний — {p.States:N0} · Макс. глубина — {p.Depth}";
            ProofStatus.Text = $"{stage} · Граница по тройкам — {p.LowerBound}";
        });
        try
        {
            var run = await Task.Run(() => Rankings.Refine(ranks, snapshot.Local, snapshot.Votes,
                Accuracy.Exact, linked.Token, untilProof: true, progress: progress));
            linked.Token.ThrowIfCancellationRequested();
            if (proofRun != source) return;
            if (automatic)
            {
                var first = snapshot.Reinserted;
                run.Solution = run.Solution with
                {
                    Elapsed = first.Elapsed + timer.Elapsed,
                    FoundAt = run.Solution.Total == first.Total ? first.FoundAt
                        : first.Elapsed + (run.Solution.FoundAt - snapshot.Local.Elapsed)
                };
            }
            precisionRuns[Accuracy.Exact] = run;
            ProofStatus.Text = "";
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            if (proofRun != source) return;
            proofTimedOut = !source.IsCancellationRequested && deadline.IsCancellationRequested;
            if (automatic)
                precisionRuns[Accuracy.Exact] = (snapshot.Reinserted with
                    { Elapsed = snapshot.Reinserted.Elapsed + timer.Elapsed }, snapshot.Reinsertion);
            ProofStatus.Text = proofTimedOut
                ? $"Истёк лимит {seconds} с. Сохранён быстрый результат. Можно продолжить без таймера."
                : "Проверка остановлена. Сохранён быстрый результат.";
        }
        catch (Exception ex) when (ex is OverflowException or InvalidOperationException)
        {
            if (proofRun == source)
                ProofStatus.Text = $"Проверка прервана. {ex.Message} Сохранён быстрый результат.";
        }
        finally
        {
            if (proofRun == source)
            {
                proofRun = null;
                ProveButton.Content = "До доказательства";
                if (latestSnapshot != null) DisplayResults(ranks, latestSnapshot, calculation != null);
            }
        }
    }

    private async Task Calculate(int[,] ranks)
    {
        using var source = new CancellationTokenSource();
        using var stop = new CancellationTokenSource();
        enumeration = stop;
        StopEnumeration.IsEnabled = true;
        calculation = source;
        Generator.IsEnabled = Examples.IsEnabled = false;
        CompareButton.Content = "Остановить всё";
        CompareButton.ToolTip = "Остановить расчёт";
        Ranks.IsReadOnly = true;
        Comparison? latest = null;
        try
        {
            ClearResults("Вычисляем расстояния и сравниваем порядки…");
            activeSettings = settings;
            var options = activeSettings;
            var accuracy = SelectedAccuracy;
            bool autoProof = options.ExtendInsertions && accuracy == Accuracy.Exact;
            void StartProofIfNeeded(Comparison snapshot)
            {
                if (!autoProof || source.IsCancellationRequested) return;
                autoProof = false;
                if (!snapshot.Reinserted.Proven && proofRun == null)
                    _ = RunProof(options.Seconds, automatic: true);
            }
            var progress = new Progress<Comparison>(snapshot =>
            {
                if (calculation != source) return;
                latest = snapshot;
                DisplayResults(ranks, snapshot, running: true);
                StartProofIfNeeded(snapshot);
            });
            bool warmUp = showIntroduction;
            var result = await Task.Run(() =>
            {
                // Прогрев повторных вставок не должен блокировать окно.
                if (warmUp) Rankings.Compare(Rankings.Generate(11, 8, 26), source.Token);
                return Rankings.Compare(ranks, source.Token, progress, stop.Token, accuracy);
            }, source.Token);
            source.Token.ThrowIfCancellationRequested();
            DisplayResults(ranks, result);
            StartProofIfNeeded(result);
        }
        catch (OperationCanceledException)
        {
            if (latest == null) ClearResults("Расчёт отменён. Исходные ранги сохранены.");
            else DisplayResults(ranks, latest);
        }
        finally
        {
            showVectorExample = false;
            Ranks.IsReadOnly = false;
            Generator.IsEnabled = Examples.IsEnabled = true;
            CompareButton.Content = "Сравнить";
            CompareButton.ToolTip = "Рассчитать результаты для текущей таблицы";
            StopEnumeration.Visibility = Visibility.Collapsed;
            enumeration = null;
            calculation = null;
            AccuracyPicker.IsEnabled = precisionChange == null && proofRun == null;
        }
    }

    private void ClearResults(string text, bool error = false)
    {
        proofRun?.Cancel();
        proofRun = null;
        proofTimedOut = false;
        ProveButton.Content = "До доказательства";
        ProveButton.Visibility = Visibility.Collapsed;
        ProofStatus.Text = "";
        precisionChange?.Cancel();
        precisionChange = null;
        latestSnapshot = null;
        displayedRanks = null;
        precisionRuns.Clear();
        AccuracyStatus.Text = "";
        AccuracyPicker.IsEnabled = calculation == null;
        if (hasResults || Results.ItemsSource == null)
        {
            hasResults = false;
            ShowMethods(null);
            for (int i = 1; i <= ObjectCount; i++) input.Rows[ExpertCount][i] = "—";
            Pairs.ItemsSource = Orders.ItemsSource = Between.ItemsSource = ToSolutions.ItemsSource = null;
            EnableResultTabs(false);
        }
        Summary.ToolTip = null;
        Summary.Text = text;
        Summary.Foreground = error ? Brushes.Firebrick : (Brush)FindResource("Muted");
    }

    private void EnableResultTabs(bool enabled)
    {
        foreach (var tab in new[] { PairsTab, OrdersTab, SolutionsTab, BetweenTab, VectorTab, BranchTab })
        {
            if (!enabled && tab.IsSelected) Details.SelectedIndex = 0;
            tab.IsEnabled = enabled;
        }
    }

    private void DisplayResults(int[,] ranks, Comparison result, bool running = false)
    {
        latestSnapshot = result;
        displayedRanks = ranks;
        if (precisionChange != null) return;
        AccuracyPicker.IsEnabled = proofRun == null;
        precisionRuns.TryAdd(result.Reinsertion.Accuracy, (result.Reinserted, result.Reinsertion));
        if (precisionRuns.TryGetValue(SelectedAccuracy, out var selected))
        {
            result = result with
            {
                Reinserted = selected.Solution,
                Reinsertion = selected.Details,
                PriorLowerBound = precisionRuns.Values.Max(r => r.Details.LowerBound),
                PriorUpperBound = precisionRuns.Values.Min(r => r.Details.RankProof?.Minimum ?? r.Solution.Total)
            };
        }
        ShowMethods(result, running);
        var exact = result.Exact;
        var branch = result.Branch;
        bool enumerating = running && !exact.Proven && !result.EnumerationStopped;
        StopEnumeration.Visibility = enumerating ? Visibility.Visible : Visibility.Collapsed;
        string state = exact.Proven ? "Проверено" : enumerating ? "Идёт перебор ·" : "Перебор остановлен ·";
        string total = result.PermutationCount < 1_000_000_000_000
            ? result.PermutationCount.ToString("N0") : result.PermutationCount.ToString("0.###E+0");
        string proof = exact.Proven && branch.Proven && result.Dynamic != null ? $"Перебор, ветви и ДП совпали. Минимум — {exact.Total}."
            : result.Dynamic != null && branch.Proven ? $"ДП и ветви дали один порядок. Минимум — {branch.Total}."
            : result.Dynamic != null && exact.Proven ? $"ДП и перебор совпали. Минимум — {exact.Total}."
            : exact.Proven && branch.Proven ? $"Перебор и ветви совпали. Минимум — {exact.Total}."
            : result.Minimum is int minimum ? $"Минимум доказан — {minimum}."
            : $"Минимум в пределах от {result.BestLowerBound} до {result.BestUpperBound}.";
        Summary.Text = $"{state} {result.PermutationsChecked:N0} из {total}. " +
            $"Узлов поиска — {branch.Nodes:N0}. {proof}";
        Summary.ToolTip = $"Полный перебор проверяет {ObjectCount}! = {result.PermutationCount:N0} перестановок.";

        if (!hasResults)
        {
            for (int i = 0; i < ObjectCount; i++)
                input.Rows[ExpertCount][i + 1] = result.MeanRanks[i].ToString("F2");
            PopulateDetails(ranks, result);
            ShowVectorExplanation(result);
            EnableResultTabs(true);
            BranchScroll.ScrollToTop();
            if (showIntroduction)
            {
                BranchTab.IsSelected = true;
                showIntroduction = false;
            }
            else if (showVectorExample) VectorTab.IsSelected = true;
            hasResults = true;
        }
        ShowBranchExplanation(ranks, result, running);
        ShowReinsertionComparison(result);
        ShowDynamicExplanation(result, running);
        // Сохраняем выделение и прокрутку таблиц при обновлении промежуточных результатов.
        var orders = (DataView)Orders.ItemsSource;
        var distances = (DataView)ToSolutions.ItemsSource;
        string finalMethod = result.Reinsertion.UsedWitness ? "Вставки + ДП" : "Вставки";
        Orders.Columns[6].Header = ToSolutions.Columns[6].Header = finalMethod;
        UpdateColumn(1, exact);
        UpdateColumn(4, branch);
        UpdateColumn(5, result.Dynamic);
        UpdateColumn(6, result.Reinserted);
        UpdateColumn(7, result.Experimental);

        void UpdateColumn(int column, Solution? solution)
        {
            for (int k = 0; k < ObjectCount; k++)
            {
                string name = solution == null ? "—" : NameOf(solution.Order[k]);
                if (!name.Equals(orders[k][column])) orders[k][column] = name;
            }
            for (int e = 0; e < ExpertCount; e++)
            {
                string distance = solution?.Distances[e].ToString() ?? "—";
                if (!distance.Equals(distances[e][column])) distances[e][column] = distance;
            }
        }
    }

    private static string DynamicStatus(Comparison result, bool running)
    {
        var dp = result.Dp;
        if (dp?.Unavailable != null)
            return $"Не рассчитано · группа из {dp.LargestGroup}";
        if (result.Dynamic != null)
            return $"Точный · подмножеств {dp!.Processed:N0}";
        if (!running) return "Расчёт остановлен";
        return dp == null ? "Вычисление подмножеств…" : $"{dp.Processed:N0} из {dp.Total:N0}";
    }

    private void ShowDynamicExplanation(Comparison result, bool running)
    {
        var dp = result.Dp;
        if (result.Dynamic is { } solution)
        {
            int gain = result.Local.Total - solution.Total;
            string difference = gain > 0 ? $"ДП уменьшило сумму на {gain}."
                : solution.Order.SequenceEqual(result.Local.Order) ? "Порядки совпали."
                : "Оба порядка оптимальны, хотя они различаются.";
            DynamicSummary.Text = $"Переносы — {result.Local.Total}. Точное ДП — {solution.Total}. {difference}";
        }
        else DynamicSummary.Text = dp?.Unavailable ?? DynamicStatus(result, running);

        if (dp == null)
        {
            DynamicDetails.Text = "";
            return;
        }
        double tableBytes = (double)(dp.Total + dp.Groups) * sizeof(int);
        double memory = tableBytes;
        string[] units = ["байт", "КиБ", "МиБ", "ГиБ", "ТиБ", "ПиБ", "ЭиБ", "ЗиБ", "ЙиБ"];
        int unit = 0;
        while (memory >= 1024 && unit < units.Length - 1)
        {
            memory /= 1024;
            unit++;
        }
        string groups = dp.Groups == 1 ? "" : $"Групп — {dp.Groups}, крупнейшая — {dp.LargestGroup}. ";
        string required = memory >= 1024 ? $"{tableBytes:0.###E+0} байт" : $"{memory:0.##} {units[unit]}";
        DynamicDetails.Text = $"{groups}Непустых подмножеств — {dp.Processed:N0} из {dp.Total:N0}. " +
            $"Память для таблиц баллов — {required}. " +
            (dp.Unavailable == null ? "Порядок восстанавливается после заполнения таблиц."
                : "ДП работает с группами до 25 объектов. Другие методы доступны.");
    }

    private void ShowReinsertionComparison(Comparison result)
    {
        var solution = result.Reinserted;
        var search = result.Reinsertion;
        ProveButton.Visibility = search.Accuracy == Accuracy.Exact && !solution.Proven
            ? Visibility.Visible : Visibility.Collapsed;
        int lower = result.BestLowerBound;
        bool confirmed = search.Accuracy.Accepts(solution.Total, lower);
        int gap = solution.Total - lower;
        string error = lower == 0 ? $"разрыв ≤ {gap}" :
            $"≤ {Math.Ceiling(gap * 100_000m / lower) / 1000:0.###} %";
        string status = confirmed ? "Допуск соблюдён"
            : result.Minimum.HasValue ? "Допуск превышен" : "Допуск не подтверждён";
        AccuracyStatus.Text = search.UsedWitness ? "Минимум восстановлен ДП"
            : gap == 0 ? "Вставки достигли минимума" : $"{status} · {error}";
        AccuracyStatus.Foreground = confirmed ? (Brush)FindResource("Teal") : Brushes.SaddleBrown;
        string comparison;
        if (result.ExactReference is { } reference)
        {
            comparison = solution.Total > reference.Total
                ? $"До точного минимума {reference.Total} осталось {solution.Total - reference.Total}."
                : solution.Order.SequenceEqual(reference.Order)
                    ? "С точным решением совпали и сумма, и порядок."
                    : "Сумма минимальна. Точный метод выбрал другой равный по сумме порядок.";
        }
        else if (solution.Proven) comparison = "Вставки самостоятельно доказали минимум.";
        else if (result.Minimum is int minimum)
            comparison = $"Доказанный минимум — {minimum}.";
        else comparison = $"Отклонение от минимума не больше {gap}.";
        ReinsertionSummary.Text = search.UsedWitness
            ? $"Переносы — {result.Local.Total}. Послойное ДП восстановило оптимальный порядок с суммой {solution.Total}."
            : $"Переносы — {result.Local.Total}. Вставки — {solution.Total}. {comparison}";
        string best = search.UsedWitness ? "Вставки не достигли доказанной суммы."
            : search.BestAttempt == 0 ? "Сохранили исходный порядок переносов."
            : $"Лучшая сумма впервые получена на попытке № {search.BestAttempt}.";
        ReinsertionSteps.Text = search.Attempts == 0
            ? "После переносов уже подтверждён выбранный допуск. Повторные вставки не понадобились."
            : $"Вынимаем несколько объектов и по одному возвращаем на лучшие места. Попыток — {search.Attempts} из {search.Limit}. " +
              $"{best} Переходов к другому порядку с равной суммой — {search.NeutralRestarts}.";
        string triangles = search.ProofPasses == 0 ? "" :
            $" Граница по тройкам — {search.TriangleBound}. Проходов — {search.ProofPasses}.";
        string rankCheck = "";
        if (search.RankProof is { } ranks)
        {
            rankCheck = $" Проверка по местам (ДП) обработала {ranks.States:N0} состояний. Проверено мест — {ranks.Layers}.";
            if (ranks.LimitReached) rankCheck += " Лимит в 131 072 состояния с учётом очереди исчерпан. Проверка не завершена.";
            else if (search.BeforeRetry is int first)
                rankCheck += $" После 128 попыток сумма была {first}. Проверка установила точный минимум {ranks.Minimum}.";
            else if (solution.Proven)
                rankCheck += $" Исключены все варианты с суммой ≤ {solution.Total - search.CostStep}.";
            else rankCheck += $" Точный минимум — {ranks.Minimum}.";
        }
        string pairCheck = "";
        if (search.PairProof is { } pair)
        {
            string a = NameOf(pair.First), b = NameOf(pair.Second);
            pairCheck = $" Если {a} раньше {b}, сумма ≥ {pair.Forward}. Если {b} раньше {a}, сумма ≥ {pair.Reverse}. " +
                $"Общая граница — {pair.LowerBound}.";
        }
        if (search.PairPasses > 0) pairCheck += $" Дополнительных проходов — {search.PairPasses}.";
        string verdict = proofRun != null ? "Идёт проверка без лимита состояний."
            : search.UsedWitness ? "Порядок получен из слоёв ДП."
            : solution.Proven && search.RankProof?.Minimum != null
            ? search.BeforeRetry != null ? "Вставки достигли этой суммы." : $"Минимальная сумма — {solution.Total}."
            : solution.Proven && search.PairProof != null
            ? "Оба варианта исключают улучшение."
            : solution.Proven && search.ProofPasses > 0
            ? $"Для улучшения нужно выиграть хотя бы {search.CostStep}, а проверка допускает меньше {search.CostStep}. Улучшить сумму нельзя."
            : solution.Proven ? "Вставки доказали минимум."
            : search.Accuracy.Accepts(solution.Total, search.LowerBound) ? "Вставки подтвердили допуск."
            : "Вставки исчерпали лимит без подтверждения допуска.";
        ReinsertionProof.Text = (proofRun != null ? "Быстрый расчёт. " : search.ExtendedProof ? "Расчёт без лимита состояний. " : "") +
            $"Граница по циклам — {search.PairMinimum} + {search.CyclePenalty} " +
            $"= {search.PairMinimum + search.CyclePenalty}.{triangles}{rankCheck}{pairCheck} {verdict}" +
            (lower > search.LowerBound ? $" С учётом других расчётов нижняя граница — {lower}." : "");
    }

    private void ShowVectorExplanation(Comparison result)
    {
        var path = result.Vector;
        string winner = path.UsedDirectPath ? "сразу от Борда" : "после обменов соседей";
        VectorSummary.Text = $"Борда — {result.Borda.Total}. Только соседи — {path.NeighborTotal}. " +
            $"Итог — {result.Local.Total}." + (result.Swaps > 0 ? $" Выбран путь {winner}." : "");
        static string Order(int[] items) => string.Join(" → ", items.Select(NameOf));
        var lines = new List<string>
        {
            $"Борда   {Order(result.Borda.Order)}   ·   сумма {result.Borda.Total}",
            $"После обменов соседей ({result.Swaps})   {Order(path.NeighborOrder)}   ·   сумма {path.NeighborTotal}"
        };
        void AddPath(string label, int score, VectorMove[] moves)
        {
            lines.Add(label + (moves.Length == 0 ? " · выгодных переносов нет" : ""));
            foreach (var move in moves)
            {
                lines.Add($"   [{Order(move.Left)}] за [{Order(move.Right)}]     {score} → {score - move.Gain}   (−{move.Gain})");
                score -= move.Gain;
            }
        }
        AddPath("Переносы после соседних обменов", path.NeighborTotal, path.AfterNeighbors);
        if (result.Swaps > 0)
            AddPath("Переносы сразу от Борда", result.Borda.Total, path.FromBorda);
        else lines.Add("Соседние обмены не изменили порядок Борда, поэтому достаточно одного запуска.");
        VectorSteps.Text = string.Join(Environment.NewLine, lines);
        VectorScroll.ScrollToTop();
    }

    private void ShowBranchExplanation(int[,] ranks, Comparison result, bool running)
    {
        if (result.BranchDetails is not { } info)
        {
            StartExplanation.Text = "Ожидаем первый шаг поиска.";
            BoundExplanation.Text = ImprovementExplanation.Text = CutExplanation.Text = ProofExplanation.Text = "";
            return;
        }

        var branch = result.Branch;
        var start = Enumerable.Range(0, ObjectCount).OrderBy(i => ranks[0, i]);
        StartExplanation.Text = $"{string.Join(" → ", start.Select(NameOf))} даёт сумму {info.InitialCost}. " +
            "Это начальная верхняя граница. Результаты других методов не используются.";

        string cycles = info.CyclePenalty == 0 ? "Поправка за циклы равна 0."
            : $"В цикле из трёх объектов нельзя выполнить все решения большинства. Поправка за такие циклы — {info.CyclePenalty}.";
        int lower = info.PairMinimum + info.CyclePenalty;
        BoundExplanation.Text = $"Для каждой пары берём меньшее из двух чисел голосов. " +
            $"В сумме это {info.PairMinimum}. {cycles} Ни один порядок не даст меньше {lower}.";

        string path = string.Join(" → ", info.FirstImprovements.Prepend(info.InitialCost));
        if (info.ImprovementCount > info.FirstImprovements.Length) path += $" → … → {branch.Total}";
        ImprovementExplanation.Text = info.ImprovementCount == 0
            ? $"Лучшей остаётся стартовая сумма {branch.Total}."
            : $"{path}. Число улучшений — {info.ImprovementCount}.";

        if (info.Cut is { } cut)
        {
            int committed = PrefixCost(cut.Prefix, result.Votes);
            string prefix = string.Join(" → ", cut.Prefix.Select(NameOf));
            CutExplanation.Text = $"Почему пропустили ветвь «{prefix}»? Выбранное начало уже даёт {committed} расхождений. " +
                $"Оставшиеся пары добавят минимум {cut.Bound - committed}. " +
                $"Лучшая сумма на этом шаге была {cut.BestAtCut}, а здесь меньше {cut.Bound} получить нельзя.";
        }
        else if (branch.Total == lower)
        {
            CutExplanation.Text = $"Сумма {branch.Total} достигла нижней границы {info.PairMinimum} + {info.CyclePenalty} = {lower}. " +
                "Можно остановить поиск минимума — лучше уже не получится.";
        }
        else
        {
            CutExplanation.Text = $"Ветвь можно исключить, если её продолжения дадут в сумме хотя бы {branch.Total} расхождений. " +
                "При одинаковом наборе оставшихся объектов достаточно сохранить самое выгодное начало.";
        }

        string state = running ? "идёт" : "остановлен";
        ProofExplanation.Text = info.ProofNodes is long proofNodes
            ? $"Минимум {branch.Total} доказан. Для поиска минимума посетили {proofNodes:N0} узлов. " +
              $"Для выбора первого порядка среди равных по сумме — ещё {branch.Nodes - proofNodes:N0}. " +
              (branch.Proven ? "Оба прохода завершены." : $"Второй проход {state}.")
            : $"Поиск {state}. Посещено узлов — {branch.Nodes:N0}. Один узел соответствует одному шагу построения порядка.";
    }

    // Уже определены все пары, в которых хотя бы один объект входит в начало.
    private static int PrefixCost(int[] prefix, int[,] votes)
    {
        int cost = 0;
        var placed = new bool[votes.GetLength(0)];
        foreach (int x in prefix)
        {
            placed[x] = true;
            for (int y = 0; y < placed.Length; y++)
                if (!placed[y]) cost += votes[y, x];
        }
        return cost;
    }

    private void PopulateDetails(int[,] ranks, Comparison result)
    {
        string[] methods = ["Перебор", "Борда", "Переносы", "Ветви и границы", "Векторное ДП", "Вставки",
            "Эксперимент"];
        var orders = NewTable(["Место", .. methods]);
        for (int k = 0; k < ObjectCount; k++)
            orders.Rows.Add(k + 1, "", NameOf(result.Borda.Order[k]), NameOf(result.Local.Order[k]), "", "—",
                NameOf(result.Reinserted.Order[k]), "—");
        ShowTable(Orders, orders, minWidth: 118);

        var solutions = NewTable(["Эксперт", .. methods]);
        string[] experts = Enumerable.Range(1, ExpertCount).Select(i => $"Э{i}").ToArray();
        var matrix = NewTable(["Эксперт", .. experts]);
        for (int e = 0; e < ExpertCount; e++)
        {
            solutions.Rows.Add($"Эксперт {e + 1}", "", result.Borda.Distances[e], result.Local.Distances[e], "", "—",
                result.Reinserted.Distances[e], "—");
            var row = matrix.NewRow();
            row[0] = experts[e];
            for (int j = 0; j < ExpertCount; j++) row[j + 1] = result.ExpertDistances[e, j];
            matrix.Rows.Add(row);
        }
        ShowTable(ToSolutions, solutions, minWidth: 118);
        ShowTable(Between, matrix);

        var pairs = NewTable(["Пара", "За +1", "Равны (0)", "За −1", "Среднее", .. experts]);
        for (int i = 0; i < ObjectCount; i++)
        for (int j = i + 1; j < ObjectCount; j++)
        {
            var row = pairs.NewRow();
            row[0] = $"{NameOf(i)} / {NameOf(j)}";
            row[1] = result.Votes[i, j];
            row[2] = ExpertCount - result.Votes[i, j] - result.Votes[j, i];
            row[3] = result.Votes[j, i];
            row[4] = ((result.Votes[i, j] - result.Votes[j, i]) / (double)ExpertCount).ToString("F3");
            for (int e = 0; e < ExpertCount; e++)
                row[e + 5] = ranks[e, i] == ranks[e, j] ? "0" : ranks[e, i] < ranks[e, j] ? "+1" : "−1";
            pairs.Rows.Add(row);
        }
        ShowTable(Pairs, pairs, frozen: 5);
    }

    private void ShowMethods(Comparison? comparison, bool running = false)
    {
        int? minimum = comparison?.Minimum;
        static string Milliseconds(TimeSpan time) => time.TotalMilliseconds < 0.001 ? "< 0,001"
            : time.TotalMilliseconds.ToString(time.TotalMilliseconds >= 1000 ? "N0" : "F3");
        object Method(string name, string description, Solution? solution, string accent, string fill,
            TimeSpan? elapsed = null, bool partial = false) => new
        {
            Method = name, Description = description, Accent = accent, Fill = fill,
            Order = solution == null ? "—" : string.Join("  →  ", solution.Order.Select(NameOf)),
            Total = solution?.Total.ToString() ?? "—",
            Gap = solution == null || comparison == null ? "—" : minimum is int value
                ? (solution.Total - value).ToString("+0;-0;0") : $"≤ {solution.Total - comparison.BestLowerBound}",
            Found = solution == null ? "—" : Milliseconds(solution.FoundAt),
            Time = (solution?.Elapsed ?? elapsed) is { } time ? (partial ? "≥ " : "") + Milliseconds(time) : "—"
        };
        string Status(Solution? solution, bool stopped = false) =>
            solution == null || solution.Proven ? "" : running && !stopped ? "  ·  идёт" : "  ·  стоп";
        string experimentalStatus = comparison == null || comparison.Experimental != null ? ""
            : running ? "  ·  идёт" : "  ·  стоп";
        string experimentalDetails = comparison?.ExperimentalDetails is { } experiment
            ? $"Эксперимент · ухудшений принято {experiment.AcceptedWorse} · улучшений {experiment.Improvements}"
            : comparison == null ? "Эксперимент · порог ухудшения" : "Эксперимент · поиск с ухудшениями";
        Results.ItemsSource = new[]
        {
            Method("Полный перебор" + Status(comparison?.Exact, comparison?.EnumerationStopped == true),
                comparison != null && ObjectCount <= 12
                    ? $"Точный · {ObjectCount}! = {comparison.PermutationCount:N0} вариантов"
                    : $"Точный · перебор {ObjectCount}! вариантов",
                comparison?.Exact, "#00766F", "#E4F5F1"),
            Method("Борда", "Эвристика · по средним местам", comparison?.Borda, "#497BC7", "#EDF3FC"),
            Method("Векторный поиск · переносы", comparison == null ? "Борда · обмены и переносы"
                : $"Соседи {comparison.Vector.NeighborTotal} · с переносами {comparison.Local.Total}",
                comparison?.Local, "#8453B7", "#F4EFFB"),
            Method("Ветви и границы" + Status(comparison?.Branch), comparison?.BranchDetails is { } info
                ? $"Точный · от эксперта 1 · {info.InitialCost} → {comparison.Branch.Total}" : "Точный метод · от эксперта 1",
                comparison?.Branch, "#B56A13", "#FFF4E4"),
            Method("Векторный поиск · ДП", comparison == null ? "Динамическое программирование"
                : DynamicStatus(comparison, running), comparison?.Dynamic, "#137CA0", "#E5F4FA",
                comparison?.Dp?.Unavailable == null ? comparison?.Dp?.Elapsed : null),
            Method(comparison?.Reinsertion.UsedWitness == true ? "Вставки + послойное ДП" : "Повторные вставки",
                comparison == null ? "После переносов · проверка суммы"
                : proofRun != null ? (proofSeconds > 0 ? $"Проверка · лимит {proofSeconds} с" : "Идёт доказательство · без лимита")
                : proofTimedOut && comparison.Reinsertion.Accuracy == Accuracy.Exact ? $"Истёк лимит проверки {proofSeconds} с"
                : (comparison.Reinserted.Proven ? "Минимум доказан"
                    : comparison.Reinsertion.Accuracy.Accepts(comparison.Reinserted.Total, comparison.Reinsertion.LowerBound)
                        ? "Допуск соблюдён" : "Лимит исчерпан") +
                  $" · попыток {comparison.Reinsertion.Attempts}",
                comparison?.Reinserted, "#B53970", "#FCEBF2"),
            Method("Эксперимент · ухудшения" + experimentalStatus, experimentalDetails,
                comparison?.Experimental, "#5B6B7F", "#EEF1F5")
        };
    }

    private static DataTable NewTable(string[] headers)
    {
        var table = new DataTable();
        foreach (string header in headers)
            table.Columns.Add($"C{table.Columns.Count}", typeof(string)).Caption = header;
        return table;
    }

    private void ShowTable(DataGrid grid, DataTable table, int frozen = 1, int minWidth = 68)
    {
        grid.ItemsSource = null;
        grid.Columns.Clear();
        // В WPF ширина * принуждает таблицу создавать ячейки даже за границей экрана.
        var width = table.Columns.Count > 12
            ? new DataGridLength(minWidth) : new DataGridLength(1, DataGridLengthUnitType.Star);
        foreach (DataColumn column in table.Columns)
        {
            bool first = column.Ordinal == 0;
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = column.Caption,
                Binding = new Binding(column.ColumnName),
                ElementStyle = (Style)FindResource("TableText"),
                Width = first ? new DataGridLength(128) : width,
                MinWidth = first ? 110 : column.Ordinal < frozen ? 88 : minWidth,
                IsReadOnly = first
            });
        }
        grid.FrozenColumnCount = frozen;
        grid.ItemsSource = table.DefaultView;
    }
}
