using PomodoroGlass.Core.IPC;
using PomodoroGlass.Core.Validation;
using PomodoroGlass.Service;

namespace PomodoroGlass.Tests;

public class ValidatorAndHostsTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", "youtube.com")]
    [InlineData("  HTTP://Reddit.COM/r/programming/ ", "reddit.com")]
    [InlineData("twitter.com.", "twitter.com")]
    [InlineData("sub.domain.example.org", "sub.domain.example.org")]
    public void Normalize_ValidInputs_ReturnsCleanDomain(string raw, string expected)
    {
        Assert.Equal(expected, DomainValidator.Normalize(raw));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("localhost")]
    [InlineData("mybox.local")]
    [InlineData("127.0.0.1")]
    [InlineData("192.168.1.1")]
    [InlineData("evil.com; rm -rf /")]
    [InlineData("bad\ndomain.com")]
    public void Normalize_InvalidInputs_ReturnsNull(string raw)
    {
        Assert.Null(DomainValidator.Normalize(raw));
    }

    [Fact]
    public void ExpandedHosts_IncludesWwwAndCompanions()
    {
        IReadOnlyList<string> expanded = DomainExpander.ExpandedHosts(["youtube.com"]);

        Assert.Contains("youtube.com", expanded);
        Assert.Contains("www.youtube.com", expanded);
        Assert.Contains("m.youtube.com", expanded);
        Assert.Contains("youtu.be", expanded);
    }

    [Fact]
    public void KnownCidrs_ReturnsMetaCidrs_OnlyForMetaDomains()
    {
        Assert.NotEmpty(DomainExpander.KnownCidrs(["facebook.com"]));
        Assert.NotEmpty(DomainExpander.KnownCidrs(["instagram.com"]));
        Assert.Empty(DomainExpander.KnownCidrs(["youtube.com", "reddit.com"]));
    }

    [Fact]
    public void BuildUpdatedHostsContent_AddsAndClearsBlockCleanly()
    {
        string initial = "127.0.0.1 localhost\r\n::1 localhost\r\n";

        string withBlock = HostsFileEditor.BuildUpdatedHostsContent(initial, ["youtube.com", "www.youtube.com"]);
        Assert.Contains(BlockerConstants.BeginMarker, withBlock);
        Assert.Contains("127.0.0.1 youtube.com", withBlock);
        Assert.Contains("::1 youtube.com", withBlock);
        Assert.Contains("127.0.0.1 www.youtube.com", withBlock);
        Assert.Contains(BlockerConstants.EndMarker, withBlock);
        Assert.Contains("127.0.0.1 localhost", withBlock);

        string cleared = HostsFileEditor.BuildUpdatedHostsContent(withBlock, []);
        Assert.DoesNotContain(BlockerConstants.BeginMarker, cleared);
        Assert.DoesNotContain("youtube.com", cleared);
        Assert.Equal(initial, cleared);
    }
}
