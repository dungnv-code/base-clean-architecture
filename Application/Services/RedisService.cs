using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Application.IServices;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Application.Services;

public class RedisService : IRedisService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly IDatabase _db;
    private readonly ILogger<RedisService>? _logger;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly ConcurrentDictionary<string, LockEntry> Locks = new();
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

    // INCRBY + PEXPIRE nguyên tử: chỉ đặt TTL ở lần tăng đầu tiên.
    private const string IncrementWithTtlScript = @"
local value = redis.call('INCRBY', KEYS[1], ARGV[1])
if value == tonumber(ARGV[1]) and tonumber(ARGV[2]) > 0 then
  redis.call('PEXPIRE', KEYS[1], ARGV[2])
end
return value";

    public RedisService(IConnectionMultiplexer redis, ILogger<RedisService>? logger = null)
    {
        _redis = redis;
        _db = redis.GetDatabase();
        _logger = logger;
    }

    // ---------- Keyed lock: quản lý vòng đời an toàn bằng reference counting ----------
    private sealed class LockEntry
    {
        public readonly SemaphoreSlim Semaphore = new(1, 1);
        public int RefCount;
    }

    private static LockEntry RentLock(string key)
    {
        while (true)
        {
            var entry = Locks.GetOrAdd(key, _ => new LockEntry());
            lock (entry)
            {
                entry.RefCount++;
                if (Locks.TryGetValue(key, out var current) && ReferenceEquals(current, entry))
                    return entry;

                // Entry đã bị luồng khác gỡ khi refcount về 0 -> hoàn tác và thử lại.
                entry.RefCount--;
            }
        }
    }

    private static void ReturnLock(string key, LockEntry entry)
    {
        lock (entry)
        {
            entry.RefCount--;
            if (entry.RefCount == 0)
                Locks.TryRemove(new KeyValuePair<string, LockEntry>(key, entry));
        }
    }

    // ---------- Helpers: cache lỗi không được làm vỡ nghiệp vụ ----------
    // RedisTimeoutException/RedisConnectionException đều là con của RedisException.
    private async Task<T> SafeAsync<T>(Func<Task<T>> op, T fallback, string opName)
    {
        try
        {
            return await op();
        }
        catch (Exception ex) when (ex is RedisException or ObjectDisposedException)
        {
            _logger?.LogWarning(ex, "Redis lỗi khi {Operation}, bỏ qua cache", opName);
            return fallback;
        }
    }

    private async Task<bool> SafeVoidAsync(Func<Task> op, string opName)
    {
        try
        {
            await op();
            return true;
        }
        catch (Exception ex) when (ex is RedisException or ObjectDisposedException)
        {
            _logger?.LogWarning(ex, "Redis lỗi khi {Operation}, bỏ qua cache", opName);
            return false;
        }
    }

    // ---------- String / Cache ----------
    public Task<bool> SetAsync(string key, string value, TimeSpan? ttl = null)
        => SafeAsync(() => _db.StringSetAsync(key, value, ttl, When.Always), false, nameof(SetAsync));

    public async Task<string?> GetAsync(string key)
    {
        var value = await SafeAsync(() => _db.StringGetAsync(key), RedisValue.Null, nameof(GetAsync));
        return value.HasValue ? value.ToString() : null;
    }

    public async Task<bool> DeleteAsync(params string[] keys)
    {
        if (keys is null || keys.Length == 0) return false;
        if (keys.Length == 1)
            return await SafeAsync(() => _db.KeyDeleteAsync(keys[0]), false, nameof(DeleteAsync));

        var redisKeys = Array.ConvertAll(keys, k => (RedisKey)k);
        return await SafeAsync(() => _db.KeyDeleteAsync(redisKeys), 0L, nameof(DeleteAsync)) > 0;
    }

    public Task<bool> ExistsAsync(string key)
        => SafeAsync(() => _db.KeyExistsAsync(key), false, nameof(ExistsAsync));

    public Task<TimeSpan?> GetTtlAsync(string key)
        => SafeAsync(() => _db.KeyTimeToLiveAsync(key), (TimeSpan?)null, nameof(GetTtlAsync));

    // ---------- JSON ----------
    public Task<bool> SetJsonAsync<T>(string key, T data, TimeSpan? ttl = null)
    {
        if (data is null) return Task.FromResult(false);
        return SafeAsync(
            () => _db.StringSetAsync(key, JsonSerializer.Serialize(data, JsonOptions), ttl, When.Always),
            false, nameof(SetJsonAsync));
    }

    public async Task<T?> GetJsonAsync<T>(string key)
    {
        var raw = await SafeAsync(() => _db.StringGetAsync(key), RedisValue.Null, nameof(GetJsonAsync));
        if (!raw.HasValue) return default;

        try
        {
            return JsonSerializer.Deserialize<T>(raw.ToString(), JsonOptions);
        }
        catch (JsonException ex)
        {
            // Dữ liệu cache hỏng/không đúng kiểu -> xoá để lần sau ghi lại.
            _logger?.LogWarning(ex, "Redis cache không đọc được, xoá key {Key}", key);
            await SafeAsync(() => _db.KeyDeleteAsync(key), false, "GetJsonAsync.DeleteCorrupted");
            return default;
        }
    }

    // ---------- Cache-aside ----------
    public async Task<T?> GetOrSetAsync<T>(string key, Func<Task<T>> fetch, TimeSpan? ttl = null)
    {
        var cached = await GetJsonAsync<T>(key);
        if (cached is not null) return cached;

        var entry = RentLock(key);
        var acquired = false;
        try
        {
            // Có timeout để không treo vô hạn nếu fetch chậm; nếu không lấy được lock vẫn fetch (bỏ qua cache).
            acquired = await entry.Semaphore.WaitAsync(LockTimeout);

            if (acquired)
            {
                // Double-check sau khi lấy được lock (request khác có thể đã nạp cache).
                cached = await GetJsonAsync<T>(key);
                if (cached is not null) return cached;
            }

            var data = await fetch();
            if (data is not null)
                await SetJsonAsync(key, data, ttl ?? DefaultTtl);
            return data;
        }
        finally
        {
            if (acquired)
                entry.Semaphore.Release();
            ReturnLock(key, entry);
        }
    }

    // ---------- Counter ----------
    public async Task<long> IncrementAsync(string key, long amount = 1, TimeSpan? ttl = null)
    {
        var ttlMs = ttl is null ? 0L : (long)ttl.Value.TotalMilliseconds;
        // INCRBY và PEXPIRE chạy nguyên tử trong 1 Lua script (tránh trạng thái counter không có TTL).
        return await SafeAsync(
            async () => (long)await _db.ScriptEvaluateAsync(
                IncrementWithTtlScript,
                new RedisKey[] { key },
                new RedisValue[] { amount, ttlMs }),
            0L,
            nameof(IncrementAsync));
    }

    // ---------- Hash ----------
    public async Task SetHashAsync(string key, IReadOnlyDictionary<string, string> data, TimeSpan? ttl = null)
    {
        if (data is null || data.Count == 0) return;

        var entries = new HashEntry[data.Count];
        var i = 0;
        foreach (var item in data)
            entries[i++] = new HashEntry(item.Key, item.Value);

        // Chỉ đặt TTL nếu ghi Hash thành công.
        var success = await SafeVoidAsync(() => _db.HashSetAsync(key, entries), nameof(SetHashAsync));
        if (success && ttl is not null)
            await SafeAsync(() => _db.KeyExpireAsync(key, ttl), false, "SetHashAsync.Expire");
    }

    public async Task<Dictionary<string, string>> GetHashAsync(string key)
    {
        var entries = await SafeAsync(
            () => _db.HashGetAllAsync(key), Array.Empty<HashEntry>(), nameof(GetHashAsync));
        return entries.ToDictionary(x => x.Name.ToString(), x => x.Value.ToString());
    }

    // ---------- List (queue) ----------
    // Queue là dữ liệu cần độ tin cậy cao (không phải cache) nên KHÔNG nuốt lỗi Redis.
    public Task<long> PushQueueAsync(string key, string value)
        => _db.ListRightPushAsync(key, value);

    public async Task<string?> PopQueueAsync(string key)
    {
        var value = await _db.ListLeftPopAsync(key);
        return value.HasValue ? value.ToString() : null;
    }

    // ---------- Set ----------
    public Task<bool> AddToSetAsync(string key, string value)
        => SafeAsync(() => _db.SetAddAsync(key, value), false, nameof(AddToSetAsync));

    public async Task<string[]> GetSetAsync(string key)
    {
        var members = await SafeAsync(
            () => _db.SetMembersAsync(key), Array.Empty<RedisValue>(), nameof(GetSetAsync));
        return members.Select(x => x.ToString()).ToArray();
    }

    // ---------- Debug ----------
    public async IAsyncEnumerable<string> GetKeysAsync(
        string pattern = "*",
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        // Duyệt TẤT CẢ primary (đúng cho cả Cluster), không chỉ node đầu tiên.
        foreach (var server in GetPrimaries())
        {
            await foreach (var key in ScanServerAsync(server, pattern, ct))
                yield return key;
        }
    }

    private async IAsyncEnumerable<string> ScanServerAsync(
        IServer server, string pattern, [EnumeratorCancellation] CancellationToken ct)
    {
        // SCAN chỉ dùng cho debug/admin, tránh chạy trên dataset lớn.
        var enumerator = server.KeysAsync(pattern: pattern).GetAsyncEnumerator(ct);
        try
        {
            while (true)
            {
                RedisKey key;
                try
                {
                    if (!await enumerator.MoveNextAsync()) break;
                    key = enumerator.Current;
                }
                catch (RedisException ex)
                {
                    _logger?.LogWarning(ex, "Redis lỗi khi quét key {Pattern}", pattern);
                    yield break;
                }
                yield return key.ToString();
            }
        }
        finally
        {
            await enumerator.DisposeAsync();
        }
    }

    public async Task<string> GetKeyTypeAsync(string key)
        => (await SafeAsync(() => _db.KeyTypeAsync(key), RedisType.None, nameof(GetKeyTypeAsync))).ToString();

    private IEnumerable<IServer> GetPrimaries()
    {
        foreach (var endpoint in _redis.GetEndPoints())
        {
            var server = _redis.GetServer(endpoint);
            if (server.IsConnected && !server.IsReplica)
                yield return server;
        }
    }
}
