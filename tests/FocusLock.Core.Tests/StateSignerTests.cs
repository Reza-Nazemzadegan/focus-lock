using System.Text;
using FocusLock.Core.State;
using Xunit;

namespace FocusLock.Core.Tests;

public class StateSignerTests
{
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("test-key-0123456789-abcdef-32byte!");

    [Fact]
    public void Sign_then_verify_succeeds()
    {
        var signer = new StateSigner(Key);
        var payload = Encoding.UTF8.GetBytes("{\"locks\":[]}");
        var sig = signer.Sign(payload);
        Assert.True(signer.Verify(payload, sig));
    }

    [Fact]
    public void Verify_fails_when_payload_tampered()
    {
        var signer = new StateSigner(Key);
        var payload = Encoding.UTF8.GetBytes("{\"locks\":[]}");
        var sig = signer.Sign(payload);
        var tampered = Encoding.UTF8.GetBytes("{\"locks\":[1]}");
        Assert.False(signer.Verify(tampered, sig));
    }

    [Fact]
    public void Verify_fails_with_wrong_key()
    {
        var payload = Encoding.UTF8.GetBytes("data");
        var sig = new StateSigner(Key).Sign(payload);
        var other = new StateSigner(Encoding.UTF8.GetBytes("different-key-different-different!"));
        Assert.False(other.Verify(payload, sig));
    }

    [Fact]
    public void Verify_fails_on_malformed_signature()
    {
        var signer = new StateSigner(Key);
        var payload = Encoding.UTF8.GetBytes("data");
        Assert.False(signer.Verify(payload, new byte[] { 1, 2, 3 }));
    }
}
