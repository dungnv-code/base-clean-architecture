using Application.Services;

namespace Basebe.Tests.Services;

public class NullRedisServiceTests
{
    private readonly NullRedisService _sut = new();

    [Fact]
    public async Task CacheOperations_AreNoOps()
    {
        Assert.False(await _sut.SetAsync("k", "v"));
        Assert.Null(await _sut.GetAsync("k"));
        Assert.False(await _sut.DeleteAsync("k"));
        Assert.False(await _sut.ExistsAsync("k"));
        Assert.Null(await _sut.GetTtlAsync("k"));
        Assert.False(await _sut.SetJsonAsync("k", new { A = 1 }));
        Assert.Null(await _sut.GetJsonAsync<object>("k"));
        Assert.Equal(0L, await _sut.IncrementAsync("k"));
        Assert.Equal("none", await _sut.GetKeyTypeAsync("k"));
    }

    [Fact]
    public async Task CollectionOperations_ReturnEmpty()
    {
        await _sut.SetHashAsync("h", new Dictionary<string, string> { ["a"] = "b" });
        Assert.Empty(await _sut.GetHashAsync("h"));

        Assert.False(await _sut.AddToSetAsync("s", "v"));
        Assert.Empty(await _sut.GetSetAsync("s"));
    }

    [Fact]
    public async Task GetOrSetAsync_InvokesFetchDelegate()
    {
        var invoked = false;
        var value = await _sut.GetOrSetAsync("k", () =>
        {
            invoked = true;
            return Task.FromResult("result");
        });

        Assert.True(invoked);
        Assert.Equal("result", value);
    }

    [Fact]
    public async Task QueueOperations_ThrowBecauseNotConfigured()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.PushQueueAsync("q", "v"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.PopQueueAsync("q"));
    }

    [Fact]
    public async Task GetKeysAsync_YieldsNothing()
    {
        var keys = new List<string>();
        await foreach (var key in _sut.GetKeysAsync())
            keys.Add(key);

        Assert.Empty(keys);
    }
}
