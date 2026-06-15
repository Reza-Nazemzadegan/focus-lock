using System;
using System.Windows;
using System.Windows.Threading;

namespace FocusLock.App;

public partial class BlockingOverlayWindow : Window
{
    private readonly DispatcherTimer _autoClose = new() { Interval = TimeSpan.FromSeconds(4) };

    public BlockingOverlayWindow(string exeName, long remainingSeconds)
    {
        InitializeComponent();
        TitleText.Text = $"{exeName} is locked";
        SubText.Text = $"{Format(remainingSeconds)} remaining";

        _autoClose.Tick += (_, __) => { _autoClose.Stop(); Close(); };
        Loaded += (_, __) => _autoClose.Start();
    }

    private static string Format(long secs)
    {
        var t = TimeSpan.FromSeconds(secs);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m {t.Seconds}s" : $"{t.Minutes}m {t.Seconds}s";
    }
}
