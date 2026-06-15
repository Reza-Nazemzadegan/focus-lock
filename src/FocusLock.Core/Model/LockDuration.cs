using System;

namespace FocusLock.Core.Model;

public readonly struct LockDuration
{
    public const int MaxMinutes = 24 * 60;
    public TimeSpan Value { get; }

    private LockDuration(TimeSpan value) => Value = value;

    public static LockDuration FromMinutes(int minutes)
    {
        if (minutes <= 0)
            throw new ArgumentOutOfRangeException(nameof(minutes), "Duration must be positive.");
        if (minutes > MaxMinutes)
            throw new ArgumentOutOfRangeException(nameof(minutes), $"Duration cannot exceed {MaxMinutes} minutes (24h).");
        return new LockDuration(TimeSpan.FromMinutes(minutes));
    }
}
