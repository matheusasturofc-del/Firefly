using System.ComponentModel;
using System.Globalization;
using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace Firefly.Localization;

/// <summary>Runtime-switchable string table. Bind with <c>{l:Tr Key}</c> in XAML.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();

    public static readonly IReadOnlyList<string> Languages = ["pt", "en"];

    private string _language = "en";

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Language
    {
        get => _language;
        set
        {
            var lang = Normalize(value);
            if (lang == _language) return;
            _language = lang;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
            LanguageChanged?.Invoke();
        }
    }

    public event Action? LanguageChanged;

    public string this[string key] =>
        (Strings.Table.TryGetValue(key, out var row) && row.TryGetValue(_language, out var s)) ? s
        : row?.GetValueOrDefault("en") ?? key;

    public static string T(string key) => Instance[key];

    public static string T(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Instance[key], args);

    public static string Normalize(string? lang)
    {
        if (string.IsNullOrWhiteSpace(lang))
            lang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return lang.StartsWith("pt", StringComparison.OrdinalIgnoreCase) ? "pt" : "en";
    }
}

/// <summary>XAML markup extension: <c>Text="{l:Tr Browse}"</c>.</summary>
public sealed class TrExtension : MarkupExtension
{
    public TrExtension() { }
    public TrExtension(string key) => Key = key;

    public string Key { get; set; } = "";

    // Bind to Loc.Language and translate in a converter: every language switch raises
    // PropertyChanged("Language"), which reliably re-evaluates all bound texts.
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding(nameof(Loc.Language))
        {
            Source = Loc.Instance,
            Mode = BindingMode.OneWay,
            Converter = new TrConverter(Key),
        };

    private sealed class TrConverter(string key) : Avalonia.Data.Converters.IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Loc.T(key);
        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
