using Masrah;
using Masrah.Testing;

internal static class Starter
{
    // dotnet run -- --test exercises the same view without opening a terminal.
    public static Task<int> Run(string[] args, Action<Frame> draw, int inlineRows = 0)
    {
        var stage = Stage.Create().WithMouse().EnableDiagnostics().Draw(draw);
        if (args.Contains("--test"))
        {
            var test = StageTest.Create(stage).WithSize(80, 24);
            test.Advance(100.Milliseconds());
            test.ExpectNoOverflow();
            if (string.IsNullOrWhiteSpace(test.Text)) throw new InvalidOperationException("Empty frame");
            Console.WriteLine("MasrahExample rendered.");
            return Task.FromResult(0);
        }
        return inlineRows > 0 ? stage.RunInlineAsync(inlineRows) : stage.RunAsync();
    }
}
