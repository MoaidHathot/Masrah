using System.Diagnostics;
using System.Text;

namespace Masrah.Clipboard;

[Flags]
public enum ClipboardFormats { Text = 1, Image = 2, Files = 4, All = Text | Image | Files }
public sealed record ClipboardContent(string? Text = null, byte[]? Png = null, IReadOnlyList<string>? Files = null)
{
    public static ClipboardContent FromImage(RgbImage image)
    {
        using var data = new MemoryStream(); Masrah.Png.Write(data, image); return new(Png: data.ToArray());
    }
}

public interface IClipboard
{
    Task<ClipboardContent> ReadAsync(ClipboardFormats formats = ClipboardFormats.All, CancellationToken token = default);
    Task WriteAsync(ClipboardContent content, CancellationToken token = default);
}

/// <summary>Explicit user actions only. There is no polling or automatic remote clipboard read.</summary>
public sealed class ClipboardService : IClipboard
{
    internal const int Limit = 32 * 1024 * 1024;
    public static string TerminalCopy(string text, bool tmux = false, int maxBytes = 64_000)
    {
        if (Encoding.UTF8.GetByteCount(text) > maxBytes) throw new ArgumentException("OSC 52 text exceeds the configured bound.", nameof(text));
        string osc = $"\e]52;c;{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}\a";
        return tmux ? $"\ePtmux;\e{osc}\e\\" : osc;
    }

