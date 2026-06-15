using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading.Tasks;
using FocusLock.Core.Ipc;
using Microsoft.Win32;

namespace FocusLock.Setup;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var command = args.Length == 0 ? "install" : args[0].Trim().ToLowerInvariant();
        if (command is not ("install" or "repair" or "status" or "uninstall"))
        {
            Console.Error.WriteLine("Usage: FocusLock.Setup.exe [install|repair|status|uninstall]");
            return 2;
        }

        if (command is not "status" && !IsAdministrator())
            return RelaunchElevated(args.Length == 0 ? ["install"] : args);

        try
        {
            return command switch
            {
                "install" => await SetupActions.InstallOrRepairAsync(),
                "repair" => await SetupActions.InstallOrRepairAsync(),
                "status" => await SetupActions.StatusAsync(),
                "uninstall" => await SetupActions.UninstallAsync(),
                _ => 2
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static int RelaunchElevated(string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "FocusLock.Setup.exe",
                UseShellExecute = true,
                Verb = "runas"
            };
            foreach (var arg in args) psi.ArgumentList.Add(arg);
            using var proc = Process.Start(psi);
            proc?.WaitForExit();
            return proc?.ExitCode ?? 1;
        }
        catch (Win32Exception)
        {
            Console.Error.WriteLine("Administrator elevation was cancelled.");
            return 5;
        }
    }
}

internal static class SetupActions
{
    private const string ServiceName = "FocusLock";
    private const string WatchdogServiceName = "FocusLockWatchdog";

    public static async Task<int> InstallOrRepairAsync()
    {
        StopExistingRuntime();

        Directory.CreateDirectory(SetupPaths.InstallDir);
        Acl.ApplyInstallDirectoryAcl(SetupPaths.InstallDir);

        Directory.CreateDirectory(SetupPaths.DataDir);
        Acl.ApplyDataDirectoryAcl(SetupPaths.DataDir);

        CopyPayload(AppContext.BaseDirectory, SetupPaths.InstallDir);
        Acl.ApplyInstallTreeAcl(SetupPaths.InstallDir);

        ServiceManager.EnsureService(
            ServiceName,
            Path.Combine(SetupPaths.InstallDir, "FocusLock.Service.exe"),
            "FocusLock");
        ServiceManager.EnsureService(
            WatchdogServiceName,
            Path.Combine(SetupPaths.InstallDir, "FocusLock.Watchdog.exe"),
            "FocusLock Watchdog");

        SafeBootKeys.Write(ServiceName);
        SafeBootKeys.Write(WatchdogServiceName);
        Shortcut.Create();

        ServiceManager.Start(WatchdogServiceName);
        ServiceManager.Start(ServiceName);

        Console.WriteLine("FocusLock installed/repaired.");
        await Task.Delay(250);
        return 0;
    }

