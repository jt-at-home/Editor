namespace Editor.Core.Settings;

public enum EditorTheme
{
    System,
    Light,
    Dark
}

/// <summary>
/// Global appearance preferences. Font sizes are base sizes; the effective
/// display size is multiplied by <see cref="Zoom"/>.
/// </summary>
public sealed record EditorSettings
{
    public const int CurrentVersion = 1;
    public const double DefaultFontSize = 14;
    public const double MinFontSize = 8;
    public const double MaxFontSize = 36;
    public const double DefaultZoom = 1.0;
    public const double MinZoom = 0.5;
    public const double MaxZoom = 2.0;
    public const double ZoomStep = 0.1;

    public int Version { get; init; } = CurrentVersion;

    public EditorTheme Theme { get; init; } = EditorTheme.System;

    public string? EditorFontFamily { get; init; }

    public double EditorFontSize { get; init; } = DefaultFontSize;

    public string? PreviewFontFamily { get; init; }

    public double PreviewFontSize { get; init; } = DefaultFontSize;

    public double Zoom { get; init; } = DefaultZoom;

    public static EditorSettings Default { get; } = new();

    public EditorSettings Normalize()
    {
        return this with
        {
            Version = CurrentVersion,
            Theme = Enum.IsDefined(Theme) ? Theme : EditorTheme.System,
            EditorFontFamily = NormalizeFamily(EditorFontFamily),
            EditorFontSize = NormalizeFontSize(EditorFontSize),
            PreviewFontFamily = NormalizeFamily(PreviewFontFamily),
            PreviewFontSize = NormalizeFontSize(PreviewFontSize),
            Zoom = NormalizeZoom(Zoom)
        };
    }

    public EditorSettings ZoomIn()
    {
        return this with { Zoom = NormalizeZoom(Zoom + ZoomStep) };
    }

    public EditorSettings ZoomOut()
    {
        return this with { Zoom = NormalizeZoom(Zoom - ZoomStep) };
    }

    public EditorSettings ResetZoom()
    {
        return this with { Zoom = DefaultZoom };
    }

    private static string? NormalizeFamily(string? family)
    {
        return string.IsNullOrWhiteSpace(family) ? null : family.Trim();
    }

    private static double NormalizeFontSize(double font)
    {
        return double.IsFinite(font)
            ? Math.Clamp(font, MinFontSize, MaxFontSize)
            : DefaultFontSize;
    }

    private static double NormalizeZoom(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            return DefaultZoom;
        }

        var clamped = Math.Clamp(zoom, MinZoom, MaxZoom);
        return Math.Round(clamped, 1, MidpointRounding.AwayFromZero);
    }
}
