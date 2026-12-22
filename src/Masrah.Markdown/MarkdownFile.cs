using System.Text;

namespace Masrah.Markdown;

/// <summary>A single local editing target. Compare against the actual bytes read before
/// replacing the file; neither a stale preview nor an external save grants overwrite permission.</summary>
public sealed class MarkdownFile
{
    private readonly string path, root;
    private readonly Encoding encoding;
    private readonly int preamble;
    private byte[] original;
    public string Text { get; private set; }

    private MarkdownFile(string path, string root, string displayed)
    {
        this.path = Path.GetFullPath(path);
        this.root = Path.GetFullPath(root);
        Validate();
        original = Read();
        (encoding, preamble) = Detect(original);
        Text = encoding.GetString(original, preamble, original.Length - preamble);
        if (Text != displayed) throw Changed();
    }

    public static MarkdownFile Open(string path, string root, string displayed) => new(path, root, displayed);

    private static (Encoding, int) Detect(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith(Encoding.UTF32.Preamble)) return (new UTF32Encoding(false, true, true), 4);
        if (data.StartsWith(new byte[] { 0, 0, 254, 255 })) return (new UTF32Encoding(true, true, true), 4);
        if (data.StartsWith(Encoding.Unicode.Preamble)) return (new UnicodeEncoding(false, true, true), 2);
        if (data.StartsWith(Encoding.BigEndianUnicode.Preamble)) return (new UnicodeEncoding(true, true, true), 2);
        return (new UTF8Encoding(false, true), data.StartsWith(Encoding.UTF8.Preamble) ? 3 : 0);
    }

    private void Validate()
    {
        string relative = Path.GetRelativePath(root, path);
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new IOException("File outside the document root.");
        if (Path.GetExtension(path).ToLowerInvariant() is not (".md" or ".markdown" or ".mkd" or ".mdown"))
            throw new IOException("Editing requires a local Markdown file.");
        string current = root;
        foreach (string part in relative.Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Cannot edit through a symbolic link.");
        }
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReadOnly)) != 0)
            throw new IOException("This document is read-only.");
    }

    private byte[] Read()
    {
        if (new FileInfo(path).Length > MarkdownEditor.Capacity * 4L + 4) throw new IOException("Document too large for the editor.");
        return File.ReadAllBytes(path);
    }

    public bool IsCurrent()
    {
        try { Validate(); return original.AsSpan().SequenceEqual(Read()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Revalidate the path before accepting a newly written external revision.</summary>
    public string ReadCurrent()
    {
        Validate();
        var bytes = Read();
        var (charset, skip) = Detect(bytes);
        return charset.GetString(bytes, skip, bytes.Length - skip);
    }

    private static IOException Changed() => new("File changed on disk. Reload before editing or saving.");

    public void Save(string draft)
    {
        Validate();
        if (!IsCurrent()) throw Changed();
        var normalized = Text.ReplaceLineEndings("\n");
        if (draft == normalized) return;
        // Preserve the unchanged prefix/suffix byte-for-byte, including mixed line endings.
        int prefix = 0, suffix = 0;
        int shared = Math.Min(normalized.Length, draft.Length);
        while (prefix < shared && normalized[prefix] == draft[prefix]) prefix++;
        while (suffix < shared - prefix && normalized[^(suffix + 1)] == draft[^(suffix + 1)]) suffix++;
        int Raw(int offset)
        {
            int i = 0;
            while (offset-- > 0)
                if (Text[i++] == '\r' && i < Text.Length && Text[i] == '\n') i++;
            return i;
        }
        int first = Text.IndexOfAny(['\r','\n']);
        string eol = first < 0 ? Environment.NewLine : Text.AsSpan(first).StartsWith("\r\n") ? "\r\n" : Text[first].ToString();
        string next = Text[..Raw(prefix)] + draft[prefix..^suffix].ReplaceLineEndings(eol) + Text[Raw(normalized.Length - suffix)..];
        var bytes = new byte[preamble + encoding.GetByteCount(next)];
        original.AsSpan(0, preamble).CopyTo(bytes);
        encoding.GetBytes(next, bytes.AsSpan(preamble));
        string tmp = Path.Combine(Path.GetDirectoryName(path)!, ".readmd-" + Guid.NewGuid().ToString("N") + ".tmp");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        bool created = false;
        try
        {
            using (var output = new FileStream(tmp, options))
            {
                created = true;
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(tmp, File.GetUnixFileMode(path));
            if (!IsCurrent()) throw Changed();
            File.Replace(tmp, path, null);
            created = false;
            original = bytes;
            Text = next;
        }
        finally { if (created) File.Delete(tmp); }
    }
}
