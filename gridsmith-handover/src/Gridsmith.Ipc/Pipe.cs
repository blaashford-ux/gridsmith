using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Api;
namespace Gridsmith.Ipc;

/// <summary>
/// The contract between the running app and the MCP server: one JSON object per line over a named pipe
/// that only the current Windows user can open. The same tools run either way (see ToolHost).
/// </summary>
public static class PipeContract
{
    /// <summary>One pipe per Windows user. GRIDSMITH_PIPE_NAME overrides it (tests, or running two copies side by side).</summary>
    public static string PipeName => Environment.GetEnvironmentVariable("GRIDSMITH_PIPE_NAME") is { Length: > 0 } n ? n : "gridsmith-mcp-" + Environment.UserName.ToLowerInvariant().Replace(' ', '_');

    public static string EncodeRequest(string id, string tool, JsonObject args) =>
        new JsonObject { ["id"] = id, ["tool"] = tool, ["args"] = args.DeepClone() }.ToJsonString();

    public static string EncodeResponse(string id, ToolResponse r) => new JsonObject
    {
        ["id"] = id, ["ok"] = true, ["data"] = r.Data.DeepClone(),
        ["images"] = new JsonArray(r.Images.Select(i => (JsonNode?)new JsonObject { ["label"] = i.Label, ["png"] = Convert.ToBase64String(i.Png) }).ToArray()),
    }.ToJsonString();

    public static string EncodeError(string id, ToolError e) => new JsonObject { ["id"] = id, ["ok"] = false, ["error"] = e.ToJson() }.ToJsonString();

    /// <summary>Parses a response line. Throws ToolError when the other side reported one.</summary>
    public static ToolResponse DecodeResponse(string line)
    {
        var o = JsonNode.Parse(line)!.AsObject();
        if (o["ok"]!.GetValue<bool>() == false)
        {
            var e = o["error"]!.AsObject();
            throw new ToolError(e["code"]!.GetValue<string>(), e["message"]!.GetValue<string>(), e["field"]?.GetValue<string>(), e["allowed"]?.AsArray().Select(x => x!.GetValue<string>()));
        }
        var r = new ToolResponse { Data = o["data"]!.AsObject().DeepClone().AsObject() };
        foreach (var i in o["images"]!.AsArray()) r.Images.Add(new ToolImage { Label = i!["label"]!.GetValue<string>(), Png = Convert.FromBase64String(i["png"]!.GetValue<string>()) });
        return r;
    }
}

/// <summary>Hosted by the app. Requests are marshalled to the caller's thread (the UI thread) before touching the project.</summary>
public sealed class PipeServer : IDisposable
{
    private readonly ToolHost _host;
    private readonly Func<Func<ToolResponse>, Task<ToolResponse>> _marshal;
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    public PipeServer(ToolHost host, Func<Func<ToolResponse>, Task<ToolResponse>>? marshal = null)
    {
        _host = host; _marshal = marshal ?? (f => Task.FromResult(f()));
    }

    public void Start() => _loop = Task.Run(AcceptLoop);

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new NamedPipeServerStream(PipeContract.PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_cts.Token);
                _ = Task.Run(() => Serve(pipe));
            }
            catch (OperationCanceledException) { pipe?.Dispose(); return; }
            catch (IOException) { pipe?.Dispose(); await Task.Delay(200); }
        }
    }

    private async Task Serve(NamedPipeServerStream pipe)
    {
        using (pipe)
        {
            using var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 1 << 16, leaveOpen: true);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1 << 16, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
            try
            {
                string? line;
                while (!_cts.IsCancellationRequested && (line = await reader.ReadLineAsync(_cts.Token)) != null)
                {
                    string id = "";
                    try
                    {
                        var req = JsonNode.Parse(line)!.AsObject();
                        id = req["id"]?.GetValue<string>() ?? "";
                        string tool = req["tool"]!.GetValue<string>(); var args = req["args"]?.AsObject() ?? new JsonObject();
                        var r = await _marshal(() => _host.Invoke(tool, args));
                        await writer.WriteLineAsync(PipeContract.EncodeResponse(id, r));
                    }
                    catch (ToolError e) { await writer.WriteLineAsync(PipeContract.EncodeError(id, e)); }
                    catch (Exception e) when (e is JsonException or InvalidOperationException or NullReferenceException)
                    { await writer.WriteLineAsync(PipeContract.EncodeError(id, new ToolError("invalid_argument", "bad request: " + e.Message))); }
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException) { /* client went away */ }
        }
    }

    public void Dispose() { _cts.Cancel(); try { _loop?.Wait(500); } catch (AggregateException) { } _cts.Dispose(); }
}

/// <summary>Used by the MCP server to reach a running app. Connect returns null when no app is listening.</summary>
public sealed class PipeClient : IDisposable
{
    private readonly NamedPipeClientStream _pipe;
    private readonly StreamReader _reader; private readonly StreamWriter _writer;
    private int _next;

    private PipeClient(NamedPipeClientStream p)
    {
        _pipe = p;
        _reader = new StreamReader(p, new UTF8Encoding(false), false, 1 << 16, leaveOpen: true);
        _writer = new StreamWriter(p, new UTF8Encoding(false), 1 << 16, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
    }

    public static PipeClient? Connect(int timeoutMs = 200)
    {
        var p = new NamedPipeClientStream(".", PipeContract.PipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
        try { p.Connect(timeoutMs); return new PipeClient(p); }
        catch (Exception e) when (e is TimeoutException or IOException) { p.Dispose(); return null; }
    }

    public bool Connected => _pipe.IsConnected;

    public ToolResponse Call(string tool, JsonObject args)
    {
        string id = (++_next).ToString();
        _writer.WriteLine(PipeContract.EncodeRequest(id, tool, args));
        string? line = _reader.ReadLine() ?? throw new IOException("Gridsmith closed the connection.");
        return PipeContract.DecodeResponse(line);
    }

    public void Dispose() { _pipe.Dispose(); }
}
