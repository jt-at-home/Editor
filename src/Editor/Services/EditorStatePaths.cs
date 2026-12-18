namespace Editor.Services;

/// <summary>
/// Resolves the persistent application-state directory used for untitled
/// drafts and global appearance settings. The EDITOR_STATE_DIR environment
/// variable overrides the default, which makes test runs isolated from the
/// user's real workspace state.
/// </summary>
public static class EditorStatePaths
{
    public static string GetDraftDirectory()
    {
        return Path.Combine(GetStateDirectory(), "drafts");
    }

    public static string GetSettingsFilePath()
    {
        return Path.Combine(GetStateDirectory(), "settings.json");
    }

    private static string GetStateDirectory()
    {
        var overrideRoot = Environment.GetEnvironmentVariable("EDITOR_STATE_DIR");
        if (!string.IsNullOrWhiteSpace(overrideRoot))
        {
            return overrideRoot;
        }

        if (OperatingSystem.IsLinux())
        {
            var stateRoot = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
            if (string.IsNullOrWhiteSpace(stateRoot))
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                stateRoot = string.IsNullOrWhiteSpace(home)
                    ? Path.Combine(Path.GetTempPath(), "editor-state")
                    : Path.Combine(home, ".local", "state");
            }

            return Path.Combine(stateRoot, "editor");
        }

        var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localData))
        {
            localData = Path.Combine(Path.GetTempPath(), "editor-state");
        }

        return Path.Combine(localData, "Editor");
    }
}
