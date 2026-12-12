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

    private Task<AuthenticationState>? current;

    /// <summary>The brand of the session's organization; null while signed out.</summary>
    public BrandSettings? Brand { get; private set; }

    public override Task<AuthenticationState> GetAuthenticationStateAsync() => current ??= LoadAsync();

    /// <summary>Asks again. The pages stay as they are until the answer has arrived.</summary>
    public async Task RefreshAsync()
    {
        AuthenticationState state = await LoadAsync();
        current = Task.FromResult(state);
        NotifyAuthenticationStateChanged(current);
    }

    private async Task<AuthenticationState> LoadAsync()
    {
        SessionInfo? session = await api.GetSessionAsync();
        Brand = session?.Brand is BrandInfo brand
            ? BrandSettings.From(brand.ProductName, brand.LogoPath, brand.PrimaryColor, brand.AccentColor, brand.Key)
            : null;
        if (session is null)
        {
            return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
        }

        List<Claim> claims = [];
        if (session.OrganizationName is string organization)
        {
            claims.Add(new Claim(OrganizationClaim, organization));
        }

        return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "ServerSession")));
    }
}
