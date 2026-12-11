using System.Net;
using System.Text.Json;
using Application.Services;
using Moq;
using StackExchange.Redis;

namespace Basebe.Tests.Services;

public class RedisServiceTests
{
    private static readonly string[] AbValues = { "a", "b" };
    private static readonly HashEntry[] HashEntries = { new("a", "b") };

    private readonly Mock<IDatabase> _db = new();
    private readonly Mock<IConnectionMultiplexer> _multiplexer = new();
    private readonly RedisService _sut;

    public RedisServiceTests()
    {
        _multiplexer
            .Setup(m => m.GetDatabase(It.IsAny<int>(), It.IsAny<object>()))
            .Returns(_db.Object);
        _sut = new RedisService(_multiplexer.Object);
    }

    [Fact]
    public async Task SetAsync_DelegatesToRedis()
    {
        _db.Setup(d => d.StringSetAsync(It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<TimeSpan?>(), It.IsAny<When>()))
            .ReturnsAsync(true);

        Assert.True(await _sut.SetAsync("k", "v"));
    }

    [Fact]
    public async Task SetAsync_RedisFailure_ReturnsFalse()
    {
        _db.Setup(d => d.StringSetAsync(It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<TimeSpan?>(), It.IsAny<When>()))
            .ThrowsAsync(new RedisConnectionException(ConnectionFailureType.UnableToConnect, CommandFlags.None, "boom"));

        Assert.False(await _sut.SetAsync("k", "v"));
    }

