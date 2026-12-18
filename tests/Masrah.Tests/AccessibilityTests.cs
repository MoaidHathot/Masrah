using Masrah.Globalization;
using Masrah.Testing;

namespace Masrah.Tests;

public class AccessibilityTests
{
    [Fact]
    public void HebrewReordersNumbersStayReadableAndArabicShapesWithIcu()
    {
        var hebrew = Bidi.Visual("אבג 123", Direction.RightToLeft);
        if (!Bidi.Available) { Assert.Equal("אבג 123", hebrew); return; }
        Assert.Equal("123 גבא", hebrew);
        Assert.Contains(Bidi.Visual("مسرح 123"), c => c >= '\ufe70' && c <= '\ufeff');
        Assert.DoesNotContain('\u202e', Bidi.Visual("abc\u202ex"));
    }

    [Fact]
    public void LabelsAndWidthOverridesPreserveContinuationAndNeverAnnouncePassword()
    {
        Assert.Equal(2, DisplayText.Width("🇯🇵"));
        Assert.Equal(2, DisplayText.Width("7\u20e3"));
        var input = TextInput.Password("key").Label("Passcode");
        var app = StageTest.Create(f => f.Center(input)).WithTheme(Themes.HighContrast);
        app.Type("private");
        var description = app.Stage.Input.LinearText();
        Assert.Contains("Passcode", description);
        Assert.DoesNotContain("private", description);
        Assert.True(app.Stage.Input.Sensitive);
        var c = new Canvas(8, 1) { WidthPolicy = s => s == "Ω" ? 2 : DisplayText.GraphemeWidth(s) };
        c.Text(0, 0, "Ωa", Rgb.White);
        Assert.True(c[1, 0].IsContinuation);
        Assert.Equal('a', c[2, 0].Glyph);
    }
}
