namespace Editor.Services;

/// <summary>
/// Resolves the persistent state directory used for untitled drafts. The
/// EDITOR_STATE_DIR environment variable overrides the default, which makes
/// test runs isolated from the user's real workspace state.
/// </summary>
public static class EditorStatePaths
{
    public static string GetDraftDirectory()
    {
        var overrideRoot = Environment.GetEnvironmentVariable("EDITOR_STATE_DIR");
        if (!string.IsNullOrWhiteSpace(overrideRoot))
        {
            return Path.Combine(overrideRoot, "drafts");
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

            return Path.Combine(stateRoot, "editor", "drafts");
        }

        var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localData))
        {
            localData = Path.Combine(Path.GetTempPath(), "editor-state");
        }

        return Path.Combine(localData, "Editor", "drafts");
    }
}
