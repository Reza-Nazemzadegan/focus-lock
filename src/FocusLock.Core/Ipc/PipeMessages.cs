using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FocusLock.Core.Ipc;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum IpcCommand { CreateLock, ListLocks, Ping, PopBlockEvent, HasActiveLocks }

public sealed class IpcRequest
{
    public IpcCommand Command { get; set; }
    public string? ExePath { get; set; }
    public string? ExeName { get; set; }
    public int DurationMinutes { get; set; }
}

public sealed class IpcLockView
{
    public string ExeName { get; set; } = "";
    public string ExePath { get; set; } = "";
    public long RemainingSeconds { get; set; }
}

public sealed class IpcResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public List<IpcLockView> Locks { get; set; } = new();
    public string? BlockedExeName { get; set; }   // null when there is no pending block event
    public long BlockedRemainingSeconds { get; set; }
    public bool HasActiveLocks { get; set; }
}

public static class IpcSerializer
{
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = false };

    public static string Serialize(IpcRequest r) => JsonSerializer.Serialize(r, Opts);
    public static string Serialize(IpcResponse r) => JsonSerializer.Serialize(r, Opts);
    public static IpcRequest DeserializeRequest(string json)
        => JsonSerializer.Deserialize<IpcRequest>(json, Opts) ?? throw new JsonException("Null request payload.");
    public static IpcResponse DeserializeResponse(string json)
        => JsonSerializer.Deserialize<IpcResponse>(json, Opts) ?? throw new JsonException("Null response payload.");
}
