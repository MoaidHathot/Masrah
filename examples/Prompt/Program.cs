using Masrah;

var result = await MasrahForm.Create("Watch a video")
    .Add(TextInput.Create("url").Label("Video URL").Required().ValidateUrl())
    .Multiline("question", "Question", rows: 2)
    .Select("mode", "Screening", ["Matinee", "Premiere"])
    .Confirm("captions", "Include captions")
    .SubmitAsync("Watch");

Console.WriteLine(result is null ? "Cancelled" : $"Queued {result.Text("mode")}: {result.Text("url")}");
