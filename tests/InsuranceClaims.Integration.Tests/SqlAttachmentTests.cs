using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Doc.Files;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Private attachments over HTTP on the real database (AC-T032-10): only the backend delivers a file,
/// after checking the right and recording the disclosure, and only if a scan result released it.
/// The store is the Dev store in a temporary folder; the scanner answers as each test says.
/// </summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlAttachmentTests(SqlSchemaFixture schema)
{
    private const int Limit = 10 * 1024 * 1024;
    private const string Pdf = "application/pdf";

    private static readonly byte[] Content = Encoding.ASCII.GetBytes("%PDF-1.7 synthetic attachment 8c1f");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ACleanFile_IsStoredPrivately_Listed_AndDelivered_WithItsAudit()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage uploaded = await UploadAsync(client, s.Data.A.CaseId, Content, Pdf, "گزارش.pdf");

        Assert.Equal(HttpStatusCode.Created, uploaded.StatusCode);
        JsonElement body = await ReadBodyAsync(uploaded);
        Guid id = body.GetProperty("attachmentId").GetGuid();
        Assert.Equal("Available", body.GetProperty("state").GetString());
        Assert.Equal(Content.Length, body.GetProperty("sizeBytes").GetInt32());
        Assert.Equal(ContentPath(s.Data.A.CaseId, id), uploaded.Headers.Location!.OriginalString);

        // One file, in the folder of its tenant, and no answer says where.
        string file = Assert.Single(s.Folder.Files);
        Assert.Equal(s.Data.A.Broker.TenantId.ToString("N"), Path.GetFileName(Path.GetDirectoryName(file)));
        Assert.DoesNotContain(
            Path.GetFileName(file), await uploaded.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);

        FileObject stored = await s.StoredFileAsync(id);
        Assert.Equal("Available", stored.AvailabilityState);
        Assert.Equal(ScriptedScanner.Evidence, stored.InspectionEvidenceRef);
        Assert.Equal(SHA256.HashData(Content), stored.ContentSha256);

        using HttpResponseMessage list = await client.GetAsync(ListPath(s.Data.A.CaseId), Cancel);
        JsonElement item = Assert.Single((await ReadBodyAsync(list)).GetProperty("items").EnumerateArray());
        Assert.Equal(id, item.GetProperty("attachmentId").GetGuid());
        Assert.Equal("گزارش.pdf", item.GetProperty("fileName").GetString());
        Assert.DoesNotContain(
            Path.GetFileName(file), await list.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);

        using HttpResponseMessage download = await client.GetAsync(ContentPath(s.Data.A.CaseId, id), Cancel);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(Content, await download.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal(Pdf, download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("گزارش.pdf", download.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.True(download.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(download.Headers.GetValues("X-Content-Type-Options")));

        List<AuditEnvelope> audit = await s.AuditOfAsync(id);
        Assert.Equal(
            ["A Document.UploadAttachment", "A Document.RecordScanResult", "B Document.Download"],
            audit.Select(x => $"{x.EvidenceClass} {x.ActionCode}"));
        Assert.All(audit, x => Assert.Equal(s.Data.A.Broker.TenantId, x.OwnerTenantId));
        Assert.Equal(s.Data.A.Broker.AccountId, audit[0].ActorAccountId);
        Assert.Equal("FileScanner", audit[1].ServiceActor);
        Assert.Equal("Clean", audit[1].OutcomeCode);
        Assert.Equal(s.Data.A.Broker.AccountId, audit[2].ActorAccountId);
    }

    [Fact]
    public async Task EveryDownload_IsRecorded_AndARangeGetsTheWholeFile()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid id = await UploadedAsync(client, s.Data.A.CaseId);

        using HttpResponseMessage first = await client.GetAsync(ContentPath(s.Data.A.CaseId, id), Cancel);
        using HttpRequestMessage ranged = new(HttpMethod.Get, ContentPath(s.Data.A.CaseId, id));
        ranged.Headers.Range = new RangeHeaderValue(0, 3);
        using HttpResponseMessage second = await client.SendAsync(ranged, Cancel);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(Content, await second.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal(2, (await s.AuditOfAsync(id)).Count(x => x.EvidenceClass == "B"));
    }

    [Fact]
    public async Task AnotherTenant_Gets404_ForEveryOperation_LikeSomethingThatDoesNotExist()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient asA = await s.SignedInAsync(s.Data.A);
        using HttpClient asB = await s.SignedInAsync(s.Data.B);
        Guid id = await UploadedAsync(asA, s.Data.A.CaseId);

        using HttpResponseMessage list = await asB.GetAsync(ListPath(s.Data.A.CaseId), Cancel);
        using HttpResponseMessage upload = await UploadAsync(asB, s.Data.A.CaseId, Content, Pdf, "synthetic.pdf");
        using HttpResponseMessage download = await asB.GetAsync(ContentPath(s.Data.A.CaseId, id), Cancel);
        using HttpResponseMessage throughOwnCase = await asB.GetAsync(ContentPath(s.Data.B.CaseId, id), Cancel);
        using HttpResponseMessage missing = await asB.GetAsync(
            ContentPath(s.Data.B.CaseId, Guid.NewGuid()), Cancel);
        using HttpResponseMessage ownList = await asB.GetAsync(ListPath(s.Data.B.CaseId), Cancel);

        foreach (HttpResponseMessage response in new[] { list, upload, download, throughOwnCase, missing })
        {
            await AssertProblemAsync(response, HttpStatusCode.NotFound, "resource_unavailable");
        }

        Assert.Empty((await ReadBodyAsync(ownList)).GetProperty("items").EnumerateArray());
        Assert.Single(s.Folder.Files);
        Assert.DoesNotContain(await s.Data.AuditAsync(s.Data.B), x => x.ActionCode.StartsWith("Document.", StringComparison.Ordinal));
    }

    /// <summary>An attachment is reached only through the case it belongs to.</summary>
    [Fact]
    public async Task AnAttachmentThroughAnotherCaseOfTheSameTenant_Is404()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid id = await UploadedAsync(client, s.Data.A.CaseId);
        using HttpResponseMessage other = await client.PostWithKeyAsync(
            "/api/cases", new { manualAddress = "Synthetic second case" }, Guid.NewGuid().ToString("N"));
        Guid otherCase = (await ReadBodyAsync(other)).GetProperty("caseId").GetGuid();

        using HttpResponseMessage response = await client.GetAsync(ContentPath(otherCase, id), Cancel);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "resource_unavailable");
    }

    [Fact]
    public async Task WithoutASession_EveryOperationIs401_AndNothingIsStored()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient signedIn = await s.SignedInAsync(s.Data.A);
        Guid id = await UploadedAsync(signedIn, s.Data.A.CaseId);
        using HttpClient anonymous = s.Host.Anonymous();

        using HttpResponseMessage list = await anonymous.GetAsync(ListPath(s.Data.A.CaseId), Cancel);
        using HttpResponseMessage upload = await UploadAsync(anonymous, s.Data.A.CaseId, Content, Pdf, "synthetic.pdf");
        using HttpResponseMessage download = await anonymous.GetAsync(ContentPath(s.Data.A.CaseId, id), Cancel);

        foreach (HttpResponseMessage response in new[] { list, upload, download })
        {
            await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "authentication_required");
        }

        Assert.Single(s.Folder.Files);
        Assert.DoesNotContain(await s.AuditOfAsync(id), x => x.EvidenceClass == "B");
    }

    /// <summary>The stored file has no address of its own.</summary>
    [Fact]
    public async Task TheStoredFile_IsNotServedFromAnyPublicPath()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid id = await UploadedAsync(client, s.Data.A.CaseId);
        string reference = (await s.StoredFileAsync(id)).StorageRef;
        using HttpClient anonymous = s.Host.Anonymous();

        foreach (string path in new[] { $"/{reference}", $"/files/{reference}", $"/DevFiles/{reference}" })
        {
            using HttpResponseMessage response = await anonymous.GetAsync(path, Cancel);

            Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.DoesNotContain(
                "synthetic attachment", await response.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task UntilAResultIsRecorded_TheNewFileIsInQuarantine()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        HttpStatusCode during = default;
        string? stateDuringScan = null;
        s.Scanner.Answer = async () =>
        {
            // The scanner is still working: the record exists and the file is asked for.
            using HttpResponseMessage list = await client.GetAsync(ListPath(s.Data.A.CaseId), Cancel);
            JsonElement item = (await ReadBodyAsync(list)).GetProperty("items")[0];
            stateDuringScan = item.GetProperty("state").GetString();
            using HttpResponseMessage download = await client.GetAsync(
                ContentPath(s.Data.A.CaseId, item.GetProperty("attachmentId").GetGuid()), Cancel);
            during = download.StatusCode;
            return new FileScanResult(FileScanVerdict.Clean, ScriptedScanner.Evidence);
        };

        Guid id = await UploadedAsync(client, s.Data.A.CaseId);

        Assert.Equal("Quarantined", stateDuringScan);
        Assert.Equal(HttpStatusCode.Conflict, during);
        using HttpResponseMessage after = await client.GetAsync(ContentPath(s.Data.A.CaseId, id), Cancel);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    [Theory]
    [InlineData("no result", false)]
    [InlineData("scanner failure", false)]
    [InlineData("clean without evidence", false)]
    [InlineData("rejected", true)]
    public async Task AFileNotReportedClean_StaysInQuarantine_AndCannotBeDownloaded(string answer, bool recorded)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        s.Scanner.Answer = () => answer switch
        {
            "no result" => Task.FromResult(FileScanResult.NoResult),
            "scanner failure" => throw new InvalidOperationException("Synthetic scanner failure"),
            "clean without evidence" => Task.FromResult(new FileScanResult(FileScanVerdict.Clean, null)),
            _ => Task.FromResult(new FileScanResult(FileScanVerdict.Rejected, ScriptedScanner.Evidence)),
        };

        using HttpResponseMessage uploaded = await UploadAsync(client, s.Data.A.CaseId, Content, Pdf, "synthetic.pdf");

        Assert.Equal(HttpStatusCode.Created, uploaded.StatusCode);
        JsonElement body = await ReadBodyAsync(uploaded);
        Assert.Equal("Quarantined", body.GetProperty("state").GetString());
        Guid id = body.GetProperty("attachmentId").GetGuid();
        using HttpResponseMessage download = await client.GetAsync(ContentPath(s.Data.A.CaseId, id), Cancel);
        await AssertProblemAsync(download, HttpStatusCode.Conflict, "file_quarantined");

        FileObject stored = await s.StoredFileAsync(id);
        Assert.Equal("Quarantined", stored.AvailabilityState);
        Assert.Equal(recorded ? ScriptedScanner.Evidence : null, stored.InspectionEvidenceRef);
        Assert.Equal(
            recorded
                ? ["Document.UploadAttachment", "Document.RecordScanResult"]
                : ["Document.UploadAttachment"],
            (await s.AuditOfAsync(id)).Select(x => x.ActionCode));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileOverTheLimit_Is413_AndNothingIsKept(bool lengthNotStated)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await UploadAsync(
            client, s.Data.A.CaseId, PdfOfSize(Limit + 1), Pdf, "synthetic.pdf", lengthNotStated);

        await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, "payload_limit");
        await s.AssertNothingWasAddedAsync();
    }

    [Fact]
    public async Task AFileOfExactlyTheLimit_IsAccepted()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await UploadAsync(
            client, s.Data.A.CaseId, PdfOfSize(Limit), Pdf, "synthetic.pdf");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    // A type that is not allowed.
    [InlineData("text/plain", "synthetic.txt", "%PDF-")]
    [InlineData("text/html", "synthetic.html", "<html>")]
    [InlineData("image/svg+xml", "synthetic.svg", "<svg>")]
    [InlineData("application/octet-stream", "synthetic.pdf", "%PDF-")]
    // An allowed type with a name that says otherwise.
    [InlineData("application/pdf", "synthetic.exe", "%PDF-")]
    [InlineData("application/pdf", "synthetic", "%PDF-")]
    // An allowed type and name with other content.
    [InlineData("application/pdf", "synthetic.pdf", "MZ synthetic program")]
    [InlineData("image/png", "synthetic.png", "%PDF-")]
    public async Task ADisallowedFile_Is415_AndNothingIsKept(string mediaType, string name, string start)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await UploadAsync(
            client, s.Data.A.CaseId, Encoding.ASCII.GetBytes(start), mediaType, name);

        await AssertProblemAsync(response, HttpStatusCode.UnsupportedMediaType, "unsupported_media");
        await s.AssertNothingWasAddedAsync();
    }

    [Theory]
    [InlineData(null, 5)]
    [InlineData("synthetic.pdf", 0)]
    public async Task AFileWithoutANameOrWithoutContent_Is400(string? name, int length)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await UploadAsync(
            client, s.Data.A.CaseId, Content[..length], Pdf, name);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_request");
        await s.AssertNothingWasAddedAsync();
    }

    [Fact]
    public async Task Upload_WithoutTheCsrfToken_Is400()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");

        using HttpResponseMessage response = await UploadAsync(client, s.Data.A.CaseId, Content, Pdf, "synthetic.pdf");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery_rejected");
        await s.AssertNothingWasAddedAsync();
    }

    [Fact]
    public async Task ARoleThatMayOnlyRead_CanDownloadButNotUpload_AndWithoutAnyRoleNeither()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid id = await UploadedAsync(client, s.Data.A.CaseId);
        await s.Data.RevokeRolesAsync(s.Data.A.Broker);
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.Broker, TenantOperations.ReadCase);

        using HttpResponseMessage upload = await UploadAsync(client, s.Data.A.CaseId, Content, Pdf, "synthetic.pdf");
        using HttpResponseMessage download = await client.GetAsync(ContentPath(s.Data.A.CaseId, id), Cancel);
        await s.Data.RevokeRolesAsync(s.Data.A.Broker);
        using HttpResponseMessage revoked = await client.GetAsync(ContentPath(s.Data.A.CaseId, id), Cancel);

        await AssertProblemAsync(upload, HttpStatusCode.Forbidden, "permission_denied");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
        Assert.Single(s.Folder.Files);
    }

    [Fact]
    public async Task ARegisteredCase_StillTakesNewFiles()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        await s.Data.ExecuteAsync(
            "UPDATE dbo.Case_CaseRecord SET State = 'Open', RegisteredAt = SYSUTCDATETIME() WHERE CaseId = @id;",
            s.Data.A.CaseId);

        using HttpResponseMessage response = await UploadAsync(client, s.Data.A.CaseId, Content, Pdf, "synthetic.pdf");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Single(s.Folder.Files);
    }

    // The test host runs as Production, so a Dev scanner's mark must release nothing there.
    [Fact]
    public async Task AFileOnlyTheDevScannerPassed_CannotBeDownloadedOutsideDevelopment()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpResponseMessage uploaded = await UploadAsync(client, s.Data.A.CaseId, Content, Pdf, "synthetic.pdf");
        Guid id = (await ReadBodyAsync(uploaded)).GetProperty("attachmentId").GetGuid();
        // Only the uploaded file: the seeded case already has a file object of its own.
        await s.Data.ExecuteAsync(
            "UPDATE dbo.Doc_FileObject SET InspectionEvidenceRef = 'dev-scanner:not-a-real-scan' WHERE FileId = @id;",
            (await s.StoredFileAsync(id)).FileId);

        using HttpResponseMessage response = await client.GetAsync(ContentPath(s.Data.A.CaseId, id), Cancel);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "file_quarantined");
        Assert.DoesNotContain(await s.AuditOfAsync(id), x => x.ActionCode == "Document.Download");
    }

    [Fact]
    public async Task ACaseThatIsClosed_TakesNoNewFile()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        await s.Data.ExecuteAsync(
            "UPDATE dbo.Case_CaseRecord SET State = 'Closed' WHERE CaseId = @id;", s.Data.A.CaseId);

        using HttpResponseMessage response = await UploadAsync(client, s.Data.A.CaseId, Content, Pdf, "synthetic.pdf");

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "case_not_accepting_documents");
        await s.AssertNothingWasAddedAsync();
    }

    [Fact]
    public async Task WithoutAConfiguredStore_UploadIs503_WithAClearReason()
    {
        await using Scenario s = await Scenario.StartAsync(schema, withStore: false);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await UploadAsync(client, s.Data.A.CaseId, Content, Pdf, "synthetic.pdf");

        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "file_storage_unavailable");
        Assert.Contains("no private file store is configured", s.Host.Logs.All, StringComparison.Ordinal);
        await s.AssertNothingWasAddedAsync();
    }

    [Fact]
    public async Task WithoutAConfiguredScanner_UploadIs503_WithAClearReason()
    {
        await using Scenario s = await Scenario.StartAsync(schema, withScanner: false);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await UploadAsync(client, s.Data.A.CaseId, Content, Pdf, "synthetic.pdf");

        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "file_scanner_unavailable");
        Assert.Contains("no file scanner is configured", s.Host.Logs.All, StringComparison.Ordinal);
        await s.AssertNothingWasAddedAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AStoredFileThatWasChangedOrLost_IsNotDelivered(bool changed)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid id = await UploadedAsync(client, s.Data.A.CaseId);
        string file = Assert.Single(s.Folder.Files);
        if (changed)
        {
            await File.WriteAllBytesAsync(file, Encoding.ASCII.GetBytes("%PDF- synthetic replacement"), Cancel);
        }
        else
        {
            File.Delete(file);
        }

        using HttpResponseMessage response = await client.GetAsync(ContentPath(s.Data.A.CaseId, id), Cancel);

        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "file_storage_unavailable");
        Assert.DoesNotContain(await s.AuditOfAsync(id), x => x.EvidenceClass == "B");
    }

    [Fact]
    public async Task IfTheDisclosureCannotBeRecorded_NoByteIsSent()
    {
        await using Scenario s = await Scenario.StartAsync(schema, disclosureFails: true);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid id = await UploadedAsync(client, s.Data.A.CaseId);

        using HttpResponseMessage response = await client.GetAsync(ContentPath(s.Data.A.CaseId, id), Cancel);

        await AssertProblemAsync(response, HttpStatusCode.InternalServerError, "unexpected_failure");
        Assert.DoesNotContain(
            "synthetic attachment", await response.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
    }

    [Fact]
    public async Task IfTheUploadCannotBeAudited_NeitherRecordNorFileRemains()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        s.Faults.AfterAudit = true;

        using HttpResponseMessage response = await UploadAsync(client, s.Data.A.CaseId, Content, Pdf, "synthetic.pdf");

        await AssertProblemAsync(response, HttpStatusCode.InternalServerError, "unexpected_failure");
        await s.AssertNothingWasAddedAsync();
    }

    /// <summary>The whole path with the two Dev providers switched on by configuration.</summary>
    [Fact]
    public async Task InDevelopment_WithTheDevProviders_ACleanFileIsDelivered_AndTheTestVirusIsNot()
    {
        string connectionString = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connectionString);
        using TemporaryFolder folder = new();
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString)
        {
            Environment = "Development",
            WithProviders = true,
            UseDevFileStore = true,
            UseDevScanner = true,
            DevStorePath = folder.Path,
        });
        using HttpClient client = await host.SignedInAsync(
            data.A.Broker.AccountId, data.A.Broker.MembershipId, data.A.Broker.OrganizationId);

        Guid clean = await UploadedAsync(client, data.A.CaseId);
        using HttpResponseMessage infected = await UploadAsync(
            client, data.A.CaseId,
            Encoding.ASCII.GetBytes("%PDF- EICAR-STANDARD-ANTIVIRUS-TEST-FILE"), Pdf, "synthetic.pdf");

        using HttpResponseMessage delivered = await client.GetAsync(ContentPath(data.A.CaseId, clean), Cancel);
        using HttpResponseMessage refused = await client.GetAsync(infected.Headers.Location, Cancel);
        Assert.Equal(HttpStatusCode.OK, delivered.StatusCode);
        await AssertProblemAsync(refused, HttpStatusCode.Conflict, "file_quarantined");
    }

    [Fact]
    public async Task EveryFile_IsReachedByPaging_AlsoPastTheFirstHundred()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid[] added = await s.AddFilesAsync(105);
        string path = ListPath(s.Data.A.CaseId);

        JsonElement first = await PageAsync(string.Empty);
        JsonElement last = await PageAsync("?offset=100");
        JsonElement middle = await PageAsync("?offset=15&limit=15");

        // The seeded case has a document of its own.
        Assert.Equal(105, first.GetProperty("total").GetInt32());
        Assert.Equal(100, first.GetProperty("items").GetArrayLength());
        Assert.Equal(100, first.GetProperty("nextOffset").GetInt32());
        Assert.Equal(105, last.GetProperty("total").GetInt32());
        Assert.Equal(5, last.GetProperty("items").GetArrayLength());
        Assert.False(last.TryGetProperty("nextOffset", out _));
        Guid[] all = [.. Ids(first), .. Ids(last)];
        Assert.Equal(105, all.Distinct().Count());
        Assert.Empty(added.Except(all));
        Assert.Equal(all[15..30], Ids(middle));
        Assert.Equal(30, middle.GetProperty("nextOffset").GetInt32());

        foreach (string wrong in new[] { "?offset=-1", "?limit=0", "?limit=101" })
        {
            using HttpResponseMessage refused = await client.GetAsync(path + wrong, Cancel);
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_request");
        }

        using HttpClient other = await s.SignedInAsync(s.Data.B);
        using HttpResponseMessage foreign = await other.GetAsync(path + "?offset=100", Cancel);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");

        async Task<JsonElement> PageAsync(string query)
        {
            using HttpResponseMessage response = await client.GetAsync(path + query, Cancel);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await ReadBodyAsync(response);
        }

        static Guid[] Ids(JsonElement page) =>
            [.. page.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("attachmentId").GetGuid())];
    }

    private static string ListPath(Guid caseId) => $"/api/cases/{caseId}/attachments";

    private static string ContentPath(Guid caseId, Guid id) => $"/api/cases/{caseId}/attachments/{id}/content";

    private static byte[] PdfOfSize(int size)
    {
        byte[] content = new byte[size];
        "%PDF-"u8.CopyTo(content);
        return content;
    }

    private static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client, Guid caseId, byte[] content, string mediaType, string? name,
        bool lengthNotStated = false)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, ListPath(caseId))
        {
            Content = new ByteArrayContent(content),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        if (name is not null)
        {
            request.Content.Headers.ContentDisposition =
                new ContentDispositionHeaderValue("attachment") { FileNameStar = name };
        }

        if (lengthNotStated)
        {
            request.Headers.TransferEncodingChunked = true;
        }

        return await client.SendAsync(request, Cancel);
    }

    private static async Task<Guid> UploadedAsync(HttpClient client, Guid caseId)
    {
        using HttpResponseMessage response = await UploadAsync(client, caseId, Content, Pdf, "synthetic.pdf");
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadBodyAsync(response)).GetProperty("attachmentId").GetGuid();
    }

    private sealed class FailingDisclosureAudit : IDisclosureAudit
    {
        public Task RecordDisclosureAsync(AuditEffect disclosure, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Faults.Message);
    }

    /// <summary>Two committed tenants, a running API, a private folder and a scanner the test controls.</summary>
    private sealed class Scenario(
        string connectionString,
        TwoTenants data,
        ApiTestHost host,
        TemporaryFolder folder,
        ScriptedScanner scanner,
        Faults faults) : IAsyncDisposable
    {
        internal TwoTenants Data => data;

        internal ApiTestHost Host => host;

        internal TemporaryFolder Folder => folder;

        internal ScriptedScanner Scanner => scanner;

        internal Faults Faults => faults;

        internal static async Task<Scenario> StartAsync(
            SqlSchemaFixture schema,
            bool withStore = true,
            bool withScanner = true,
            bool disclosureFails = false)
        {
            string connectionString = schema.RequireConnectionString();
            TwoTenants data = await TwoTenants.SeedAsync(connectionString);
            TemporaryFolder folder = new();
            ScriptedScanner scanner = new();
            Faults faults = new();
            ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString)
            {
                WithProviders = true,
                ConfigureServices = services =>
                {
                    faults.Register(services);
                    if (withStore)
                    {
                        services.AddSingleton<IPrivateFileStore>(
                            new DevLocalFileStore(folder.Path, AppContext.BaseDirectory));
                    }

                    if (withScanner)
                    {
                        services.AddSingleton<IFileScanner>(scanner);
                    }

                    if (disclosureFails)
                    {
                        services.AddSingleton<IDisclosureAudit>(new FailingDisclosureAudit());
                    }
                },
            });
            return new Scenario(connectionString, data, host, folder, scanner, faults);
        }

        internal Task<HttpClient> SignedInAsync(SeededTenant tenant) => host.SignedInAsync(
            tenant.Broker.AccountId, tenant.Broker.MembershipId, tenant.Broker.OrganizationId);

        /// <summary>Released files of case A, written directly; many share one creation time.</summary>
        internal async Task<Guid[]> AddFilesAsync(int count)
        {
            await using DocDbContext doc = DocDbContext.Create(connectionString, TestTenant.For(data.A.Broker.TenantId));
            DateTimeOffset start = new(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);
            var added = Enumerable.Range(0, count).Select(index =>
            {
                DateTimeOffset at = start.AddMinutes(index / 10);
                FileObject file = new()
                {
                    OwnerTenantId = data.A.Broker.TenantId, CaseId = data.A.CaseId, FileId = Guid.NewGuid(),
                    StorageRef = $"synthetic/{Guid.NewGuid():N}", ByteLength = 1, ValidatedMediaType = Pdf,
                    ContentSha256 = SHA256.HashData([1]), InspectionEvidenceRef = ScriptedScanner.Evidence,
                    AvailabilityState = "Available", CreatedAt = at,
                };
                Document document = new()
                {
                    OwnerTenantId = file.OwnerTenantId, CaseId = file.CaseId, DocumentId = Guid.NewGuid(),
                    DocumentCategory = "CaseAttachment", CreatedAt = at,
                };
                DocumentVersion version = new()
                {
                    OwnerTenantId = file.OwnerTenantId, CaseId = file.CaseId, DocumentId = document.DocumentId,
                    VersionId = Guid.NewGuid(), FileId = file.FileId, VersionDisposition = "Current",
                    DisplayName = $"synthetic-{index}.pdf", CreatedByAccountId = data.A.Broker.AccountId, CreatedAt = at,
                };
                return (file, document, version);
            }).ToArray();
            doc.AddRange(added.Select(x => x.file));
            doc.AddRange(added.Select(x => x.document));
            doc.AddRange(added.Select(x => x.version));
            await doc.SaveChangesAsync(Cancel);
            foreach (var (_, document, version) in added)
            {
                document.CurrentVersionId = version.VersionId;
            }

            await doc.SaveChangesAsync(Cancel);
            return [.. added.Select(x => x.document.DocumentId)];
        }

        /// <summary>Read past the tenant filter, to check what really happened.</summary>
        internal async Task<FileObject> StoredFileAsync(Guid attachmentId)
        {
            await using DocDbContext doc = DocDbContext.Create(connectionString);
            Guid fileId = await doc.DocumentVersions.IgnoreQueryFilters()
                .Where(x => x.DocumentId == attachmentId).Select(x => x.FileId).SingleAsync(Cancel);
            return await doc.FileObjects.IgnoreQueryFilters().AsNoTracking()
                .SingleAsync(x => x.FileId == fileId, Cancel);
        }

        internal async Task<List<AuditEnvelope>> AuditOfAsync(Guid attachmentId)
        {
            await using AudDbContext audit = AudDbContext.Create(connectionString);
            return await audit.AuditEnvelopes.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.ResourceId == attachmentId)
                .OrderBy(x => x.OccurredAt).ToListAsync(Cancel);
        }

        /// <summary>Tenant A still has only the one record it was seeded with, and no stored file.</summary>
        internal async Task AssertNothingWasAddedAsync()
        {
            await using DocDbContext doc = DocDbContext.Create(connectionString);
            Guid tenant = data.A.Broker.TenantId;
            Assert.Equal(1, await doc.FileObjects.IgnoreQueryFilters().CountAsync(x => x.OwnerTenantId == tenant, Cancel));
            Assert.Equal(1, await doc.Documents.IgnoreQueryFilters().CountAsync(x => x.OwnerTenantId == tenant, Cancel));
            Assert.Empty(folder.Files);
            Assert.DoesNotContain(
                await data.AuditAsync(data.A), x => x.ActionCode.StartsWith("Document.", StringComparison.Ordinal));
        }

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await data.DisposeAsync();
            folder.Dispose();
        }
    }
}
