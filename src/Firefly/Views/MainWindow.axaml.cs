using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Firefly.ViewModels;

namespace Firefly.Views;

public partial class MainWindow : Window, IPlatformDialogs
{
    public MainWindow()
    {
        InitializeComponent();
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var result = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        return result.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> PickFileAsync(string title, string patternName, params string[] patterns)
    {
        var result = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(patternName) { Patterns = patterns }],
        });
        return result.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> SaveFileAsync(string title, string suggestedName)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = "json",
        });
        return file?.TryGetLocalPath();
    }
}
