using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.Json;

namespace FocusLock.Core.State;

public sealed class LockStoreLoadResult
{
    public LockState State { get; init; } = new();
    public bool IsValid { get; init; }
    public bool IsTampered { get; init; }

    public static LockStoreLoadResult Valid(LockState s) => new() { State = s, IsValid = true };
    public static LockStoreLoadResult Tampered() => new() { State = new LockState(), IsValid = false, IsTampered = true };
}

public sealed class LockStore
{
    private const int SigLen = 32; // HMACSHA256
    private readonly string _path;
    private readonly StateSigner _signer;
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };

    // Redundant signed backup. The realistic tamper is editing the single primary
    // file; a backup written with the same signed bytes lets locks survive that.
    private string BackupPath => _path + ".bak";

    public LockStore(string path, StateSigner signer)
    {
        _path = path;
        _signer = signer;
    }

    public LockStoreLoadResult Load()
    {
        // A genuinely-missing primary returns Valid(empty) from LoadFromFile, so it is
        // returned directly. Only a TAMPERED primary falls through to the backup:
        //   primary tampered + backup valid           -> return backup (locks recovered)
        //   primary tampered + backup tampered/missing -> Tampered()
        // Note: a MISSING backup must NOT mask a tampered primary (that would let the
        // attacker corrupt the primary and delete the backup to wipe locks), so we only
        // trust the backup when its file actually exists and verifies.
        var primary = LoadFromFile(_path);
        if (primary.IsValid)
            return primary;

        if (File.Exists(BackupPath))
        {
            var backup = LoadFromFile(BackupPath);
            if (backup.IsValid)
                return backup;
        }

        return LockStoreLoadResult.Tampered();
    }

    private LockStoreLoadResult LoadFromFile(string path)
    {
        if (!File.Exists(path))
            return LockStoreLoadResult.Valid(new LockState());

        byte[] raw;
        try { raw = File.ReadAllBytes(path); }
        catch { return LockStoreLoadResult.Tampered(); }

        if (raw.Length < 4 + SigLen)
            return LockStoreLoadResult.Tampered();

        int payloadLen = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(0, 4));
        if (payloadLen < 0 || 4 + payloadLen + SigLen != raw.Length)
            return LockStoreLoadResult.Tampered();

        var payload = raw.AsSpan(4, payloadLen).ToArray();
        var sig = raw.AsSpan(4 + payloadLen, SigLen).ToArray();

        if (!_signer.Verify(payload, sig))
            return LockStoreLoadResult.Tampered();

        try
        {
            var state = JsonSerializer.Deserialize<LockState>(payload, JsonOpts) ?? new LockState();
            return LockStoreLoadResult.Valid(state);
        }
        catch
        {
            return LockStoreLoadResult.Tampered();
        }
    }

    public void Save(LockState state)
    {
        // Write both the primary and the redundant backup with identical signed bytes.
        WriteSignedFile(_path, state);
        WriteSignedFile(BackupPath, state);
    }

    private void WriteSignedFile(string path, LockState state)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(state, JsonOpts);
        var sig = _signer.Sign(payload);

        var buffer = new byte[4 + payload.Length + SigLen];
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(0, 4), payload.Length);
        payload.CopyTo(buffer.AsSpan(4));
        sig.CopyTo(buffer.AsSpan(4 + payload.Length));

        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        // Unique temp name so concurrent saves can't clobber each other's bytes
        // before the move (the move itself is the atomic publish step).
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(tmp, buffer);
        File.Move(tmp, path, overwrite: true); // atomic-ish replace
    }
}
