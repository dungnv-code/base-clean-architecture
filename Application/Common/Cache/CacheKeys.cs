// Application/Common/CacheKeys.cs
namespace Application.Common.CacheKeys;

public static class CacheKeys
{
    private const string Prefix = "basebe";
    public static string User(Guid id) => $"{Prefix}:user:{id}";
    public static string UserListVersion => $"{Prefix}:user:list:ver";
    public static string UserList(long ver, string queryHash) => $"{Prefix}:user:list:{ver}:{queryHash}";
    public static string Session(Guid sid) => $"{Prefix}:session:{sid}";
    public static string LoginFail(string email) => $"{Prefix}:login:fail:{email}";
}
