// Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Emgu.LiteRT.LM.Agents;

/// <summary>
/// Tells public web addresses from the device's own and the local network's. The <c>read_web_page</c> tool fetches an
/// address the model chose - which can come from a page, a document or a tool result that someone else wrote - so it must not
/// reach loopback, the home or office network, or a cloud provider's metadata service (169.254.169.254).
/// </summary>
public static class WebAddressGuard
{
    /// <summary>Whether an address is on the public internet: not loopback, private, link-local, shared (carrier-grade NAT), multicast or reserved.</summary>
    /// <param name="address">The address</param>
    /// <returns>True for a public address; false otherwise, and for null.</returns>
    public static bool IsPublic(IPAddress address)
    {
        if (address == null)
            return false;
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address))
            return false;
        byte[] b = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            if (b[0] == 0 || b[0] == 10 || b[0] >= 224)
                return false;                                   // this network, private, multicast and reserved
            if (b[0] == 100 && (b[1] & 0xC0) == 64)
                return false;                                   // 100.64.0.0/10, carrier-grade NAT
            if (b[0] == 169 && b[1] == 254)
                return false;                                   // link-local, including the metadata service
            if (b[0] == 172 && (b[1] & 0xF0) == 16)
                return false;                                   // 172.16.0.0/12
            if (b[0] == 192 && b[1] == 168)
                return false;
            if (b[0] == 192 && b[1] == 0 && b[2] == 0)
                return false;                                   // 192.0.0.0/24, protocol assignments
            if (b[0] == 198 && (b[1] & 0xFE) == 18)
                return false;                                   // 198.18.0.0/15, benchmarking
            return true;
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.Equals(IPAddress.IPv6Any) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast)
                return false;
            if ((b[0] & 0xFE) == 0xFC)
                return false;                                   // fc00::/7, unique local
            return true;
        }
        return false;
    }

    /// <summary>
    /// Whether what is sent to this address can be read on the way: it starts with http:// and the host is not this device
    /// (localhost or a loopback address). A home server's address (192.168...) counts: the network is shared. Anything that
    /// isn't an http:// address is not cleartext.
    /// </summary>
    /// <param name="url">The address, as a full URL</param>
    /// <returns>True for an http:// address of another device; false otherwise, and for text that isn't a full URL.</returns>
    public static bool IsCleartextToAnotherDevice(string url)
    {
        if (!Uri.TryCreate((url ?? string.Empty).Trim(), UriKind.Absolute, out Uri uri) || uri.Scheme != Uri.UriSchemeHttp)
            return false;
        if (uri.IsLoopback)
            return false;
        return !string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)
            && !uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether every address the host name resolves to is public (an address given as digits is checked as it is). A name that
    /// doesn't resolve is not public. A name can resolve differently when the connection is made; this is a check before the
    /// request, not a replacement for a firewall.
    /// </summary>
    /// <param name="uri">The address to be fetched</param>
    /// <param name="cancellationToken">Checked before the name lookup (the lookup itself can't be cancelled on every platform)</param>
    /// <returns>True when every address is public; false otherwise, and for a null address or one without a host.</returns>
    public static async Task<bool> IsPublicAsync(Uri uri, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (uri == null || string.IsNullOrEmpty(uri.Host))
            return false;
        if (IPAddress.TryParse(uri.Host.Trim('[', ']'), out IPAddress literal))
            return IsPublic(literal);
        try
        {
            IPAddress[] addresses = await Dns.GetHostAddressesAsync(uri.Host).ConfigureAwait(false);
            if (addresses.Length == 0)
                return false;
            foreach (IPAddress address in addresses)
                if (!IsPublic(address))
                    return false;
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
