using System;
using System.IO;
using System.Security.Cryptography;

namespace FocusLock.Service;

public sealed record KeyLoadResult(byte[] Key, bool WasCreated);

public static class KeyProvider
{
    private const int KeyLength = 32;

    public static KeyLoadResult GetOrCreate()
    {
        DataDirectorySecurity.EnsureLockedDown();

        if (File.Exists(Paths.KeyFile))
        {
            var protectedBytes = File.ReadAllBytes(Paths.KeyFile);
            var key = ProtectedData.Unprotect(protectedBytes, optionalEntropy: null, DataProtectionScope.LocalMachine);
            if (key.Length != KeyLength)
                throw new InvalidOperationException("FocusLock machine key has an invalid length.");
            return new KeyLoadResult(key, WasCreated: false);
        }

        var newKey = RandomNumberGenerator.GetBytes(KeyLength);
        var protectedKey = ProtectedData.Protect(newKey, optionalEntropy: null, DataProtectionScope.LocalMachine);
        File.WriteAllBytes(Paths.KeyFile, protectedKey);
        DataDirectorySecurity.LockDownFile(Paths.KeyFile);
        return new KeyLoadResult(newKey, WasCreated: true);
    }
}
