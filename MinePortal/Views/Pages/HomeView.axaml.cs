using Avalonia.Controls;
using Avalonia.Input;
using MinePortal.ViewModels.Items;
using MinePortal.ViewModels.Pages;

namespace MinePortal.Views.Pages;

public partial class HomeView : InitializableUserControl
{
    private static readonly DataFormat<PackTileViewModel> PackTileDragFormat =
        DataFormat.CreateInProcessFormat<PackTileViewModel>("mineportal.home-pack-tile");

    public HomeView()
    {
        InitializeComponent();
    }

    private async void OnPackTileDragPointerPressed(object? sender, PointerPressedEventArgs eventArgs)
    {
        if (sender is not Control control || control.DataContext is not PackTileViewModel tile)
        {
            return;
        }

        if (!eventArgs.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
        {
            return;
        }

        eventArgs.Handled = true;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(PackTileDragFormat, tile));
        var effect = await DragDrop.DoDragDropAsync(eventArgs, data, DragDropEffects.Move);
        if (effect == DragDropEffects.None && tile.SelectCommand.CanExecute(null))
        {
            tile.SelectCommand.Execute(null);
        }
    }

    private void OnPackTileDragOver(object? sender, DragEventArgs eventArgs)
    {
        eventArgs.DragEffects = eventArgs.DataTransfer.Contains(PackTileDragFormat)
            ? DragDropEffects.Move
            : DragDropEffects.None;
        eventArgs.Handled = true;
    }

    private async void OnPackTileDrop(object? sender, DragEventArgs eventArgs)
    {
        if (DataContext is not HomeViewModel home
            || sender is not Control { DataContext: PackTileViewModel target }
            || eventArgs.DataTransfer.TryGetValue(PackTileDragFormat) is not PackTileViewModel source
            || ReferenceEquals(source, target))
        {
            return;
        }

        var targetIndex = home.InstanceTiles.IndexOf(target);
        if (targetIndex < 0)
        {
            return;
        }

        await home.MoveTileToIndexAsync(source, targetIndex);
        eventArgs.Handled = true;
    }
}
