using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using FinanceCommandCenter.Presentation.ViewModels;

namespace FinanceCommandCenter.App.Views;

public partial class ImportCentreView : UserControl
{
    public ImportCentreView()
    {
        InitializeComponent();
        DropZone.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        DropZone.AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DataContext is ImportCentreViewModel { CanUseRealFiles: true } && e.DataTransfer.TryGetFiles() is { Length: > 0 }
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not ImportCentreViewModel { CanUseRealFiles: true } vm) return;
        var file = e.DataTransfer.TryGetFiles()?.OfType<IStorageFile>().FirstOrDefault();
        if (file is null) return;
        if (!file.Name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            vm.ErrorMessage = "Please drop an Excel workbook (.xlsx).";
            return;
        }
        var picked = await AvaloniaWorkbookPicker.ReadAsync(file);
        if (picked is not null) await vm.AnalyseAsync(picked);
    }
}
