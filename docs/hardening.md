# FocusLock hardening

FocusLock targets aggressive user-mode resistance. It is not kernel-grade
protection: a determined elevated admin, offline disk access, kernel tooling, or
taking ownership of protected files can still bypass it.

## Build and install

Publish the self-contained executables:

```powershell
.\publish.ps1
```

Run the portable-looking entry point:

```powershell
.\dist\FocusLock.exe
```

If the service is not running and `FocusLock.Setup.exe` is beside the app, the UI
requests UAC and runs:

```powershell
FocusLock.Setup.exe repair
```

Direct setup commands:

```powershell
FocusLock.Setup.exe install
FocusLock.Setup.exe repair
FocusLock.Setup.exe status
FocusLock.Setup.exe uninstall
```

`install`, `repair`, and `uninstall` require Administrator elevation. `uninstall`
refuses while active locks exist. If the service cannot be reached, uninstall also
refuses and asks for repair first.

`install` and `repair` stop existing installed services and terminate old
non-installed `FocusLock.Service.exe` / `FocusLock.Watchdog.exe` helper processes
before starting the hardened services. This avoids a stale portable helper owning
the IPC pipe or writing legacy-key state during migration.

## Installed layout

Files are copied to:

```text
%ProgramFiles%\FocusLock
```

Setup creates two shortcuts:

- Start Menu: opens the main FocusLock window.
- Current user's Startup folder: runs `FocusLock.exe --background` at login so
  block overlays can appear even when the main window is closed.

Authoritative state lives in:

```text
%ProgramData%\FocusLock\locks.dat
%ProgramData%\FocusLock\locks.dat.bak
%ProgramData%\FocusLock\key.bin
```

`key.bin` contains a random 32-byte HMAC key protected with DPAPI
`LocalMachine`. On the first hardened service run only, legacy dev-key state is
migrated and re-signed with the machine key.

## Services

Setup installs two `LocalSystem` auto-start services:

```text
FocusLock
FocusLockWatchdog
```

Both are configured with Service Control Manager recovery:

```text
restart/1000/restart/1000/restart/1000
```

The services also monitor each other. If one stops, the other attempts to restart
it.

## ACLs

`%ProgramFiles%\FocusLock`:

- `SYSTEM`: Full Control
- `Administrators`: Full Control
- `Users`: Read & Execute

`%ProgramData%\FocusLock`:

- `SYSTEM`: Full Control
- `Administrators`: Full Control
- inheritance disabled
- no normal-user read/write grant

The service reapplies the ProgramData ACL at startup when it has sufficient
privilege. Setup is the authoritative install-time ACL pass.

## Safe Mode

Setup writes Safe Boot service keys for both services:

```text
HKLM\SYSTEM\CurrentControlSet\Control\SafeBoot\Minimal\FocusLock
HKLM\SYSTEM\CurrentControlSet\Control\SafeBoot\Minimal\FocusLockWatchdog
HKLM\SYSTEM\CurrentControlSet\Control\SafeBoot\Network\FocusLock
HKLM\SYSTEM\CurrentControlSet\Control\SafeBoot\Network\FocusLockWatchdog
```

Each default value is `Service`.

## Manual verification

After install:

- Create a short lock, close the UI, and verify the target app is still killed.
- After closing the UI, verify the tray icon remains and the blocked-app overlay
  still appears when launching the locked target.
- Reboot, do not open the UI, and verify the target app is still killed.
- Stop one service and verify it is restarted.
- Confirm a standard user cannot edit `locks.dat`, `locks.dat.bak`, or `key.bin`.
- Rename/copy a locked executable and verify hash matching still blocks it.
- Boot Safe Mode and verify the services start.
- Try `FocusLock.Setup.exe uninstall` while locked and verify it refuses.
- Retry uninstall after expiry and verify services, Safe Boot keys, binaries, and
  ProgramData are removed or scheduled for removal after reboot.
