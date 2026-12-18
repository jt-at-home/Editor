using Avalonia.Controls;
using Editor.Core.Settings;
using Editor.Services;

namespace Editor.Views;

public sealed partial class FontSettingsDialog : Window
{
    private readonly FontChoice _defaultEditorFont = new("Default (monospace fallback)", null);
    private readonly FontChoice _defaultPreviewFont = new("Theme default", null);

    public FontSettingsDialog()
        : this(EditorSettings.Default)
    {
    }

    public FontSettingsDialog(EditorSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        InitializeComponent();

        EditorFontCombo.ItemsSource = CreateChoices(
            FontCatalog.GetMonospaceFamilies(),
            _defaultEditorFont,
            settings.EditorFontFamily);
        PreviewFontCombo.ItemsSource = CreateChoices(
            FontCatalog.GetAllFamilies(),
            _defaultPreviewFont,
            settings.PreviewFontFamily);

        SelectFamily(EditorFontCombo, settings.EditorFontFamily, _defaultEditorFont);
        SelectFamily(PreviewFontCombo, settings.PreviewFontFamily, _defaultPreviewFont);
        EditorFontSizeInput.Value = (decimal)settings.EditorFontSize;
        PreviewFontSizeInput.Value = (decimal)settings.PreviewFontSize;
        ZoomText.Text =
            $"Shared zoom: {Math.Round(settings.Zoom * 100):0}% — change it from View > Zoom.";

        ResetButton.Click += (_, _) =>
        {
            SelectFamily(EditorFontCombo, null, _defaultEditorFont);
            SelectFamily(PreviewFontCombo, null, _defaultPreviewFont);
            EditorFontSizeInput.Value = (decimal)EditorSettings.DefaultFontSize;
            PreviewFontSizeInput.Value = (decimal)EditorSettings.DefaultFontSize;
        };
        CancelButton.Click += (_, _) => Close(null);
        OkButton.Click += (_, _) =>
        {
            var result = (settings with
            {
                EditorFontFamily = ((FontChoice?)EditorFontCombo.SelectedItem)?.FamilyName,
                EditorFontSize = (double)(EditorFontSizeInput.Value ?? (decimal)EditorSettings.DefaultFontSize),
                PreviewFontFamily = ((FontChoice?)PreviewFontCombo.SelectedItem)?.FamilyName,
                PreviewFontSize = (double)(PreviewFontSizeInput.Value ?? (decimal)EditorSettings.DefaultFontSize)
            }).Normalize();
            Close(result);
        };
    }

    private static IReadOnlyList<FontChoice> CreateChoices(
        IEnumerable<string> families,
        FontChoice defaultChoice,
        string? currentFamily)
    {
        var choices = new List<FontChoice> { defaultChoice };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var family in families)
        {
            if (seen.Add(family))
            {
                choices.Add(new FontChoice(family, family));
            }
        }

        if (currentFamily is not null && !families.Contains(currentFamily, StringComparer.OrdinalIgnoreCase))
        {
            var label = FontCatalog.IsFamilyAvailable(currentFamily)
                ? currentFamily
                : $"{currentFamily} (not installed)";
            choices.Add(new FontChoice(label, currentFamily));
        }

        return choices;
    }

    private static void SelectFamily(ComboBox comboBox, string? family, FontChoice defaultChoice)
    {
        var choices = (IEnumerable<FontChoice>)comboBox.ItemsSource!;
        comboBox.SelectedItem = family is null
            ? defaultChoice
            : choices.FirstOrDefault(choice =>
                  string.Equals(choice.FamilyName, family, StringComparison.OrdinalIgnoreCase))
              ?? defaultChoice;
    }

    private sealed record FontChoice(string Label, string? FamilyName)
    {
        public override string ToString() => Label;
    }
}
