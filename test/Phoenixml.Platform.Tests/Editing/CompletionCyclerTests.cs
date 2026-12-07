using Phoenixml.Platform.Editing;
using Xunit;

namespace Phoenixml.Platform.Tests.Editing;

public class CompletionCyclerTests
{
    private static readonly string[] s_names = ["title", "total", "author", "Tag"];

    [Fact]
    public void FirstTabPicksFirstMatchAndLaterTabsCycleWithWrap()
    {
        var first = CompletionCycler.Next(s_names, "t", "t", backwards: false);
        var second = CompletionCycler.Next(s_names, "t", first!, backwards: false);
        var third = CompletionCycler.Next(s_names, "t", second!, backwards: false);
        var wrapped = CompletionCycler.Next(s_names, "t", third!, backwards: false);

        Assert.Equal("title", first);
        Assert.Equal("total", second);
        Assert.Equal("Tag", third);
        Assert.Equal("title", wrapped);
    }

    [Fact]
    public void ShiftTabGoesBackwardsFromTheEnd()
    {
        Assert.Equal("Tag", CompletionCycler.Next(s_names, "t", "t", backwards: true));
        Assert.Equal("Tag", CompletionCycler.Next(s_names, "t", "title", backwards: true));
    }

    [Fact]
    public void NoMatchReturnsNull()
    {
        Assert.Null(CompletionCycler.Next(s_names, "zz", "zz", backwards: false));
    }

    [Fact]
    public void EmptySeedCyclesEverything()
    {
        Assert.Equal("title", CompletionCycler.Next(s_names, "", "", backwards: false));
    }

    [Fact]
    public void RingListsTheSeedMatchesInOrder()
    {
        var ring = CompletionCycler.Ring(s_names, "t");
        Assert.Equal(CompletionCycler.Next(s_names, "t", "t", backwards: false), ring[0]);
        Assert.All(ring, c => Assert.StartsWith("t", c, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(CompletionCycler.Ring(s_names, "zz"));
    }
}
