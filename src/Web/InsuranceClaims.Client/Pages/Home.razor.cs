using System.Net;
using System.Net.Http.Json;
using System.Resources;
using System.Text.Json;
using InsuranceClaims.Client.Auth;
using InsuranceClaims.Client.Cases;
using InsuranceClaims.Client.Resources;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace InsuranceClaims.Client.Pages;

public partial class Home
{
    private enum LoadState
    {
        Loading,
        Ready,
        Failed,
        Denied,
        Redirecting,
    }

    private const string InvalidSummaryCode = "home_invalid_summary";

    private static readonly ResourceManager Texts = new("InsuranceClaims.Client.Resources.HomeText", typeof(Home).Assembly);
    private static readonly JsonSerializerOptions SummaryJson = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    /// <summary>The road of a case, as the sign-in page draws it.</summary>
    private static readonly string[] Stages =
        [UiText.RouteRegister, UiText.RouteReview, UiText.RouteAssess, UiText.RouteClaim, UiText.RouteClose];

    private readonly CancellationTokenSource lifetime = new();
    private LoadState state;
    private CaseSummary? summary;
    private ApiError? error;
    private ElementReference results;
    private bool focusResults;

    [Inject]
    private HttpClient Http { get; set; } = default!;

    [Inject]
    private SessionAccess Access { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private string ErrorMessage => error?.Code == InvalidSummaryCode
        ? Texts.GetString("InvalidSummary")!
        : UiText.ForProblem(error?.Code ?? ApiError.Unknown);

    protected override Task OnInitializedAsync() => LoadAsync();

    private Task RetryAsync() => state == LoadState.Failed ? LoadAsync(retry: true) : Task.CompletedTask;

    private async Task LoadAsync(bool retry = false)
    {
        state = LoadState.Loading;
        summary = null;
        error = null;
        CancellationToken cancellationToken = lifetime.Token;

        try
        {
            // The counts need the same permission as the list of cases.
            if (await Access.IsDeniedAsync(SessionAccess.Cases))
            {
                state = LoadState.Denied;
                return;
            }

            using HttpResponseMessage response = await Http.GetAsync("api/cases/summary", cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                state = LoadState.Redirecting;
                // A full load discards the old client session before the sign-in route checks it.
                Navigation.NavigateTo("sign-in?returnUrl=" + Uri.EscapeDataString(ReturnPath.Home),
                    forceLoad: true, replace: true);
                return;
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                error = await AuthApi.ReadErrorAsync(response, cancellationToken);
                state = response.StatusCode == HttpStatusCode.Forbidden ? LoadState.Denied : LoadState.Failed;
                return;
            }

            CaseSummary? data = await response.Content.ReadFromJsonAsync<CaseSummary>(SummaryJson, cancellationToken);
            if (data is null || !IsConsistent(data))
            {
                SetError(InvalidSummaryCode);
                return;
            }

            summary = data;
            state = LoadState.Ready;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (JsonException)
        {
            SetError(InvalidSummaryCode);
        }
        catch (Exception failure) when (AuthApi.IsTransportFailure(failure, cancellationToken))
        {
            SetError(ApiError.Network);
        }
        finally
        {
            // A failure takes the focus itself, in ProblemAlert.
            focusResults = !cancellationToken.IsCancellationRequested && state == LoadState.Ready && retry;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusResults)
        {
            focusResults = false;
            await results.FocusAsync(preventScroll: true);
        }
    }

    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
    }

    private void SetError(string code)
    {
        error = new ApiError(code);
        state = LoadState.Failed;
    }

    private static bool IsConsistent(CaseSummary summary)
    {
        if (summary.Total < 0 || summary.ByState is null)
        {
            return false;
        }

        long counted = 0;
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (StateCount row in summary.ByState)
        {
            if (row is null || row.Count < 0
                || row.State is not ("Draft" or "Open" or "DestinationReview" or "Duplicate" or "Cancelled" or "Closed")
                || !seen.Add(row.State))
            {
                return false;
            }

            counted += row.Count;
        }

        return counted == summary.Total;
    }
}
