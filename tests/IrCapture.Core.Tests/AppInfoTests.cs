using IrCapture.Core;

namespace IrCapture.Core.Tests;

public class AppInfoTests
{
    [Theory]
    [InlineData("1.2.3", "1.2.3", "")]
    [InlineData("1.3.0-beta.1", "1.3.0-beta.1", "")]
    [InlineData("1.2.3+0123456789abcdef", "1.2.3", "0123456")]
    [InlineData("1.2.3+abc", "1.2.3", "abc")]
    [InlineData("0.0.0-dev+5e2d9fa", "0.0.0-dev", "5e2d9fa")]
    [InlineData("1.2.3+", "1.2.3", "")]
    [InlineData("", "0.0.0-dev", "")]
    [InlineData(null, "0.0.0-dev", "")]
    public void Split_separates_the_version_from_the_commit(string? raw, string version, string revision)
    {
        var parts = AppInfo.Split(raw);

        Assert.Equal(version, parts.Version);
        Assert.Equal(revision, parts.Revision);
    }

    [Fact]
    public void Title_is_the_name_and_version()
    {
        Assert.Equal($"IrCapture {AppInfo.Version}", AppInfo.Title);
    }

    [Fact]
    public void The_version_never_carries_the_commit()
    {
        Assert.DoesNotContain("+", AppInfo.Version);
    }

    [Fact]
    public void The_long_form_starts_with_the_version()
    {
        Assert.StartsWith(AppInfo.Version, AppInfo.VersionWithRevision);
    }
}