    private static void StopExistingRuntime()
    {
        ServiceManager.Disable(ServiceName);
        ServiceManager.Disable(WatchdogServiceName);
        ServiceManager.Stop(WatchdogServiceName);
        ServiceManager.Stop(ServiceName);

        var installRoot = Path.GetFullPath(SetupPaths.InstallDir)
            .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (var processName in new[] { "FocusLock.Service", "FocusLock.Watchdog" })
        {
            foreach (var process in Process.GetProcessesByName(processName))
            using (process)
            {
                try
                {
                    var path = process.MainModule?.FileName;
                    var fullPath = string.IsNullOrEmpty(path) ? null : Path.GetFullPath(path);
                    if (fullPath is not null &&
                        fullPath.StartsWith(installRoot, StringComparison.OrdinalIgnoreCase))
                        continue;

                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5000);
                }
                catch { }
            }
        }
    }

    public static async Task<int> StatusAsync()
    {
        Console.WriteLine($"Install directory: {SetupPaths.InstallDir}");
        Console.WriteLine($"Installed files: {File.Exists(Path.Combine(SetupPaths.InstallDir, "FocusLock.exe"))}");
        Console.WriteLine($"ProgramData: {SetupPaths.DataDir}");
        var canReadProgramData = CanReadDirectory(SetupPaths.DataDir);
        Console.WriteLine($"ProgramData readable: {canReadProgramData}");
        Console.WriteLine($"State file: {DescribeProtectedFile(Path.Combine(SetupPaths.DataDir, "locks.dat"), canReadProgramData)}");
        Console.WriteLine($"Machine key: {DescribeProtectedFile(Path.Combine(SetupPaths.DataDir, "key.bin"), canReadProgramData)}");
        Console.WriteLine($"{ServiceName}: {ServiceManager.GetStatus(ServiceName)}");
        Console.WriteLine($"{WatchdogServiceName}: {ServiceManager.GetStatus(WatchdogServiceName)}");
        var active = await Ipc.TryHasActiveLocksAsync();
        Console.WriteLine($"Active locks: {(active.HasValue ? active.Value.ToString() : "unreachable")}");
        return 0;
    }

    private static bool CanReadDirectory(string path)
    {
        try
        {
            _ = Directory.EnumerateFileSystemEntries(path).FirstOrDefault();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static string DescribeProtectedFile(string path, bool canReadDirectory)
    {
        if (!canReadDirectory)
            return "inaccessible (expected unless status is elevated)";

        try { return File.Exists(path).ToString(); }
        catch (UnauthorizedAccessException) { return "inaccessible"; }
    }

    public static async Task<int> UninstallAsync()
    {
        var active = await Ipc.TryHasActiveLocksAsync();
        if (active is null)
        {
            Console.Error.WriteLine("Cannot verify active locks because the FocusLock service is unreachable. Run repair, then uninstall after locks expire.");
            return 3;
        }

        if (active.Value)
        {
            Console.Error.WriteLine("You have active FocusLock locks. Uninstall is blocked until they expire.");
            return 4;
        }

        ServiceManager.Disable(ServiceName);
        ServiceManager.Disable(WatchdogServiceName);
        ServiceManager.Stop(WatchdogServiceName);
        ServiceManager.Stop(ServiceName);
        ServiceManager.Delete(WatchdogServiceName);
        ServiceManager.Delete(ServiceName);

        SafeBootKeys.Delete(ServiceName);
        SafeBootKeys.Delete(WatchdogServiceName);
        Shortcut.Delete();

        DeleteOrSchedule(SetupPaths.DataDir);
        DeleteOrSchedule(SetupPaths.InstallDir);

        Console.WriteLine("FocusLock uninstalled. Some files may be removed after reboot if they were in use.");
        return 0;
    }

    private static void CopyPayload(string sourceDir, string targetDir)
    {
        var source = Path.GetFullPath(sourceDir).TrimEnd(Path.DirectorySeparatorChar);
        var target = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar);
        if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
            return;

        var allowedExtensions = new[] { ".exe", ".dll", ".json", ".deps.json", ".runtimeconfig.json", ".pdb" };
        foreach (var file in Directory.EnumerateFiles(sourceDir))
        {
            var name = Path.GetFileName(file);
            var ext = Path.GetExtension(file);
            if (!name.StartsWith("FocusLock", StringComparison.OrdinalIgnoreCase) &&
                !name.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!allowedExtensions.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase) ||
                                            string.Equals(ext, e, StringComparison.OrdinalIgnoreCase)))
                continue;

            File.Copy(file, Path.Combine(targetDir, name), overwrite: true);
        }
    }

    private static void DeleteOrSchedule(string path)
    {
        if (!Directory.Exists(path)) return;

        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                DelayedDelete.Schedule(file);
            foreach (var dir in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories)
                         .OrderByDescending(d => d.Length))
                DelayedDelete.Schedule(dir);
            DelayedDelete.Schedule(path);
        }
    }
}

internal static class SetupPaths
{
    public static string InstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "FocusLock");

    public static string DataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "FocusLock");

    public static string ShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs", "FocusLock.lnk");

    public static string StartupShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "FocusLock.lnk");
}

internal static class ServiceManager
{
    public static void EnsureService(string name, string binPath, string displayName)
    {
        if (!File.Exists(binPath))
            throw new FileNotFoundException("Required service binary is missing.", binPath);

        if (Exists(name))
            RunSc("config", name, "binPath=", binPath, "start=", "auto", "obj=", "LocalSystem", "DisplayName=", displayName);
        else
            RunSc("create", name, "binPath=", binPath, "start=", "auto", "obj=", "LocalSystem", "DisplayName=", displayName);

        RunSc("failure", name, "reset=", "0", "actions=", "restart/1000/restart/1000/restart/1000");
        RunScAllowFailure("failureflag", name, "1");
    }

    public static void Start(string name)
    {
        try
        {
            using var sc = new ServiceController(name);
            if (sc.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending)
                return;
            sc.Start();
            sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not start {name}: {ex.Message}");
        }
    }

    public static void Disable(string name)
    {
        if (Exists(name))
            RunScAllowFailure("config", name, "start=", "disabled");
    }

    public static void Stop(string name)
    {
        try
        {
            using var sc = new ServiceController(name);
            if (sc.Status is ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending)
                return;
            sc.Stop();
            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
        }
        catch { }
    }

    public static void Delete(string name)
    {
        if (Exists(name))
            RunScAllowFailure("delete", name);
    }

    public static string GetStatus(string name)
    {
        try
        {
            using var sc = new ServiceController(name);
            return sc.Status.ToString();
        }
        catch
        {
            return "not installed";
        }
    }

    private static bool Exists(string name)
    {
        try
        {
            using var sc = new ServiceController(name);
            _ = sc.Status;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void RunSc(params string[] args)
    {
        var (code, output) = RunScCore(args);
        if (code != 0)
            throw new InvalidOperationException($"sc.exe {string.Join(' ', args)} failed with exit code {code}: {output}");
    }

    private static void RunScAllowFailure(params string[] args)
    {
        var (code, output) = RunScCore(args);
        if (code != 0)
            Console.Error.WriteLine($"Warning: sc.exe {string.Join(' ', args)} failed: {output}");
    }

    private static (int Code, string Output) RunScCore(string[] args)
    {
        var psi = new ProcessStartInfo("sc.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in args) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start sc.exe.");
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output.Trim());
    }
}

internal static class Acl
{
    public static void ApplyInstallDirectoryAcl(string path)
        => ApplyDirectoryAcl(path, includeUsersReadExecute: true);

