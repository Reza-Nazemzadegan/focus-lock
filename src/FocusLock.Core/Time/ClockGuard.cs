using System;

namespace FocusLock.Core.Time;

public sealed class ClockGuard
{
    public static readonly TimeSpan BackwardTolerance = TimeSpan.FromMinutes(2);

    public DateTime HighWaterMark { get; private set; }

    public ClockGuard(DateTime highWaterMark) => HighWaterMark = highWaterMark;

    public DateTime EffectiveNow(DateTime clockUtcNow)
    {
        if (clockUtcNow > HighWaterMark)
            HighWaterMark = clockUtcNow;
        return HighWaterMark;
    }

    public bool IsSuspiciousBackwardJump(DateTime clockUtcNow)
        => clockUtcNow < HighWaterMark - BackwardTolerance;
}
