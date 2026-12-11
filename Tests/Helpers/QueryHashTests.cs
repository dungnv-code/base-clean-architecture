using Application.Helpers;

namespace Basebe.Tests.Helpers;

public class QueryHashTests
{
    private sealed class SampleQuery
    {
        public string? Keyword { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public List<string> Tags { get; set; } = new();
        [CacheKeyIgnore] public int Total { get; set; }
    }

    [Fact]
    public void Create_Null_ReturnsNullLiteral()
    {
        Assert.Equal("null", QueryHash.Create<SampleQuery>(null!));
    }

    [Fact]
    public void Create_SameValues_ProducesSameHash()
    {
        var a = new SampleQuery { Keyword = "abc", Page = 1, PageSize = 10 };
        var b = new SampleQuery { Keyword = "abc", Page = 1, PageSize = 10 };

        Assert.Equal(QueryHash.Create(a), QueryHash.Create(b));
    }

    [Fact]
    public void Create_DifferentValues_ProducesDifferentHash()
    {
        var a = new SampleQuery { Keyword = "abc" };
        var b = new SampleQuery { Keyword = "xyz" };

        Assert.NotEqual(QueryHash.Create(a), QueryHash.Create(b));
    }

    [Fact]
    public void Create_TrimsStringValues()
    {
        var padded = new SampleQuery { Keyword = "  abc  " };
        var trimmed = new SampleQuery { Keyword = "abc" };

        Assert.Equal(QueryHash.Create(padded), QueryHash.Create(trimmed));
    }

    [Fact]
    public void Create_IgnoresCacheKeyIgnoreProperties()
    {
        var a = new SampleQuery { Keyword = "abc", Total = 1 };
        var b = new SampleQuery { Keyword = "abc", Total = 999 };

        Assert.Equal(QueryHash.Create(a), QueryHash.Create(b));
    }

    [Fact]
    public void Create_ListOrderDoesNotMatter()
    {
        var a = new SampleQuery { Tags = new List<string> { "x", "y", "z" } };
        var b = new SampleQuery { Tags = new List<string> { "z", "x", "y" } };

        Assert.Equal(QueryHash.Create(a), QueryHash.Create(b));
    }
}
