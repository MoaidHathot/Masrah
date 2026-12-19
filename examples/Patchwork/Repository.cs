using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Masrah.Examples;

public sealed record Revision(string Id, string Author, DateOnly Date, string Title);
public sealed record ChangedFile(string Path, int Added, int Removed, bool Binary = false);
public readonly record struct PatchLine(char Kind, int Old, int New, string Text);
public sealed record History(string Name, string Branch, Revision[] Commits);

public interface IReviewSource
{
    Task<History> ReadAsync(CancellationToken cancel);
    Task<ChangedFile[]> FilesAsync(string revision, CancellationToken cancel);
    Task<PatchLine[]> PatchAsync(string revision, string path, CancellationToken cancel);
}

public sealed class GitRepository : IReviewSource
{
    private readonly string root;
    private readonly int limit;
    public GitRepository(string directory, int limit = 150)
    {
        root = Path.GetFullPath(directory);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
        if (limit is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(limit));
        this.limit = limit;
    }

    // No shell expansion. Read only local objects; don't invoke repository diff drivers,
    // run a pager or fetch missing objects from a partial clone during navigation.
    private async Task<string> Git(CancellationToken cancel, params string[] args)
    {
        var command = new ProcessStartInfo("git")
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        command.Environment["GIT_TERMINAL_PROMPT"] = "0";
        command.Environment["GIT_NO_LAZY_FETCH"] = "1";
        foreach (var option in new[] { "--no-pager", "--no-optional-locks", "-c", "log.showSignature=false", "-c", "core.quotepath=false" })
            command.ArgumentList.Add(option);
        foreach (var arg in args) command.ArgumentList.Add(arg);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        token.ThrowIfCancellationRequested();
        using var proc = Process.Start(command) ?? throw new IOException("Unable to launch Git.");
        proc.StandardInput.Close();
        try
        {
            var error = proc.StandardError.ReadToEndAsync(token);
            var result = new StringBuilder();
            var chunk = new char[8192];
            while (await proc.StandardOutput.ReadAsync(chunk.AsMemory(), token).ConfigureAwait(false) is var n && n > 0)
            {
                if (result.Length + n > 2_000_000) throw new IOException("Output exceeds 2 million characters. Choose a smaller change.");
                result.Append(chunk, 0, n);
            }
            await proc.WaitForExitAsync(token).ConfigureAwait(false);
            var message = await error.ConfigureAwait(false);
            if (proc.ExitCode != 0) throw new IOException(DisplayText.Sanitize(message.Trim()));
            return result.ToString();
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new IOException("Git operation timed out."); }
        finally
        {
            if (!proc.HasExited)
                try { proc.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
        }
    }
    public async Task<History> ReadAsync(CancellationToken cancel)
    {
        var name = await Git(cancel, "rev-parse", "--show-toplevel");
        var branch = await Git(cancel, "rev-parse", "--abbrev-ref", "HEAD");
        var log = await Git(cancel, "log", $"--max-count={limit}", "--no-color", "--no-decorate", "--no-notes", "--encoding=UTF-8",
            "--format=%H%x00%as%x00%an%x00%s", "-z", "HEAD", "--");
        var fields = log.Split('\0');
        var rows = new List<Revision>();
        for (var i = 0; i + 3 < fields.Length; i += 4)
        {
            var date = DateOnly.ParseExact(fields[i + 1], "yyyy-MM-dd", CultureInfo.InvariantCulture);
            rows.Add(new(fields[i], DisplayText.Sanitize(fields[i + 2]), date, DisplayText.Sanitize(fields[i + 3])));
        }
        return new(DisplayText.Sanitize(Path.GetFileName(name.Trim())), DisplayText.Sanitize(branch.Trim()), rows.ToArray());
    }
    private static string Check(string id) => id.Length is 40 or 64 && id.All(char.IsAsciiHexDigit) ? id : throw new ArgumentException("Invalid object ID.");
    public async Task<ChangedFile[]> FilesAsync(string revision, CancellationToken cancel)
    {
        var raw = await Git(cancel, "show", "--format=", "--no-notes", "--no-relative", "--diff-merges=first-parent", "--no-renames", "--no-ext-diff", "--no-textconv", "--numstat", "-z", Check(revision), "--");
        var files = new List<ChangedFile>();
        foreach (var entry in raw.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = entry.Split('\t', 3);
            if (fields.Length != 3) continue;
            var binary = fields[0] == "-";
            files.Add(new(fields[2], binary ? 0 : int.Parse(fields[0], CultureInfo.InvariantCulture),
                binary ? 0 : int.Parse(fields[1], CultureInfo.InvariantCulture), binary));
        }
        return files.ToArray();
    }
    public async Task<PatchLine[]> PatchAsync(string revision, string path, CancellationToken cancel)
    {
        var raw = await Git(cancel, "show", "--format=", "--no-notes", "--no-relative", "--diff-merges=first-parent", "--no-color", "--no-renames",
            "--no-ext-diff", "--no-textconv", "--unified=4", Check(revision), "--", ":(top,literal)" + path);
        return ParsePatch(raw);
    }
    public static PatchLine[] ParsePatch(string raw)
    {
        int oldLine = 0, newLine = 0;
        var inHunk = false;
        var rows = new List<PatchLine>();
        foreach (var line in raw.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.StartsWith("@@ -", StringComparison.Ordinal))
            {
                var range = line.Split(' ', 4);
                if (range.Length < 3 || !int.TryParse(range[1].Split(',')[0].AsSpan(1), out oldLine) ||
                    !int.TryParse(range[2].Split(',')[0].AsSpan(1), out newLine)) throw new InvalidDataException("Invalid Git hunk header.");
                inHunk = true;
                rows.Add(new('@', 0, 0, DisplayText.Sanitize(line)));
                continue;
            }
            if (!inHunk || line.Length == 0) continue;
            var kind = line[0];
            if (kind is not (' ' or '-' or '+')) continue;
            rows.Add(new(kind, kind == '+' ? 0 : oldLine++, kind == '-' ? 0 : newLine++,
                DisplayText.Sanitize(line[1..].Replace("\t", "    "))));
        }
        return rows.ToArray();
    }
}
