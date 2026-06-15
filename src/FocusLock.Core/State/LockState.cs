using System;
using System.Collections.Generic;
using FocusLock.Core.Model;

namespace FocusLock.Core.State;

public sealed class LockState
{
    public List<LockRecord> Locks { get; set; } = new();
    public DateTime ClockHighWaterMarkUtc { get; set; }
}
