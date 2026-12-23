using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The OpenAPI files, as the host serves them, against the endpoints it actually has (AC-T032-11).
/// No database server is needed; what the endpoints answer with data is checked in the SQL tests.
/// </summary>
public sealed class OpenApiContractTests
{
    private static readonly string[] Documents = ["assessments", "auth", "branding", "cases", "catalogs", "claims", "delegations", "feature-flags", "health", "insurer-claims", "intakes", "members", "notifications", "organizations", "reporting", "setup"];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheServedContracts_DescribeExactlyTheEndpointsThatExist()
    {
        await using ApiTestHost host = await HostAsync();
        List<Operation> documented = await OperationsAsync(host);

        string[] actual = [.. ApiEndpoints(host)
            .Select(x => $"{x.Method} {x.Path} {x.Name}")
            .Order(StringComparer.Ordinal)];
        string[] described = [.. documented
            .Select(x => $"{x.Method} {x.Path} {x.Id}")
            .Order(StringComparer.Ordinal)];

        Assert.Equal(actual, described);
    }

    /// <summary>A new contract file must be added to the list above, or it is never checked.</summary>
    [Fact]
    public void EveryContractFile_IsChecked()
    {
        string folder = Path.Combine(RepositoryRoot(), "src", "Web", "InsuranceClaims.Host", "wwwroot", "openapi");

        Assert.Equal(
            Documents,
            Directory.GetFiles(folder, "*.json")
                .Select(file => Path.GetFileNameWithoutExtension(file))
                .Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task EachOperation_DocumentsItsHeadersAndRefusals()
    {
        await using ApiTestHost host = await HostAsync();
        List<Operation> documented = await OperationsAsync(host);

        foreach (var endpoint in ApiEndpoints(host))
        {
            Operation operation = documented.Single(x => x.Method == endpoint.Method && x.Path == endpoint.Path);
            string[] headers = operation.RequiredHeaders;

            Assert.Equal(endpoint.Method != "GET", headers.Contains("X-CSRF-TOKEN"));
            bool versioned = endpoint.Method == "PUT" || endpoint.Name is "RegisterCase" or "DeactivateMember" or "DeactivateInsurerMember"
                or "ResetMemberPassword" or "ResetInsurerMemberPassword"
                or "ConfirmCaseReview" or "MarkCaseDuplicate" or "CancelDocumentRequest" or "RevokeAssessmentOffer"
                or "DecideIntake" or "DeclineAssessmentOffer" or "RevokeAssignment" or "SubmitReport" or "ApproveReportVersion" or "RequestReportCorrection"
                or "CancelClaimDraft" or "PreviewBrandDraft" or "PublishBrandDraft" or "RollbackBrand" or "ResetBrand"
                or "ResolveAssessmentRound" or "CloseCase" or "ReopenCase" or "SubmitClaimRequest" or "ReviseClaimRequest"
                or "StartInsurerClaimReview" or "RecordInsurerClaimResponse" or "RegisterClaimObjection"
                or "ReportUnverifiedExternalPayment" or "ApproveInitialClaimAmount" or "ReviewClaimObjection" or "RecordClaimDisposition"
                or "ApproveBrokerageRelationship" or "ApproveInsurerRelationship" or "ReviewDocumentRequestItem"
                or "DeactivateTenantDomain" or "ReviewRepresentation" or "ApprovePersonalCaseGrant" or "RevokePersonalCaseGrant" or "SubmitPersonalDocumentResponse"
                or "ResolveClaimPaymentDiscrepancy" or "StartClaimPaymentDiscrepancyInvestigation" or "RecordVerifiedExternalPayment"
                or "CorrectClaimExternalPayment" or "VoidClaimExternalPayment" or "CreateClaimReplacement"
                or "CreatePlatformOrganization" or "AssignInitialOrganizationAdmin" or "PreviewPlatformOrganizationBrand"
                or "SuspendPlatformOrganization" or "ReactivatePlatformOrganization" or "RecordBrokerageSubscription"
                or "PublishPlatformOrganizationBrand" or "RollbackPlatformOrganizationBrand" or "ResetPlatformOrganizationBrand"
                || endpoint.Name is "GrantBrokerageDelegation" or "RevokeBrokerageDelegation" or "GrantInsurerDelegation"
                    or "RevokeInsurerDelegation" or "GrantPlatformDelegation" or "RevokePlatformDelegation";
            versioned |= endpoint.Name.StartsWith("Bodily", StringComparison.Ordinal);
            Assert.Equal(versioned, headers.Contains("If-Match"));
            Assert.Equal(endpoint.Name.StartsWith("Bodily", StringComparison.Ordinal) || endpoint.Name is "CreateDraftCase" or "CreateClaimDraft" or "AddMember" or "AddInsurerMember" or "CreateMemberAccount" or "CreateInsurerMemberAccount" or "CreateDocumentRequest"
                    or "CreateAssessmentOffer" or "CreateFinancialReassessmentOffer" or "AssignFinancialReassessment"
                    or "RequestRepresentation" or "SubmitInsurerIntake" or "RegisterPersonalAccident" or "CreateAssignmentDocumentRequest" or "DeclineAssessmentOffer"
                    or "AcceptAssessmentOffer" or "ReportClaimPaymentDiscrepancy" or "ReportUnverifiedExternalPayment"
                    or "RecordVerifiedExternalPayment" or "CorrectClaimExternalPayment" or "VoidClaimExternalPayment"
                    or "CreateClaimReplacement",
                headers.Contains("Idempotency-Key"));
            Assert.Contains("default", operation.Statuses);
            if (!endpoint.Anonymous)
            {
                Assert.Contains("401", operation.Statuses);
            }

            if (endpoint.Path.StartsWith("/api/cases", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/claims", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/members", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/assi", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/assessment-offers", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/insurer", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/organization", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/platform/organizations", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/platform/catalogs", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/platform/feature-flags", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/platform/accounts", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/platform/role-grants", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/platform/organization-relationships", StringComparison.Ordinal)
                || endpoint.Path.StartsWith("/api/brand", StringComparison.Ordinal))
            {
                Assert.Contains("403", operation.Statuses);
            }

            if (versioned)
            {
                Assert.Contains("412", operation.Statuses);
                Assert.Contains("428", operation.Statuses);
            }
        }
    }

    [Fact]
    public async Task EveryDocumentedError_IsAProblemDocument_AndEveryReferenceResolves()
    {
        await using ApiTestHost host = await HostAsync();

        foreach (string name in Documents)
        {
            JsonElement document = await DocumentAsync(host, name);
            AssertReferencesResolve(document, document);
            JsonElement problem = document.GetProperty("components").GetProperty("schemas").GetProperty("Problem");
            Assert.Equal(
                ["type", "title", "status", "code", "traceId"],
                problem.GetProperty("required").EnumerateArray().Select(x => x.GetString()!));

            foreach (JsonProperty path in document.GetProperty("paths").EnumerateObject())
            {
                foreach (JsonProperty operation in path.Value.EnumerateObject())
                {
                    foreach (JsonProperty response in operation.Value.GetProperty("responses").EnumerateObject())
                    {
                        if (response.Name != "default" && int.Parse(response.Name) < 400)
                        {
                            continue;
                        }

                        if (name == "health" && response.Name == "503")
                        {
                            Assert.Equal("Unhealthy", response.Value.GetProperty("content").GetProperty("text/plain")
                                .GetProperty("schema").GetProperty("const").GetString());
                            continue;
                        }

                        string schema = Follow(document, response.Value)
                            .GetProperty("content").GetProperty("application/problem+json")
                            .GetProperty("schema").GetProperty("$ref").GetString()!;
                        Assert.Equal("#/components/schemas/Problem", schema);
                    }
                }
            }
        }
    }

    /// <summary>What an anonymous caller really gets is one of the answers the contract lists.</summary>
    [Fact]
    public async Task WhatAnAnonymousCallerGets_IsListedForTheOperation()
    {
        await using ApiTestHost host = await HostAsync();
        using HttpClient client = host.Anonymous();

        foreach (Operation operation in (await OperationsAsync(host))
            .Where(x => x.Document is "assessments" or "branding" or "cases" or "catalogs" or "claims" or "delegations" or "insurer-claims" or "intakes" or "members" or "organizations" or "reporting"))
        {
            using HttpRequestMessage request = new(
                new HttpMethod(operation.Method),
                operation.Path
                    .Replace("{catalog}", "AccidentKind", StringComparison.Ordinal)
                    .Replace("{intakeId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{offerId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{assignmentId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{v}", "1", StringComparison.Ordinal)
                    .Replace("{version}", "1", StringComparison.Ordinal)
                    .Replace("{caseId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{partyId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{requestId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{itemId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{referralId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{paymentId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{discrepancyId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{objectionId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{relationshipId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{domainId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{attachmentId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{membershipId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{accountId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{grantId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{organizationId}", Guid.NewGuid().ToString(), StringComparison.Ordinal)
                    .Replace("{delegationId}", Guid.NewGuid().ToString(), StringComparison.Ordinal));

            using HttpResponseMessage response = await client.SendAsync(request, Cancel);

            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized,
                $"{operation.Method} {operation.Path}: expected 401, got {(int)response.StatusCode}.");
            Assert.Contains("401", operation.Statuses);
        }
    }

    /// <summary>
    /// A contract published ahead of its code is marked CONTRACT_READY. It must say who may call it and
    /// how it is guarded, and the mark must go once the endpoint exists.
    /// </summary>
    [Fact]
    public async Task EachPlannedOperation_IsNotServedYet_AndSaysHowItIsGuarded()
    {
        await using ApiTestHost host = await HostAsync();
        List<(string Method, string Path, string Name, bool Anonymous)> served = ApiEndpoints(host);

        foreach (Operation operation in await OperationsAsync(host, planned: true))
        {
            Assert.DoesNotContain(served, x => x.Method == operation.Method && x.Path == operation.Path);
            Assert.DoesNotContain(served, x => x.Name == operation.Id);
            Assert.NotEmpty(operation.Source.GetProperty("x-roles").EnumerateArray());
            Assert.NotEmpty(operation.Source.GetProperty("x-permission").GetString()!);
            Assert.Equal(operation.Method != "GET", operation.RequiredHeaders.Contains("X-CSRF-TOKEN"));
            Assert.Equal(operation.RequiredHeaders.Contains("If-Match"), operation.Statuses.Contains("412"));
            Assert.Equal(operation.RequiredHeaders.Contains("If-Match"), operation.Statuses.Contains("428"));
            Assert.Contains("401", operation.Statuses);
            Assert.Contains("403", operation.Statuses);
            Assert.Contains("default", operation.Statuses);
        }
    }

    private static Task<ApiTestHost> HostAsync() =>
        ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null) { ServeStaticAssets = true });

    internal static async Task<JsonElement> DocumentAsync(ApiTestHost host, string name)
    {
        using HttpClient client = host.Anonymous();
        using HttpResponseMessage response = await client.GetAsync($"/openapi/{name}.json", Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Cancel));
    }

    private static async Task<List<Operation>> OperationsAsync(ApiTestHost host, bool planned = false)
    {
        List<Operation> operations = [];
        foreach (string name in Documents)
        {
            JsonElement document = await DocumentAsync(host, name);
            foreach (JsonProperty path in document.GetProperty("paths").EnumerateObject())
            {
                foreach (JsonProperty method in path.Value.EnumerateObject())
                {
                    bool isPlanned = method.Value.TryGetProperty("x-status", out JsonElement status)
                        && status.GetString() == "CONTRACT_READY";
                    if (isPlanned != planned)
                    {
                        continue;
                    }

                    string[] required = method.Value.TryGetProperty("parameters", out JsonElement parameters)
                        ? [.. parameters.EnumerateArray()
                            .Select(x => Follow(document, x))
                            .Where(x => x.GetProperty("in").GetString() == "header"
                                && x.GetProperty("required").GetBoolean())
                            .Select(x => x.GetProperty("name").GetString()!)]
                        : [];
                    operations.Add(new Operation(
                        name,
                        method.Name.ToUpperInvariant(),
                        path.Name,
                        method.Value.GetProperty("operationId").GetString()!,
                        required,
                        [.. method.Value.GetProperty("responses").EnumerateObject().Select(x => x.Name)],
                        method.Value));
                }
            }
        }

        return operations;
    }

    /// <summary>The API endpoints, with route constraints and trailing slashes written as OpenAPI does.</summary>
    private static List<(string Method, string Path, string Name, bool Anonymous)> ApiEndpoints(ApiTestHost host) =>
        [.. host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Cast<RouteEndpoint>()
            .Where(x => x.RoutePattern.RawText!.StartsWith("/api/", StringComparison.Ordinal)
                || x.RoutePattern.RawText.StartsWith("/health/", StringComparison.Ordinal))
            .Select(x => (
                x.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Single(),
                x.RoutePattern.RawText!.Replace(":guid", string.Empty, StringComparison.Ordinal)
                    .Replace(":int", string.Empty, StringComparison.Ordinal).TrimEnd('/'),
                x.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName,
                x.Metadata.GetMetadata<IAllowAnonymous>() is not null))];

    private static JsonElement Follow(JsonElement document, JsonElement value)
    {
        if (!value.TryGetProperty("$ref", out JsonElement reference))
        {
            return value;
        }

        JsonElement target = document;
        foreach (string part in reference.GetString()!.Split('/').Skip(1))
        {
            Assert.True(target.TryGetProperty(part, out target), $"Unresolved reference {reference.GetString()}");
        }

        return target;
    }

    private static void AssertReferencesResolve(JsonElement document, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            Follow(document, value);
            foreach (JsonProperty property in value.EnumerateObject())
            {
                AssertReferencesResolve(document, property.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in value.EnumerateArray())
            {
                AssertReferencesResolve(document, item);
            }
        }
    }

    internal static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "InsuranceClaims.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("InsuranceClaims.slnx was not found above the test output directory.");
    }

    private sealed record Operation(
        string Document, string Method, string Path, string Id, string[] RequiredHeaders, string[] Statuses,
        JsonElement Source);
}
