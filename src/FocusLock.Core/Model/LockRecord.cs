using System;

namespace FocusLock.Core.Model;

public sealed class LockRecord
{
    public Guid Id { get; init; }
    public string ExePath { get; init; } = "";
    public string ExeName { get; init; } = "";
    public string FileHash { get; init; } = "";
    public DateTime CreatedUtc { get; init; }
    public DateTime ExpiryUtc { get; init; }

    public static LockRecord Create(string exePath, string exeName, string fileHash, LockDuration duration, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(exePath)) throw new ArgumentException("exePath required", nameof(exePath));
        if (string.IsNullOrWhiteSpace(exeName)) throw new ArgumentException("exeName required", nameof(exeName));
        // Expiry is an absolute UTC instant; a non-UTC clock value would compute the
        // wrong expiry and silently shorten or extend a lock. Fail loudly instead.
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("nowUtc must be DateTimeKind.Utc", nameof(nowUtc));
        return new LockRecord
        {
            Id = Guid.NewGuid(),
            ExePath = exePath,
            ExeName = exeName,
            FileHash = fileHash ?? "",
            CreatedUtc = nowUtc,
            ExpiryUtc = nowUtc.Add(duration.Value)
        };
    }

    public bool IsActiveAt(DateTime nowUtc) => nowUtc < ExpiryUtc;

    public bool MatchesProcess(string processExeName, string? processPath)
        => MatchesProcess(processExeName, processPath, processFileHash: null);

    public bool MatchesProcess(string processExeName, string? processPath, string? processFileHash)
    {
        if (!string.IsNullOrEmpty(processPath) &&
            string.Equals(processPath, ExePath, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!string.IsNullOrEmpty(FileHash) &&
            !string.IsNullOrEmpty(processFileHash) &&
            string.Equals(processFileHash, FileHash, StringComparison.OrdinalIgnoreCase))
            return true;
        return string.Equals(processExeName, ExeName, StringComparison.OrdinalIgnoreCase);
    }
}
