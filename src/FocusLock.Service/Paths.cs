using System;
using System.IO;
using System.Text;

namespace FocusLock.Service;

public static class Paths
{
    public static string DataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "FocusLock");

    public static string StateFile => Path.Combine(DataDir, "locks.dat");
    public static string KeyFile => Path.Combine(DataDir, "key.bin");

    // Legacy key used only for one-time migration of pre-hardening state.
    public static readonly byte[] LegacyDevSigningKey =
        Encoding.UTF8.GetBytes("focuslock-dev-key-CHANGE-IN-PHASE5-32b");
}
