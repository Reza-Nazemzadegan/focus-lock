using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using FocusLock.Core.Model;
using FocusLock.Core.State;
using FocusLock.Core.Time;

namespace FocusLock.Service;

public sealed class ServiceState
{
    private readonly object _gate = new();
    private readonly LockStore _store;
    private readonly IClock _clock;
    private LockState _state;
    private readonly ClockGuard _guard;

    private volatile bool _lastTickSawClockTampering;
    public bool LastTickSawClockTampering => _lastTickSawClockTampering;

    // True when BOTH the primary state file and its backup were tampered at load time.
    public bool LoadedFromTamperedState { get; }

    // ConcurrentQueue is already thread-safe, so it does NOT need the _gate lock.
    private readonly ConcurrentQueue<BlockEvent> _blockEvents = new();

    public void EnqueueBlocks(IEnumerable<BlockEvent> events) { foreach (var e in events) _blockEvents.Enqueue(e); }
    public BlockEvent? TryDequeueBlock() => _blockEvents.TryDequeue(out var e) ? e : null;

    public ServiceState(LockStore store, IClock clock)
    {
        _store = store;
        _clock = clock;
        var loaded = _store.Load();
        // A single-file tamper is now recovered transparently by LockStore's signed
        // backup, so we only reach here with IsTampered == true when BOTH the primary
        // and the backup were tampered. In that case the original lock targets are
        // unrecoverable: we fail-closed by starting empty (loaded.State is an empty
        // LockState) but record the event in LoadedFromTamperedState. The next Save
        // rewrites clean signed primary + backup files.
        LoadedFromTamperedState = loaded.IsTampered;
        _state = loaded.State;
        var hwm = _state.ClockHighWaterMarkUtc == default ? _clock.UtcNow : _state.ClockHighWaterMarkUtc;
        _guard = new ClockGuard(hwm);
    }

    public IReadOnlyList<LockRecord> ActiveLocks
    {
        get
        {
            lock (_gate)
            {
                var now = _guard.EffectiveNow(_clock.UtcNow);
                return _state.Locks.Where(l => l.IsActiveAt(now)).ToList();
            }
        }
    }

    public DateTime CurrentEffectiveNow()
    {
        lock (_gate) { return _guard.EffectiveNow(_clock.UtcNow); }
    }

    public void AddLock(LockRecord record)
    {
        lock (_gate)
        {
            _state.Locks.Add(record);
            Persist();
        }
    }

    // Drops expired locks, advances high-water mark, persists. Returns active locks.
    public IReadOnlyList<LockRecord> Tick()
    {
        lock (_gate)
        {
            var raw = _clock.UtcNow;
            _lastTickSawClockTampering = _guard.IsSuspiciousBackwardJump(raw);
            var now = _guard.EffectiveNow(raw);

            if (_lastTickSawClockTampering)
            {
                // Clock looks rolled back — do NOT expire anything this pass.
                PersistHeartbeat();
                return _state.Locks.ToList();
            }

            var before = _state.Locks.Count;
            _state.Locks = _state.Locks.Where(l => l.IsActiveAt(now)).ToList();
            if (_state.Locks.Count != before) Persist(); else PersistHeartbeat();
            return _state.Locks.ToList();
        }
    }

    private void Persist()
    {
        _state.ClockHighWaterMarkUtc = _guard.HighWaterMark;
        _store.Save(_state);
    }

    private void PersistHeartbeat()
    {
        // Only rewrite to advance the persisted high-water mark.
        _state.ClockHighWaterMarkUtc = _guard.HighWaterMark;
        _store.Save(_state);
    }
}
