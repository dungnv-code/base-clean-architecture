using System.Collections.Concurrent;
using System.Text.Json;
using Application.IServices;

namespace Basebe.Tests.Fakes;

/// <summary>
/// In-memory implementation of <see cref="IRedisService"/> for unit tests.
/// Mirrors the semantics needed by the services under test (cache, counter, hash, queue).
/// </summary>
public sealed class FakeRedisService : IRedisService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ConcurrentDictionary<string, string> _strings = new();
    private readonly ConcurrentDictionary<string, string> _json = new();
    private readonly ConcurrentDictionary<string, long> _counters = new();
    private readonly ConcurrentDictionary<string, Dictionary<string, string>> _hashes = new();
    private readonly ConcurrentDictionary<string, ConcurrentQueue<string>> _queues = new();
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> _sets = new();

    public IReadOnlyDictionary<string, string> RawStrings => _strings;

    public Task<bool> SetAsync(string key, string value, TimeSpan? ttl = null)
    {
        _strings[key] = value;
        return Task.FromResult(true);
    }

    public Task<string?> GetAsync(string key)
        => Task.FromResult(_strings.TryGetValue(key, out var v) ? v : null);

    public Task<bool> DeleteAsync(params string[] keys)
    {
        var removed = false;
        foreach (var key in keys)
        {
            removed |= _strings.TryRemove(key, out _);
            removed |= _json.TryRemove(key, out _);
            removed |= _counters.TryRemove(key, out _);
            removed |= _hashes.TryRemove(key, out _);
            removed |= _queues.TryRemove(key, out _);
            removed |= _sets.TryRemove(key, out _);
        }

        return Task.FromResult(removed);
    }

    public Task<bool> ExistsAsync(string key)
        => Task.FromResult(_strings.ContainsKey(key) || _json.ContainsKey(key) || _counters.ContainsKey(key));

    public Task<TimeSpan?> GetTtlAsync(string key) => Task.FromResult<TimeSpan?>(null);

    public Task<bool> SetJsonAsync<T>(string key, T data, TimeSpan? ttl = null)
    {
        if (data is null) return Task.FromResult(false);
        _json[key] = JsonSerializer.Serialize(data, JsonOptions);
        return Task.FromResult(true);
    }

    public Task<T?> GetJsonAsync<T>(string key)
    {
        if (!_json.TryGetValue(key, out var raw)) return Task.FromResult<T?>(default);
        return Task.FromResult(JsonSerializer.Deserialize<T>(raw, JsonOptions));
    }

    public async Task<T?> GetOrSetAsync<T>(string key, Func<Task<T>> fetch, TimeSpan? ttl = null)
    {
        if (_json.TryGetValue(key, out var raw))
            return JsonSerializer.Deserialize<T>(raw, JsonOptions);

        var data = await fetch();
        if (data is not null)
            await SetJsonAsync(key, data, ttl);
        return data;
    }

    public Task<long> IncrementAsync(string key, long amount = 1, TimeSpan? ttl = null)
        => Task.FromResult(_counters.AddOrUpdate(key, amount, (_, current) => current + amount));

    public Task SetHashAsync(string key, IReadOnlyDictionary<string, string> data, TimeSpan? ttl = null)
    {
        var hash = _hashes.GetOrAdd(key, _ => new Dictionary<string, string>());
        foreach (var pair in data)
            hash[pair.Key] = pair.Value;
        return Task.CompletedTask;
    }

    public Task<Dictionary<string, string>> GetHashAsync(string key)
        => Task.FromResult(_hashes.TryGetValue(key, out var hash)
            ? new Dictionary<string, string>(hash)
            : new Dictionary<string, string>());

    public Task<long> PushQueueAsync(string key, string value)
    {
        var queue = _queues.GetOrAdd(key, _ => new ConcurrentQueue<string>());
        queue.Enqueue(value);
        return Task.FromResult((long)queue.Count);
    }

    public Task<string?> PopQueueAsync(string key)
    {
        if (_queues.TryGetValue(key, out var queue) && queue.TryDequeue(out var value))
            return Task.FromResult<string?>(value);
        return Task.FromResult<string?>(null);
    }

    public Task<bool> AddToSetAsync(string key, string value)
    {
        var set = _sets.GetOrAdd(key, _ => new ConcurrentDictionary<string, byte>());
        return Task.FromResult(set.TryAdd(value, 0));
    }

    public Task<string[]> GetSetAsync(string key)
        => Task.FromResult(_sets.TryGetValue(key, out var set) ? set.Keys.ToArray() : Array.Empty<string>());

    public async IAsyncEnumerable<string> GetKeysAsync(
        string pattern = "*",
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        await Task.CompletedTask;
        foreach (var key in _strings.Keys.Concat(_json.Keys).Concat(_counters.Keys).Distinct())
        {
            if (pattern is "*" or "" || key.Contains(pattern.Trim('*'), StringComparison.Ordinal))
                yield return key;
        }
    }

    public Task<string> GetKeyTypeAsync(string key) => Task.FromResult("string");
}
