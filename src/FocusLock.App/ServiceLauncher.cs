using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using FocusLock.Core.Ipc;

namespace FocusLock.App;

/// <summary>
/// Makes the UI self-installing: if the enforcement service is unavailable, run
/// the setup helper elevated so the real Windows Services are installed/repaired.
/// Source/dev runs usually do not have a sibling setup exe, so the UI just reports
/// "service not running" and keeps polling.
/// </summary>
public static class ServiceLauncher
{
    public static async Task<bool> EnsureRunningAsync()
    {
        if (await PingAsync().ConfigureAwait(false)) return true;

        var setup = FindSetupExe();
        if (setup is null) return false;

        if (!await RunSetupRepairAsync(setup).ConfigureAwait(false))
            return false;

        // Poll the pipe until the installed service is listening.
        for (int i = 0; i < 80; i++)
        {
            if (await PingAsync().ConfigureAwait(false)) return true;
            await Task.Delay(250).ConfigureAwait(false);
        }
        return false;
    }

    private static async Task<bool> PingAsync()
    {
        try
        {
            var resp = await new PipeClient()
                .SendAsync(new IpcRequest { Command = IpcCommand.Ping }, timeoutMs: 500)
                .ConfigureAwait(false);
            return resp.Success;
        }
        catch { return false; }
    }

    private static async Task<bool> RunSetupRepairAsync(string setupExe)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = setupExe,
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(setupExe)!
            };
            psi.ArgumentList.Add("repair");

            using var process = Process.Start(psi);
            if (process is null) return false;
            await process.WaitForExitAsync().ConfigureAwait(false);
            return process.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false; // UAC cancelled
        }
        catch
        {
            return false;
        }
    }

    private static string? FindSetupExe()
    {
        var candidate = Path.Combine(AppContext.BaseDirectory, "FocusLock.Setup.exe");
        return File.Exists(candidate) ? candidate : null;
    }
}
