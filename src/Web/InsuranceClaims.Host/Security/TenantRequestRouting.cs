using System.Globalization;
using System.Net;
using System.Net.Sockets;
using InsuranceClaims.Host.Branding;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Connections.Features;

namespace InsuranceClaims.Host.Security;

/// <summary>Validates the request authority before routing and resolves the public tenant destination.</summary>
internal sealed class TenantRequestRouting : ITenantDomainReservations
{
    private const string ForwardedHost = "X-Forwarded-Host";
    private const string ForwardedProto = "X-Forwarded-Proto";
    private const string ForwardedFor = "X-Forwarded-For";
    private const string DefaultSharedHosts = "localhost;127.0.0.1;[::1]";
    private static readonly HashSet<string> PathScopedAuthRoutes = new(StringComparer.OrdinalIgnoreCase)
    {
        "/api/auth/antiforgery", "/api/auth/personal/sign-in", "/api/auth/personal/otp",
        "/api/auth/session", "/api/auth/sign-out", "/api/auth/sign-out-all",
    };

    private readonly HashSet<string> sharedHosts;
    private readonly HashSet<IPAddress> trustedProxies;
    private readonly string? proxyHost;

    internal TenantRequestRouting(IConfiguration configuration)
    {
        if (configuration.GetValue<bool>("ForwardedHeaders_Enabled"))
        {
            throw new InvalidOperationException("Disable automatic forwarded headers and use TenantRouting.");
        }

        string? allowedHosts = configuration["AllowedHosts"];
        sharedHosts = (configuration["TenantRouting:SharedHosts"]
                ?? (string.IsNullOrWhiteSpace(allowedHosts) || allowedHosts.Contains('*') ? DefaultSharedHosts : allowedHosts))
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ConfiguredHost).ToHashSet(StringComparer.Ordinal);
        trustedProxies = configuration.GetSection("TenantRouting:TrustedProxies").GetChildren()
            .Select(entry => ConfiguredProxy(entry.Value))
            .ToHashSet();
        proxyHost = configuration["TenantRouting:ProxyHost"] is { } configured ? ConfiguredHost(configured) : null;
        if ((proxyHost is null) != (trustedProxies.Count == 0) || (proxyHost is not null && sharedHosts.Contains(proxyHost)))
        {
            throw new InvalidOperationException("TenantRouting requires both proxy settings and a separate proxy Host.");
        }
    }

    internal async Task InvokeAsync(HttpContext http, RequestDelegate next)
    {
        string? hostname = NormalizeAuthority(http.Request.Host.Value ?? string.Empty);
        if (hostname is null)
        {
            await RejectAsync(http, StatusCodes.Status400BadRequest);
            return;
        }

        bool fromProxy = http.Connection.RemoteIpAddress is { } peer && trustedProxies.Contains(CanonicalIp(peer));
        if (fromProxy || hostname == proxyHost)
        {
            if (!fromProxy || hostname != proxyHost
                || !http.Request.Headers.TryGetValue(ForwardedHost, out var host) || host.Count != 1
                || NormalizeAuthority(host[0] ?? string.Empty) is not string forwarded
                || !http.Request.Headers.TryGetValue(ForwardedProto, out var proto) || proto.Count != 1
                || !string.Equals(proto[0], "https", StringComparison.OrdinalIgnoreCase)
                || forwarded == proxyHost)
            {
                await RejectAsync(http, StatusCodes.Status400BadRequest);
                return;
            }

            // Without the header the proxy's address stays, and all its clients share one allowance.
            if (http.Request.Headers.TryGetValue(ForwardedFor, out var chain))
            {
                if (ClientOf(chain) is not { } client)
                {
                    await RejectAsync(http, StatusCodes.Status400BadRequest);
                    return;
                }

                http.Connection.RemoteIpAddress = client;
            }

            hostname = forwarded;
            http.Request.Host = new HostString(host[0]!);
            http.Request.Scheme = "https";
        }
        else
        {
            string? sni = http.Features.Get<ITlsHandshakeFeature>()?.HostName;
            if (string.IsNullOrEmpty(sni) ? !sharedHosts.Contains(hostname) : NormalizeAuthority(sni, allowPort: false) != hostname)
            {
                await RejectAsync(http, StatusCodes.Status400BadRequest);
                return;
            }
        }

        foreach (string header in http.Request.Headers.Keys.Where(IsForwardingHeader).ToArray())
        {
            http.Request.Headers.Remove(header);
        }

        if (!sharedHosts.Contains(hostname))
        {
            if (!hostname.Contains('.') || http.Request.Path.StartsWithSegments("/b"))
            {
                await RejectAsync(http, StatusCodes.Status404NotFound);
                return;
            }

            TenantDomainDestination? destination = await http.RequestServices.GetRequiredService<ITenantDomainDirectory>()
                .ResolveAsync(hostname, http.RequestAborted,
                    includeSuspended: IsPathScopedApi(http.Request.Path.Value?.TrimEnd('/') ?? string.Empty));
            if (destination is null
                || !http.RequestServices.GetRequiredService<BrandCatalog>().CanServeAsset(destination, http.Request.Path))
            {
                await RejectAsync(http, StatusCodes.Status404NotFound);
                return;
            }

            http.Features.Set(destination);
            http.Features.Set(new TenantRequestContext(destination.TenantId, destination.OrganizationId, destination.DisplayName));
        }
        else if (http.Request.Path.StartsWithSegments("/b", out PathString tail)
            && tail.Value is { Length: > 2 } path && path.IndexOf('/', 1) is > 1 and var end
            && IsPathScopedApi(path[end..].TrimEnd('/')))
        {
            string key = path[1..end];
            Guid? owner = http.RequestServices.GetRequiredService<BrandCatalog>().FindPathOrganization(key);
            TenantDomainDestination? destination = owner is Guid organizationId
                ? await http.RequestServices.GetRequiredService<ITenantDomainDirectory>()
                    .ResolveOrganizationAsync(organizationId, http.RequestAborted, includeSuspended: true)
                : null;
            if (destination is null)
            {
                await RejectAsync(http, StatusCodes.Status404NotFound);
                return;
            }

            http.Features.Set(new TenantRequestContext(
                destination.TenantId, destination.OrganizationId, destination.DisplayName, PathScoped: true));
            http.Request.PathBase = http.Request.PathBase.Add(new PathString("/b" + path[..end]));
            http.Request.Path = new PathString(path[end..].TrimEnd('/'));
        }

        await next(http);
    }

    private static bool IsPathScopedApi(string path) =>
        PathScopedAuthRoutes.Contains(path) || new PathString(path).StartsWithSegments("/api/personal/cases")
        || new PathString(path).StartsWithSegments("/api/personal/notifications")
        || new PathString(path).StartsWithSegments("/api/personal/representations")
        || string.Equals(path, "/api/personal/registrations/options", StringComparison.OrdinalIgnoreCase)
        || string.Equals(path, "/api/personal/registrations", StringComparison.OrdinalIgnoreCase);

    public bool IsReserved(string canonicalHostname) =>
        sharedHosts.Contains(canonicalHostname) || canonicalHostname == proxyHost;

    private static bool IsForwardingHeader(string header) =>
        header.Equals("Forwarded", StringComparison.OrdinalIgnoreCase)
        || header.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase)
        || header.StartsWith("X-Original-", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The nearest address that is not a trusted proxy, read from the right: each proxy appends the peer
    /// it saw, so whatever a client wrote itself stands further left and is never reached.
    /// </summary>
    private IPAddress? ClientOf(IEnumerable<string?> chain)
    {
        IPAddress? client = null;
        foreach (string entry in string.Join(',', chain).Split(',').Reverse())
        {
            client = ForwardedAddress(entry.Trim());
            if (client is null || !trustedProxies.Contains(client))
            {
                return client;
            }
        }

        return client;
    }

    /// <summary>An address, with or without a port. Shorthand such as "1" or "0x7f.1" is not one.</summary>
    private static IPAddress? ForwardedAddress(string value)
    {
        if (!IPEndPoint.TryParse(value, out IPEndPoint? endpoint))
        {
            return null;
        }

        IPAddress address = endpoint.Address;
        bool exact = address.AddressFamily == AddressFamily.InterNetworkV6
            ? address.ScopeId == 0
            : value.Split(':')[0] == address.ToString();
        address = CanonicalIp(address);
        return exact && !address.Equals(IPAddress.Any) && !address.Equals(IPAddress.IPv6Any) ? address : null;
    }

    private static IPAddress CanonicalIp(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    private static IPAddress ConfiguredProxy(string? value)
    {
        if (!IPAddress.TryParse(value, out IPAddress? address)
            || (address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0)
            || (address.AddressFamily == AddressFamily.InterNetwork && value != address.ToString()))
        {
            throw new InvalidOperationException("TenantRouting requires explicit proxy IP addresses.");
        }

        IPAddress canonical = CanonicalIp(address);
        return canonical.Equals(IPAddress.Any) || canonical.Equals(IPAddress.IPv6Any)
            ? throw new InvalidOperationException("TenantRouting requires explicit proxy IP addresses.")
            : canonical;
    }

    private static string ConfiguredHost(string value) =>
        NormalizeAuthority(value, allowPort: false)
        ?? throw new InvalidOperationException("TenantRouting requires an exact hostname without a port.");

    private static string? NormalizeAuthority(string value, bool allowPort = true)
    {
        if (value.StartsWith('['))
        {
            int end = value.IndexOf(']');
            return end > 0 && ValidPort(value.AsSpan(end + 1), allowPort)
                && IPAddress.TryParse(value.AsSpan(1, end - 1), out var address)
                && address.AddressFamily == AddressFamily.InterNetworkV6 && !value.Contains('%')
                ? $"[{address}]" : null;
        }

        int colon = value.IndexOf(':');
        if (colon >= 0)
        {
            if (!ValidPort(value.AsSpan(colon), allowPort))
            {
                return null;
            }

            value = value[..colon];
        }

        if (IPAddress.TryParse(value, out var ip))
        {
            return ip.AddressFamily == AddressFamily.InterNetwork && ip.ToString() == value ? value : null;
        }

        return TenantHostname.Normalize(value);
    }

    private static bool ValidPort(ReadOnlySpan<char> suffix, bool allowPort) =>
        suffix.IsEmpty || (allowPort && suffix[0] == ':'
            && ushort.TryParse(suffix[1..], NumberStyles.None, CultureInfo.InvariantCulture, out ushort port) && port > 0);

    private static Task RejectAsync(HttpContext http, int status)
    {
        http.Response.Headers.CacheControl = "no-store";
        return new ApiProblem(status, "tenant_host_unavailable").ExecuteAsync(http);
    }
}
