using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace FocusLock.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
    private MainWindow? _mainWindow;
    private Forms.NotifyIcon? _trayIcon;
    private bool _allowExit;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        try { await Task.Run(ServiceLauncher.EnsureRunningAsync); }
        catch { /* UI will surface "service not running" and keep retrying */ }

        _mainWindow = new MainWindow();
        MainWindow = _mainWindow;
        _mainWindow.Closing += MainWindow_Closing;
        CreateTrayIcon();

        await _mainWindow.StartPollingAsync();

        if (e.Args.Any(a => string.Equals(a, "--background", StringComparison.OrdinalIgnoreCase)))
            _mainWindow.Hide();
        else
            ShowMainWindow();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayIcon?.Dispose();
        base.OnExit(e);
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_allowExit) return;

        e.Cancel = true;
        _mainWindow?.Hide();
        _trayIcon?.ShowBalloonTip(
            timeout: 2500,
            tipTitle: "FocusLock is still protecting you",
            tipText: "The lock screen can still appear when a blocked app is opened. Use the tray icon to reopen or exit.",
            tipIcon: Forms.ToolTipIcon.Info);
    }

    private void CreateTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open FocusLock", null, (_, __) => Dispatcher.Invoke(ShowMainWindow));
        menu.Items.Add("Exit", null, (_, __) => Dispatcher.Invoke(ExitFromTray));

        _trayIcon = new Forms.NotifyIcon
        {
            Text = "FocusLock",
            Icon = LoadTrayIcon(),
            Visible = true,
            ContextMenuStrip = menu
        };
        _trayIcon.DoubleClick += (_, __) => Dispatcher.Invoke(ShowMainWindow);
    }

    private static Drawing.Icon LoadTrayIcon()
    {
        try
        {
            var processPath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(processPath))
                return Drawing.Icon.ExtractAssociatedIcon(processPath) ?? Drawing.SystemIcons.Application;
        }
        catch { }
        return Drawing.SystemIcons.Application;
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private void ExitFromTray()
    {
        _allowExit = true;
        _trayIcon?.Dispose();
        _mainWindow?.Close();
        Shutdown();
    }
}
