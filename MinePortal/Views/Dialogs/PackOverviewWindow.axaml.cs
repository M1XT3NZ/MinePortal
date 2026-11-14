using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using MinePortal.Helpers;

namespace MinePortal.Views.Dialogs;

public partial class PackOverviewWindow : Window
{
    private readonly string _html;
    private readonly string? _websiteUrl;

    public PackOverviewWindow()
        : this("Pack overview", "Pack", null, OverviewHtmlDocument.Wrap(null), null)
    {
    }

    public PackOverviewWindow(
        string title,
        string packName,
        string? summary,
        string htmlDocument,
        string? websiteUrl)
    {
        Title = title;
        PackName = packName;
        Summary = summary?.Trim() ?? string.Empty;
        HasSummary = !string.IsNullOrWhiteSpace(Summary);
        _html = htmlDocument;
        _websiteUrl = websiteUrl;
        CanOpenWebsite = !string.IsNullOrWhiteSpace(websiteUrl);
        PlainTextOverview = string.IsNullOrWhiteSpace(Summary)
            ? OverviewHtmlDocument.ToPlainText(htmlDocument)
            : Summary + "\n\n" + OverviewHtmlDocument.ToPlainText(htmlDocument);

        InitializeComponent();
        WebViewEnvironmentConfigurator.Configure(OverviewWebView, UsePlainFallback);
        DataContext = this;
        Opened += OnOpened;
        OverviewWebView.AdapterCreated += (_, _) => NavigateOverview();
        OverviewWebView.NavigationStarted += OverviewWebView_OnNavigationStarted;
    }

    public string PackName { get; }

    public string Summary { get; }

    public bool HasSummary { get; }

    public bool CanOpenWebsite { get; }

    public string PlainTextOverview { get; }

    public bool ShowPlainFallback { get; private set; }

    private void OnOpened(object? sender, EventArgs e) => NavigateOverview();

    private void UsePlainFallback()
    {
        if (ShowPlainFallback)
        {
            return;
        }

        ShowPlainFallback = true;
        DataContext = null;
        DataContext = this;
    }

    private void NavigateOverview()
    {
        if (WebViewEnvironmentConfigurator.HasInitializationFailed(OverviewWebView))
        {
            UsePlainFallback();
            return;
        }

        try
        {
            OverviewWebView.NavigateToString(_html);
            if (ShowPlainFallback)
            {
                ShowPlainFallback = false;
                DataContext = null;
                DataContext = this;
            }
        }
        catch
        {
            UsePlainFallback();
        }
    }

    private void OverviewWebView_OnNavigationStarted(object? sender, WebViewNavigationStartingEventArgs args)
    {
        if (args.Request is not Uri uri || !uri.IsAbsoluteUri)
        {
            return;
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            return;
        }

        args.Cancel = true;
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // Opening the system browser is best-effort.
        }
    }

    private void OpenWebsite_OnClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_websiteUrl))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(_websiteUrl) { UseShellExecute = true });
        }
        catch
        {
            // Best-effort.
        }
    }

    private void Close_OnClick(object? sender, RoutedEventArgs e) => Close();
}
