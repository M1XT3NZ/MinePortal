using Avalonia.Controls;

namespace MinePortal.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // Startup continues from App via Opened → CompleteStartup (after first paint).
    }
}
