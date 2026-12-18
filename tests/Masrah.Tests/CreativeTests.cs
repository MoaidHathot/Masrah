using Masrah.Creative;
using System.Numerics;

namespace Masrah.Tests;

public class CreativeTests
{
    [Fact]
    public void ClipsSerializeEmbeddedImagesAndScrubWithoutHistory()
    {
        var clip = new AnimationClip();
        var layer = clip.Add("Hi \"scene\"", Shape.Photo, Rgb.White).At(0, new(15, 5, 5)).At(120, new(35, 5, 15));
        layer.Image = new RgbImage(1, 1, [80, 90, 100]);
        var saved = AnimationClip.Load(clip.Save());
        Assert.Equal(new Pose(25, 5, 10), saved.Layers[0].Sample(60));
        Assert.Equal(layer.Image.GetPixel(0, 0), saved.Layers[0].Image!.GetPixel(0, 0));
        Assert.Equal(clip.GenerateCSharp(), saved.GenerateCSharp());
    }
    [Fact]
    public void BlackmanWindowHasUnityGainAtTheInputBinAndSilenceFallsAway()
    {
        var analyzer = new Spectrum(512);
        analyzer.Analyze(Enumerable.Range(0, 512).Select(i => (float)Math.Sin(i * Math.Tau * 16 / 512)).ToArray(), 0);
        Assert.True(analyzer.Beat);
        Assert.InRange(analyzer.Magnitudes[16], .999f, 1.001f);
        Assert.InRange(analyzer.Magnitudes[24], 0, .0001f);
        analyzer.Analyze(new float[512], 0);
        Assert.False(analyzer.Beat);
        Assert.Equal(0, analyzer.Rms);
    }
    [Fact]
    public void CuesHoldTheClockAtAnInteractiveBranchAndFireOnce()
    {
        var camera = new Camera2D();
        var count = 0;
        var cues = Director.Create().MoveCameraTo(camera, new(10, 10), 1.Seconds()).WaitForInput()
            .Branch(() => camera.Position.X == 10, () => count++, () => count--).Wait(1.Seconds());
        var app = Testing.StageTest.Create(cues.Play);
        app.Render();
        app.Advance(500.Milliseconds());
        Assert.Equal(5, camera.Position.X);
        app.Advance(20.Seconds());
        Assert.True(cues.Waiting);
        cues.Continue();
        app.Render();
        Assert.False(cues.Finished);
        app.Advance(1.Seconds());
        Assert.True(cues.Finished);
        Assert.Equal(1, count);
    }
    [Fact]
    public void SlidesTransitionToTimedContentWithPresenterNotes()
    {
        var slides = Presentation.Create().Title("Hi", duration: 1.Seconds()).Code("var text = 42;", notes: "Demo");
        var app = Testing.StageTest.Create(Stage.Create().AddScene(slides));
        app.Render();
        app.Advance(1.Seconds());
        app.Render();
        app.Advance(1.Seconds());
        app.Type("n");
        app.ExpectVisible("var text");
        app.ExpectVisible("Demo");
    }
    [Fact]
    public void BlurPreservesUniformFieldAndHistoryIsExplicitlyResettable()
    {
        var s = new PixelSurface(20, 10);
        s.Clear(Vector3.One);
        var effects = new EffectStack().GaussianBlur(2).Trails(.75f);
        effects.Apply(s);
        Assert.All(s.Pixels, p => Assert.InRange(p.X, .999f, 1.001f));
        s.Clear(default);
        effects.Apply(s);
        Assert.InRange(s.Pixels[1].Y, .749f, .751f);
        effects.Reset();
        s.Clear(default);
        effects.Apply(s);
        Assert.All(s.Pixels, p => Assert.Equal(Vector3.Zero, p));
        s.Clear(Vector3.One);
        var pipeline = new EffectStack().Crt().FilmGrain().Pixelate(2).Dither().Vignette().Dissolve(1);
        pipeline.Apply(s);
        Assert.All(s.Pixels, p => Assert.Equal(Vector3.Zero, p));
    }
    [Fact]
    public void ParticlePoolsAreBoundedAndSeeded()
    {
        foreach (var style in Enum.GetValues<ParticleStyle>())
        {
            var emitter = Emitter.Preset(style, 15, 43);
            emitter.Burst(500);
            emitter.Update(10.Milliseconds());
            Assert.Equal(15, emitter.Count);
            var first = emitter.Particles.ToArray();
            emitter.Reset();
            emitter.Burst(15);
            emitter.Update(10.Milliseconds());
            Assert.Equal(first, emitter.Particles.ToArray());
            emitter.Rate = 0;
            emitter.Update(15.Seconds());
            Assert.Equal(0, emitter.Count);
        }
    }
}
