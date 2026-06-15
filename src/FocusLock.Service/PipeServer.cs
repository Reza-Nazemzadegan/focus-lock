using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using FocusLock.Core.Ipc;
using FocusLock.Core.Model;
using FocusLock.Core.Time;

namespace FocusLock.Service;

public sealed class PipeServer
{
    private readonly ServiceState _state;
    private readonly IClock _clock;

    public PipeServer(ServiceState state, IClock clock)
    {
        _state = state;
        _clock = clock;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            using var server = CreatePipeServer();
            try
            {
                await server.WaitForConnectionAsync(ct);
                using var reader = new StreamReader(server, leaveOpen: true);
                using var writer = new StreamWriter(server, leaveOpen: true) { AutoFlush = true };
                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                readCts.CancelAfter(TimeSpan.FromSeconds(10));
                string? line;
                try { line = await reader.ReadLineAsync(readCts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { continue; } // client too slow; drop connection
                if (line is null) continue;
                var response = await Handle(line);
                await writer.WriteLineAsync(IpcSerializer.Serialize(response));
            }
            catch (OperationCanceledException) { break; }
            catch { /* swallow per-connection errors, keep serving */ }
        }
    }

    private static NamedPipeServerStream CreatePipeServer()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            PipeNames.Control,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: 0,
            outBufferSize: 0,
            pipeSecurity: security);
    }

    private Task<IpcResponse> Handle(string json)
    {
        IpcRequest req;
        try { req = IpcSerializer.DeserializeRequest(json); }
        catch { return Task.FromResult(new IpcResponse { Success = false, Message = "Malformed request." }); }

        switch (req.Command)
        {
            case IpcCommand.Ping:
                return Task.FromResult(new IpcResponse { Success = true, Message = "pong" });

            case IpcCommand.CreateLock:
                return CreateLock(req);

            case IpcCommand.ListLocks:
                return Task.FromResult(ListLocks());

            case IpcCommand.PopBlockEvent:
                return Task.FromResult(PopBlockEvent());

            case IpcCommand.HasActiveLocks:
                return Task.FromResult(HasActiveLocks());

            default:
                return Task.FromResult(new IpcResponse { Success = false, Message = "Unknown command." });
        }
    }

    private async Task<IpcResponse> CreateLock(IpcRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ExePath) || string.IsNullOrWhiteSpace(req.ExeName))
            return new IpcResponse { Success = false, Message = "Missing target." };

        LockDuration duration;
        try { duration = LockDuration.FromMinutes(req.DurationMinutes); }
        catch (ArgumentOutOfRangeException ex) { return new IpcResponse { Success = false, Message = ex.Message }; }

        string hash = await Task.Run(() => ComputeHashSafe(req.ExePath!));
        var record = LockRecord.Create(req.ExePath!, req.ExeName!, hash, duration, _clock.UtcNow);
        _state.AddLock(record);
        return new IpcResponse { Success = true, Message = "Lock created." };
    }

    private IpcResponse PopBlockEvent()
    {
        var e = _state.TryDequeueBlock();
        return e is null
            ? new IpcResponse { Success = true, BlockedExeName = null }
            : new IpcResponse { Success = true, BlockedExeName = e.ExeName, BlockedRemainingSeconds = e.RemainingSeconds };
    }

    private IpcResponse ListLocks()
    {
        var now = _state.CurrentEffectiveNow();
        var resp = new IpcResponse { Success = true };
        foreach (var l in _state.ActiveLocks)
        {
            var remaining = (long)Math.Max(0, (l.ExpiryUtc - now).TotalSeconds);
            resp.Locks.Add(new IpcLockView { ExeName = l.ExeName, ExePath = l.ExePath, RemainingSeconds = remaining });
        }
        return resp;
    }

    private IpcResponse HasActiveLocks()
        => new() { Success = true, HasActiveLocks = _state.ActiveLocks.Count > 0 };

    private static string ComputeHashSafe(string path)
    {
        try
        {
            using var sha = SHA256.Create();
            using var fs = File.OpenRead(path);
            return Convert.ToHexString(sha.ComputeHash(fs));
        }
        catch { return ""; }
    }
}
