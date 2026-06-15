# Security policy

FocusLock is a self-control app with aggressive user-mode hardening. Please do
not use security reports to request an early unlock for an active lock.

## Reporting a vulnerability

For now, report issues through GitHub Issues after the repository is public.

If you enable GitHub private vulnerability reporting, prefer that for:

- Bypasses that let a normal user remove active locks.
- Bugs that corrupt lock state or shorten active locks.
- Service, IPC, or ACL mistakes that create broader system risk.
- Installer or uninstaller behavior that can leave a machine in a bad state.

Please include:

- Windows version.
- FocusLock version or commit.
- Install method.
- Steps to reproduce.
- Whether the user account was standard or administrator.

## Supported versions

Until the project has stable releases, only the latest public release and the
main branch receive fixes.

## Scope and limits

FocusLock does not claim kernel-grade security. A determined elevated admin,
offline disk editing, kernel debugging, or taking file ownership can bypass a
user-mode app. Reports should focus on bypasses available to ordinary users or
unexpected security impact from FocusLock itself.
