using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using MinePortal.ViewModels;

namespace MinePortal.Views;

public partial class InstanceEditorView : InitializableUserControl
{
    public InstanceEditorView()
    {
        InitializeComponent();
        AttachContentDropHandlers(ContentSectionRoot);
        AttachContentDropHandlers(ContentFilesCard);
    }

    private void AttachContentDropHandlers(Control? target)
    {
        if (target is null)
        {
            return;
        }

        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, OnContentDragOver);
        target.AddHandler(DragDrop.DragLeaveEvent, OnContentDragLeave);
        target.AddHandler(DragDrop.DropEvent, OnContentDrop);
    }

    private void OnContentDragOver(object? sender, DragEventArgs eventArgs)
    {
        var canDrop = eventArgs.DataTransfer.Contains(DataFormat.File);
        eventArgs.DragEffects = canDrop ? DragDropEffects.Copy : DragDropEffects.None;
        if (DataContext is InstanceEditorViewModel viewModel)
        {
            viewModel.IsContentDropHintVisible = canDrop && viewModel.IsContentSection;
        }

        eventArgs.Handled = true;
    }

    private void OnContentDragLeave(object? sender, DragEventArgs eventArgs)
    {
        if (DataContext is InstanceEditorViewModel viewModel)
        {
            viewModel.IsContentDropHintVisible = false;
        }
    }

    private void OnContentDrop(object? sender, DragEventArgs eventArgs)
    {
        if (DataContext is InstanceEditorViewModel viewModel)
        {
            viewModel.IsContentDropHintVisible = false;
        }

        if (DataContext is not InstanceEditorViewModel editor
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

        if (editor.ImportContentFilesCommand.CanExecute(paths))
        {
            editor.ImportContentFilesCommand.Execute(paths);
        }

        eventArgs.Handled = true;
    }
}
