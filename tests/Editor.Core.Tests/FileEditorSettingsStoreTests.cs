using Editor.Core.Settings;
using Xunit;

namespace Editor.Core.Tests;

public sealed class FileEditorSettingsStoreTests
{
    [Fact]
    public async Task Settings_are_saved_and_loaded()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "nested", "settings.json");
            var store = new FileEditorSettingsStore(path);
            var settings = new EditorSettings
            {
                Theme = EditorTheme.Dark,
                EditorFontFamily = "DejaVu Sans Mono",
                EditorFontSize = 16,
                PreviewFontFamily = "Noto Serif",
                PreviewFontSize = 18,
                Zoom = 1.3
            };

            await store.SaveAsync(settings);
            var loaded = await store.LoadAsync();

            Assert.Equal(settings, loaded);
            Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*.tmp"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Settings_are_saved_synchronously_for_shutdown()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            var store = new FileEditorSettingsStore(path);
            store.Save(new EditorSettings { Zoom = 1.2 });

            var loaded = await store.LoadAsync();

            Assert.Equal(1.2, loaded.Zoom);
            Assert.Empty(Directory.EnumerateFiles(directory, "*.tmp"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_settings_return_defaults()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FileEditorSettingsStore(Path.Combine(directory, "missing.json"));
            var loaded = await store.LoadAsync();

            Assert.Equal(EditorSettings.Default, loaded);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Malformed_settings_return_defaults()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            await File.WriteAllTextAsync(path, "{ not valid json");
            var store = new FileEditorSettingsStore(path);

            var loaded = await store.LoadAsync();

            Assert.Equal(EditorSettings.Default, loaded);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Loaded_settings_are_normalized()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            await File.WriteAllTextAsync(
                path,
                """
                {
                  "editorFontFamily": "  ",
                  "editorFontSize": 999,
                  "previewFontFamily": "  Noto Serif  ",
                  "previewFontSize": 1,
                  "zoom": 9
                }
                """);
            var store = new FileEditorSettingsStore(path);

            var loaded = await store.LoadAsync();

            Assert.Null(loaded.EditorFontFamily);
            Assert.Equal(EditorSettings.MaxFontSize, loaded.EditorFontSize);
            Assert.Equal("Noto Serif", loaded.PreviewFontFamily);
            Assert.Equal(EditorSettings.MinFontSize, loaded.PreviewFontSize);
            Assert.Equal(EditorSettings.MaxZoom, loaded.Zoom);
            Assert.Equal(EditorSettings.CurrentVersion, loaded.Version);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Zoom_steps_are_clamped_and_reset()
    {
        Assert.Equal(1.1, EditorSettings.Default.ZoomIn().Zoom, 3);
        Assert.Equal(0.9, EditorSettings.Default.ZoomOut().Zoom, 3);
        Assert.Equal(2.0, new EditorSettings { Zoom = 2.0 }.ZoomIn().Zoom, 3);
        Assert.Equal(0.5, new EditorSettings { Zoom = 0.5 }.ZoomOut().Zoom, 3);
        Assert.Equal(1.0, new EditorSettings { Zoom = 1.4 }.ResetZoom().Zoom, 3);
    }

    [Fact]
    public async Task Theme_is_serialized_by_name_and_loaded()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            var store = new FileEditorSettingsStore(path);

            await store.SaveAsync(new EditorSettings { Theme = EditorTheme.Light });
            var json = await File.ReadAllTextAsync(path);
            var loaded = await store.LoadAsync();

            Assert.Contains("\"theme\": \"Light\"", json);
            Assert.Equal(EditorTheme.Light, loaded.Theme);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Settings_normalize_invalid_values()
    {
        var settings = new EditorSettings
        {
            Theme = (EditorTheme)99,
            EditorFontSize = double.NaN,
            PreviewFontSize = double.PositiveInfinity,
            Zoom = double.NaN
        }.Normalize();

        Assert.Equal(EditorTheme.System, settings.Theme);
        Assert.Equal(EditorSettings.DefaultFontSize, settings.EditorFontSize);
        Assert.Equal(EditorSettings.DefaultFontSize, settings.PreviewFontSize);
        Assert.Equal(EditorSettings.DefaultZoom, settings.Zoom);
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "editor-settings-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
