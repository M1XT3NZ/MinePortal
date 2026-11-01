using Avalonia.Controls;

namespace MinePortal.Views.Shell;

public class InitializableUserControl : UserControl
{
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (DataContext is IInitializableViewModel viewModel && viewModel.InitializeCommand.CanExecute(null))
        {
            viewModel.InitializeCommand.Execute(null);
        }
    }
}
