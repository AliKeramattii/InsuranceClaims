using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Cases;

public sealed record StateCount(string State, int Count);

public sealed record CaseSummary(int Total, IReadOnlyList<StateCount> ByState)
{
    public int Of(string state) => ByState.FirstOrDefault(x => x.State == state)?.Count ?? 0;
}

/// <summary>The counts the dashboard shows, read from the server at the time of the request.</summary>
public sealed class SummaryApi(HttpClient http)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public async Task<CaseResult<CaseSummary>> GetAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync("api/cases/summary", cancellationToken);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                JsonElement? problem = await AuthApi.ReadProblemAsync(response, cancellationToken);
                return new CaseResult<CaseSummary>(default, null, AuthApi.ErrorOf(problem), null, response.StatusCode);
            }

            CaseSummary? summary = await response.Content.ReadFromJsonAsync<CaseSummary>(Web, cancellationToken);
            return summary is null
                ? new CaseResult<CaseSummary>(default, null, new ApiError(ApiError.Network), null, HttpStatusCode.ServiceUnavailable)
                : new CaseResult<CaseSummary>(summary);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, cancellationToken))
        {
            return new CaseResult<CaseSummary>(
                default, null, new ApiError(ApiError.Network), null, HttpStatusCode.ServiceUnavailable);
        }
    }
}
