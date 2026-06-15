using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace FocusLock.Service;

public static class DataDirectorySecurity
{
    public static void EnsureLockedDown()
    {
        Directory.CreateDirectory(Paths.DataDir);

        try
        {
            var security = new DirectorySecurity();
            var inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                FileSystemRights.FullControl,
                inheritance,
                PropagationFlags.None,
                AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                FileSystemRights.FullControl,
                inheritance,
                PropagationFlags.None,
                AccessControlType.Allow));
            new DirectoryInfo(Paths.DataDir).SetAccessControl(security);
        }
        catch
        {
            // Console/dev runs may not be elevated. Installed LocalSystem service runs
            // should succeed, and setup applies the same ACLs during installation.
        }
    }

    public static void LockDownFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            var security = new FileSecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                FileSystemRights.FullControl,
                AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                FileSystemRights.FullControl,
                AccessControlType.Allow));
            new FileInfo(path).SetAccessControl(security);
        }
        catch
        {
            // Best-effort repair; setup owns the authoritative install-time ACL pass.
        }
    }
}
