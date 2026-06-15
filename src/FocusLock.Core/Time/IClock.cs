using System;

namespace FocusLock.Core.Time;

public interface IClock
{
    DateTime UtcNow { get; }
}
