using System.Buffers.Binary;
using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace Masrah.Testing;

public sealed record InspectedElement(string Id, string? Parent, Role Role, string Label, Rect Bounds, SemanticState State);
public sealed record InspectedFrame(long Number, double Seconds, double UpdateUs, double DrawUs, long Allocated,
    string? Route, string[] Animations, InspectedElement[] Elements, string[] Rows, bool Protected);

/// <summary>Opt-in, local, one-way inspector. Only one same-user reader at a time. No input or business messages.</summary>
public sealed class Inspection : IAsyncDisposable
{
    private const int MaxBytes = 2 * 1024 * 1024;
    private readonly Stage stage;
    private readonly bool profiling;
    private readonly CancellationTokenSource stop = new();
    private readonly Channel<InspectedFrame> frames = Channel.CreateBounded<InspectedFrame>(new BoundedChannelOptions(1)
        { SingleWriter = true, SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly NamedPipeServerStream server;
    private readonly Task sender;
    private volatile bool connected;
    private long number;

    private static string Pipe(string name)
    {
        if (name.Length is < 1 or > 40 || name.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not '-' and not '_'))
            throw new ArgumentException("Use 1–40 letters, digits, hyphens or underscores.", nameof(name));
        return "masrah-inspect-" + name;
    }

    private Inspection(Stage stage, string name)
    {
        this.stage = stage;
        server = new NamedPipeServerStream(Pipe(name), PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        profiling = stage.Diagnostics.Profiling;
        stage.Diagnostics.Profiling = true;
        stage.FrameCompleted += Publish;
        sender = ServeAsync();
    }

    public static Inspection Share(Stage stage, string name) => new(stage, name);

    private void Publish(Frame frame)
    {
        if (!connected || frame.Semantics is not { } tree) return;
        frames.Writer.TryWrite(Capture(tree, frame.Canvas, frame.Diagnostics, ++number, frame.Seconds));
    }

    /// <summary>Make a detached diagnostic snapshot on the stage owner loop.</summary>
    public static InspectedFrame Capture(SemanticTree tree, Canvas canvas, Spotlight stats, long number, double seconds)
    {
        bool hidden = tree.HasSensitiveContent;
        // When protected content is present, omit the entire screen and identifiers,
        // including those of siblings that might mirror an editor's current value.
        bool preview = !hidden && canvas.Cells.Length <= 65_536 && canvas.Images.Count == 0;
        return new(number, seconds, stats.UpdateTime.TotalMicroseconds,
            stats.DrawTime.TotalMicroseconds, stats.AllocatedBytes, hidden ? null : stats.InputRoute,
            hidden ? [] : [.. stats.ActiveAnimations],
            hidden ? [] : tree.Nodes.Take(1024).Select(n => new InspectedElement(n.Id, n.ParentId, n.Role, n.Label, n.Bounds, n.State)).ToArray(),
            preview ? canvas.ToPlainText().Replace("\r", "").Split('\n') : [], hidden);
    }

    private async Task ServeAsync()
    {
        var token = stop.Token;
        var size = new byte[4];
        while (!token.IsCancellationRequested)
        {
            try
            {
                await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                while (frames.Reader.TryRead(out _)) { }
                connected = true;
                stage.Invalidate();
                await foreach (var frame in frames.Reader.ReadAllAsync(token).ConfigureAwait(false))
                {
                    var data = JsonSerializer.SerializeToUtf8Bytes(frame, InspectionJson.Default.InspectedFrame);
                    if (data.Length > MaxBytes) continue;
                    BinaryPrimitives.WriteInt32LittleEndian(size, data.Length);
                    await server.WriteAsync(size, token).ConfigureAwait(false);
                    await server.WriteAsync(data, token).ConfigureAwait(false);
                }
            }
            catch (IOException) { /* The viewer can leave before the application. */ }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            finally
            {
                connected = false;
                if (server.IsConnected) server.Disconnect();
            }
        }
    }

    public static async IAsyncEnumerable<InspectedFrame> Connect(string name,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var client = new NamedPipeClientStream(".", Pipe(name), PipeDirection.In, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
        await client.ConnectAsync(5000, cancellationToken).ConfigureAwait(false);
        var header = new byte[4];
        while (true)
        {
            var n = await client.ReadAtLeastAsync(header, header.Length, false, cancellationToken).ConfigureAwait(false);
            if (n == 0) yield break;
            var length = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (n != header.Length || length is < 1 or > MaxBytes) throw new InvalidDataException("Invalid inspection frame.");
            var data = new byte[length];
            await client.ReadExactlyAsync(data, cancellationToken).ConfigureAwait(false);
            yield return JsonSerializer.Deserialize(data, InspectionJson.Default.InspectedFrame) ?? throw new InvalidDataException();
        }
    }

    public async ValueTask DisposeAsync()
    {
        stage.FrameCompleted -= Publish;
        stage.Diagnostics.Profiling = profiling;
        stop.Cancel();
        try { await sender.ConfigureAwait(false); }
        finally { server.Dispose(); stop.Dispose(); }
    }
}

[JsonSerializable(typeof(InspectedFrame))]
internal partial class InspectionJson : JsonSerializerContext;
