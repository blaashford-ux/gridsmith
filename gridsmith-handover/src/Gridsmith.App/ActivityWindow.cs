using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Gridsmith.Core.Api;

namespace Gridsmith.App;

/// <summary>What Claude has been doing, newest last. Failures show the message Claude received.</summary>
public sealed class ActivityWindow : Window
{
    private readonly ListBox _list = new();
    public ActivityWindow(ToolHost host)
    {
        Title = "Claude activity"; Width = 520; Height = 420;
        void Fill() => _list.ItemsSource = host.Activity.Select(e => $"{e.Utc.ToLocalTime():HH:mm:ss}  {(e.Ok ? "ok " : "ERR")}  {e.Tool}  {e.Summary}{(e.Error != null ? "  - " + e.Error : "")}").ToList();
        Fill();
        host.ActivityAdded += _ => Dispatcher.UIThread.Post(Fill);
        Content = _list;
    }
}
