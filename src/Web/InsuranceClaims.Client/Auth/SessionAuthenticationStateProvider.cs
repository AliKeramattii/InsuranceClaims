using System.Security.Claims;
using InsuranceClaims.Client.Branding;
using Microsoft.AspNetCore.Components.Authorization;

namespace InsuranceClaims.Client.Auth;

/// <summary>
/// Tells the interface whether someone is signed in, by asking the server. This only decides what to
/// show: every API request is checked again by the server. When the server cannot confirm a session,
/// the interface treats the user as signed out.
/// </summary>
public sealed class SessionAuthenticationStateProvider(AuthApi api) : AuthenticationStateProvider
{
    public const string OrganizationClaim = "ic:organization_name";

    private Task<(AuthenticationState State, ApiError? Error)>? current;

    /// <summary>The brand of the session's organization; null while signed out.</summary>
    public BrandSettings? Brand { get; private set; }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync() =>
        (await GetSessionStateAsync()).State;

    internal Task<(AuthenticationState State, ApiError? Error)> GetSessionStateAsync() => current ??= LoadAsync();

    /// <summary>Asks again. The pages stay as they are until the answer has arrived.</summary>
    public async Task RefreshAsync()
    {
        var result = await LoadAsync();
        current = Task.FromResult(result);
        NotifyAuthenticationStateChanged(Task.FromResult(result.State));
    }

    private async Task<(AuthenticationState State, ApiError? Error)> LoadAsync()
    {
        (SessionInfo? session, ApiError? error) = await api.ReadSessionAsync();
        Brand = session?.Brand is BrandInfo brand
            ? BrandSettings.From(brand.ProductName, brand.LogoPath, brand.PrimaryColor, brand.AccentColor, brand.Key)
            : null;
        if (session is null)
        {
            return (new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())), error);
        }

        List<Claim> claims = [];
        if (session.OrganizationName is string organization)
        {
            claims.Add(new Claim(OrganizationClaim, organization));
        }

        return (new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "ServerSession"))), null);
    }
}
