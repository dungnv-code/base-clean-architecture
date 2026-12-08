using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Application.Services;

public class RedisService : IRedisService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly IDatabase _db;
    private readonly ILogger<RedisService>? _logger;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    // Khóa in-process chống cache stampede (nhiều request cùng miss 1 key).
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();
    public RedisService(IConnectionMultiplexer redis, ILogger<RedisService>? logger = null)
    {
        _redis = redis;
        _db = redis.GetDatabase();
        _logger = logger;
    }

    // ---------- String / Cache ----------
    public Task<bool> SetAsync(string key, string value, TimeSpan? ttl = null)
        => _db.StringSetAsync(key, value, ttl, When.Always);

    public async Task<string?> GetAsync(string key)
    {
        var value = await _db.StringGetAsync(key);
        return value.HasValue ? value.ToString() : null;
    }

    public Task<bool> DeleteAsync(params string[] keys)
    {
        if (keys is null || keys.Length == 0) return Task.FromResult(false);
        if (keys.Length == 1) return _db.KeyDeleteAsync(keys[0]);

        var redisKeys = Array.ConvertAll(keys, k => (RedisKey)k);
        return DeleteManyAsync(redisKeys);
    }

    private async Task<bool> DeleteManyAsync(RedisKey[] keys)
        => await _db.KeyDeleteAsync(keys) > 0;

    public Task<bool> ExistsAsync(string key) => _db.KeyExistsAsync(key);

    public Task<TimeSpan?> GetTtlAsync(string key) => _db.KeyTimeToLiveAsync(key);

    // ---------- JSON ----------
    public Task<bool> SetJsonAsync<T>(string key, T data, TimeSpan? ttl = null)
    {
        if (data is null) return Task.FromResult(false);
        return _db.StringSetAsync(key, JsonSerializer.Serialize(data, JsonOptions), ttl, When.Always);
    }

    public async Task<T?> GetJsonAsync<T>(string key)
    {
        var raw = await _db.StringGetAsync(key);
        if (!raw.HasValue) return default;

        try
        {
            return JsonSerializer.Deserialize<T>(raw.ToString(), JsonOptions);
        }
        catch (JsonException ex)
        {
            // Dữ liệu cache hỏng/không đúng kiểu -> xoá để lần sau ghi lại.
            _logger?.LogWarning(ex, "Redis cache không đọc được, xoá key {Key}", key);
            await _db.KeyDeleteAsync(key);
            return default;
        }
    }

    // ---------- Cache-aside ----------
    public async Task<T?> GetOrSetAsync<T>(string key, Func<Task<T>> fetch, TimeSpan? ttl = null)
    {
        var cached = await GetJsonAsync<T>(key);
        if (cached is not null) return cached;

        var semaphore = Locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync();
        try
        {
            // Double-check sau khi lấy được lock (request khác có thể đã nạp cache).
            cached = await GetJsonAsync<T>(key);
            if (cached is not null) return cached;

            var data = await fetch();
            if (data is not null)
                await SetJsonAsync(key, data, ttl ?? TimeSpan.FromMinutes(5));
            return data;
        }
        finally
        {
            semaphore.Release();
            if (semaphore.CurrentCount == 1)
                Locks.TryRemove(key, out _);
        }
    }

    // ---------- Counter ----------
    public async Task<long> IncrementAsync(string key, long amount = 1, TimeSpan? ttl = null)
    {
        var value = await _db.StringIncrementAsync(key, amount);
        // Chỉ đặt TTL ở lần tăng đầu tiên để không reset hạn mỗi lần gọi.
        if (ttl is not null && value == amount)
            await _db.KeyExpireAsync(key, ttl);
        return value;
    }

    // ---------- Hash ----------
    public async Task SetHashAsync(string key, IReadOnlyDictionary<string, string> data, TimeSpan? ttl = null)
    {
        if (data is null || data.Count == 0) return;

        var entries = new HashEntry[data.Count];
        var i = 0;
        foreach (var item in data)
            entries[i++] = new HashEntry(item.Key, item.Value);

        await _db.HashSetAsync(key, entries);
        if (ttl is not null)
            await _db.KeyExpireAsync(key, ttl);
    }

    public async Task<Dictionary<string, string>> GetHashAsync(string key)
    {
        var entries = await _db.HashGetAllAsync(key);
        return entries.ToDictionary(x => x.Name.ToString(), x => x.Value.ToString());
    }

    // ---------- List (queue) ----------
    public Task<long> PushQueueAsync(string key, string value)
        => _db.ListRightPushAsync(key, value);

    public async Task<string?> PopQueueAsync(string key)
    {
        var value = await _db.ListLeftPopAsync(key);
        return value.HasValue ? value.ToString() : null;
    }

    // ---------- Set ----------
    public Task<bool> AddToSetAsync(string key, string value)
        => _db.SetAddAsync(key, value);

    public async Task<string[]> GetSetAsync(string key)
    {
        var members = await _db.SetMembersAsync(key);
        return members.Select(x => x.ToString()).ToArray();
    }

    // ---------- Debug ----------
    public async IAsyncEnumerable<string> GetKeysAsync(
        string pattern = "*",
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var server = GetServer();
        if (server is null) yield break;

        await foreach (var key in server.KeysAsync(pattern: pattern).WithCancellation(ct))
            yield return key.ToString();
    }

    public async Task<string> GetKeyTypeAsync(string key)
        => (await _db.KeyTypeAsync(key)).ToString();

    private IServer? GetServer()
    {
        foreach (var endpoint in _redis.GetEndPoints())
        {
            var server = _redis.GetServer(endpoint);
            if (server.IsConnected && !server.IsReplica)
                return server;
        }
        return null;
    }
}
