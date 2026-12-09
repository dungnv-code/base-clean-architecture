using Application.IServices;
using Microsoft.Extensions.Logging;

namespace Application.Services;

/// <summary>
/// Fallback dùng khi chưa cấu hình Redis. Mọi thao tác cache là no-op để app vẫn chạy bình thường.
/// </summary>
public class NullRedisService : IRedisService
{
    private readonly ILogger<NullRedisService>? _logger;

    public NullRedisService(ILogger<NullRedisService>? logger = null)
    {
        _logger = logger;
    }

    // ---------- String / Cache ----------
    public Task<bool> SetAsync(string key, string value, TimeSpan? ttl = null) => Task.FromResult(false);
    public Task<string?> GetAsync(string key) => Task.FromResult<string?>(null);
    public Task<bool> DeleteAsync(params string[] keys) => Task.FromResult(false);
    public Task<bool> ExistsAsync(string key) => Task.FromResult(false);
    public Task<TimeSpan?> GetTtlAsync(string key) => Task.FromResult<TimeSpan?>(null);

    // ---------- JSON ----------
    public Task<bool> SetJsonAsync<T>(string key, T data, TimeSpan? ttl = null) => Task.FromResult(false);
    public Task<T?> GetJsonAsync<T>(string key) => Task.FromResult<T?>(default);

    // ---------- Cache-aside ----------
    public async Task<T?> GetOrSetAsync<T>(string key, Func<Task<T>> fetch, TimeSpan? ttl = null) => await fetch();

    // ---------- Counter ----------
    public Task<long> IncrementAsync(string key, long amount = 1, TimeSpan? ttl = null) => Task.FromResult(0L);

    // ---------- Hash ----------
    public Task SetHashAsync(string key, IReadOnlyDictionary<string, string> data, TimeSpan? ttl = null) => Task.CompletedTask;
    public Task<Dictionary<string, string>> GetHashAsync(string key) => Task.FromResult(new Dictionary<string, string>());

    // ---------- List (queue) ----------
    // Queue là dữ liệu cần xử lý thật -> không được âm thầm "thành công" như cache.
    public Task<long> PushQueueAsync(string key, string value)
        => throw new InvalidOperationException("Redis Queue chưa được cấu hình.");
    public Task<string?> PopQueueAsync(string key)
        => throw new InvalidOperationException("Redis Queue chưa được cấu hình.");

    // ---------- Set ----------
    public Task<bool> AddToSetAsync(string key, string value) => Task.FromResult(false);
    public Task<string[]> GetSetAsync(string key) => Task.FromResult(Array.Empty<string>());

    // ---------- Debug ----------
    public async IAsyncEnumerable<string> GetKeysAsync(string pattern = "*", [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        await Task.CompletedTask;
        yield break;
    }

    public Task<string> GetKeyTypeAsync(string key) => Task.FromResult("none");
}
