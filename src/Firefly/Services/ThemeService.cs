using Avalonia;
using Avalonia.Media;

namespace Firefly.Services;

public sealed record ThemePalette(
    string Key,
    string NamePt,
    string NameEn,
    Color Background,
    Color BackgroundGlow,
    Color Panel,
    Color PanelAlt,
    Color Text,
    Color Muted,
    Color Accent,
    Color Warn,
    Color Danger)
{
    public string Name(string lang) => lang == "pt" ? NamePt : NameEn;
    public IBrush AccentPreview => new SolidColorBrush(Accent);
    public IBrush BackgroundPreview => new SolidColorBrush(Panel);
}

/// <summary>Swaps the colour resources at runtime; every view uses DynamicResource.</summary>
public static class ThemeService
{
    private static Color C(string hex) => Color.Parse(hex);

    public static readonly IReadOnlyList<ThemePalette> Palettes =
    [
        new("soul", "Alma", "Soul",
            C("#05070B"), C("#14213A"), C("#0C1018"), C("#121825"), C("#ECE9E2"), C("#8A93A5"),
            C("#BFD8F5"), C("#F0A04B"), C("#E0565B")),
        new("abyss", "Abismo", "Abyss",
            C("#020203"), C("#16131F"), C("#09090D"), C("#101016"), C("#E4E1EA"), C("#7F7B8E"),
            C("#A99BE0"), C("#F0A04B"), C("#E0565B")),
        new("infection", "Infecção", "Infection",
            C("#0A0705"), C("#3A1A08"), C("#140E0A"), C("#1C140E"), C("#F2E8DC"), C("#A08C7A"),
            C("#F39A45"), C("#FFD27A"), C("#E0565B")),
        new("grimm", "Trupe Grimm", "Grimm Troupe",
            C("#0A0506"), C("#3A0A12"), C("#150A0C"), C("#1D0F12"), C("#F2E4E6"), C("#A3858B"),
            C("#EC4459"), C("#F0A04B"), C("#FF7A7A")),
        new("greenpath", "Caminho Verde", "Greenpath",
            C("#040906"), C("#0F2A17"), C("#0A140E"), C("#0F1C14"), C("#E6F0E4"), C("#81988A"),
            C("#93D88E"), C("#F0C04B"), C("#E0565B")),
        new("crystal", "Pico de Cristal", "Crystal Peak",
            C("#09060A"), C("#2E1233"), C("#140D16"), C("#1C1220"), C("#F4E8F3"), C("#A08AA0"),
            C("#F3A9E4"), C("#F0A04B"), C("#E0565B")),
        new("palace", "Palácio Branco", "White Palace",
            C("#0A0907"), C("#2C2716"), C("#15130E"), C("#1D1A13"), C("#F6F1E4"), C("#A59D88"),
            C("#E9D9A6"), C("#F0A04B"), C("#E0565B")),
    ];

    public static ThemePalette Get(string? key) =>
        Palettes.FirstOrDefault(p => p.Key == key) ?? Palettes[0];

    public static void Apply(string? key)
    {
        var app = Application.Current;
        if (app is null) return;
        var p = Get(key);
        var r = app.Resources;

        r["BgColor"] = p.Background;
        r["BgGlowColor"] = p.BackgroundGlow;
        r["AccentColor"] = p.Accent;
        r["BgBrush"] = new SolidColorBrush(p.Background);
        r["PanelBrush"] = new SolidColorBrush(p.Panel, 0.92);
        r["PanelAltBrush"] = new SolidColorBrush(p.PanelAlt);
        r["LineBrush"] = new SolidColorBrush(WithAlpha(p.Accent, 0x30));
        r["LineStrongBrush"] = new SolidColorBrush(WithAlpha(p.Accent, 0x70));
        r["TextBrush"] = new SolidColorBrush(p.Text);
        r["MutedBrush"] = new SolidColorBrush(p.Muted);
        r["AccentBrush"] = new SolidColorBrush(p.Accent);
        r["AccentSoftBrush"] = new SolidColorBrush(WithAlpha(p.Accent, 0x22));
        r["AccentHoverBrush"] = new SolidColorBrush(WithAlpha(p.Accent, 0x3A));
        r["OnAccentBrush"] = new SolidColorBrush(p.Background);
        r["WarnBrush"] = new SolidColorBrush(p.Warn);
        r["WarnSoftBrush"] = new SolidColorBrush(WithAlpha(p.Warn, 0x26));
        r["DangerBrush"] = new SolidColorBrush(p.Danger);
        r["DangerSoftBrush"] = new SolidColorBrush(WithAlpha(p.Danger, 0x26));
        // Re-tint the Fluent controls we use (they look these keys up dynamically).
        var accent = new SolidColorBrush(p.Accent);
        var onAccent = new SolidColorBrush(p.Background);
        foreach (var k in new[]
                 {
                     "ToggleSwitchFillOn", "ToggleSwitchFillOnPointerOver", "ToggleSwitchFillOnPressed",
                     "ToggleSwitchStrokeOn", "CheckBoxCheckBackgroundFillChecked",
                     "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundStrokeChecked",
                     "TextControlBorderBrushFocused", "SliderThumbBackground", "SliderTrackValueFill",
                 })
            r[k] = accent;
        foreach (var k in new[] { "ToggleSwitchKnobFillOn", "ToggleSwitchKnobFillOnPointerOver", "ToggleSwitchKnobFillOnPressed", "CheckBoxCheckGlyphForegroundChecked" })
            r[k] = onAccent;
        r["ToggleSwitchFillOff"] = new SolidColorBrush(p.PanelAlt);
        r["ToggleSwitchStrokeOff"] = new SolidColorBrush(WithAlpha(p.Accent, 0x70));
        r["ToggleSwitchKnobFillOff"] = new SolidColorBrush(p.Muted);
        r["TextControlSelectionHighlightColor"] = new SolidColorBrush(WithAlpha(p.Accent, 0x66));
        r["ComboBoxDropDownBackground"] = new SolidColorBrush(p.PanelAlt);
        r["ComboBoxDropDownBorderBrush"] = new SolidColorBrush(WithAlpha(p.Accent, 0x50));
        r["SystemAccentColor"] = p.Accent;

        r["BackgroundGradient"] = new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.9, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.9, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(p.BackgroundGlow, 0),
                new GradientStop(p.Background, 1),
            },
        };
    }

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
}
