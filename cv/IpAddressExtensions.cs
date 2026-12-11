using System.Net;

namespace cv;

public static class IpAddressExtensions
{
    /// <summary>The IP as text, with IPv4-mapped IPv6 (::ffff:1.2.3.4) shown as plain IPv4.</summary>
    public static string? Normalize(this IPAddress? ip) =>
        ip is null ? null
        : ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4().ToString()
        : ip.ToString();
}
