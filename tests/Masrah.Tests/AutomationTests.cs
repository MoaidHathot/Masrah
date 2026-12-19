using Masrah.Automation;

namespace Masrah.Tests;

public class AutomationTests
{
    [Fact]
    public async Task ProtectedFieldsAndExplicitPolicyAreEnforcedAtTheActionBoundary()
    {
        var secret = TextInput.Password("pass").Label("Password");
        secret.Value = "never-export";
        var enabled = Checkbox.Create("updates").Label("Updates");
        var stage = Stage.Create().Draw(f => { f.Widget(secret, f.Bounds.Row(0, 4)); f.Widget(enabled, f.Bounds.Row(5)); });
        await using var session = new AutomationSession(stage, new(true, true, true));
        Assert.DoesNotContain("never-export", await session.TreeAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ActAsync("type", new(Id: "pass"), "hidden"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ScreenAsync());
        await session.ActAsync("check", new(Role: Role.Checkbox, Label: "Updates"));
        await session.ActAsync("check", new(Id: "updates"));
        Assert.True(enabled.Value);
        Assert.Equal("never-export", secret.Value);
    }
}
