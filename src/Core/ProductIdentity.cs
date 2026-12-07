namespace PetTracker;

public static class ProductIdentity
{
#if PETTRACKER_TEST
    public const string DisplayName = "PetTracker Aion Test";
    public const string DataDirectoryName = "PetTrackerAion-Test";
    public const string UninstallRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PetTrackerAion-Test";
    public const string ShortcutName = "PetTracker Aion Test.lnk";
#else
    public const string DisplayName = "PetTracker Aion";
    public const string DataDirectoryName = "PetTrackerAion";
    public const string UninstallRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PetTrackerAion";
    public const string ShortcutName = "PetTracker Aion.lnk";
#endif
}
