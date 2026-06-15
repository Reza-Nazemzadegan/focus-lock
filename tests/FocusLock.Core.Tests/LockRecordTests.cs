using System;
using FocusLock.Core.Model;
using Xunit;

namespace FocusLock.Core.Tests;

public class LockRecordTests
{
    private static readonly DateTime T0 = new(2026, 6, 12, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_sets_absolute_expiry_from_now_plus_duration()
    {
        var r = LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "HASH", LockDuration.FromMinutes(120), T0);
        Assert.Equal(T0.AddHours(2), r.ExpiryUtc);
        Assert.Equal(T0, r.CreatedUtc);
        Assert.NotEqual(Guid.Empty, r.Id);
    }

    [Fact]
    public void IsActive_true_before_expiry()
    {
        var r = LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "HASH", LockDuration.FromMinutes(60), T0);
        Assert.True(r.IsActiveAt(T0.AddMinutes(59)));
    }

    [Fact]
    public void IsActive_false_at_or_after_expiry()
    {
        var r = LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "HASH", LockDuration.FromMinutes(60), T0);
        Assert.False(r.IsActiveAt(T0.AddMinutes(60)));
        Assert.False(r.IsActiveAt(T0.AddMinutes(61)));
    }

    [Fact]
    public void Matches_on_exe_name_case_insensitive()
    {
        var r = LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "HASH", LockDuration.FromMinutes(60), T0);
        Assert.True(r.MatchesProcess("STEAM.EXE", @"C:\Steam\steam.exe"));
    }

    [Fact]
    public void Matches_on_path_even_if_renamed()
    {
        var r = LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "HASH", LockDuration.FromMinutes(60), T0);
        Assert.True(r.MatchesProcess("renamed.exe", @"C:\Steam\steam.exe"));
    }

    [Fact]
    public void Matches_on_hash_even_when_path_and_name_differ()
    {
        var r = LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "ABC123", LockDuration.FromMinutes(60), T0);
        Assert.True(r.MatchesProcess("renamed.exe", @"C:\Temp\renamed.exe", "abc123"));
    }

    [Fact]
    public void Does_not_match_wrong_hash_when_name_and_path_differ()
    {
        var r = LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "ABC123", LockDuration.FromMinutes(60), T0);
        Assert.False(r.MatchesProcess("renamed.exe", @"C:\Temp\renamed.exe", "DEF456"));
    }

    [Fact]
    public void Does_not_match_unrelated_process()
    {
        var r = LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "HASH", LockDuration.FromMinutes(60), T0);
        Assert.False(r.MatchesProcess("notepad.exe", @"C:\Windows\notepad.exe"));
    }

    [Fact]
    public void Matches_on_name_when_path_is_null()
    {
        // Protected/64-bit processes deny MainModule access, so the enforcer often
        // only has the process name. Name-only matching must still work.
        var r = LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "HASH", LockDuration.FromMinutes(60), T0);
        Assert.True(r.MatchesProcess("steam.exe", null));
    }

    [Fact]
    public void Does_not_match_unrelated_process_when_path_is_null()
    {
        var r = LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "HASH", LockDuration.FromMinutes(60), T0);
        Assert.False(r.MatchesProcess("notepad.exe", null));
    }

    [Fact]
    public void Create_rejects_non_utc_clock()
    {
        var local = new DateTime(2026, 6, 12, 10, 0, 0, DateTimeKind.Local);
        Assert.Throws<ArgumentException>(
            () => LockRecord.Create(@"C:\Steam\steam.exe", "steam.exe", "HASH", LockDuration.FromMinutes(60), local));
    }
}
