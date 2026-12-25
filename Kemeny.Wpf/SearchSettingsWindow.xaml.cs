using System.IO;
using System.Text.Json;
using System.Windows;
using Kemeny.Core;

namespace Kemeny.Wpf;

internal sealed record SearchSettings(int Seconds = Rankings.DefaultProofSeconds, bool ExtendInsertions = false)
{
    private static readonly string FileName = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kemeny", "search.json");
    internal const int MaxSeconds = int.MaxValue / 1000;

    internal static SearchSettings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<SearchSettings>(File.ReadAllText(FileName));
            if (settings is { Seconds: >= 0 and <= MaxSeconds }) return settings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    internal void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
        File.WriteAllText(FileName, JsonSerializer.Serialize(this));
    }
}

public partial class SearchSettingsWindow : Window
{
    internal SearchSettings Value { get; private set; }

    internal SearchSettingsWindow(SearchSettings current)
    {
        InitializeComponent();
        Value = current;
        ShowSettings(current);
    }

    private void ShowSettings(SearchSettings settings)
    {
        Seconds.Text = (settings.Seconds == 0 ? Rankings.DefaultProofSeconds : settings.Seconds).ToString();
        Unlimited.IsChecked = settings.Seconds == 0;
        Extend.IsChecked = settings.ExtendInsertions;
        Error.Text = "";
    }

    private void ToggleLimit(object sender, RoutedEventArgs e) => Seconds.IsEnabled = Unlimited.IsChecked != true;
    private void ResetClick(object sender, RoutedEventArgs e) => ShowSettings(new());

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        int seconds = 0;
        if (Unlimited.IsChecked != true && (!int.TryParse(Seconds.Text, out seconds) ||
            seconds is < 1 or > SearchSettings.MaxSeconds))
        {
            Error.Text = $"Введите целое число секунд от 1 до {SearchSettings.MaxSeconds}.";
            Seconds.Focus();
            Seconds.SelectAll();
            return;
        }
        Value = new(seconds, Extend.IsChecked == true);
        try { Value.Save(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            Error.Text = $"Не удалось сохранить настройки. {ex.Message}";
            return;
        }
        DialogResult = true;
    }
}
