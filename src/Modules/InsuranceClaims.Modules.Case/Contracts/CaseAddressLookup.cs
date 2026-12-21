using System.Text.Json.Serialization;

namespace InsuranceClaims.Modules.Case.Contracts;

public sealed record CaseMapPoint([property: JsonRequired] decimal Latitude, [property: JsonRequired] decimal Longitude)
{
    public bool IsValid() => Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180;
}

public sealed record CaseAddressSuggestion(string Title, string Address, CaseMapPoint Point);
public sealed record CaseReverseAddress(string Address);

public enum AddressLookupOutcome
{
    Found,
    NotFound,
    NotConfigured,
    RateLimited,
    Unavailable,
}

public sealed record AddressLookupResult<T>(AddressLookupOutcome Outcome, T? Value = null) where T : class;

/// <summary>Looks up an address for the case editor without persisting a case change.</summary>
public interface ICaseAddressLookup
{
    Task<Uri?> FrameAsync(CancellationToken token) => Task.FromResult<Uri?>(null);

    Task<AddressLookupResult<IReadOnlyList<CaseAddressSuggestion>>> SearchAsync(string term, CaseMapPoint center,
        CancellationToken cancellationToken);

    Task<AddressLookupResult<CaseReverseAddress>> ReverseAsync(CaseMapPoint point, CancellationToken cancellationToken);
}
