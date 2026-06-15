namespace FocusLock.Service;

public sealed record BlockEvent(string ExeName, long RemainingSeconds);
