using Avalonia.Controls;
using Avalonia.Platform.Storage;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.App;

/// <summary>Windows file dialog for choosing a workbook. The file is read into memory only.</summary>
public sealed class AvaloniaWorkbookPicker(Func<TopLevel?> topLevel) : IWorkbookPicker
{
    public async Task<PickedFile?> PickWorkbookAsync()
    {
        var storage = topLevel()?.StorageProvider;
        if (storage is null || !storage.CanOpen) return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose your monthly workbook",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Excel workbook") { Patterns = ["*.xlsx"] }],
        });
        return files.Count == 1 ? await ReadAsync(files[0]) : null;
    }

    public static async Task<PickedFile?> ReadAsync(IStorageFile file)
    {
        await using var stream = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return new PickedFile(file.Name, buffer.ToArray());
    }
}
