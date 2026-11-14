using System;
using System.Diagnostics;
using Avalonia;
#if DEBUG
using AvaloniaUI.DiagnosticsSupport;
#endif

namespace MinePortal;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        if (IsStartupTraceEnabled())
        {
            StartupTrace.Mark("Main");
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

#if DEBUG
        // Developer tools add multi-second cold-start cost; opt in explicitly.
        if (string.Equals(
                Environment.GetEnvironmentVariable("MINEPORTAL_DEVTOOLS"),
                "1",
                StringComparison.OrdinalIgnoreCase))
        {
            builder = builder.WithDeveloperTools();
        }
#endif

        return builder;
    }

    internal static bool IsStartupTraceEnabled() =>
        string.Equals(
            Environment.GetEnvironmentVariable("MINEPORTAL_STARTUP_TRACE"),
            "1",
            StringComparison.OrdinalIgnoreCase);
}

internal static class StartupTrace
{
    private static readonly Stopwatch Watch = Stopwatch.StartNew();

    public static void Mark(string label)
    {
        Console.Error.WriteLine($"[startup] {Watch.ElapsedMilliseconds,5} ms  {label}");
    }
}
