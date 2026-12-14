
namespace Gp200.Replica;

internal static class AppPaths
{
    // Windows: %LocalAppData%\GP200 Replica (unchanged).
    // macOS: ~/Library/Application Support/GP200 Custom Editor.
    internal static string Root => OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "GP200 Custom Editor")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GP200 Replica");
    internal static string Backups => Path.Combine(Root, "Backups");
    internal static string Evidence => Path.Combine(Root, "Evidence");
    internal static string Profiles => Path.Combine(Root, "Profiles");
    internal static string Preferences => Path.Combine(Root, "Preferences", "preferences.json");
    // Read-only fallback used once to copy old preferences. On macOS, the previous folder name
    // (used by earlier test builds) is tried first; it is never modified or deleted.
    internal static string LegacyPreferences
    {
        get
        {
            if (OperatingSystem.IsMacOS())
            {
                string old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "GP200 Replica", "Preferences", "preferences.json");
                if (File.Exists(old)) return old;
            }
            return Path.Combine(AppContext.BaseDirectory, "Preferences", "preferences.json");
        }
    }
}
