using IrCapture.Core.Model;

namespace IrCapture.Core.Tests;

public class DeviceIdRulesTests
{
    [Theory]
    [InlineData("Onkyo RC-709M", "onkyo_rc_709m")]
    [InlineData("  sceptre_tv ", "sceptre_tv")]
    [InlineData("123 TV", "d_123_tv")]
    [InlineData("A&B", "a_b")]
    [InlineData("__x__", "x")]
    public void Cleans_text_into_a_valid_identifier(string input, string expected)
    {
        Assert.Equal(expected, DeviceIdRules.Clean(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("---")]
    public void Returns_null_when_nothing_usable_is_left(string? input)
    {
        Assert.Null(DeviceIdRules.Clean(input));
    }
}
