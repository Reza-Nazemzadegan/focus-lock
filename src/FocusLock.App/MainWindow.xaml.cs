using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using FocusLock.Core.Ipc;

namespace FocusLock.App;

public partial class MainWindow : Window
{
    private readonly PipeClient _client = new();
    private readonly ObservableCollection<LockRow> _rows = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _refreshing;

    public MainWindow()
    {
        InitializeComponent();
        LocksList.ItemsSource = _rows;
        _timer.Tick += async (_, __) => await RefreshAsync();
        Loaded += async (_, __) => await StartPollingAsync();
    }

    public async System.Threading.Tasks.Task StartPollingAsync()
    {
        await RefreshAsync();
        if (!_timer.IsEnabled)
            _timer.Start();
    }

    private async System.Threading.Tasks.Task RefreshAsync()
    {
        // Skip if a previous (possibly slow/blocked) refresh is still in flight,
        // so 1s ticks can't pile up overlapping pipe calls.
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            var resp = await _client.SendAsync(new IpcRequest { Command = IpcCommand.ListLocks });
            _rows.Clear();
            if (!resp.Success)
            {
                StatusText.Text = "⚠  FocusLock service is not running";
                EmptyState.Visibility = Visibility.Collapsed;
                return;
            }
            foreach (var l in resp.Locks)
                _rows.Add(new LockRow { ExeName = l.ExeName, Remaining = Format(l.RemainingSeconds) });

            EmptyState.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            StatusText.Text = _rows.Count == 0
                ? "Protected and ready."
                : _rows.Count == 1 ? "1 app locked." : $"{_rows.Count} apps locked.";

            var blk = await _client.SendAsync(new IpcRequest { Command = IpcCommand.PopBlockEvent });
            if (blk.Success && !string.IsNullOrEmpty(blk.BlockedExeName))
                new BlockingOverlayWindow(blk.BlockedExeName!, blk.BlockedRemainingSeconds).Show();
        }
        catch
        {
            StatusText.Text = "⚠  FocusLock service is not running";
            EmptyState.Visibility = Visibility.Collapsed;
        }
        finally { _refreshing = false; }
    }

    private static string Format(long secs)
    {
        var t = TimeSpan.FromSeconds(secs);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m {t.Seconds}s" : $"{t.Minutes}m {t.Seconds}s";
    }

    private void AddLockButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new AddLockWindow { Owner = this };
        win.ShowDialog();
    }

    private sealed class LockRow
    {
        public string ExeName { get; set; } = "";
        public string Remaining { get; set; } = "";
    }
}
