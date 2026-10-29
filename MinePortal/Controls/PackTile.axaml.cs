using Avalonia.Controls;
using Avalonia.Input;
using MinePortal.ViewModels;

namespace MinePortal.Controls;

public partial class PackTile : UserControl
{
    public PackTile()
    {
        InitializeComponent();
    }

    private void OnTilePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is PackTileViewModel tile
            && tile.SelectCommand.CanExecute(null))
        {
            tile.SelectCommand.Execute(null);
        }
    }
}
