using System.Linq;
using Avalonia.Input;
using MinePortal.ViewModels;

namespace MinePortal.Views;

public partial class InstanceEditorView : InitializableUserControl
{
    public InstanceEditorView()
    {
        InitializeComponent();
        ContentFilesCard.AddHandler(DragDrop.DragOverEvent, OnContentDragOver);
        ContentFilesCard.AddHandler(DragDrop.DropEvent, OnContentDrop);
    }

    private void OnContentDragOver(object? sender, DragEventArgs eventArgs)
    {
        eventArgs.DragEffects = eventArgs.DataTransfer.Contains(DataFormat.File)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        eventArgs.Handled = true;
    }

    private void OnContentDrop(object? sender, DragEventArgs eventArgs)
    {
        if (DataContext is not InstanceEditorViewModel viewModel
            || eventArgs.DataTransfer.TryGetFiles() is not { } files)
        {
            return;
        }

        var paths = files
            .Select(file => file.Path.LocalPath)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .ToList();

        if (paths.Count == 0)
        {
            return;
        }

        if (viewModel.ImportContentFilesCommand.CanExecute(paths))
        {
            viewModel.ImportContentFilesCommand.Execute(paths);
        }

        eventArgs.Handled = true;
    }
}
