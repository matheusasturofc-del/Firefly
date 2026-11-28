using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Firefly.Services;

public sealed record AccentColor(string Key, string NamePt, string NameEn, Color Dark, Color Light)
{
    public string Name(string lang) => lang == "pt" ? NamePt : NameEn;
}

/// <summary>Dark/light base palette plus a user-picked accent. Every view uses DynamicResource.</summary>
public static class ThemeService
{
    private static Color C(string hex) => Color.Parse(hex);

    public static readonly IReadOnlyList<AccentColor> Accents =
    [
        new("soul", "Azul", "Blue", C("#8DB4E8"), C("#2F67AD")),
        new("infection", "Laranja", "Orange", C("#EC9A4F"), C("#B85A0C")),
        new("grimm", "Vermelho", "Red", C("#E8676B"), C("#BE2A30")),
        new("greenpath", "Verde", "Green", C("#7DC27C"), C("#2E7D36")),
        new("crystal", "Rosa", "Pink", C("#E39AD3"), C("#A23B89")),
        new("palace", "Dourado", "Gold", C("#D8C08A"), C("#86691C")),
    ];

    private sealed record Base(Color Bg, Color Surface, Color Hover, Color Selected, Color Line, Color Text, Color Muted, Color Warn, Color Danger);

    private static readonly Base DarkBase = new(
        C("#111214"), C("#16171A"), C("#1C1D21"), C("#222328"), C("#2A2B31"), C("#E8E8EA"), C("#8D9098"), C("#E3A043"), C("#E5534B"));

    private static readonly Base LightBase = new(
        C("#F6F6F7"), C("#FFFFFF"), C("#EEEEF0"), C("#E6E7EA"), C("#DFE0E4"), C("#1B1C1F"), C("#696C74"), C("#A86200"), C("#C4352F"));

    /// <summary>Maps v1 theme keys to the new accent keys.</summary>
    public static string MigrateAccent(string? accent, string? legacyTheme) =>
        Accents.Any(a => a.Key == accent) ? accent!
        : Accents.Any(a => a.Key == legacyTheme) ? legacyTheme!
        : "soul";

    public static AccentColor GetAccent(string? key) => Accents.FirstOrDefault(a => a.Key == key) ?? Accents[0];

    public static void Apply(string? appearance, string? accentKey)
    {
        var app = Application.Current;
        if (app is null) return;

        var light = appearance == "light";
        var b = light ? LightBase : DarkBase;
        var accent = light ? GetAccent(accentKey).Light : GetAccent(accentKey).Dark;
        var onAccent = light ? Colors.White : b.Bg;

        app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;

        var r = app.Resources;
        void Brush(string key, Color c) => r[key] = new SolidColorBrush(c);

        r["AccentColor"] = accent;
        Brush("BgBrush", b.Bg);
        Brush("SurfaceBrush", b.Surface);
        Brush("HoverBrush", b.Hover);
        Brush("SelectedBrush", b.Selected);
        Brush("LineBrush", b.Line);
        Brush("TextBrush", b.Text);
        Brush("MutedBrush", b.Muted);
        Brush("AccentBrush", accent);
        Brush("OnAccentBrush", onAccent);
        Brush("WarnBrush", b.Warn);
        Brush("WarnSoftBrush", WithAlpha(b.Warn, 0x1F));
        Brush("DangerBrush", b.Danger);
        Brush("DangerSoftBrush", WithAlpha(b.Danger, 0x1F));

        // Re-tint the Fluent controls we use (their templates look these keys up dynamically).
        foreach (var k in new[]
                 {
                     "ToggleSwitchFillOn", "ToggleSwitchFillOnPointerOver", "ToggleSwitchFillOnPressed",
                     "ToggleSwitchStrokeOn", "CheckBoxCheckBackgroundFillChecked",
                     "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundStrokeChecked",
                     "TextControlBorderBrushFocused",
                 })
            Brush(k, accent);
        foreach (var k in new[] { "ToggleSwitchKnobFillOn", "ToggleSwitchKnobFillOnPointerOver", "ToggleSwitchKnobFillOnPressed", "CheckBoxCheckGlyphForegroundChecked" })
            Brush(k, onAccent);
        Brush("ToggleSwitchFillOff", b.Surface);
        Brush("ToggleSwitchStrokeOff", b.Muted);
        Brush("ToggleSwitchKnobFillOff", b.Muted);
        Brush("TextControlSelectionHighlightColor", WithAlpha(accent, 0x55));
        Brush("ComboBoxDropDownBackground", b.Surface);
        Brush("ComboBoxDropDownBorderBrush", b.Line);
        r["SystemAccentColor"] = accent;
    }

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
}
