using Application.Helpers;

namespace Basebe.Tests.Helpers;

public class DeviceInfoHelperTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void GetDeviceName_EmptyUserAgent_ReturnsUnknown(string? userAgent)
    {
        Assert.Equal("Unknown", DeviceInfoHelper.GetDeviceName(userAgent));
    }

    [Fact]
    public void GetDeviceName_ChromeOnWindows_ContainsBrowserAndOs()
    {
        const string ua =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

        var result = DeviceInfoHelper.GetDeviceName(ua);

        Assert.Contains("Chrome", result);
        Assert.Contains("Windows", result);
    }

    [Fact]
    public void GetDeviceName_NeverReturnsEmptyForValidUserAgent()
    {
        const string ua =
            "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) " +
            "AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1";

        Assert.False(string.IsNullOrWhiteSpace(DeviceInfoHelper.GetDeviceName(ua)));
    }
}
