using Masrah;
using Masrah.Automation;
using Masrah.Elm;
using Masrah.Mcp;

var input = TextInput.Create("name").Label("Cue name");
var armed = Checkbox.Create("armed").Label("Arm next cue");
var app = Application.Create<string[], string>([]).WithHistory()
    .Update((model, name) => [.. model.TakeLast(99), name])
    .View((f, cues, dispatch) =>
    {
        var body = f.Panel(f.Bounds.Center(72, 24), " CUE LIST   /   LIVE PRODUCTION ");
        using (f.Region("composer", "Cue composer", body.Row(0, 9), Role.Form))
        {
            f.Widget(input, body.Row(0, 4));
            f.Widget(armed, body.Row(4));
            if (f.Button("add", body.Row(6, 3), "Add cue", armed.Value && !string.IsNullOrWhiteSpace(input.Value)))
            {
                dispatch(input.Value);
                input.Value = "";
                armed.Value = false;
            }
        }
        f.Widget(Text.Create($"{cues.Length} cues").Bold(), body.Row(10));
        for (var i = 0; i < Math.Min(cues.Length, body.Height - 12); i++)
        {
            var row = body.Row(11 + i);
            f.Text(row, $"{cues.Length - i:D2}   {cues[^(i + 1)]}", f.Theme.Primary);
            f.Semantics?.Add($"cue-{cues.Length - i}", Role.ListItem, cues[^(i + 1)], row);
        }
        f.Text(body.Row(body.Height - 1), "Tab focus    Space arm    Enter add    Esc exit", f.Theme.Muted);
    });
if (!args.Contains("--mcp")) return await app.RunAsync();
await using var session = new AutomationSession(app.CreateStage(), new(AllowInput: args.Contains("--allow-input")));
await MasrahServer.RunAsync(session);
return 0;
