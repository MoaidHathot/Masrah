using System.Text.Json;

namespace Masrah.Documents;

/// <summary>Transport supplied by the host (e.g. an existing JSON-RPC client). The host owns
/// initialization, trust, workspace selection, server capabilities and shutdown.</summary>
public interface ILspTransport
{
    ValueTask NotifyAsync(string method, JsonElement parameters, CancellationToken token);
    ValueTask<JsonElement> RequestAsync(string method, JsonElement parameters, CancellationToken token);
}

/// <summary>Adapts an initialized UTF-16, full-sync language server. Only plain completion
/// text is inserted. Commands, snippets and workspace edits are never executed.</summary>
public sealed class LanguageServer(ILspTransport server, Uri document, string languageId) : ILanguageService, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private TextSnapshot? current;
    private int version;
    private readonly string uri = document.AbsoluteUri;
    public bool PullDiagnostics { get; init; } = true;
    public bool FoldingRanges { get; init; } = true;
    private async ValueTask Sync(TextSnapshot snapshot, CancellationToken token)
    {
        if (current == snapshot) return;
        int next = version + 1;
        if (current == null)
            await server.NotifyAsync("textDocument/didOpen", JsonSerializer.SerializeToElement(new
            { textDocument = new { uri, languageId, version = next, text = snapshot.ToString() } }), token).ConfigureAwait(false);
        else
            await server.NotifyAsync("textDocument/didChange", JsonSerializer.SerializeToElement(new
            { textDocument = new { uri, version = next }, contentChanges = new[] { new { text = snapshot.ToString() } } }), token).ConfigureAwait(false);
        current = snapshot; version = next;
    }
    private static int Position(TextSnapshot snapshot, JsonElement pos)
    {
        int line = Math.Clamp(pos.GetProperty("line").GetInt32(), 0, snapshot.LineCount - 1);
        int start = snapshot.LineStart(line);
        return start + Math.Clamp(pos.GetProperty("character").GetInt32(), 0, snapshot.LineEnd(line) - start);
    }
    public async ValueTask<EditorAnalysis> AnalyzeAsync(TextSnapshot snapshot, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            await Sync(snapshot, token).ConfigureAwait(false);
            var parameters = JsonSerializer.SerializeToElement(new { textDocument = new { uri } });
            var errors = new List<Diagnostic>(); var folds = new List<Fold>();
            if (PullDiagnostics)
            {
                var response = await server.RequestAsync("textDocument/diagnostic", parameters, token).ConfigureAwait(false);
                if (response.ValueKind == JsonValueKind.Object && response.TryGetProperty("items", out var items))
                foreach (var item in items.EnumerateArray())
                {
                    var range = item.GetProperty("range");
                    int start = Position(snapshot, range.GetProperty("start")), end = Position(snapshot, range.GetProperty("end"));
                    var level = item.TryGetProperty("severity", out var severity) ? severity.GetInt32() : 1;
                    errors.Add(new(start, Math.Max(1, end - start), item.GetProperty("message").GetString() ?? "",
                        level == 1 ? DiagnosticLevel.Error : level == 2 ? DiagnosticLevel.Warning : DiagnosticLevel.Hint));
                }
            }
            if (FoldingRanges)
            {
                var response = await server.RequestAsync("textDocument/foldingRange", parameters, token).ConfigureAwait(false);
                if (response.ValueKind == JsonValueKind.Array) foreach (var item in response.EnumerateArray())
                {
                    int first = item.GetProperty("startLine").GetInt32(), last = item.GetProperty("endLine").GetInt32();
                    if (first >= 0 && first < last && last < snapshot.LineCount) folds.Add(new(first, last));
                }
            }
            return new(errors, folds);
        }
        finally { gate.Release(); }
    }
    public async ValueTask<IReadOnlyList<string>> CompleteAsync(TextSnapshot snapshot, int offset, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            await Sync(snapshot, token).ConfigureAwait(false);
            int line = snapshot.LineAt(offset), character = offset - snapshot.LineStart(line);
            var parameters = JsonSerializer.SerializeToElement(new { textDocument = new { uri }, position = new { line, character } });
            var response = await server.RequestAsync("textDocument/completion", parameters, token).ConfigureAwait(false);
            if (response.ValueKind == JsonValueKind.Object) response = response.GetProperty("items");
            if (response.ValueKind != JsonValueKind.Array) return [];
            var results = new List<string>();
            int from = offset;
            while (from > 0 && (char.IsLetterOrDigit(snapshot[from - 1]) || snapshot[from - 1] == '_')) from--;
            string prefix = snapshot.GetText(from, offset - from);
            foreach (var item in response.EnumerateArray())
            {
                if (item.TryGetProperty("insertTextFormat", out var format) && format.GetInt32() != 1) continue;
                var text = item.TryGetProperty("insertText", out var insert) ? insert.GetString() : item.GetProperty("label").GetString();
                if (text != null && text.Length > prefix.Length && text.StartsWith(prefix, StringComparison.Ordinal)) results.Add(text[prefix.Length..]);
                if (results.Count == 100) break;
            }
            return results;
        }
        finally { gate.Release(); }
    }
    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (current != null) await server.NotifyAsync("textDocument/didClose", JsonSerializer.SerializeToElement(new { textDocument = new { uri } }), default).ConfigureAwait(false);
            current = null;
        }
        finally { gate.Release(); gate.Dispose(); }
    }
}
