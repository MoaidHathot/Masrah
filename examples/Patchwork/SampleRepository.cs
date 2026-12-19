namespace Masrah.Examples;

// A small deterministic fixture with the same asynchronous contract as the real Git reader.
internal sealed class SampleRepository : IReviewSource
{
    private static readonly string[] Titles = [
        "feat: stream waveform previews", "fix: preserve the playhead on resize", "perf: reuse the sample window",
        "docs: add first session walkthrough", "feat: crossfade between takes", "test: cover silent audio buffers",
        "fix: trim leading silence", "feat: preview clips before import", "chore: refresh demo fixtures",
        "perf: cache track thumbnails", "feat: add studio shortcuts", "fix: handle empty playlists",
        "feat: group tracks by artist", "docs: recording from the desk", "test: cover invalid sample rates",
        "feat: introduce a mixer timeline", "fix: respect the gain ceiling", "feat: create the first transport"
    ];
    private static readonly string[] Authors = ["Lea Haddad", "Theo Lin", "Sam Reyes", "Yara Noor"];
    private static readonly string[] Parts = ["Waveform", "Playhead", "Window", "Session", "Mixer", "Samples", "Trim", "Preview", "Fixtures", "Thumbnail", "Shortcuts", "Playlist", "Artist", "Recording", "Rate", "Timeline", "Gain", "Transport"];
    private static readonly Revision[] Items = Titles.Select((title, i) => new Revision(
        string.Concat(Enumerable.Repeat(unchecked((uint)(0x8af32e10 + i * 34871821)).ToString("x8"), 5)),
        Authors[i % Authors.Length], new DateOnly(2026, 12, 18).AddDays(-(i * i / 9 + i / 3)), title)).ToArray();
    private static string Part(string id) => Parts[Array.FindIndex(Items, r => r.Id == id)];
    public Task<History> ReadAsync(CancellationToken cancel) => Task.FromResult(new History("nocturne", "feature/preview", Items));
    public Task<ChangedFile[]> FilesAsync(string revision, CancellationToken cancel)
    {
        var part = Part(revision);
        return Task.FromResult<ChangedFile[]>([new($"src/Audio/{part}.cs", 7, 2), new($"tests/{part}Tests.cs", 5, 0), new("docs/studio.md", 3, 1), new("artwork/cover.png", 0, 0, true)]);
    }
    public Task<PatchLine[]> PatchAsync(string revision, string path, CancellationToken cancel)
    {
        var name = Part(revision);
        var diff = path.StartsWith("tests/", StringComparison.Ordinal) ? $$"""
            @@ -15,0 +16,5 @@
            +[Fact]
            +public void {{name}}AcceptsAnEmptyBuffer()
            +{
            +    Assert.Empty({{name}}.Read([]));
            +}
            """ : path.EndsWith(".md", StringComparison.Ordinal) ? $$"""
            @@ -5,1 +5,3 @@
            -Select a track to start.
            +## {{name}}
            +Select a track and press Space to start.
            +Use the arrow keys to seek.
            """ : $$"""
            @@ -18,6 +18,9 @@ public sealed class {{name}}
                 public void Preview(Track track)
                 {
            -        var buffer = track.ReadAll();
            -        Draw(buffer);
            +        foreach (var block in track.Stream())
            +        {
            +            if (block.IsEmpty) continue;
            +            Draw(block.Span);
            +        }
                 }

            @@ -41,2 +44,4 @@
                 {
            +        if (samples.Length == 0) return;
            +        meter.Push(samples);
                 }
            """;
        return Task.FromResult(GitRepository.ParsePatch(diff));
    }
}
