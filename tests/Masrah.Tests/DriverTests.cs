using System.Text;
using Masrah.Hosting;

namespace Masrah.Tests;

public class DriverTests
{
    private sealed class LoopChannel : Stream
    {
        public readonly MemoryStream Wire = new();
        public readonly TaskCompletionSource<bool> Presented = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        { await Task.Delay(Timeout.Infinite, token); return 0; }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) { Wire.Write(buffer, offset, count); Presented.TrySetResult(true); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    [Fact]
    public async Task RemoteResizeInvalidatesAnIdleViewAndCancellationEndsTheScene()
    {
        using var channel = new LoopChannel();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var resize = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var driver = new RemoteDriver(channel, 40, 10);
        var stage = Stage.Create().WithDriver(driver).Draw(f =>
        {
            f.Text(f.Bounds, "remote");
            if (f.Bounds.Width == 52) resize.TrySetResult(f.Bounds.Height);
        });
        var session = stage.RunAsync(cts.Token);
        await channel.Presented.Task.WaitAsync(cts.Token);
        driver.Resize(52, 19);
        Assert.Equal(19, await resize.Task.WaitAsync(cts.Token));
        cts.Cancel();
        Assert.Equal(130, await session);
        Assert.True(stage.QuitRequested);
        Assert.Contains("remote", Encoding.UTF8.GetString(channel.Wire.ToArray()));
    }

    [Fact]
    public async Task TwoIndependentStreamHostsPreserveUnicodeAndRestoreEachOwnScreen()
    {
        static async Task<string> Render(string value)
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes($"\x1b[200~{value}\x1b[201~"));
            using var output = new MemoryStream();
            var field = new TextField();
            var stage = Stage.Create().WithDriver(new StreamDriver(input, output, 40, 6) { AlternateScreen = true })
                .Draw(f => f.Field("name", f.Bounds.Row(0, 4), field, "Name"));
            Assert.Equal(0, await stage.RunAsync());
            Assert.Equal(value, field.Text);
            return Encoding.UTF8.GetString(output.ToArray());
        }
        var outputs = await Task.WhenAll(Render("東京"), Render("Oslo"));
        Assert.Contains("東京", outputs[0]); Assert.DoesNotContain("Oslo", outputs[0]);
        Assert.Contains("Oslo", outputs[1]);
        Assert.All(outputs, s => Assert.EndsWith(TerminalSession.LeaveScreen, s, StringComparison.Ordinal));
    }
    [Fact]
    public async Task BrowserDoesNotPaintWhenIdleButResumesAfterResizeAndDeadlines()
    {
        var sizes = new List<int>();
        var driver = new BrowserDriver(c => sizes.Add(c.Width));
        CancellationToken lifetime = default;
        var stage = Stage.Create().WithDriver(driver).Draw(f => { lifetime = f.SceneToken; f.RedrawAfter(1.Seconds()); });
        var run = stage.RunAsync();
        Assert.True(driver.Tick(TimeSpan.Zero, 80, 25));
        Assert.False(driver.Tick(500.Milliseconds(), 80, 25));
        Assert.True(driver.Tick(1.Seconds(), 80, 25));
        driver.Suspend(); Assert.False(driver.Tick(2.Seconds(), 120, 30));
        driver.Resume(); Assert.True(driver.Tick(2.Seconds(), 120, 30));
        driver.Stop(); Assert.Equal(0, await run);
        Assert.Equal([80, 80, 120], sizes);
        Assert.True(lifetime.IsCancellationRequested);
    }
    [Fact]
    public async Task HeadlessReplaysTheProductionClockAndInput()
    {
        var result = new List<string>();
        var driver = new HeadlessDriver([new(TimeSpan.Zero, 20, 1), new(1.Seconds(), 20, 1, [new KeyInput(ConsoleKey.B)])], c => result.Add(c.ToPlainText().Trim()));
        await Stage.Create().WithDriver(driver).Draw(f => f.Text(f.Bounds, $"{f.Seconds}:{f.Input.Pressed(ConsoleKey.B)}")).RunAsync();
        Assert.Equal(["0:False", "1:True"], result);
    }
}