    public static void ApplyDataDirectoryAcl(string path)
        => ApplyDirectoryAcl(path, includeUsersReadExecute: false);

    public static void ApplyInstallTreeAcl(string path)
    {
        ApplyInstallDirectoryAcl(path);
        foreach (var dir in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories))
            ApplyInstallDirectoryAcl(dir);
        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            ApplyFileAcl(file, includeUsersReadExecute: true);
    }

    private static void ApplyDirectoryAcl(string path, bool includeUsersReadExecute)
    {
        Directory.CreateDirectory(path);
        var security = new DirectorySecurity();
        var inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        AddFullControl(security, WellKnownSidType.LocalSystemSid, inherit);
        AddFullControl(security, WellKnownSidType.BuiltinAdministratorsSid, inherit);
        if (includeUsersReadExecute)
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                FileSystemRights.ReadAndExecute,
                inherit,
                PropagationFlags.None,
                AccessControlType.Allow));
        new DirectoryInfo(path).SetAccessControl(security);
    }

    private static void ApplyFileAcl(string path, bool includeUsersReadExecute)
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            FileSystemRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            FileSystemRights.FullControl,
            AccessControlType.Allow));
        if (includeUsersReadExecute)
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                FileSystemRights.ReadAndExecute,
                AccessControlType.Allow));
        new FileInfo(path).SetAccessControl(security);
    }

    private static void AddFullControl(DirectorySecurity security, WellKnownSidType sidType, InheritanceFlags inheritance)
        => security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(sidType, null),
            FileSystemRights.FullControl,
            inheritance,
            PropagationFlags.None,
            AccessControlType.Allow));
}

internal static class SafeBootKeys
{
    public static void Write(string serviceName)
    {
        foreach (var mode in new[] { "Minimal", "Network" })
        {
            using var key = Registry.LocalMachine.CreateSubKey($@"SYSTEM\CurrentControlSet\Control\SafeBoot\{mode}\{serviceName}");
            key?.SetValue("", "Service", RegistryValueKind.String);
        }
    }

    public static void Delete(string serviceName)
    {
        foreach (var mode in new[] { "Minimal", "Network" })
        {
            try
            {
                Registry.LocalMachine.DeleteSubKeyTree($@"SYSTEM\CurrentControlSet\Control\SafeBoot\{mode}\{serviceName}", throwOnMissingSubKey: false);
            }
            catch { }
        }
    }
}

internal static class Shortcut
{
    public static void Create()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SetupPaths.ShortcutPath)!);
            CreateShortcut(SetupPaths.ShortcutPath, arguments: "");
            Directory.CreateDirectory(Path.GetDirectoryName(SetupPaths.StartupShortcutPath)!);
            CreateShortcut(SetupPaths.StartupShortcutPath, arguments: "--background");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Warning: could not create FocusLock shortcuts: {ex.Message}");
        }
    }

    private static void CreateShortcut(string shortcutPath, string arguments)
    {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            shortcut.TargetPath = Path.Combine(SetupPaths.InstallDir, "FocusLock.exe");
            shortcut.Arguments = arguments;
            shortcut.WorkingDirectory = SetupPaths.InstallDir;
            shortcut.Description = "FocusLock";
            shortcut.Save();
    }

    public static void Delete()
    {
        try
        {
            if (File.Exists(SetupPaths.ShortcutPath))
                File.Delete(SetupPaths.ShortcutPath);
            if (File.Exists(SetupPaths.StartupShortcutPath))
                File.Delete(SetupPaths.StartupShortcutPath);
        }
        catch { }
    }
}

internal static class Ipc
{
    public static async Task<bool?> TryHasActiveLocksAsync()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeNames.Control, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(1500).ConfigureAwait(false);
            using var writer = new StreamWriter(client, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(client, leaveOpen: true);
            await writer.WriteLineAsync(IpcSerializer.Serialize(new IpcRequest { Command = IpcCommand.HasActiveLocks })).ConfigureAwait(false);
            var line = await reader.ReadLineAsync().ConfigureAwait(false);
            if (line is null) return null;
            var response = IpcSerializer.DeserializeResponse(line);
            return response.Success ? response.HasActiveLocks : null;
        }
        catch
        {
            return null;
        }
    }
}

internal static class DelayedDelete
{
    [Flags]
    private enum MoveFileFlags
    {
        DelayUntilReboot = 0x00000004
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFileEx(string existingFileName, string? newFileName, MoveFileFlags flags);

    public static void Schedule(string path)
    {
        try { MoveFileEx(path, null, MoveFileFlags.DelayUntilReboot); }
        catch { }
    }
}
