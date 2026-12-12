using Kestrel.Core;

namespace Kestrel.Tests;

/// <summary>The palette in App.ApplyPalette must pass WCAG 2.2 AA on Fluent's surfaces.</summary>
public class PaletteTests
{
    const uint LightSurface = 0xF3F3F3, LightCard = 0xFFFFFF, DarkSurface = 0x202020, DarkCard = 0x2B2B2B;

    [Theory]
    [InlineData(0x9A5B0Bu)] // accent / caution
    [InlineData(0x0F7B45u)] // success
    [InlineData(0xC42B1Cu)] // critical
    [InlineData(0x005FB8u)] // info
    public void Light_status_colours_are_readable_as_text(uint c)
    {
        Assert.True(Contrast.Ratio(c, LightSurface) >= 4.5);
        Assert.True(Contrast.Ratio(c, LightCard) >= 4.5);
    }

    [Theory]
    [InlineData(0xF2A93Bu)]
    [InlineData(0x4CC38Au)]
    [InlineData(0xFF7A6Eu)]
    [InlineData(0x6EB6FFu)]
    public void Dark_status_colours_are_readable_as_text(uint c)
    {
        Assert.True(Contrast.Ratio(c, DarkSurface) >= 4.5);
        Assert.True(Contrast.Ratio(c, DarkCard) >= 4.5);
    }

    [Fact]
    public void Text_on_accent_buttons_is_readable()
    {
        Assert.True(Contrast.Ratio(0xFFFFFF, 0x9A5B0B) >= 4.5);
        Assert.True(Contrast.Ratio(0x1A1205, 0xF2A93B) >= 4.5);
    }

    [Fact]
    public void Ratio_matches_known_values()
    {
        Assert.Equal(21, Contrast.Ratio(0x000000, 0xFFFFFF), 1);
        Assert.Equal(1, Contrast.Ratio(0x777777, 0x777777), 3);
    }
}