    [Fact]
    public async Task GetAsync_ReturnsValue_OrNull()
    {
        _db.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisValue)"value");
        Assert.Equal("value", await _sut.GetAsync("k"));

        _db.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(RedisValue.Null);
        Assert.Null(await _sut.GetAsync("k"));
    }

    [Fact]
    public async Task DeleteAsync_EmptyKeys_ReturnsFalse()
    {
        Assert.False(await _sut.DeleteAsync());
    }

    [Fact]
    public async Task DeleteAsync_SingleKey_UsesSingleDelete()
    {
        _db.Setup(d => d.KeyDeleteAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(true);

        Assert.True(await _sut.DeleteAsync("k"));
    }

    [Fact]
    public async Task DeleteAsync_MultipleKeys_UsesBatchDelete()
    {
        _db.Setup(d => d.KeyDeleteAsync(It.IsAny<RedisKey[]>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(2L);

        Assert.True(await _sut.DeleteAsync("a", "b"));
    }

    [Fact]
    public async Task ExistsAndTtl_DelegateToRedis()
    {
        _db.Setup(d => d.KeyExistsAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(true);
        _db.Setup(d => d.KeyTimeToLiveAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(TimeSpan.FromMinutes(1));

        Assert.True(await _sut.ExistsAsync("k"));
        Assert.Equal(TimeSpan.FromMinutes(1), await _sut.GetTtlAsync("k"));
    }

    [Fact]
    public async Task SetJsonAsync_NullData_ReturnsFalse_WithoutCallingRedis()
    {
        Assert.False(await _sut.SetJsonAsync<TestPayload>("k", null!));
        _db.Verify(d => d.StringSetAsync(
            It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<TimeSpan?>(), It.IsAny<When>()), Times.Never);
    }

    [Fact]
    public async Task SetJsonAsync_SerializesData()
    {
        _db.Setup(d => d.StringSetAsync(It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<TimeSpan?>(), It.IsAny<When>()))
            .ReturnsAsync(true);

        Assert.True(await _sut.SetJsonAsync("k", new TestPayload { A = 1 }));
    }

    [Fact]
    public async Task GetJsonAsync_NoValue_ReturnsDefault()
    {
        _db.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(RedisValue.Null);

        Assert.Null(await _sut.GetJsonAsync<TestPayload>("k"));
    }

    [Fact]
    public async Task GetJsonAsync_DeserializesValue()
    {
        _db.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisValue)"{\"a\":7}");

        var result = await _sut.GetJsonAsync<TestPayload>("k");

        Assert.NotNull(result);
        Assert.Equal(7, result!.A);
    }

    [Fact]
    public async Task GetJsonAsync_CorruptJson_DeletesKeyAndReturnsDefault()
    {
        _db.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisValue)"not-json");
        _db.Setup(d => d.KeyDeleteAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(true);

        Assert.Null(await _sut.GetJsonAsync<TestPayload>("k"));
        _db.Verify(d => d.KeyDeleteAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()), Times.Once);
    }

    [Fact]
    public async Task GetOrSetAsync_CacheHit_ReturnsCachedWithoutCallingFetch()
    {
        _db.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisValue)JsonSerializer.Serialize("cached"));
        var fetched = false;

        var result = await _sut.GetOrSetAsync("k", () =>
        {
            fetched = true;
            return Task.FromResult("fresh");
        });

        Assert.Equal("cached", result);
        Assert.False(fetched);
    }

    [Fact]
    public async Task GetOrSetAsync_CacheMiss_FetchesAndCaches()
    {
        _db.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(RedisValue.Null);
        _db.Setup(d => d.StringSetAsync(It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<TimeSpan?>(), It.IsAny<When>()))
            .ReturnsAsync(true);

        var result = await _sut.GetOrSetAsync("k", () => Task.FromResult("fresh"));

        Assert.Equal("fresh", result);
        _db.Verify(d => d.StringSetAsync(
            It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<TimeSpan?>(), It.IsAny<When>()), Times.Once);
    }

    [Fact]
    public async Task GetOrSetAsync_FetchReturnsNull_DoesNotCache()
    {
        _db.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(RedisValue.Null);

        var result = await _sut.GetOrSetAsync<string?>("k", () => Task.FromResult<string?>(null));

        Assert.Null(result);
        _db.Verify(d => d.StringSetAsync(
            It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<TimeSpan?>(), It.IsAny<When>()), Times.Never);
    }

    [Fact]
    public async Task IncrementAsync_ReturnsScriptResult()
    {
        _db.Setup(d => d.ScriptEvaluateAsync(
                It.IsAny<string>(), It.IsAny<RedisKey[]>(), It.IsAny<RedisValue[]>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(RedisResult.Create((RedisValue)5L, ResultType.Integer));

        Assert.Equal(5L, await _sut.IncrementAsync("k", 2, TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public async Task IncrementAsync_RedisFailure_ReturnsZero()
    {
        _db.Setup(d => d.ScriptEvaluateAsync(
                It.IsAny<string>(), It.IsAny<RedisKey[]>(), It.IsAny<RedisValue[]>(), It.IsAny<CommandFlags>()))
            .ThrowsAsync(new RedisConnectionException(ConnectionFailureType.UnableToConnect, CommandFlags.None, "boom"));

        Assert.Equal(0L, await _sut.IncrementAsync("k"));
    }

    [Fact]
    public async Task SetHashAsync_NullOrEmpty_DoesNothing()
    {
        await _sut.SetHashAsync("h", null!);
        await _sut.SetHashAsync("h", new Dictionary<string, string>());

        _db.Verify(d => d.HashSetAsync(It.IsAny<RedisKey>(), It.IsAny<HashEntry[]>(), It.IsAny<CommandFlags>()), Times.Never);
    }

    [Fact]
    public async Task SetHashAsync_WithTtl_WritesHashAndExpiresKey()
    {
        _db.Setup(d => d.HashSetAsync(It.IsAny<RedisKey>(), It.IsAny<HashEntry[]>(), It.IsAny<CommandFlags>()))
            .Returns(Task.CompletedTask);
        _db.Setup(d => d.KeyExpireAsync(It.IsAny<RedisKey>(), It.IsAny<TimeSpan?>(), It.IsAny<ExpireWhen>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(true);

        await _sut.SetHashAsync("h", new Dictionary<string, string> { ["a"] = "b" }, TimeSpan.FromMinutes(1));

        _db.Verify(d => d.HashSetAsync(It.IsAny<RedisKey>(), It.IsAny<HashEntry[]>(), It.IsAny<CommandFlags>()), Times.Once);
        _db.Verify(d => d.KeyExpireAsync(It.IsAny<RedisKey>(), It.IsAny<TimeSpan?>(), It.IsAny<ExpireWhen>(), It.IsAny<CommandFlags>()), Times.Once);
    }

    [Fact]
    public async Task SetHashAsync_RedisFailure_DoesNotExpire()
    {
        _db.Setup(d => d.HashSetAsync(It.IsAny<RedisKey>(), It.IsAny<HashEntry[]>(), It.IsAny<CommandFlags>()))
            .ThrowsAsync(new RedisConnectionException(ConnectionFailureType.UnableToConnect, CommandFlags.None, "boom"));

        await _sut.SetHashAsync("h", new Dictionary<string, string> { ["a"] = "b" }, TimeSpan.FromMinutes(1));

        _db.Verify(d => d.KeyExpireAsync(It.IsAny<RedisKey>(), It.IsAny<TimeSpan?>(), It.IsAny<ExpireWhen>(), It.IsAny<CommandFlags>()), Times.Never);
    }

    [Fact]
    public async Task GetHashAsync_ReturnsDictionary()
    {
        _db.Setup(d => d.HashGetAllAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(HashEntries);

        var result = await _sut.GetHashAsync("h");

        Assert.Equal("b", result["a"]);
    }

    [Fact]
    public async Task QueueOperations_DelegateToRedis()
    {
        _db.Setup(d => d.ListRightPushAsync(It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<When>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(1L);
        _db.Setup(d => d.ListLeftPopAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisValue)"v");

        Assert.Equal(1L, await _sut.PushQueueAsync("q", "v"));
        Assert.Equal("v", await _sut.PopQueueAsync("q"));
    }

    [Fact]
    public async Task PopQueueAsync_Empty_ReturnsNull()
    {
        _db.Setup(d => d.ListLeftPopAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(RedisValue.Null);

        Assert.Null(await _sut.PopQueueAsync("q"));
    }

    [Fact]
    public async Task SetOperations_DelegateToRedis()
    {
        _db.Setup(d => d.SetAddAsync(It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(true);
        _db.Setup(d => d.SetMembersAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(new RedisValue[] { "a", "b" });

        Assert.True(await _sut.AddToSetAsync("s", "v"));
        Assert.Equal(AbValues, await _sut.GetSetAsync("s"));
    }

    [Fact]
    public async Task GetKeyTypeAsync_ReturnsTypeName()
    {
        _db.Setup(d => d.KeyTypeAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(RedisType.String);

        Assert.Equal("String", await _sut.GetKeyTypeAsync("k"));
    }

    [Fact]
    public async Task GetKeysAsync_YieldsKeysFromPrimaryServersOnly()
    {
        var primaryEndpoint = new DnsEndPoint("primary", 6379);
        var replicaEndpoint = new DnsEndPoint("replica", 6379);
        var offlineEndpoint = new DnsEndPoint("offline", 6379);

        var primary = new Mock<IServer>();
        primary.SetupGet(s => s.IsConnected).Returns(true);
        primary.SetupGet(s => s.IsReplica).Returns(false);
        primary.Setup(s => s.KeysAsync(
                It.IsAny<int>(), It.IsAny<RedisValue>(), It.IsAny<int>(),
                It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CommandFlags>()))
            .Returns(ToAsyncEnumerable((RedisKey)"a", (RedisKey)"b"));

        var replica = new Mock<IServer>();
        replica.SetupGet(s => s.IsConnected).Returns(true);
        replica.SetupGet(s => s.IsReplica).Returns(true);

        var offline = new Mock<IServer>();
        offline.SetupGet(s => s.IsConnected).Returns(false);

        _multiplexer.Setup(m => m.GetEndPoints(It.IsAny<bool>()))
            .Returns(new EndPoint[] { primaryEndpoint, replicaEndpoint, offlineEndpoint });
        _multiplexer.Setup(m => m.GetServer(primaryEndpoint, It.IsAny<object>())).Returns(primary.Object);
        _multiplexer.Setup(m => m.GetServer(replicaEndpoint, It.IsAny<object>())).Returns(replica.Object);
        _multiplexer.Setup(m => m.GetServer(offlineEndpoint, It.IsAny<object>())).Returns(offline.Object);

        var keys = new List<string>();
        await foreach (var key in _sut.GetKeysAsync())
            keys.Add(key);

        Assert.Equal(AbValues, keys);
    }

    private static async IAsyncEnumerable<RedisKey> ToAsyncEnumerable(params RedisKey[] keys)
    {
        foreach (var key in keys)
        {
            await Task.Yield();
            yield return key;
        }
    }

    private sealed class TestPayload
    {
        public int A { get; set; }
    }
}
