using Application.Common.CacheKeys;

namespace Basebe.Tests.Common;

public class CacheKeysTests
{
    [Fact]
    public void Keys_UseExpectedPrefixAndFormat()
    {
        var id = Guid.NewGuid();

        Assert.Equal($"basebe:user:{id}", CacheKeys.User(id));
        Assert.Equal("basebe:user:list:ver", CacheKeys.UserListVersion);
        Assert.Equal("basebe:user:list:5:abc", CacheKeys.UserList(5, "abc"));
        Assert.Equal($"basebe:session:{id}", CacheKeys.Session(id));
        Assert.Equal("basebe:login:fail:a@b.com", CacheKeys.LoginFail("a@b.com"));
    }
}
