# Release checklist

Use this before publishing a GitHub Release.

## Before tagging

- [ ] Review `git status --short`; no accidental local files.
- [ ] Confirm `dist/`, `bin/`, `obj/`, `.vs/`, and `.claude/` are ignored.
- [ ] Search for local paths, secrets, tokens, and certificates.
- [ ] Confirm `README.md`, `SECURITY.md`, `LICENSE`, and `docs/hardening.md` are current.
- [ ] Run `dotnet build FocusLock.sln`.
- [ ] Run `dotnet test FocusLock.sln`.
- [ ] Run `.\publish.ps1`.

## Manual smoke test

- [ ] Install from the published `dist` folder.
- [ ] Confirm `FocusLock` and `FocusLockWatchdog` are running.
- [ ] Create a 1-minute lock.
- [ ] Confirm the target app is killed.
- [ ] Close the main window and confirm FocusLock stays in the tray.
- [ ] Confirm a blocked launch shows the overlay while the main window is hidden.
- [ ] Confirm `FocusLock.Setup.exe uninstall` refuses while locked.
- [ ] Confirm uninstall succeeds after the lock expires.

## GitHub Release

- [ ] Zip the entire `dist` folder.
- [ ] Name the release `vX.Y.Z`.
- [ ] Mark alpha/beta builds as **Pre-release**.
- [ ] Attach the zip.
- [ ] Include the install and uninstall commands in the release notes.
- [ ] Include the warning that FocusLock installs Windows Services and blocks uninstall while locks are active.
