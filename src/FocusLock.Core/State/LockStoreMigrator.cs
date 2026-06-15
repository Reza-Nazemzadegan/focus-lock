namespace FocusLock.Core.State;

public static class LockStoreMigrator
{
    public static LockStore OpenWithOptionalLegacyMigration(
        string path,
        StateSigner currentSigner,
        bool allowLegacyMigration,
        StateSigner legacySigner)
    {
        var current = new LockStore(path, currentSigner);
        if (!allowLegacyMigration)
            return current;

        var legacy = new LockStore(path, legacySigner);
        var loaded = legacy.Load();
        if (loaded.IsValid)
            current.Save(loaded.State);

        return current;
    }
}
