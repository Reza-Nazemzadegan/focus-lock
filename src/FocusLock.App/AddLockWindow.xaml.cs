using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using FocusLock.Core.Ipc;

namespace FocusLock.App;

public partial class AddLockWindow : Window
{
    private readonly PipeClient _client = new();
    private readonly ObservableCollection<AppEntry> _apps = new();
    private readonly ICollectionView _view;
    private AppEntry? _selected;
    private bool _loading;

    public AddLockWindow()
    {
        InitializeComponent();
        AppsList.ItemsSource = _apps;
        _view = CollectionViewSource.GetDefaultView(_apps);
        _view.Filter = FilterApp;
        AppsList.SelectionChanged += (_, __) =>
        {
            _selected = AppsList.SelectedItem as AppEntry;
            UpdateSelectedText();
        };
        Loaded += async (_, __) => await LoadCatalogAsync();
    }

    private async System.Threading.Tasks.Task LoadCatalogAsync()
    {
        if (_loading) return;
        _loading = true;
        ArmButton.IsEnabled = false;
        CatalogEmptyState.Visibility = Visibility.Visible;
        CatalogEmptyTitle.Text = "Scanning for games";
        CatalogEmptyText.Text = "Checking Steam, Epic, installed games, shortcuts, and running apps.";
        CatalogStatusText.Text = "Scanning game libraries...";

        try
        {
            var entries = await System.Threading.Tasks.Task.Run(AppCatalog.DetectedGames);
            _apps.Clear();
            foreach (var entry in entries)
                _apps.Add(entry);
            _view.Refresh();
            AppsList.SelectedIndex = _apps.Count > 0 ? 0 : -1;
        }
        catch
        {
            CatalogStatusText.Text = "Could not scan game libraries. Browse for an .exe instead.";
        }
        finally
        {
            _loading = false;
            ArmButton.IsEnabled = true;
            UpdateCatalogStatus();
            UpdateSelectedText();
        }
    }

    private bool FilterApp(object item)
    {
        if (item is not AppEntry app) return false;
        var query = SearchBox.Text?.Trim();
        if (string.IsNullOrEmpty(query)) return true;

        return Contains(app.DisplayName, query) ||
               Contains(app.ExeName, query) ||
               Contains(app.Source, query) ||
               Contains(app.ExePath, query);
    }

    private static bool Contains(string text, string query)
        => text.Contains(query, StringComparison.CurrentCultureIgnoreCase);

    private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        _view.Refresh();
        if (AppsList.SelectedItem is null && AppsList.Items.Count > 0)
            AppsList.SelectedIndex = 0;
        UpdateCatalogStatus();
        UpdateSelectedText();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
        => await LoadCatalogAsync();

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Programs (*.exe)|*.exe" };
        if (dlg.ShowDialog() != true) return;

        var name = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
        var entry = new AppEntry(name, System.IO.Path.GetFileName(dlg.FileName), dlg.FileName, "Manual");
        var existing = _apps.FirstOrDefault(a => string.Equals(a.ExePath, entry.ExePath, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            _apps.Insert(0, entry);
            _view.Refresh();
            AppsList.SelectedItem = entry;
        }
        else
        {
            AppsList.SelectedItem = existing;
        }
        UpdateCatalogStatus();
        UpdateSelectedText();
    }

    private async void Arm_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) { System.Windows.MessageBox.Show(this, "Pick a game or browse for an .exe first."); return; }
        if (!int.TryParse(DurationBox.Text, out var minutes) || minutes <= 0 || minutes > 1440)
        { System.Windows.MessageBox.Show(this, "Enter a duration between 1 and 1440 minutes."); return; }

        var span = TimeSpan.FromMinutes(minutes);
        var pretty = span.TotalHours >= 1 ? $"{(int)span.TotalHours}h {span.Minutes}m" : $"{span.Minutes}m";
        var confirm = System.Windows.MessageBox.Show(this,
            $"You will NOT be able to open {_selected.DisplayName} for {pretty}.\n\n" +
            $"Target: {_selected.ExePath}\n\n" +
            "There is no early unlock. Continue?",
            "Confirm lock", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            var resp = await _client.SendAsync(new IpcRequest
            {
                Command = IpcCommand.CreateLock,
                ExePath = _selected.ExePath,
                ExeName = _selected.ExeName,
                DurationMinutes = minutes
            });
            System.Windows.MessageBox.Show(this, resp.Message, resp.Success ? "Locked" : "Failed");
            if (resp.Success) Close();
        }
        catch
        {
            System.Windows.MessageBox.Show(this, "Could not reach the FocusLock service. Is it running?", "Failed");
        }
    }

    private void UpdateCatalogStatus()
    {
        var visible = AppsList.Items.Count;
        CatalogEmptyState.Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (visible == 0)
        {
            CatalogEmptyTitle.Text = string.IsNullOrWhiteSpace(SearchBox.Text) ? "No games found" : "No matches";
            CatalogEmptyText.Text = string.IsNullOrWhiteSpace(SearchBox.Text)
                ? "Browse for an .exe if a game was missed."
                : "Try a different search or browse for an .exe.";
        }

        CatalogStatusText.Text = visible == 1 ? "1 target shown." : $"{visible} targets shown.";
    }

    private void UpdateSelectedText()
    {
        SelectedText.Text = _selected is null ? "No target selected" : $"Selected: {_selected.DisplayName}";
    }
}
