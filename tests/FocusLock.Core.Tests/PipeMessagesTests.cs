using FocusLock.Core.Ipc;
using Xunit;

namespace FocusLock.Core.Tests;

public class PipeMessagesTests
{
    [Fact]
    public void CreateLock_request_round_trips_through_json()
    {
        var req = new IpcRequest
        {
            Command = IpcCommand.CreateLock,
            ExePath = @"C:\Steam\steam.exe",
            ExeName = "steam.exe",
            DurationMinutes = 120
        };
        var json = IpcSerializer.Serialize(req);
        var back = IpcSerializer.DeserializeRequest(json);
        Assert.Equal(IpcCommand.CreateLock, back.Command);
        Assert.Equal("steam.exe", back.ExeName);
        Assert.Equal(120, back.DurationMinutes);
    }

    [Fact]
    public void Response_round_trips_through_json()
    {
        var resp = new IpcResponse { Success = true, Message = "ok" };
        var json = IpcSerializer.Serialize(resp);
        var back = IpcSerializer.DeserializeResponse(json);
        Assert.True(back.Success);
        Assert.Equal("ok", back.Message);
    }

    [Fact]
    public void PopBlockEvent_request_round_trips_through_json()
    {
        var req = new IpcRequest { Command = IpcCommand.PopBlockEvent };
        var json = IpcSerializer.Serialize(req);
        var back = IpcSerializer.DeserializeRequest(json);
        Assert.Equal(IpcCommand.PopBlockEvent, back.Command);
    }

    [Fact]
    public void Response_with_block_event_round_trips_through_json()
    {
        var resp = new IpcResponse { Success = true, BlockedExeName = "steam.exe", BlockedRemainingSeconds = 120 };
        var json = IpcSerializer.Serialize(resp);
        var back = IpcSerializer.DeserializeResponse(json);
        Assert.True(back.Success);
        Assert.Equal("steam.exe", back.BlockedExeName);
        Assert.Equal(120, back.BlockedRemainingSeconds);
    }

    [Fact]
    public void HasActiveLocks_round_trips_through_json()
    {
        var req = new IpcRequest { Command = IpcCommand.HasActiveLocks };
        var reqJson = IpcSerializer.Serialize(req);
        var reqBack = IpcSerializer.DeserializeRequest(reqJson);
        Assert.Equal(IpcCommand.HasActiveLocks, reqBack.Command);

        var resp = new IpcResponse { Success = true, HasActiveLocks = true };
        var respJson = IpcSerializer.Serialize(resp);
        var respBack = IpcSerializer.DeserializeResponse(respJson);
        Assert.True(respBack.Success);
        Assert.True(respBack.HasActiveLocks);
    }
}
