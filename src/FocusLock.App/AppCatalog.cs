using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace FocusLock.App;

public sealed record AppEntry(string DisplayName, string ExeName, string ExePath, string Source = "Detected")
{
    public string DirectoryPath => Path.GetDirectoryName(ExePath) ?? "";
}

public static class AppCatalog
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    public static IReadOnlyList<AppEntry> DetectedGames()
    {
        var result = new List<AppEntry>();
        AddSafe(result, SteamGames);
        AddSafe(result, EpicGames);
        AddSafe(result, KnownGameFolderGames);
        AddSafe(result, ShortcutGames);
        AddSafe(result, InstalledProgramGames);
        AddSafe(result, RunningApps);

        return result
            .Where(e => File.Exists(e.ExePath))
            .GroupBy(e => e.ExePath, PathComparer)
            .Select(g => g.OrderBy(SourceRank).ThenBy(e => e.DisplayName).First())
            .OrderBy(SourceRank)
            .ThenBy(e => e.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // Running, user-facing processes with a visible window/title and a resolvable path.
    public static IReadOnlyList<AppEntry> RunningApps()
    {
        var result = new List<AppEntry>();
        foreach (var p in Process.GetProcesses())
        using (p)
        {
            try
            {
                if (string.IsNullOrEmpty(p.MainWindowTitle)) continue;
                string? path = null;
                try { path = p.MainModule?.FileName; } catch { }
                if (string.IsNullOrEmpty(path)) continue;
                result.Add(new AppEntry(p.MainWindowTitle, p.ProcessName + ".exe", path, "Running now"));
            }
            catch { }
        }
        return result;
    }

    private static IEnumerable<AppEntry> SteamGames()
    {
        foreach (var library in SteamLibraries())
        {
            var appDir = Path.Combine(library, "steamapps");
            if (!Directory.Exists(appDir)) continue;

            foreach (var manifest in SafeEnumerateFiles(appDir, "appmanifest_*.acf", SearchOption.TopDirectoryOnly))
            {
                var text = SafeReadAllText(manifest);
                if (text is null) continue;

                var name = VdfValue(text, "name");
                var installDirName = VdfValue(text, "installdir");
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(installDirName)) continue;

                var installDir = Path.Combine(appDir, "common", installDirName);
                var exe = FindBestExecutable(installDir, name);
                if (exe is not null)
                    yield return NewEntry(name, exe, "Steam");
            }
        }
    }

    private static IEnumerable<string> SteamLibraries()
    {
        var roots = new HashSet<string>(PathComparer);
        foreach (var root in SteamInstallRoots())
        {
            if (!Directory.Exists(root)) continue;
            roots.Add(root);

            var libraryFolders = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            var text = SafeReadAllText(libraryFolders);
            if (text is null) continue;

            foreach (Match match in Regex.Matches(text, "\"path\"\\s+\"(?<path>[^\"]+)\"", RegexOptions.IgnoreCase))
            {
                var path = match.Groups["path"].Value.Replace(@"\\", @"\");
                if (Directory.Exists(path)) roots.Add(path);
            }
        }
        return roots;
    }

    private static IEnumerable<string> SteamInstallRoots()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                string? value = null;
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var key = baseKey.OpenSubKey(@"SOFTWARE\Valve\Steam");
                    value = key?.GetValue("InstallPath") as string;
                }
                catch { }
                if (!string.IsNullOrWhiteSpace(value)) yield return value;
            }
        }

        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(programFilesX86))
            yield return Path.Combine(programFilesX86, "Steam");
    }

    private static IEnumerable<AppEntry> EpicGames()
    {
        var manifestDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic",
            "EpicGamesLauncher",
            "Data",
            "Manifests");
        if (!Directory.Exists(manifestDir)) yield break;

        foreach (var manifest in SafeEnumerateFiles(manifestDir, "*.item", SearchOption.TopDirectoryOnly))
        {
            JsonDocument? doc = null;
            try { doc = JsonDocument.Parse(File.ReadAllText(manifest)); }
            catch { }
            using (doc)
            {
                if (doc is null) continue;
                var root = doc.RootElement;
                var name = JsonString(root, "DisplayName") ?? JsonString(root, "AppName");
                var installLocation = JsonString(root, "InstallLocation");
                var launchExecutable = JsonString(root, "LaunchExecutable");
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(installLocation)) continue;

                var exe = ResolveExecutable(installLocation, launchExecutable) ?? FindBestExecutable(installLocation, name);
                if (exe is not null)
                    yield return NewEntry(name, exe, "Epic Games");
            }
        }
    }

    private static IEnumerable<AppEntry> ShortcutGames()
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
        }.Where(Directory.Exists).Distinct(PathComparer);

        foreach (var root in roots)
        {
            foreach (var lnk in SafeEnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
            {
                var target = ResolveShortcutTarget(lnk);
                if (target is null || !IsExecutable(target)) continue;
                var name = Path.GetFileNameWithoutExtension(lnk);
                if (!LooksLikeGame(name, publisher: null, target) || IsKnownLauncher(name, target)) continue;
                yield return NewEntry(name, target, "Shortcut");
            }
        }
    }

    private static IEnumerable<AppEntry> KnownGameFolderGames()
    {
        foreach (var root in KnownGameFolders())
        {
            foreach (var gameDir in SafeEnumerateDirectories(root))
            {
                var displayName = Path.GetFileName(gameDir);
                var exe = FindBestExecutable(gameDir, displayName);
                if (exe is not null)
                    yield return NewEntry(displayName, exe, "Game folder");
            }
        }
    }

    private static IEnumerable<string> KnownGameFolders()
    {
        var candidates = new HashSet<string>(PathComparer);
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            candidates.Add(Path.Combine(drive.RootDirectory.FullName, "Games"));
            candidates.Add(Path.Combine(drive.RootDirectory.FullName, "XboxGames"));
            candidates.Add(Path.Combine(drive.RootDirectory.FullName, "GOG Games"));
        }

        foreach (var baseDir in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                 }.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            candidates.Add(Path.Combine(baseDir, "EA Games"));
            candidates.Add(Path.Combine(baseDir, "Origin Games"));
            candidates.Add(Path.Combine(baseDir, "GOG Galaxy", "Games"));
            candidates.Add(Path.Combine(baseDir, "Ubisoft", "Ubisoft Game Launcher", "games"));
        }

        return candidates.Where(Directory.Exists);
    }

    private static IEnumerable<AppEntry> InstalledProgramGames()
    {
        foreach (var item in UninstallEntries())
        {
            if (!LooksLikeGame(item.DisplayName, item.Publisher, item.InstallLocation ?? item.DisplayIcon)) continue;
            if (IsKnownLauncher(item.DisplayName, item.InstallLocation ?? item.DisplayIcon)) continue;

            var exe = ParseDisplayIconExecutable(item.DisplayIcon);
            if (exe is null && !string.IsNullOrWhiteSpace(item.InstallLocation))
                exe = FindBestExecutable(item.InstallLocation, item.DisplayName);
            if (exe is not null)
                yield return NewEntry(item.DisplayName, exe, "Installed game");
        }
    }

    private static IEnumerable<UninstallEntry> UninstallEntries()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                using var baseKey = OpenBaseKey(hive, view);
                using var uninstall = baseKey?.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) continue;

                foreach (var subName in uninstall.GetSubKeyNames())
                {
                    using var sub = uninstall.OpenSubKey(subName);
                    var name = sub?.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    yield return new UninstallEntry(
                        name,
                        sub?.GetValue("Publisher") as string,
                        sub?.GetValue("InstallLocation") as string,
                        sub?.GetValue("DisplayIcon") as string);
                }
            }
        }
    }

    private static RegistryKey? OpenBaseKey(RegistryHive hive, RegistryView view)
    {
        try { return RegistryKey.OpenBaseKey(hive, view); }
        catch { return null; }
    }

    private static string? FindBestExecutable(string installDir, string displayName)
    {
        if (string.IsNullOrWhiteSpace(installDir) || !Directory.Exists(installDir)) return null;

        var all = SafeEnumerateFiles(installDir, "*.exe", SearchOption.AllDirectories)
            .Take(500)
            .ToList();
        if (all.Count == 0) return null;

        var filtered = all.Where(p => !IsToolExecutable(p)).ToList();
        var candidates = filtered.Count == 0 ? all : filtered;
        return candidates
            .OrderByDescending(p => ScoreExecutable(p, installDir, displayName))
            .FirstOrDefault();
    }

    private static int ScoreExecutable(string path, string installDir, string displayName)
    {
        var file = Path.GetFileNameWithoutExtension(path);
        var normalizedFile = Normalize(file);
        var normalizedName = Normalize(displayName);
        var normalizedInstall = Normalize(Path.GetFileName(installDir));
        var score = 0;

        if (normalizedFile == normalizedName) score += 120;
        if (normalizedFile == normalizedInstall) score += 90;
        if (normalizedName.Contains(normalizedFile) || normalizedFile.Contains(normalizedName)) score += 45;
        if (normalizedInstall.Contains(normalizedFile) || normalizedFile.Contains(normalizedInstall)) score += 35;

        var lowerPath = path.ToLowerInvariant();
        if (lowerPath.Contains(@"\binaries\win64\")) score += 40;
        if (lowerPath.Contains(@"\win64\") || lowerPath.Contains(@"\x64\")) score += 20;
        if (normalizedFile.Contains("shipping")) score += 25;
        if (Path.GetDirectoryName(path)?.Equals(installDir, StringComparison.OrdinalIgnoreCase) == true) score += 10;
        if (normalizedFile.Contains("launcher")) score -= 15;
        return score;
    }

    private static bool LooksLikeGame(string? name, string? publisher, string? path)
    {
        var text = $"{name} {publisher} {path}".ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(text)) return false;

        return ContainsAny(text,
            @"steamapps\common",
            @"\epic games\",
            @"\gog games\",
            @"\riot games\",
            @"\ubisoft game launcher\games\",
            @"\ea games\",
            @"\origin games\",
            @"\xboxgames\",
            @"\games\",
            "valve",
            "electronic arts",
            "ubisoft",
            "riot games",
            "blizzard",
            "activision",
            "bethesda",
            "rockstar",
            "cd projekt",
            "gog.com",
            "paradox interactive",
            "take-two",
            "2k games",
            "square enix",
            "capcom",
            "bandai namco",
            "sega");
    }

    private static bool IsKnownLauncher(string? name, string? path)
    {
        var text = $"{name} {path}".ToLowerInvariant();
        return ContainsAny(text,
            "steam.exe",
            "epicgameslauncher",
            "epic games launcher",
            "gog galaxy",
            "ubisoft connect",
            "battle.net launcher",
            "battle.net.exe",
            "ea app",
            "eadesktop",
            "riot client",
            "rockstar games launcher");
    }

    private static bool IsToolExecutable(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        return ContainsAny(name,
            "unins",
            "uninstall",
            "crashhandler",
            "crashreport",
            "unitycrashhandler",
            "dxsetup",
            "vcredist",
            "vc_redist",
            "dotnet",
            "setup",
            "install",
            "installer",
            "redistributable",
            "benchmark");
    }

    private static string? ResolveExecutable(string installLocation, string? launchExecutable)
    {
        if (string.IsNullOrWhiteSpace(launchExecutable)) return null;
        var candidate = Path.IsPathRooted(launchExecutable)
            ? launchExecutable
            : Path.Combine(installLocation, launchExecutable);
        return IsExecutable(candidate) ? candidate : null;
    }

    private static string? ParseDisplayIconExecutable(string? displayIcon)
    {
        if (string.IsNullOrWhiteSpace(displayIcon)) return null;
        var text = displayIcon.Trim();
        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            if (end > 1) text = text.Substring(1, end - 1);
        }
        else
        {
            var match = Regex.Match(text, @"^(?<path>.+?\.exe)", RegexOptions.IgnoreCase);
            if (match.Success) text = match.Groups["path"].Value;
            var comma = text.IndexOf(',');
            if (comma > 0) text = text[..comma];
        }

        return IsExecutable(text) ? text : null;
    }

    private static string? ResolveShortcutTarget(string shortcutPath)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return null;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            string? target = shortcut.TargetPath;
            return IsExecutable(target) ? target : null;
        }
        catch { return null; }
    }

    private static AppEntry NewEntry(string displayName, string exePath, string source)
        => new(displayName.Trim(), Path.GetFileName(exePath), exePath, source);

    private static bool IsExecutable(string? path)
        => !string.IsNullOrWhiteSpace(path) &&
           path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
           File.Exists(path);

    private static IEnumerable<string> SafeEnumerateFiles(string path, string pattern, SearchOption option)
    {
        if (option == SearchOption.TopDirectoryOnly)
        {
            try { return Directory.EnumerateFiles(path, pattern).ToArray(); }
            catch { return Array.Empty<string>(); }
        }

        var files = new List<string>();
        var pending = new Stack<string>();
        pending.Push(path);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            try { files.AddRange(Directory.EnumerateFiles(current, pattern)); } catch { }
            try
            {
                foreach (var child in Directory.EnumerateDirectories(current))
                    pending.Push(child);
            }
            catch { }
        }
        return files;
    }

    private static IEnumerable<string> SafeEnumerateDirectories(string path)
    {
        try { return Directory.EnumerateDirectories(path).ToArray(); }
        catch { return Array.Empty<string>(); }
    }

    private static string? SafeReadAllText(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : null; }
        catch { return null; }
    }

    private static string? VdfValue(string text, string key)
    {
        var match = Regex.Match(text, "\"" + Regex.Escape(key) + "\"\\s+\"(?<value>[^\"]+)\"", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups["value"].Value : null;
    }

    private static string? JsonString(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static bool ContainsAny(string text, params string[] needles)
        => needles.Any(n => text.Contains(n, StringComparison.OrdinalIgnoreCase));

    private static string Normalize(string text)
        => Regex.Replace(text.ToLowerInvariant(), "[^a-z0-9]", "");

    private static int SourceRank(AppEntry entry)
        => entry.Source switch
        {
            "Steam" => 0,
            "Epic Games" => 1,
            "Installed game" => 2,
            "Game folder" => 3,
            "Shortcut" => 4,
            "Running now" => 5,
            _ => 5
        };

    private static void AddSafe(List<AppEntry> target, Func<IEnumerable<AppEntry>> source)
    {
        try { target.AddRange(source()); }
        catch { }
    }

    private sealed record UninstallEntry(
        string DisplayName,
        string? Publisher,
        string? InstallLocation,
        string? DisplayIcon);
}
