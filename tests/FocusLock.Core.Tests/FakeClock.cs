using System;
using FocusLock.Core.Time;

namespace FocusLock.Core.Tests;

public sealed class FakeClock : IClock
{
    public DateTime UtcNowValue { get; set; }
    public DateTime UtcNow => UtcNowValue;
    public FakeClock(DateTime start) => UtcNowValue = start;
    public void Advance(TimeSpan by) => UtcNowValue = UtcNowValue.Add(by);
}
