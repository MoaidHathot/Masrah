namespace Masrah.Tests;

public sealed class AdaptiveQualityTests
{
    [Fact]
    public void SustainedBackpressureLowersQualityAndHeadroomRestoresItGradually()
    {
        var quality = new AdaptiveQuality(maximum: 4, initial: 3, targetFps: 50);
        var fast = new FrameTiming(3.Milliseconds(), 2.Milliseconds(), 1.Milliseconds(), default);
        var slow = fast with { Write = 24.Milliseconds() };
        for (int i = 0; i < 8; i++) quality.Observe(slow.Total, 40.Milliseconds());
        Assert.Equal(2, quality.Level);
        for (int i = 0; i < 150; i++) quality.Observe(fast.Total, 20.Milliseconds());
        Assert.Equal(2, quality.Level);
        for (int i = 0; i < 600; i++) quality.Observe(fast.Total, 20.Milliseconds());
        Assert.Equal(4, quality.Level);
        for (int i = 0; i < 50; i++) quality.Observe(slow.Total, 40.Milliseconds());
        Assert.Equal(0, quality.Level);
    }

    [Fact]
    public void CadenceMattersButOneLongPauseCannotTriggerAChange()
    {
        var quality = new AdaptiveQuality(3, 2, 50);
        for (int i = 0; i < 300; i++)
            quality.Observe(14.Milliseconds(), (i % 60 == 0 ? 40 : 20).Milliseconds());
        Assert.Equal(2, quality.Level);
        Assert.Equal(2, quality.Observe(10.Seconds(), 10.Seconds()));
        for (int i = 0; i < 20; i++) quality.Observe(5.Milliseconds(), 40.Milliseconds());
        Assert.Equal(0, quality.Level);
        var slowerTarget = new AdaptiveQuality(3, 2, 25);
        for (int i = 0; i < 300; i++) slowerTarget.Observe(26.Milliseconds(), 40.Milliseconds());
        Assert.Equal(2, slowerTarget.Level);
    }

    [Fact]
    public void ACostlyNextLevelIsRetriedLessOftenButCanRecover()
    {
        var controller = new AdaptiveQuality(1, 0, 60);
        int attempts = 0;
        for (int i = 0; i < 60 * 60; i++)
        {
            var level = controller.Level;
            int next = level == 0 ? controller.Observe(3.Milliseconds(), 17.Milliseconds())
                : controller.Observe(25.Milliseconds(), 33.Milliseconds());
            if (next > level) attempts++;
        }
        Assert.InRange(attempts, 2, 5);
        for (int i = 0; i < 65 * 60; i++) controller.Observe(3.Milliseconds(), 17.Milliseconds());
        Assert.Equal(1, controller.Level);
    }

    [Fact]
    public void HeadlessFramesNeverInheritWallTimeOrPresentationCosts()
    {
        var stage = Stage.Create().Draw(frame => Assert.Null(frame.PreviousTiming));
        stage.RenderAt(60, 20, TimeSpan.Zero);
        stage.RenderAt(60, 20, 10.Seconds());
    }
}
