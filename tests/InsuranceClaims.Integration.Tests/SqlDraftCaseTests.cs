using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Case.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Creating, reading and updating a draft over HTTP on the real database: idempotent creation,
/// optimistic concurrency, and an audit record and outbox event committed with every change or not at
/// all (AC-T032-07 to 09 and 11).
/// </summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlDraftCaseTests(SqlSchemaFixture schema)
{
    private const string Cases = "/api/cases";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SavedMapPointRoundTripsAndManualReplacementClearsIt()
    {
        await using Scenario s = await Scenario.StartAsync(schema, enableMap: true);
        using var client = await s.SignedInAsync(s.Data.A);
        using var created = await CreateAsync(client, Draft("Synthetic address"));
        string path = $"{created.Headers.Location}/accident-facts";
        var input = new { point = new { latitude = 35.123456m, longitude = 51.987654m } };
        using var selected = await client.PutIfMatchAsync(path, input, created.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        using var read = await client.GetAsync(created.Headers.Location, Cancel);
        var point = (await ReadBodyAsync(read)).GetProperty("point");
        Assert.Equal(input.point.latitude, point.GetProperty("latitude").GetDecimal());
        Assert.Equal(input.point.longitude, point.GetProperty("longitude").GetDecimal());
        using var manual = await client.PutIfMatchAsync(path, Draft("Manual"), read.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, manual.StatusCode);
        Assert.False((await ReadBodyAsync(manual)).TryGetProperty("point", out _));
    }

    private sealed class SyntheticFrame : ICaseAddressLookup
    {
        public Task<Uri?> FrameAsync(CancellationToken token) => Task.FromResult<Uri?>(new Uri("https://map.invalid"));
        public Task<AddressLookupResult<IReadOnlyList<CaseAddressSuggestion>>> SearchAsync(
            string term, CaseMapPoint center, CancellationToken token) => throw new NotSupportedException();
        public Task<AddressLookupResult<CaseReverseAddress>> ReverseAsync(CaseMapPoint point, CancellationToken token) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task CoordinatesRequireEnabledMapValidAddressAndOwnedDraft()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using var client = await s.SignedInAsync(s.Data.A);
        using var created = await CreateAsync(client, Draft("Synthetic address"));
        string path = $"{created.Headers.Location}/accident-facts";
        string version = created.Headers.ETag!.Tag;
        object FactsAt(decimal latitude) => new { manualAddress = "Synthetic", point = new { latitude, longitude = 51m } };
        using var bad = await client.PutIfMatchAsync(path, FactsAt(91m), version);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        using var disabled = await client.PutIfMatchAsync(path, FactsAt(35m), version);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, disabled.StatusCode);
        using var other = await s.SignedInAsync(s.Data.B);
        using var denied = await other.PutIfMatchAsync(path, FactsAt(35m), version);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        using var manual = await client.PutIfMatchAsync(path, Draft("Manual fallback"), version);
        Assert.Equal(HttpStatusCode.OK, manual.StatusCode);
    }

    [Fact]
    public async Task Create_StoresTheDraft_WithItsHistoryAuditOutboxAndReceipt()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await client.PostWithKeyAsync(Cases, Draft("Synthetic first"), NewKey());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        JsonElement body = await ReadBodyAsync(response);
        Guid caseId = body.GetProperty("caseId").GetGuid();
        Assert.Equal($"/api/cases/{caseId}", response.Headers.Location?.OriginalString);
        Assert.Equal("Draft", body.GetProperty("state").GetString());
        Assert.False(response.Headers.Contains("Idempotency-Replayed"));
        string version = response.Headers.ETag!.Tag.Trim('"');

        CaseHistory history = Assert.Single(await s.Data.HistoryAsync(caseId));
        Assert.Equal("DraftCreated", history.ChangeKind);
        Assert.Equal(s.Data.A.Broker.AccountId, history.ActorAccountId);

        AuditEnvelope audit = Assert.Single(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "Case.CreateDraft");
        Assert.Equal("A", audit.EvidenceClass);
        Assert.Equal(s.Data.A.Broker.TenantId, audit.OwnerTenantId);
        Assert.Equal(s.Data.A.Broker.OrganizationId, audit.ActingOrganizationId);
        Assert.Equal(caseId, audit.ResourceId);
        Assert.Equal(version, audit.ResourceVersion);

        OutboxEvent message = Assert.Single(await s.Data.OutboxAsync(s.Data.A));
        Assert.Equal("Case.DraftCreated", message.EventType);
        Assert.Equal(caseId, message.SourceId);
        Assert.Equal("Pending", message.DispatchState);
        Assert.Equal(1, await s.Data.ReceiptCountAsync(s.Data.A));
        Assert.DoesNotContain(await s.Data.AuditAsync(s.Data.B), x => x.ActionCode.StartsWith("Case.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReadAfterCreate_ReturnsTheSameContentAndETag_AsTheContractDescribesThem()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpResponseMessage created = await client.PostWithKeyAsync(Cases, Draft("Synthetic first"), NewKey());

        using HttpResponseMessage read = await client.GetAsync(created.Headers.Location, Cancel);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(created.Headers.ETag, read.Headers.ETag);
        Assert.False(read.Headers.ETag!.IsWeak);
        JsonElement body = await ReadBodyAsync(read);
        Assert.Equal((await ReadBodyAsync(created)).GetRawText(), body.GetRawText());

        JsonElement contract = (await OpenApiContractTests.DocumentAsync(s.Host, "cases"))
            .GetProperty("components").GetProperty("schemas").GetProperty("Case");
        string[] members = [.. body.EnumerateObject().Select(x => x.Name)];
        Assert.Empty(members.Except(contract.GetProperty("properties").EnumerateObject().Select(x => x.Name)));
        Assert.Empty(contract.GetProperty("required").EnumerateArray().Select(x => x.GetString()!).Except(members));
    }

    /// <summary>Also after the draft has changed: the answer is that of the original creation.</summary>
    [Fact]
    public async Task TheSameKeyAgain_ReturnsTheOriginalResult_AndCreatesNothing()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string key = NewKey();
        using HttpResponseMessage first = await client.PostWithKeyAsync(Cases, Draft("Synthetic first"), key);
        using HttpResponseMessage changed = await client.PutIfMatchAsync(
            $"{first.Headers.Location}/accident-facts", Draft("Synthetic changed"), first.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        int auditBefore = (await s.Data.AuditAsync(s.Data.A)).Count;

        using HttpResponseMessage again = await client.PostWithKeyAsync(Cases, Draft("Synthetic first"), key);

        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        Assert.Equal(first.Headers.Location, again.Headers.Location);
        Assert.Equal(first.Headers.ETag, again.Headers.ETag);
        Assert.Equal(
            await first.Content.ReadAsStringAsync(Cancel), await again.Content.ReadAsStringAsync(Cancel));
        Assert.Equal("true", Assert.Single(again.Headers.GetValues("Idempotency-Replayed")));
        Assert.Equal(2, await s.Data.CaseCountAsync(s.Data.A));
        Assert.Equal(1, await s.Data.ReceiptCountAsync(s.Data.A));
        Assert.Equal(2, (await s.Data.OutboxAsync(s.Data.A)).Count);
        Assert.Equal(auditBefore, (await s.Data.AuditAsync(s.Data.A)).Count);
    }

    [Fact]
    public async Task TheSameKeyWithOtherContent_Is409_AndCreatesNothing()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string key = NewKey();
        using HttpResponseMessage first = await client.PostWithKeyAsync(Cases, Draft("Synthetic first"), key);

        using HttpResponseMessage other = await client.PostWithKeyAsync(Cases, Draft("Synthetic other"), key);

        await AssertProblemAsync(other, HttpStatusCode.Conflict, "idempotency_conflict");
        Assert.Equal(2, await s.Data.CaseCountAsync(s.Data.A));
        Assert.Single(await s.Data.OutboxAsync(s.Data.A));
    }

    [Fact]
    public async Task ConcurrentRequestsWithOneKey_CreateExactlyOneDraft()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string key = NewKey();

        HttpResponseMessage[] responses = await Task.WhenAll(
            Enumerable.Range(0, 6).Select(_ => client.PostWithKeyAsync(Cases, Draft("Synthetic raced"), key)));

        Assert.All(responses, x => Assert.Equal(HttpStatusCode.Created, x.StatusCode));
        Assert.Single(responses.Select(x => x.Headers.Location!.OriginalString).Distinct());
        Assert.Equal(2, await s.Data.CaseCountAsync(s.Data.A));
        Assert.Equal(1, await s.Data.ReceiptCountAsync(s.Data.A));
        Assert.Single(await s.Data.OutboxAsync(s.Data.A));
        Assert.Single(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "Case.CreateDraft");
        foreach (HttpResponseMessage response in responses)
        {
            response.Dispose();
        }
    }

    /// <summary>A key belongs to its tenant and actor: another tenant's use of it is unrelated.</summary>
    [Fact]
    public async Task AnotherTenantUsingTheSameKey_GetsItsOwnDraft()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient asA = await s.SignedInAsync(s.Data.A);
        using HttpClient asB = await s.SignedInAsync(s.Data.B);
        string key = NewKey();

        using HttpResponseMessage first = await asA.PostWithKeyAsync(Cases, Draft("Synthetic same"), key);
        using HttpResponseMessage second = await asB.PostWithKeyAsync(Cases, Draft("Synthetic same"), key);
        using HttpResponseMessage foreign = await asB.GetAsync(first.Headers.Location, Cancel);

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.NotEqual(first.Headers.Location, second.Headers.Location);
        Assert.False(second.Headers.Contains("Idempotency-Replayed"));
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");
    }

    [Theory]
    [InlineData(new string[0], "idempotency_key_required")]
    // HttpClient sends two values as one header, "a, b", which is not a well-formed key.
    [InlineData(new[] { "synthetic-key-one", "synthetic-key-two" }, "invalid_request")]
    [InlineData(new[] { "short" }, "invalid_request")]
    [InlineData(new[] { "synthetic key with spaces" }, "invalid_request")]
    public async Task Create_WithoutOneWellFormedKey_Is400(string[] keys, string code)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await client.PostWithKeyAsync(Cases, Draft("Synthetic refused"), keys);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, code);
        Assert.Equal(1, await s.Data.CaseCountAsync(s.Data.A));
    }

    [Fact]
    public async Task Create_WithAnInvalidField_Is400_NamingTheFieldButNotTheValue()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await client.PostWithKeyAsync(
            Cases, new { lossKind = "Synthetic-unknown-kind" }, NewKey());

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_request");
        Assert.True((await ReadBodyAsync(response)).GetProperty("errors").TryGetProperty("lossKind", out _));
        Assert.DoesNotContain(
            "Synthetic-unknown-kind", await response.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
        Assert.Equal(1, await s.Data.CaseCountAsync(s.Data.A));
    }

    [Fact]
    public async Task Update_WithTheCurrentETag_ChangesTheCase_AndAuditsIt()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string before = await s.Data.ETagAsync(s.Data.A);

        using HttpResponseMessage response = await client.PutIfMatchAsync(
            Facts(s.Data.A), Draft("Synthetic changed"), before);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(before, response.Headers.ETag!.Tag);
        Assert.Equal(await s.Data.ETagAsync(s.Data.A), response.Headers.ETag.Tag);
        AuditEnvelope audit = Assert.Single(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "Case.UpdateDraft");
        Assert.Equal(response.Headers.ETag.Tag.Trim('"'), audit.ResourceVersion);
        Assert.Equal("Case.DraftUpdated", Assert.Single(await s.Data.OutboxAsync(s.Data.A)).EventType);
        CaseHistory history = Assert.Single(await s.Data.HistoryAsync(s.Data.A.CaseId));
        Assert.Contains(s.Data.A.Address, history.BeforeAfterFacts, StringComparison.Ordinal);
        Assert.Contains("Synthetic changed", history.BeforeAfterFacts, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Update_WithAStaleETag_Is412_AndChangesNothing()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string old = await s.Data.ETagAsync(s.Data.A);
        using HttpResponseMessage first = await client.PutIfMatchAsync(Facts(s.Data.A), Draft("Synthetic first"), old);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        int audit = (await s.Data.AuditAsync(s.Data.A)).Count;

        using HttpResponseMessage stale = await client.PutIfMatchAsync(Facts(s.Data.A), Draft("Synthetic late"), old);

        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");
        Assert.Equal("Synthetic first", (await s.Data.StoredCaseAsync(s.Data.A)).ManualAddress);
        Assert.Equal(audit, (await s.Data.AuditAsync(s.Data.A)).Count);
        Assert.Single(await s.Data.OutboxAsync(s.Data.A));
        Assert.Single(await s.Data.HistoryAsync(s.Data.A.CaseId));
    }

    /// <summary>"{tag}" stands for the current tag, which these forms must not match either.</summary>
    [Theory]
    [InlineData("*")]
    [InlineData("W/{tag}")]
    [InlineData("{tag}, \"synthetic\"")]
    [InlineData("\"synthetic\"")]
    public async Task Update_WithAnythingButTheExactETag_Is412(string ifMatch)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string current = await s.Data.ETagAsync(s.Data.A);

        using HttpResponseMessage response = await client.PutIfMatchAsync(
            Facts(s.Data.A), Draft("Synthetic refused"),
            ifMatch.Replace("{tag}", current, StringComparison.Ordinal));

        await AssertProblemAsync(response, HttpStatusCode.PreconditionFailed, "stale_version");
        Assert.Equal(s.Data.A.Address, (await s.Data.StoredCaseAsync(s.Data.A)).ManualAddress);
    }

    [Fact]
    public async Task Update_WithoutIfMatch_Is428_AndChangesNothing()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Facts(s.Data.A), Draft("Synthetic refused"), Cancel);

        await AssertProblemAsync(response, HttpStatusCode.PreconditionRequired, "precondition_required");
        Assert.Equal(s.Data.A.Address, (await s.Data.StoredCaseAsync(s.Data.A)).ManualAddress);
    }

    [Fact]
    public async Task ConcurrentUpdatesFromOneVersion_LetExactlyOneThrough()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string current = await s.Data.ETagAsync(s.Data.A);

        HttpResponseMessage[] responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(
            i => client.PutIfMatchAsync(Facts(s.Data.A), Draft($"Synthetic writer {i}"), current)));

        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
        Assert.Equal(4, responses.Count(x => x.StatusCode == HttpStatusCode.PreconditionFailed));
        Assert.Single(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "Case.UpdateDraft");
        Assert.Single(await s.Data.OutboxAsync(s.Data.A));
        foreach (HttpResponseMessage response in responses)
        {
            response.Dispose();
        }
    }

    /// <summary>The audit row is really written and then the transaction fails: neither survives.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFailureInTheTransaction_LeavesNeitherTheChangeNorItsAudit(bool atAudit)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string version = await s.Data.ETagAsync(s.Data.A);
        int auditBefore = (await s.Data.AuditAsync(s.Data.A)).Count;
        string key = NewKey();
        s.Faults.AfterAudit = atAudit;
        s.Faults.AfterOutbox = !atAudit;

        using HttpResponseMessage create = await client.PostWithKeyAsync(Cases, Draft("Synthetic lost"), key);
        using HttpResponseMessage update = await client.PutIfMatchAsync(
            Facts(s.Data.A), Draft("Synthetic lost"), version);

        foreach (HttpResponseMessage response in new[] { create, update })
        {
            await AssertProblemAsync(response, HttpStatusCode.InternalServerError, "unexpected_failure");
            Assert.DoesNotContain(
                Faults.Message, await response.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
        }

        Assert.Equal(1, await s.Data.CaseCountAsync(s.Data.A));
        Assert.Equal(version, await s.Data.ETagAsync(s.Data.A));
        Assert.Empty(await s.Data.HistoryAsync(s.Data.A.CaseId));
        Assert.Equal(auditBefore, (await s.Data.AuditAsync(s.Data.A)).Count);
        Assert.Empty(await s.Data.OutboxAsync(s.Data.A));
        Assert.Equal(0, await s.Data.ReceiptCountAsync(s.Data.A));

        // Nothing was left behind, so the same key now creates the draft.
        s.Faults.AfterAudit = s.Faults.AfterOutbox = false;
        using HttpResponseMessage retried = await client.PostWithKeyAsync(Cases, Draft("Synthetic lost"), key);
        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        Assert.False(retried.Headers.Contains("Idempotency-Replayed"));
    }

    [Fact]
    public async Task IfSigningInCannotBeAudited_NoSessionIsCreated()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        s.Faults.AfterAudit = true;

        InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => s.SignedInAsync(s.Data.A));

        Assert.Equal(Faults.Message, failure.Message);
        await s.Data.ExecuteAsync(
            "UPDATE dbo.Iam_ReferenceSession SET SessionState = SessionState WHERE AccountId = @id;",
            s.Data.A.Broker.AccountId, rows: 0);
        Assert.Empty(await s.Data.AuditAsync(s.Data.A));
    }

    [Fact]
    public async Task AuditRecordsAndReceipts_AreReadableOnlyWithinTheirTenant()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient asA = await s.SignedInAsync(s.Data.A);
        using HttpClient asB = await s.SignedInAsync(s.Data.B);
        using HttpResponseMessage a = await asA.PostWithKeyAsync(Cases, Draft("Synthetic A"), NewKey());
        using HttpResponseMessage b = await asB.PostWithKeyAsync(Cases, Draft("Synthetic B"), NewKey());
        string connectionString = schema.RequireConnectionString();
        TestTenant tenant = TestTenant.For(s.Data.A.Broker.TenantId);

        await using AudDbContext audit = AudDbContext.Create(connectionString, tenant);
        await using OperationsDbContext operations = OperationsDbContext.Create(connectionString, tenant);
        await using AudDbContext unscopedAudit = AudDbContext.Create(connectionString);
        await using OperationsDbContext unscoped = OperationsDbContext.Create(connectionString);

        List<AuditEnvelope> visible = await audit.AuditEnvelopes.ToListAsync(Cancel);
        Assert.NotEmpty(visible);
        Assert.All(visible, x => Assert.Equal(s.Data.A.Broker.TenantId, x.OwnerTenantId));
        Assert.Equal(
            s.Data.A.Broker.TenantId,
            Assert.Single(await operations.TechnicalReceipts.ToListAsync(Cancel)).OwnerTenantId);
        Assert.Empty(await unscopedAudit.AuditEnvelopes.ToListAsync(Cancel));
        Assert.Empty(await unscoped.TechnicalReceipts.ToListAsync(Cancel));
    }

    // ---- Registration: Draft becomes Open (Phase 08 slice 1; implemented, SQL-unverified) ----

    private static object Complete(
        string address = "Synthetic address", string accidentKind = "TwoVehicle", int vehicleCount = 2) => new
    {
        accidentKind,
        lossKind = "Financial",
        accidentOccurredAt = "2026-01-01T11:30:00+03:30",
        manualAddress = address,
        registrantMobile = "09120000000",
        vehicles = new[] { "Synthetic model one", "Synthetic model two", "Synthetic model three" }
            .Take(vehicleCount).Select(model => new { vehicleModel = model }).ToArray(),
    };

    private static async Task<HttpResponseMessage> CreateAsync(HttpClient client, object facts) =>
        await client.PostWithKeyAsync(Cases, facts, NewKey());

    [Fact]
    public async Task Register_OpensACompleteDraft_WithHistoryAuditAndOutboxInOneTransaction()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpResponseMessage created = await CreateAsync(client, Complete());

        using HttpResponseMessage response = await client.PostIfMatchAsync(
            $"{created.Headers.Location}/register", created.Headers.ETag!.Tag);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = await ReadBodyAsync(response);
        Guid caseId = body.GetProperty("caseId").GetGuid();
        Assert.Equal("Open", body.GetProperty("state").GetString());
        Assert.NotEqual(created.Headers.ETag, response.Headers.ETag);

        CaseHistory[] history = [.. (await s.Data.HistoryAsync(caseId)).OrderBy(x => x.OccurredAt)];
        CaseHistory registered = history[^1];
        Assert.Equal("CaseRegistered", registered.ChangeKind);
        Assert.Equal("Draft", registered.BeforeState);
        Assert.Equal("Open", registered.AfterState);
        Assert.Equal(s.Data.A.Broker.AccountId, registered.ActorAccountId);
        AuditEnvelope audit = Assert.Single(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "Case.Register");
        Assert.Equal(caseId, audit.ResourceId);
        Assert.Equal(response.Headers.ETag!.Tag.Trim('"'), audit.ResourceVersion);
        Assert.Contains(await s.Data.OutboxAsync(s.Data.A), x => x.EventType == "Case.Registered" && x.SourceId == caseId);
    }

    [Fact]
    public async Task Create_KeepsTheRegistrantMobileAndTheVehiclesInOrder()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage created = await CreateAsync(client, Complete());

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using HttpResponseMessage read = await client.GetAsync(created.Headers.Location, Cancel);
        JsonElement body = await ReadBodyAsync(read);
        Assert.Equal("09120000000", body.GetProperty("registrantMobile").GetString());
        Assert.Equal(
            ["Synthetic model one", "Synthetic model two"],
            body.GetProperty("vehicles").EnumerateArray().Select(x => x.GetProperty("vehicleModel").GetString()));
    }

    [Fact]
    public async Task Update_ReplacesTheWholeSetOfVehicles()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpResponseMessage created = await CreateAsync(client, Complete());

        using HttpResponseMessage response = await client.PutIfMatchAsync(
            $"{created.Headers.Location}/accident-facts",
            new { accidentKind = "Collision", vehicles = new[] { new { vehicleModel = "Synthetic only one" } } },
            created.Headers.ETag!.Tag);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement vehicles = (await ReadBodyAsync(response)).GetProperty("vehicles");
        Assert.Equal("Synthetic only one", Assert.Single(vehicles.EnumerateArray()).GetProperty("vehicleModel").GetString());
        using HttpResponseMessage read = await client.GetAsync(created.Headers.Location, Cancel);
        Assert.Single((await ReadBodyAsync(read)).GetProperty("vehicles").EnumerateArray());
    }

    [Theory]
    [InlineData("9120000000")]
    [InlineData("0912000000a")]
    [InlineData("08120000000")]
    [InlineData("+989120000000")]
    public async Task Create_RefusesAMalformedMobile(string mobile)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await CreateAsync(client, new { registrantMobile = mobile });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_request");
        Assert.Equal(1, await s.Data.CaseCountAsync(s.Data.A));
    }

    [Fact]
    public async Task Create_RefusesTooManyVehiclesAndABlankModel()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage many = await CreateAsync(
            client, Complete(vehicleCount: 3));
        using HttpResponseMessage blank = await CreateAsync(client, new { vehicles = new[] { new { vehicleModel = "  " } } });

        await AssertProblemAsync(many, HttpStatusCode.BadRequest, "invalid_request");
        Assert.True((await ReadBodyAsync(many)).GetProperty("errors").TryGetProperty("vehicles", out _));
        await AssertProblemAsync(blank, HttpStatusCode.BadRequest, "invalid_request");
        Assert.Equal(1, await s.Data.CaseCountAsync(s.Data.A));
    }

    [Fact]
    public async Task Update_RefusesTheThirdVehicleAndKeepsTheOriginalVersion()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string etag = await s.Data.ETagAsync(s.Data.A);
        using HttpResponseMessage changed = await client.PutIfMatchAsync(
            Facts(s.Data.A), Complete(vehicleCount: 3), etag);

        await AssertProblemAsync(changed, HttpStatusCode.BadRequest, "invalid_request");
        Assert.True((await ReadBodyAsync(changed)).GetProperty("errors").TryGetProperty("vehicles", out _));
        Assert.Equal(etag, await s.Data.ETagAsync(s.Data.A));
        Assert.Empty(await s.Data.HistoryAsync(s.Data.A.CaseId));
    }

    [Theory]
    [InlineData("SingleVehicle")]
    [InlineData("Pedestrian")]
    [InlineData("FixedObject")]
    public async Task Register_AccidentsWithOneVehicleNeedOnlyThatVehicle(string type)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpResponseMessage draft = await CreateAsync(client, Complete(accidentKind: type, vehicleCount: 1));
        using HttpResponseMessage registered = await client.PostIfMatchAsync(
            $"{draft.Headers.Location}/register", draft.Headers.ETag!.Tag);

        Assert.Equal(HttpStatusCode.OK, registered.StatusCode);
        Assert.Single((await ReadBodyAsync(registered)).GetProperty("vehicles").EnumerateArray());
    }

    [Fact]
    public async Task Register_RejectsBothAMissingSecondVehicleAndAPersistedThirdVehicle()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpResponseMessage incomplete = await CreateAsync(client, Complete(vehicleCount: 1));
        using HttpResponseMessage incompleteRegistration = await client.PostIfMatchAsync(
            $"{incomplete.Headers.Location}/register", incomplete.Headers.ETag!.Tag);
        await AssertProblemAsync(incompleteRegistration, HttpStatusCode.BadRequest, "invalid_request");
        Assert.True((await ReadBodyAsync(incompleteRegistration)).GetProperty("errors").TryGetProperty("vehicles", out _));

        using HttpResponseMessage existing = await CreateAsync(client, Complete());
        Guid caseId = (await ReadBodyAsync(existing)).GetProperty("caseId").GetGuid();
        Guid tenantId = s.Data.A.Broker.TenantId;
        // A draft stored by the earlier limit must stay readable and repairable.
        await using (CaseDbContext cases = CaseDbContext.Create(schema.RequireConnectionString(), TestTenant.For(tenantId)))
        {
            cases.CaseVehicles.Add(new CaseVehicle
            {
                OwnerTenantId = tenantId,
                CaseId = caseId,
                VehicleId = Guid.NewGuid(),
                Position = 3,
                VehicleModel = "Legacy synthetic model three",
            });
            await cases.SaveChangesAsync(Cancel);
        }

        using HttpResponseMessage refused = await client.PostIfMatchAsync(
            $"{existing.Headers.Location}/register", existing.Headers.ETag!.Tag);
        await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_request");
        Assert.True((await ReadBodyAsync(refused)).GetProperty("errors").TryGetProperty("vehicles", out _));
        using HttpResponseMessage old = await client.GetAsync(existing.Headers.Location, Cancel);
        Assert.Equal("Draft", (await ReadBodyAsync(old)).GetProperty("state").GetString());
        Assert.Equal(3, (await ReadBodyAsync(old)).GetProperty("vehicles").GetArrayLength());

        using HttpResponseMessage corrected = await client.PutIfMatchAsync(
            $"{existing.Headers.Location}/accident-facts", Complete(), old.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, corrected.StatusCode);
        using HttpResponseMessage registered = await client.PostIfMatchAsync(
            $"{existing.Headers.Location}/register", corrected.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, registered.StatusCode);
    }

    [Fact]
    public async Task Register_RefusesAnIncompleteDraft_NamingTheMissingFields_AndChangesNothing()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpResponseMessage created = await CreateAsync(client, new { lossKind = "Bodily" });
        int auditBefore = (await s.Data.AuditAsync(s.Data.A)).Count;

        using HttpResponseMessage response = await client.PostIfMatchAsync(
            $"{created.Headers.Location}/register", created.Headers.ETag!.Tag);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_request");
        string[] fields = [.. (await ReadBodyAsync(response)).GetProperty("errors").EnumerateObject().Select(x => x.Name)];
        Assert.Equal(
            ["accidentKind", "accidentOccurredAt", "manualAddress", "registrantMobile", "vehicles"],
            fields.Order(StringComparer.Ordinal));
        using HttpResponseMessage read = await client.GetAsync(created.Headers.Location, Cancel);
        Assert.Equal("Draft", (await ReadBodyAsync(read)).GetProperty("state").GetString());
        Assert.Equal(created.Headers.ETag, read.Headers.ETag);
        Assert.Equal(auditBefore, (await s.Data.AuditAsync(s.Data.A)).Count);
    }

    [Fact]
    public async Task Register_RefusesAnAccidentTimeInTheFuture()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpResponseMessage created = await CreateAsync(client, new
        {
            accidentKind = "Collision",
            lossKind = "Financial",
            accidentOccurredAt = "2999-01-01T00:00:00+03:30",
            manualAddress = "Synthetic address",
            registrantMobile = "09120000000",
            vehicles = new[] { new { vehicleModel = "Synthetic model" } },
        });

        using HttpResponseMessage response = await client.PostIfMatchAsync(
            $"{created.Headers.Location}/register", created.Headers.ETag!.Tag);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_request");
        Assert.Equal(
            "accidentOccurredAt",
            Assert.Single((await ReadBodyAsync(response)).GetProperty("errors").EnumerateObject()).Name);
    }

    [Fact]
    public async Task Register_NeedsTheCurrentVersion_AndWorksOnlyOnce()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpResponseMessage created = await CreateAsync(client, Complete());
        string path = $"{created.Headers.Location}/register";

        using HttpResponseMessage without = await client.PostIfMatchAsync(path);
        using HttpResponseMessage wildcard = await client.PostIfMatchAsync(path, "*");
        using HttpResponseMessage stale = await client.PostIfMatchAsync(path, "\"AAAAAAAAAAA\"");

        await AssertProblemAsync(without, HttpStatusCode.PreconditionRequired, "precondition_required");
        await AssertProblemAsync(wildcard, HttpStatusCode.PreconditionFailed, "stale_version");
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");

        using HttpResponseMessage first = await client.PostIfMatchAsync(path, created.Headers.ETag!.Tag);
        using HttpResponseMessage again = await client.PostIfMatchAsync(path, first.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        await AssertProblemAsync(again, HttpStatusCode.Conflict, "case_not_draft");
        using HttpResponseMessage edit = await client.PutIfMatchAsync(
            $"{created.Headers.Location}/accident-facts", Complete("Synthetic later"), first.Headers.ETag!.Tag);
        await AssertProblemAsync(edit, HttpStatusCode.Conflict, "case_not_draft");
    }

    [Fact]
    public async Task Register_OfAnotherTenantsCase_LooksLikeACaseThatDoesNotExist()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await client.PostIfMatchAsync(
            $"{Cases}/{s.Data.B.CaseId}/register", "\"AAAAAAAAAAA\"");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "resource_unavailable");
        Assert.DoesNotContain(await s.Data.AuditAsync(s.Data.B), x => x.ActionCode == "Case.Register");
    }

    private static object Draft(string address) => new
    {
        lossKind = "Financial",
        accidentOccurredAt = "2026-01-01T11:30:00+03:30",
        manualAddress = address,
    };

    private static string NewKey() => Guid.NewGuid().ToString("N");

    private static string Facts(SeededTenant tenant) => $"/api/cases/{tenant.CaseId}/accident-facts";

    /// <summary>Two committed tenants and a running API in which a test can inject a failure.</summary>
    private sealed class Scenario(TwoTenants data, ApiTestHost host, Faults faults) : IAsyncDisposable
    {
        internal TwoTenants Data => data;

        internal ApiTestHost Host => host;

        internal Faults Faults => faults;

        internal static async Task<Scenario> StartAsync(SqlSchemaFixture schema, bool enableMap = false)
        {
            string connectionString = schema.RequireConnectionString();
            TwoTenants data = await TwoTenants.SeedAsync(connectionString);
            Faults faults = new();
            ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString)
            {
                WithProviders = true,
                ServeStaticAssets = true,
                ConfigureServices = services =>
                {
                    faults.Register(services);
                    if (enableMap) services.AddSingleton<ICaseAddressLookup>(new SyntheticFrame());
                },
            });
            return new Scenario(data, host, faults);
        }

        internal Task<HttpClient> SignedInAsync(SeededTenant tenant) => host.SignedInAsync(
            tenant.Broker.AccountId, tenant.Broker.MembershipId, tenant.Broker.OrganizationId);

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await data.DisposeAsync();
        }
    }
}
