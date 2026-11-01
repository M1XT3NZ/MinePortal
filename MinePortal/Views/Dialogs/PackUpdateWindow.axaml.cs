using Avalonia.Controls;
using Avalonia.Interactivity;
using MinePortal.Helpers;
using MinePortal.Models;

namespace MinePortal.Views;

public partial class PackUpdateWindow : Window
{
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

        InitializeComponent();
        DataContext = this;
        Opened += OnOpened;
    }

    public PackUpdatePreview Preview { get; }

    public string Heading { get; }

    public string TargetLabel { get; }

    public bool ShowEmptyChangelog { get; }

    public string EmptyChangelogMessage { get; }

    private void OnOpened(object? sender, EventArgs e)
    {
        if (ShowEmptyChangelog)
        {
            return;
        }

        var html = OverviewHtmlDocument.Wrap(Preview.ChangelogHtml, "Patch notes");
        try
        {
            ChangelogWebView.NavigateToString(html);
        }
        catch
        {
            // Native host may still be warming; AdapterCreated retries below.
        }

        ChangelogWebView.AdapterCreated += (_, _) =>
        {
            try
            {
                ChangelogWebView.NavigateToString(html);
            }
            catch
            {
                // Best-effort; empty state already covers missing notes.
            }
        };
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close(false);

    private void Confirm_OnClick(object? sender, RoutedEventArgs e) => Close(true);
}
