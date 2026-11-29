using Avalonia;
using Avalonia.Themes.Fluent;

namespace Gridsmith.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args) =>
        AppBuilder.Configure<GridsmithApp>().UsePlatformDetect().LogToTrace().StartWithClassicDesktopLifetime(args);
}

public sealed class GridsmithApp : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // An error in a button handler should show a message and be logged, not close the app and lose unsaved work.
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) => { CrashLog.Write(e.Exception); e.Handled = true; CrashLog.Notify?.Invoke(e.Exception); };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => CrashLog.Write(e.ExceptionObject as Exception);
        if (ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}

/// <summary>Writes unexpected errors to %APPDATA%\Gridsmith\crash.log so a problem can be reported with its stack trace.</summary>
public static class CrashLog
{
    public static string Path => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gridsmith", "crash.log");
    public static Action<Exception>? Notify { get; set; }
    public static void Write(Exception? e)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.AppendAllText(Path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (IOException) { }
    }
}
