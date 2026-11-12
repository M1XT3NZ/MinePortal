using Avalonia.Controls;
using Avalonia.Interactivity;
using MinePortal.Helpers;

namespace MinePortal.Views.Dialogs;

public partial class PackUpdateWindow : Window
{
    private readonly string? _changelogHtmlDocument;

    public PackUpdateWindow()
        : this(new PackUpdatePreview("Pack", "Latest version", null))
    {
    }

    public PackUpdateWindow(PackUpdatePreview preview)
    {
        Preview = preview;
        Heading = $"Review patch notes for {preview.InstanceName} before installing.";
        TargetLabel = $"Target: {preview.TargetLabel}";
        ShowEmptyChangelog = string.IsNullOrWhiteSpace(preview.ChangelogHtml);
        EmptyChangelogMessage = "No patch notes were published for this update.";
        PlainTextChangelog = OverviewHtmlDocument.ToPlainText(preview.ChangelogHtml);
        _changelogHtmlDocument = ShowEmptyChangelog
            ? null
            : OverviewHtmlDocument.Wrap(preview.ChangelogHtml, "Patch notes");

        InitializeComponent();
        WebViewEnvironmentConfigurator.Configure(ChangelogWebView);
        DataContext = this;
        Opened += OnOpened;
        ChangelogWebView.AdapterCreated += (_, _) => TryNavigateChangelog();
    }

    public PackUpdatePreview Preview { get; }

    public string Heading { get; }

    public string TargetLabel { get; }

    public bool ShowEmptyChangelog { get; }

    public string EmptyChangelogMessage { get; }

    public string PlainTextChangelog { get; }

    public bool ShowPlainFallback { get; private set; }

    public bool ShowWebView => !ShowEmptyChangelog && !ShowPlainFallback;

    private void OnOpened(object? sender, EventArgs e) => TryNavigateChangelog();

    private void TryNavigateChangelog()
    {
        if (ShowEmptyChangelog || string.IsNullOrWhiteSpace(_changelogHtmlDocument))
        {
            return;
        }

        try
        {
            ChangelogWebView.NavigateToString(_changelogHtmlDocument);
            if (ShowPlainFallback)
            {
                ShowPlainFallback = false;
                RefreshBindings();
            }
        }
        catch
        {
            ShowPlainFallback = true;
            RefreshBindings();
        }
    }

    private void RefreshBindings()
    {
        DataContext = null;
        DataContext = this;
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close(false);

    private void Confirm_OnClick(object? sender, RoutedEventArgs e) => Close(true);
}
