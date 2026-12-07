using PetTracker;
using PetTracker.Setup;

static class ProductIdentityChecks
{
    public static void Run(Action<bool, string> check, string root)
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#if PETTRACKER_TEST
        const string directory = "PetTrackerAion-Test", shortcut = "PetTracker Aion Test.lnk";
#else
        const string directory = "PetTrackerAion", shortcut = "PetTracker Aion.lnk";
#endif
        check(Storage.Root(Array.Empty<string>()) == Path.Combine(local, directory), "Build uses its independent default player-data directory");
        check(Installer.DefaultLocation == Path.Combine(local, "Programs", directory), "Build installer uses its own installation directory");
        check(ProductIdentity.ShortcutName == shortcut && ProductIdentity.UninstallRegistryKey.EndsWith("\\" + directory), "Build shortcuts and uninstall registration use its own identity");
        check(Storage.Root(new[] { "--data", root }) == Path.GetFullPath(root), "Explicit test-data paths remain compatible");
        check(Storage.Pipe(Path.Combine(local, "PetTracker")) != Storage.Pipe(Storage.Root(Array.Empty<string>())), "V1 capture IPC is separate from upstream data");
    }
}
