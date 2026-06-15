using System;
using FocusLock.Core.Time;
using Xunit;

namespace FocusLock.Core.Tests;

public class ClockGuardTests
{
    private static readonly DateTime T0 = new(2026, 6, 12, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void EffectiveNow_equals_clock_when_advancing_normally()
    {
        var clock = new FakeClock(T0);
        var guard = new ClockGuard(highWaterMark: T0);
        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(T0.AddMinutes(5), guard.EffectiveNow(clock.UtcNow));
    }

    [Fact]
    public void EffectiveNow_never_goes_below_high_water_mark()
    {
        var guard = new ClockGuard(highWaterMark: T0.AddHours(1));
        // clock rolled back to T0
        Assert.Equal(T0.AddHours(1), guard.EffectiveNow(T0));
    }

    [Fact]
    public void HighWaterMark_advances_with_observed_time()
    {
        var guard = new ClockGuard(highWaterMark: T0);
        guard.EffectiveNow(T0.AddMinutes(30));
        Assert.Equal(T0.AddMinutes(30), guard.HighWaterMark);
    }

    [Fact]
    public void Detects_backward_jump_beyond_tolerance()
    {
        var guard = new ClockGuard(highWaterMark: T0.AddHours(2));
        Assert.True(guard.IsSuspiciousBackwardJump(T0)); // 2h back
    }

    [Fact]
    public void Small_backward_drift_is_not_suspicious()
    {
        var guard = new ClockGuard(highWaterMark: T0);
        Assert.False(guard.IsSuspiciousBackwardJump(T0.AddSeconds(-30))); // NTP drift
    }
}
