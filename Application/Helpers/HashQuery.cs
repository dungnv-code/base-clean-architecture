using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Application.Helpers;

[AttributeUsage(AttributeTargets.Property)]
public sealed class CacheKeyIgnoreAttribute : Attribute { }

public static class QueryHash
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> PropCache = new();

    public static string Create<T>(T query)
    {
        if (query is null) return "null";

        var bag = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (var p in GetProps(typeof(T)))
            bag[p.Name] = Normalize(p.GetValue(query));

        var json = JsonSerializer.Serialize(bag, Options);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }

    private static PropertyInfo[] GetProps(Type type) => PropCache.GetOrAdd(type, t =>
        t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
         .Where(p => p.CanRead
                     && p.GetIndexParameters().Length == 0
                     && !p.IsDefined(typeof(CacheKeyIgnoreAttribute), inherit: true))
         .ToArray());

    private static object? Normalize(object? value) => value switch
    {
        null => null,
        string s => s.Trim(),
        IEnumerable e => e.Cast<object?>()
                         .Select(x => x?.ToString())
                         .OrderBy(x => x, StringComparer.Ordinal)
                         .ToArray(),
        _ => value
    };
}
