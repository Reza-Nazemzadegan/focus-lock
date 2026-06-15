using System;
using System.IO;
using System.Text;
using FocusLock.Core.Model;
using FocusLock.Core.State;
using Xunit;

namespace FocusLock.Core.Tests;

public class LockStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "focuslock-test-" + Guid.NewGuid().ToString("N") + ".dat");
    private readonly StateSigner _signer = new(Encoding.UTF8.GetBytes("unit-test-key-0123456789-abcdef!!"));
    private readonly StateSigner _legacySigner = new(Encoding.UTF8.GetBytes("legacy-test-key-0123456789-abcd"));
    private static readonly DateTime T0 = new(2026, 6, 12, 10, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        if (File.Exists(_path)) File.Delete(_path);
        var bak = _path + ".bak";
        if (File.Exists(bak)) File.Delete(bak);
    }

    [Fact]
    public void Load_missing_file_returns_empty_valid_state()
    {
        var store = new LockStore(_path, _signer);
        var result = store.Load();
        Assert.True(result.IsValid);
        Assert.Empty(result.State.Locks);
    }

    [Fact]
    public void Save_then_load_round_trips()
    {
        var store = new LockStore(_path, _signer);
        var state = new LockState { ClockHighWaterMarkUtc = T0 };
        state.Locks.Add(LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "H", LockDuration.FromMinutes(60), T0));
        store.Save(state);

        var result = store.Load();
        Assert.True(result.IsValid);
        Assert.Single(result.State.Locks);
        Assert.Equal("steam.exe", result.State.Locks[0].ExeName);
        Assert.Equal(T0.AddMinutes(60), result.State.Locks[0].ExpiryUtc);
        Assert.Equal(T0, result.State.ClockHighWaterMarkUtc);
    }

    [Fact]
    public void Tampered_primary_with_no_backup_loads_as_invalid_fail_closed()
    {
        var store = new LockStore(_path, _signer);
        var state = new LockState { ClockHighWaterMarkUtc = T0 };
        state.Locks.Add(LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "H", LockDuration.FromMinutes(60), T0));
        store.Save(state);

        // Tamper the primary AND remove the backup -> nothing left to recover from.
        var bytes = File.ReadAllBytes(_path);
        bytes[bytes.Length / 2] ^= 0xFF;
        File.WriteAllBytes(_path, bytes);
        File.Delete(_path + ".bak");

        var result = store.Load();
        Assert.False(result.IsValid);          // signature failed, no backup
        Assert.True(result.IsTampered);        // fail-closed signal
    }

    [Fact]
    public void Garbage_file_is_treated_as_tampered_not_empty()
    {
        File.WriteAllText(_path, "not a valid focuslock file");
        var store = new LockStore(_path, _signer);
        var result = store.Load();
        Assert.False(result.IsValid);
        Assert.True(result.IsTampered);
    }

    [Fact]
    public void Save_writes_primary_and_backup_files()
    {
        var store = new LockStore(_path, _signer);
        var state = new LockState { ClockHighWaterMarkUtc = T0 };
        state.Locks.Add(LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "H", LockDuration.FromMinutes(60), T0));
        store.Save(state);

        Assert.True(File.Exists(_path));
        Assert.True(File.Exists(_path + ".bak"));
    }

    [Fact]
    public void Tamper_primary_only_recovers_from_backup()
    {
        var store = new LockStore(_path, _signer);
        var state = new LockState { ClockHighWaterMarkUtc = T0 };
        state.Locks.Add(LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "H", LockDuration.FromMinutes(60), T0));
        store.Save(state);

        // Tamper ONLY the primary; leave the backup intact.
        var bytes = File.ReadAllBytes(_path);
        bytes[bytes.Length / 2] ^= 0xFF;
        File.WriteAllBytes(_path, bytes);

        var result = store.Load();
        Assert.True(result.IsValid);                 // recovered from backup
        Assert.False(result.IsTampered);
        Assert.Single(result.State.Locks);
        Assert.Equal("steam.exe", result.State.Locks[0].ExeName);
        Assert.Equal(T0.AddMinutes(60), result.State.Locks[0].ExpiryUtc);
    }

    [Fact]
    public void Tamper_both_primary_and_backup_fails_closed()
    {
        var store = new LockStore(_path, _signer);
        var state = new LockState { ClockHighWaterMarkUtc = T0 };
        state.Locks.Add(LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "H", LockDuration.FromMinutes(60), T0));
        store.Save(state);

        var primary = File.ReadAllBytes(_path);
        primary[primary.Length / 2] ^= 0xFF;
        File.WriteAllBytes(_path, primary);

        var bakPath = _path + ".bak";
        var backup = File.ReadAllBytes(bakPath);
        backup[backup.Length / 2] ^= 0xFF;
        File.WriteAllBytes(bakPath, backup);

        var result = store.Load();
        Assert.False(result.IsValid);
        Assert.True(result.IsTampered);
    }

    [Fact]
    public void Legacy_migration_resigns_valid_state_with_current_key()
    {
        var legacy = new LockStore(_path, _legacySigner);
        var state = new LockState { ClockHighWaterMarkUtc = T0 };
        state.Locks.Add(LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "H", LockDuration.FromMinutes(60), T0));
        legacy.Save(state);

        var current = LockStoreMigrator.OpenWithOptionalLegacyMigration(
            _path,
            _signer,
            allowLegacyMigration: true,
            _legacySigner);

        var result = current.Load();
        Assert.True(result.IsValid);
        Assert.Single(result.State.Locks);
        Assert.Equal("steam.exe", result.State.Locks[0].ExeName);
    }

    [Fact]
    public void Legacy_migration_is_not_used_when_disallowed()
    {
        var legacy = new LockStore(_path, _legacySigner);
        var state = new LockState { ClockHighWaterMarkUtc = T0 };
        state.Locks.Add(LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "H", LockDuration.FromMinutes(60), T0));
        legacy.Save(state);

        var current = LockStoreMigrator.OpenWithOptionalLegacyMigration(
            _path,
            _signer,
            allowLegacyMigration: false,
            _legacySigner);

        var result = current.Load();
        Assert.False(result.IsValid);
        Assert.True(result.IsTampered);
    }
}
