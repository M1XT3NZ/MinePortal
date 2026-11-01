using Avalonia.Controls;

namespace MinePortal.Views.Shell;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // Startup continues from App via Opened → CompleteStartup (after first paint).
    }
}
