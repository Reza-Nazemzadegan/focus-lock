using System;
using System.IO;
using System.IO.Pipes;
using System.Threading.Tasks;
using FocusLock.Core.Ipc;

namespace FocusLock.App;

public sealed class PipeClient
{
    public async Task<IpcResponse> SendAsync(IpcRequest request, int timeoutMs = 3000)
    {
        using var client = new NamedPipeClientStream(".", PipeNames.Control, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(timeoutMs);
        using var writer = new StreamWriter(client, leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(client, leaveOpen: true);
        await writer.WriteLineAsync(IpcSerializer.Serialize(request));
        var line = await reader.ReadLineAsync();
        return line is null
            ? new IpcResponse { Success = false, Message = "No response from service." }
            : IpcSerializer.DeserializeResponse(line);
    }
}
