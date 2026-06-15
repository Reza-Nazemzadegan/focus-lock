<p align="center">
  <img src="icon.png" alt="FocusLock app icon" width="120" height="120">
</p>

<h1 align="center">FocusLock</h1>

<p align="center">
  <strong>Lock distracting Windows apps and games until the timer expires.</strong>
</p>

<p align="center">
  <a href="https://github.com/Reza-Nazemzadegan/focus-lock/actions/workflows/ci.yml">
    <img alt="CI" src="https://github.com/Reza-Nazemzadegan/focus-lock/actions/workflows/ci.yml/badge.svg">
  </a>
  <img alt="Windows 10/11" src="https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8.0-512BD4">
  <img alt="License MIT" src="https://img.shields.io/badge/license-MIT-green">
  <img alt="Project status alpha" src="https://img.shields.io/badge/status-alpha-orange">
</p>

FocusLock is a self-control app for Windows. Pick an app or game, choose a
duration, confirm the lock, and FocusLock blocks that executable until the timer
expires. There is no early unlock button.

It is designed for computers you own or administer. Do not use FocusLock to
control someone else's machine.

## What FocusLock Does

- Locks selected apps and games for 1 minute to 24 hours.
- Auto-detects games from Steam, Epic, common game folders, shortcuts,
  installed-program registry entries, and currently running apps.
- Lets you manually browse for any `.exe` when auto-detection misses something.
- Keeps enforcing after the main window is closed.
- Runs a tray notifier so blocked launches can still show a full-screen message.
- Uses Windows Services so locks can survive logout, reboot, service crashes, and
  normal user tampering.
- Matches locked apps by path, file hash, and executable name, so renamed copies
  are harder to bypass.

## Important Warning

> [!WARNING]
> FocusLock intentionally makes active locks hard to remove. Test with a short
> 1 or 2 minute lock first.

FocusLock uses aggressive user-mode hardening:

- Installs two Windows Services: `FocusLock` and `FocusLockWatchdog`.
- Runs the enforcement service as `LocalSystem`.
- Writes protected state under `%ProgramData%\FocusLock`.
- Configures service recovery and Safe Mode service entries.
- Blocks official uninstall while active locks exist.

Avoid locking system tools, security software, accessibility tools, password
managers, communication tools you may need in an emergency, or anything required
to administer the computer.

FocusLock is not kernel-grade protection. A determined elevated administrator,
offline disk access, kernel tooling, or taking ownership of protected files can
still bypass user-mode protection.

## Install From A Release

1. Download the latest release zip.
2. Extract the whole zip to a normal folder.
3. Run `FocusLock.exe`.
4. Approve the UAC prompt.
5. Create a short test lock before using longer durations.

Do not run only `FocusLock.exe` by itself. Keep the release folder together:

```text
FocusLock.exe
FocusLock.Setup.exe
FocusLock.Service.exe
FocusLock.Watchdog.exe
```

On first run, `FocusLock.exe` starts the setup helper with elevation, installs
FocusLock into `%ProgramFiles%\FocusLock`, registers the services, and starts
enforcement.

## Uninstall

Uninstall only works when no locks are active:

```powershell
.\FocusLock.Setup.exe uninstall
```

If uninstall says active locks exist, wait for them to expire and try again. If
the service is damaged, run:

```powershell
.\FocusLock.Setup.exe repair
```

## How It Works

FocusLock has four executables:

| Component | Purpose |
| --- | --- |
| `FocusLock.exe` | WPF UI, tray notifier, app/game picker, lock confirmation flow |
| `FocusLock.Service.exe` | Stores lock state and terminates blocked processes |
| `FocusLock.Watchdog.exe` | Restarts the enforcement service if it stops |
| `FocusLock.Setup.exe` | Installs, repairs, reports status, and uninstalls |

The service is the authority. The UI can create locks and display status, but it
cannot cancel active locks. Closing the main window hides FocusLock to the tray;
the lock stays active and blocked launches still show the overlay.

## Build From Source

Prerequisites:

- Windows 10/11
- .NET 8 SDK

Build and test:

```powershell
dotnet build FocusLock.sln
dotnet test FocusLock.sln
```

Publish a local self-contained bundle:

```powershell
.\publish.ps1
```

The output is written to `dist\`. Zip the entire `dist` folder for testing or a
GitHub Release.

## Project Status

FocusLock is early alpha software. Use short test locks and expect rough edges.
Public releases should be marked as pre-release until there is broader testing
across different Windows installs, user account types, and game libraries.

Known limits:

- Game detection is best-effort. Use **Browse for .exe** when needed.
- Code signing is not configured yet, so Windows SmartScreen or antivirus tools
  may warn on downloaded builds.
- User-mode hardening cannot stop a determined elevated admin, offline disk
  editing, kernel tooling, or ownership takeover.

## Documentation

- [Hardening notes](docs/hardening.md): service names, install paths, ACLs, Safe
  Mode keys, and manual verification.
- [Release checklist](docs/release-checklist.md): steps to prepare and smoke-test
  a GitHub Release.
- [Security policy](SECURITY.md): how to report bypasses or safety issues.

## License

FocusLock is released under the [MIT License](LICENSE).
