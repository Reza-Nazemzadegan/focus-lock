using System;
using System.Security.Cryptography;

namespace FocusLock.Core.State;

public sealed class StateSigner
{
    private readonly byte[] _key;

    public StateSigner(byte[] key)
    {
        if (key is null || key.Length < 16)
            throw new ArgumentException("Key must be at least 16 bytes.", nameof(key));
        _key = (byte[])key.Clone();
    }

    public byte[] Sign(byte[] payload)
    {
        using var hmac = new HMACSHA256(_key);
        return hmac.ComputeHash(payload);
    }

    public bool Verify(byte[] payload, byte[] signature)
    {
        var expected = Sign(payload);
        return CryptographicOperations.FixedTimeEquals(expected, signature);
    }
}
