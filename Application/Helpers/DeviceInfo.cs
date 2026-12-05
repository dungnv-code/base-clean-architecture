using UAParser;

namespace Application.Helpers;

public static class DeviceInfoHelper
{
    private static readonly Parser _parser = Parser.GetDefault();

    public static string GetDeviceName(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent)) return "Unknown";

        var c = _parser.Parse(userAgent);
        var browser = Normalize(c.UA.Family);
        var os = Normalize(c.OS.Family);
        var device = Normalize(c.Device.Family);

        if (device != null) return $"{device} - {browser ?? os ?? "Unknown"}";
        if (browser != null && os != null) return $"{browser} on {os}";
        return browser ?? os ?? "Unknown";
    }

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ||
           value.Equals("Other", StringComparison.OrdinalIgnoreCase)
            ? null : value;
}
