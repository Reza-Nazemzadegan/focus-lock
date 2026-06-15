using System;
using FocusLock.Core.Model;
using Xunit;

namespace FocusLock.Core.Tests;

public class LockDurationTests
{
    [Fact]
    public void Accepts_value_within_cap()
    {
        var d = LockDuration.FromMinutes(60);
        Assert.Equal(TimeSpan.FromMinutes(60), d.Value);
    }

    [Fact]
    public void Accepts_exactly_the_cap()
    {
        var d = LockDuration.FromMinutes(24 * 60);
        Assert.Equal(TimeSpan.FromHours(24), d.Value);
    }

    [Fact]
    public void Rejects_above_cap()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LockDuration.FromMinutes(24 * 60 + 1));
    }

    [Fact]
    public void Rejects_zero_or_negative()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LockDuration.FromMinutes(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => LockDuration.FromMinutes(-5));
    }
}
