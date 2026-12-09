namespace Application.IServices;

public interface IRedisService
{
    // String / Cache
    Task<bool> SetAsync(string key, string value, TimeSpan? ttl = null);
    Task<string?> GetAsync(string key);
    Task<bool> DeleteAsync(params string[] keys);
    Task<bool> ExistsAsync(string key);
    Task<TimeSpan?> GetTtlAsync(string key);

    // JSON (object)
    Task<bool> SetJsonAsync<T>(string key, T data, TimeSpan? ttl = null);
    Task<T?> GetJsonAsync<T>(string key);

    // Cache-aside
    Task<T?> GetOrSetAsync<T>(string key, Func<Task<T>> fetch, TimeSpan? ttl = null);

    // Counter
    Task<long> IncrementAsync(string key, long amount = 1, TimeSpan? ttl = null);

    // Hash
    Task SetHashAsync(string key, IReadOnlyDictionary<string, string> data, TimeSpan? ttl = null);
    Task<Dictionary<string, string>> GetHashAsync(string key);

    // List (queue)
    Task<long> PushQueueAsync(string key, string value);
    Task<string?> PopQueueAsync(string key);

    // Set
    Task<bool> AddToSetAsync(string key, string value);
    Task<string[]> GetSetAsync(string key);

    // Debug / quản trị
    IAsyncEnumerable<string> GetKeysAsync(string pattern = "*", CancellationToken ct = default);
    Task<string> GetKeyTypeAsync(string key);
}
