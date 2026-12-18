using Avalonia.Media;

namespace Editor.Services;

/// <summary>
/// Lazily enumerates installed font families for the Fonts dialog. Loading is
/// deferred until the dialog is first opened so startup does not query the
/// platform font catalog.
/// </summary>
internal static class FontCatalog
{
    private static IReadOnlyList<string>? _allFamilies;
    private static IReadOnlyList<string>? _monospaceFamilies;

    public static IReadOnlyList<string> GetAllFamilies()
    {
        return _allFamilies ??= LoadFamilies(fixedPitchOnly: false);
    }

    public static IReadOnlyList<string> GetMonospaceFamilies()
    {
        return _monospaceFamilies ??= LoadFamilies(fixedPitchOnly: true);
    }

    public static bool IsFamilyAvailable(string family)
    {
        if (string.IsNullOrWhiteSpace(family))
        {
            return false;
        }

        try
        {
            return FontManager.Current.TryGetGlyphTypeface(new Typeface(family), out _);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static IReadOnlyList<string> LoadFamilies(bool fixedPitchOnly)
    {
        try
        {
            var families = new List<string>();
            foreach (var family in FontManager.Current.SystemFonts)
            {
                if (string.IsNullOrWhiteSpace(family.Name))
                {
                    continue;
                }

                if (fixedPitchOnly
                    && (!FontManager.Current.TryGetGlyphTypeface(new Typeface(family), out var glyph)
                        || !glyph.Metrics.IsFixedPitch))
                {
                    continue;
                }

                families.Add(family.Name);
            }

            return families
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
        catch (Exception)
        {
            return [];
        }
    }
}