    public Task<ClipboardContent> ReadAsync(ClipboardFormats formats = ClipboardFormats.All, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        return OperatingSystem.IsWindows() ? Task.Run(() => WindowsClipboard.Read(formats), token) : ReadUnix(formats, token);
    }
    public Task WriteAsync(ClipboardContent content, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (content.Png is { } png && (png.Length > Limit || !HasSignature(png))) throw new InvalidDataException("Expected bounded PNG data.");
        if (content.Text != null && (content.Text.Length >= Limit / 2 || content.Text.Contains('\0'))) throw new InvalidDataException("Invalid clipboard text.");
        if (content.Files != null && (content.Files.Count is 0 or > 256 || content.Files.Any(f => !Path.IsPathFullyQualified(f) || f.Length > 32768 || f.Contains('\0'))))
            throw new InvalidDataException("Use absolute file paths.");
        if ((content.Text != null ? 1 : 0) + (content.Png != null ? 1 : 0) + (content.Files != null ? 1 : 0) != 1)
            throw new ArgumentException("Choose exactly one format to write.", nameof(content));
        return OperatingSystem.IsWindows() ? Task.Run(() => WindowsClipboard.Write(content), token) : WriteUnix(content, token);
    }
    internal static bool HasSignature(byte[] bytes) => bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
    private static bool Wayland => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
    private static string Mime(ClipboardFormats format) => format switch
    {
        ClipboardFormats.Image => "image/png", ClipboardFormats.Files => "text/uri-list",
        _ => Wayland ? "text/plain;charset=utf-8" : "UTF8_STRING"
    };
    private static async Task<ClipboardContent> ReadUnix(ClipboardFormats formats, CancellationToken token)
    {
        foreach (var type in new[] { ClipboardFormats.Image, ClipboardFormats.Files, ClipboardFormats.Text })
        {
            if (!formats.HasFlag(type)) continue;
            byte[]? data;
            if (OperatingSystem.IsMacOS())
            {
                if (type == ClipboardFormats.Text) data = await Tool("pbpaste", [], null, token);
                else
                {
                    var raw = await Tool("osascript", ["-l", "JavaScript", "-e", "ObjC.import('AppKit'); const p=$.NSPasteboard.generalPasteboard; " +
                        (type == ClipboardFormats.Image ? "const d=p.dataForType('public.png'); if(d) ObjC.unwrap(d.base64EncodedStringWithOptions(0))" :
                        "ObjC.deepUnwrap(p.readObjectsForClassesOptions([$.NSURL], $())).map(x=>ObjC.unwrap(x.absoluteString)).join('\\n')")], null, token);
                    data = type == ClipboardFormats.Image && raw != null ? Convert.FromBase64String(Encoding.UTF8.GetString(raw)) : raw;
                }
            }
            else data = Wayland ? await Tool("wl-paste", ["--no-newline", "--type", Mime(type)], null, token) :
                await Tool("xclip", ["-selection", "clipboard", "-t", Mime(type), "-o"], null, token);
            if (data is not { Length: > 0 }) continue;
            if (type == ClipboardFormats.Image) { if (HasSignature(data)) return new(Png: data); continue; }
            string text = Encoding.UTF8.GetString(data);
            if (type == ClipboardFormats.Text) return new(text);
            var files = FileList(text);
            if (files.Count > 0) return new(Files: files);
        }
        return new();
    }
    public static IReadOnlyList<string> FileList(string uriList)
    {
        var result = new List<string>();
        using var lines = new StringReader(uriList);
        while (result.Count < 256 && lines.ReadLine() is { } line)
            if (line.Length is > 0 and <= 32768 && !line.StartsWith('#') && Uri.TryCreate(line, UriKind.Absolute, out var uri) &&
                uri.IsFile && !uri.IsUnc && uri.Host.Length == 0 && !uri.LocalPath.Contains('\0')) result.Add(uri.LocalPath);
        return result;
    }
    private static async Task WriteUnix(ClipboardContent content, CancellationToken token)
    {
        var type = content.Png != null ? ClipboardFormats.Image : content.Files != null ? ClipboardFormats.Files : ClipboardFormats.Text;
        var data = content.Png ?? Encoding.UTF8.GetBytes(content.Text ?? string.Join("\r\n", content.Files!.Select(f => new Uri(f).AbsoluteUri)));
        byte[]? result;
        if (OperatingSystem.IsMacOS())
        {
            if (type == ClipboardFormats.Text) result = await Tool("pbcopy", [], data, token);
            else result = await Tool("osascript", ["-l", "JavaScript", "-e", "ObjC.import('AppKit'); const p=$.NSPasteboard.generalPasteboard; " +
                "const d=$.NSFileHandle.fileHandleWithStandardInput.readDataToEndOfFile;p.clearContents;" +
                (type == ClipboardFormats.Image ? "p.setDataForType(d,'public.png')" :
                "p.writeObjects(ObjC.unwrap($.NSString.alloc.initWithDataEncoding(d,$.NSUTF8StringEncoding)).split(/\\r?\\n/).map(s=>$.NSURL.URLWithString(s)))")], data, token);
        }
        else result = Wayland ? await Tool("wl-copy", ["--type", Mime(type)], data, token) :
            await Tool("xclip", ["-selection", "clipboard", "-t", Mime(type), "-i"], data, token);
        if (result == null) throw new IOException("Clipboard provider could not copy this format.");
    }
    private static async Task<byte[]?> Tool(string file, string[] args, byte[]? payload, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        var ct = deadline.Token;
        var info = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in args) info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new IOException("Clipboard provider unavailable.");
        using var kill = ct.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { } });
        process.BeginErrorReadLine();
        if (payload != null)
        {
            process.BeginOutputReadLine();
            await process.StandardInput.BaseStream.WriteAsync(payload, ct);
        }
        process.StandardInput.Close();
        using var output = new MemoryStream();
        if (payload == null)
        {
            var data = new byte[8192]; int read;
            while ((read = await process.StandardOutput.BaseStream.ReadAsync(data, ct)) > 0)
            {
                if (read + output.Length > Limit) { deadline.Cancel(); throw new InvalidDataException("Clipboard input too large."); }
                output.Write(data, 0, read);
            }
        }
        // Clipboard selection owners may fork on X11; do not wait for EOF on inherited pipes.
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        process.Exited += (_, _) => exited.TrySetResult();
        process.EnableRaisingEvents = true;
        if (!process.HasExited) await exited.Task.WaitAsync(ct).ConfigureAwait(false);
        return process.ExitCode == 0 ? output.ToArray() : null;
    }
}
