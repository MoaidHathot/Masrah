using Masrah.Testing;

namespace Masrah.Tests;

public sealed class FormTests
{
    [Fact]
    public void ShofliStyleFormValidatesFieldsAndSubmitsOnceWithTypedSnapshot()
    {
        var video = TextInput.Create("url").Label("Video").Required().ValidateUrl();
        var model = Select.Create("model").Options("Standard", "Pro");
        var actions = 0;
        var form = Form.Create("Video")
            .Add(video)
            .Text("question", "Question")
            .Add(model)
            .Confirm("captions", "Captions")
            .Add(Button.Primary("Go").OnClick(() => actions++));
        var ui = StageTest.Create(f => f.Center(form));
        ui.Click("submit");
        ui.ExpectVisible("Video is required");
        ui.ExpectFocused("url");
        ui.Type("abc");
        ui.Enter();
        ui.ExpectVisible("Enter an HTTP or HTTPS URL");
        Assert.Equal(0, actions);
        ui.Fill("url", "https://example.org");
        ui.Tab();
        ui.Paste("What happens?");
        ui.Click("model");
        ui.Click("model", 1);
        ui.Click("captions");
        ui.Click("submit");
        Assert.Equal(1, actions);
        Assert.Null(form.Error);
        var result = Assert.IsType<FormValues>(form.Result);
        Assert.True(result.Flag("captions"));
        Assert.Equal("Pro", result.Text("model"));
        Assert.Equal("What happens?", result.Text("question"));
        ui.Fill("url", "https://example.com");
        Assert.Equal("https://example.org", result.Get<string>("url"));
        Assert.Equal(1, actions);
    }

    [Fact]
    public void TallFormsFollowFocusAndSkipDisabledFieldsOnNarrowScreens()
    {
        var hidden = TextInput.Create("internal").Required();
        hidden.Enabled = false;
        var form = MasrahForm.Create("Test").Text("name", "Name", true).Add(hidden)
            .Password("key", "PIN").Multiline("notes", "Notes", 2).SubmitButton("Send");
        var ui = StageTest.Create(f => f.Center(form)).WithSize(24, 9);
        ui.ExpectVisible("Name");
        ui.Tab();
        ui.ExpectFocused("key");
        ui.ExpectVisible("PIN");
        ui.Tab();
        ui.Type("This\nworks");
        ui.Tab();
        ui.ExpectVisible("Send");
        ui.Enter();
        ui.ExpectFocused("name");
        ui.ExpectVisible("Name is required");
        ui.Type("Ada");
        ui.Enter();
        Assert.False(form.Result!.ContainsKey("internal"));
        Assert.Equal("This\nworks", form.Result.Text("notes"));
        ui.WithSize(1, 1).Render();
        ui.WithSize(90, 35).Render();
        ui.ExpectVisible("Name");
        ui.ExpectVisible("Send");
    }

    [Fact]
    public void TabRevealsAChoiceStripWhenOnlyItsCaptionFitInThePreviousViewport()
    {
        var choices = RadioGroup.Create("quality").Options("Low", "High");
        var form = Form.Create().Text("name", "Name").Add(choices).SubmitButton("Send");
        var ui = StageTest.Create(f => f.Center(form)).WithSize(32, 9);
        ui.ExpectVisible("quality");
        Assert.DoesNotContain("High", ui.Text);
        ui.Tab();
        ui.ExpectFocused("quality");
        ui.ExpectVisible("High");
        ui.Key(ConsoleKey.RightArrow);
        Assert.Equal("High", choices.Value);
    }

    [Fact]
    public void AsyncValidationIsCancelledOnEditAndNeverPublishesAnOldAnswer()
    {
        var old = new TaskCompletionSource<string?>();
        CancellationToken captured = default;
        var field = TextInput.Create("username").ValidateAsync((s, token) =>
        {
            captured = token;
            return s == "taken" ? new(old.Task) : ValueTask.FromResult<string?>(null);
        });
        var form = Form.Create().Add(field).SubmitButton("Save");
        var ui = StageTest.Create(f => f.Center(form));
        ui.Type("taken");
        ui.Enter();
        ui.ExpectVisible("Validating...");
        Assert.True(form.Busy);
        ui.Type("2");
        Assert.True(captured.IsCancellationRequested);
        Assert.False(form.Busy);
        ui.Enter();
        old.SetResult("Already in use");
        ui.Render();
        Assert.Equal("taken2", form.Result!.Text("username"));
        Assert.Null(form.Error);
        Assert.Null(field.Error);
    }

    [Fact]
    public void AsyncSubmissionPreventsReentryAndAppliesCompletionOnNextFrame()
    {
        var requests = 0;
        var completed = 0;
        var gate = new TaskCompletionSource();
        var form = Form.Create().Text("name", "Name").SubmitButton("Save")
            .OnSubmitAsync((_, _) => { requests++; return gate.Task; });
        form.Submitted += _ => completed++;
        var ui = StageTest.Create(f => f.Center(form));
        ui.Type("First");
        ui.Enter();
        ui.Enter();
        ui.Type(" draft");
        ui.ExpectVisible("Submitting...");
        Assert.Equal(1, requests);
        Assert.Equal(0, completed);
        gate.SetResult();
        ui.Render();
        ui.Render();
        Assert.Equal(1, completed);
        Assert.False(form.Busy);
        Assert.Equal("First", form.Result!.Text("name"));
    }

    [Fact]
    public void FailureRestoresSubmitAndSceneSwitchCancelsPendingWork()
    {
        CancellationToken submitted = default;
        var form = Form.Create().Text("name", "Name").SubmitButton("Go")
            .OnSubmitAsync((_, _) => Task.FromException(new InvalidOperationException("Try again")));
        var ui = StageTest.Create(f => f.Center(form));
        ui.Enter();
        ui.ExpectVisible("Try again");
        Assert.False(form.Busy);
        form.OnSubmitAsync((_, token) => { submitted = token; return Task.Delay(Timeout.Infinite, token); });
        ui.Click("submit");
        Assert.True(form.Busy);
        ui.Stage.AddScene<Next>();
        ui.Render();
        Assert.True(submitted.IsCancellationRequested);
        Assert.False(form.Busy);
        form.Cancel();
    }

    private sealed class Next : Scene
    {
        public override void Draw(Frame frame) => frame.Text(frame.Bounds, "Next");
    }

    [Fact]
    public void DuplicateIdsAreRejectedBeforeAnAmbiguousSubmission()
    {
        var form = Form.Create().Text("name", "Name");
        Assert.Throws<ArgumentException>(() => form.Confirm("name", "Confirm"));
        var ui = StageTest.Create(f => { f.Control("x", f.Bounds); f.Control("x", f.Bounds); });
        Assert.Throws<ArgumentException>(() => ui.Render());
    }
}
