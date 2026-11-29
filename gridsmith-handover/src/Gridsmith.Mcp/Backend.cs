using System.Text.Json.Nodes;
using Gridsmith.Core.Api;
using Gridsmith.Ipc;
using ModelContextProtocol.Protocol;

namespace Gridsmith.Mcp;

/// <summary>
/// Sends each tool call to the running app when there is one, otherwise runs the same engine here without a window.
/// The choice is made per call, so starting the app mid-session just works (open_project again in the app's project).
/// </summary>
public sealed class Backend : IDisposable
{
    private readonly ToolHost _local;
    private PipeClient? _remote;
    public Backend(ToolHost? local = null) { _local = local ?? new ToolHost(); }
    public ToolHost Local => _local;
    public bool UsingApp => _remote is { Connected: true };

    public ToolResponse Call(string tool, JsonObject args)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (_remote is { Connected: false }) { _remote.Dispose(); _remote = null; }
            _remote ??= _local.Session == null ? PipeClient.Connect() : null; // once a headless project is open, stay headless
            if (_remote == null) return _local.Invoke(tool, args);
            try { return _remote.Call(tool, args); }
            catch (System.IO.IOException) { _remote.Dispose(); _remote = null; }
        }
        return _local.Invoke(tool, args);
    }

    public void Dispose() { _remote?.Dispose(); _local.Dispose(); }

    // ---------- shaping results for MCP ----------

    public CallToolResult Run(string tool, JsonObject args)
    {
        try
        {
            var r = Call(tool, args);
            var content = new List<ContentBlock> { new TextContentBlock { Text = r.Data.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = false }) } };
            foreach (var img in r.Images)
            {
                content.Add(new TextContentBlock { Text = img.Label });
                content.Add(ImageContentBlock.FromBytes(img.Png, "image/png"));
            }
            return new CallToolResult { Content = content };
        }
        catch (ToolError e)
        {
            return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = e.ToJson().ToJsonString() }] };
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // A bug on our side must never kill the session or hide behind a generic message.
            var err = new ToolError("internal_error", $"{tool} failed unexpectedly: {e.GetType().Name}: {e.Message}");
            return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = err.ToJson().ToJsonString() }] };
        }
    }
}
