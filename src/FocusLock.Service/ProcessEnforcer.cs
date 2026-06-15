using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Security.Cryptography;
using FocusLock.Core.Model;

namespace FocusLock.Service;

public sealed class ProcessEnforcer
{
    private readonly Dictionary<string, CachedHash> _hashCache = new(StringComparer.OrdinalIgnoreCase);

    public ManagementEventWatcher? StartWatching(Action onProcessStarted)
    {
        try
        {
            var watcher = new ManagementEventWatcher(new WqlEventQuery("SELECT * FROM Win32_ProcessStartTrace"));
            watcher.EventArrived += (_, __) => onProcessStarted();
            watcher.Start();
            return watcher;
        }
        catch { return null; } // WMI unavailable -> poll-only still works
    }

    // Returns the block events for processes terminated this pass (empty when nothing killed).
    public IReadOnlyList<BlockEvent> EnforceOnce(IReadOnlyList<LockRecord> activeLocks, DateTime nowUtc)
    {
        if (activeLocks.Count == 0) return System.Array.Empty<BlockEvent>();
        var blocks = new List<BlockEvent>();

        foreach (var proc in Process.GetProcesses())
        using (proc)
        {
            string name;
            string? path = null;
            try
            {
                name = proc.ProcessName + ".exe";
                try { path = proc.MainModule?.FileName; } catch { /* access denied / 64-bit boundary */ }
            }
            catch { continue; }

            var hash = path is null ? null : GetHashIfNeeded(path, activeLocks);
            foreach (var lk in activeLocks)
            {
                if (!lk.IsActiveAt(nowUtc)) continue;
                if (lk.MatchesProcess(name, path, hash))
                {
                    try
                    {
                        proc.Kill(entireProcessTree: true);
                        var remaining = (long)System.Math.Max(0, (lk.ExpiryUtc - nowUtc).TotalSeconds);
                        blocks.Add(new BlockEvent(lk.ExeName, remaining));
                    }
                    catch { /* already gone / protected */ }
                    break;
                }
            }
        }
        return blocks;
    }

    private string? GetHashIfNeeded(string path, IReadOnlyList<LockRecord> activeLocks)
    {
        foreach (var lk in activeLocks)
        {
            if (string.IsNullOrEmpty(lk.FileHash)) continue;
            if (string.Equals(path, lk.ExePath, StringComparison.OrdinalIgnoreCase)) continue;
            return GetFileHash(path);
        }
        return null;
    }

    private string? GetFileHash(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;

            if (_hashCache.TryGetValue(path, out var cached) &&
                cached.Length == info.Length &&
                cached.LastWriteUtc == info.LastWriteTimeUtc)
                return cached.Hash;

            using var sha = SHA256.Create();
            using var fs = File.OpenRead(path);
            var hash = Convert.ToHexString(sha.ComputeHash(fs));
            _hashCache[path] = new CachedHash(info.Length, info.LastWriteTimeUtc, hash);
            return hash;
        }
        catch
        {
            return null;
        }
    }

    private sealed record CachedHash(long Length, DateTime LastWriteUtc, string Hash);
}
