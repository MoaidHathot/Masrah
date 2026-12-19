using Masrah.Automation;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Masrah.Mcp;

/// <summary>Serve one caller-supplied application. No listener, process discovery or shell commands.</summary>
public static class MasrahServer
{
    public static Task RunAsync(AutomationSession session, CancellationToken token = default)
        => RunAsync(session, Console.OpenStandardInput(), Console.OpenStandardOutput(), token);

    public static async Task RunAsync(AutomationSession session, Stream input, Stream output, CancellationToken token = default)
    {
        var options = new McpServerOptions
        {
            ServerInfo = new Implementation { Name = "masrah", Version = typeof(MasrahServer).Assembly.GetName().Version!.ToString() },
            ToolCollection = new()
        };
        void Add(string name, string description, Delegate action, bool readOnly = false) => options.ToolCollection.Add(
            McpServerTool.Create(action, new McpServerToolCreateOptions { Name = name, Description = description, ReadOnly = readOnly, Destructive = !readOnly }));
        static async Task<string> Call(Func<Task<string>> invoke)
        {
            try { return await invoke().ConfigureAwait(false); }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or FormatException)
            { throw new McpException(error.Message); }
        }
        Add("tree", "Inspect visible widgets, labels, states and bounds.", (CancellationToken ct) => Call(() => session.TreeAsync(ct)), true);
        Add("screen", "Read the visible screen when explicitly enabled.", (CancellationToken ct) => Call(() => session.ScreenAsync(ct)), true);
        Add("wait_for", "Wait for a unique semantic match.", (Selector target, CancellationToken ct) => Call(() => session.WaitForAsync(target, token: ct)), true);
        Add("resize", "Resize the owned viewport.", (int columns, int rows, CancellationToken ct) => Call(() => session.ResizeAsync(columns, rows, ct)));
        foreach (var action in new[] { "click", "check", "uncheck", "select" })
            Add(action, $"{action} one widget by ID or role and label.", (Selector target, CancellationToken ct) => Call(() => session.ActAsync(action, target, token: ct)));
        foreach (var action in new[] { "press", "fill", "type" })
            Add(action, $"{action} in one widget. For press use a key name like Enter.", (Selector target, string value, CancellationToken ct) => Call(() => session.ActAsync(action, target, value, ct)));
        await using var transport = new StreamServerTransport(input, output, "masrah");
        await using var server = McpServer.Create(transport, options);
        await server.RunAsync(token).ConfigureAwait(false);
    }
}
