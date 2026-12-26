using System.Net;
using System.Text.Json;
using Bunit;
using InsuranceClaims.Client.Portal;
using InsuranceClaims.Client.Review;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Components.Forms;
using Xunit;

namespace InsuranceClaims.Client.Tests;

public sealed class PortalTests : ClientTestContext
{
    private const string Prefix = "/b/test-a/api/personal";
    private const string Cases = Prefix + "/cases";
    private const string Session = "/b/test-a/api/auth/session";
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
    private readonly Guid caseId = Guid.NewGuid();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DirectDecisionUsesTheCaseVersionAndTheExactParty(bool revoke)
    {
        Guid party = Guid.NewGuid(), reference = Guid.NewGuid();
        string path = $"/api/cases/{caseId}/parties/{party}/personal-grants" + (revoke ? "/revoke" : "");
        Server.Answer(path, HttpStatusCode.Forbidden, ScriptedServer.Problem(403, "permission_denied"));
        var api = Services.GetRequiredService<CaseReviewApi>();
        var result = await api.ChangeGrantAsync(caseId, new(party, revoke, reference, "123456"), "\"case1\"",
            Xunit.TestContext.Current.CancellationToken);
        Assert.False(result.Succeeded);
        var sent = Assert.Single(Server.Posts);
        Assert.Equal("synthetic-csrf", sent.CsrfToken);
        Assert.Equal("\"case1\"", sent.IfMatch);
        Assert.Equal(path, sent.Path);
        using var json = JsonDocument.Parse(sent.Body);
        Assert.Equal(reference, json.RootElement.GetProperty(revoke ? "decisionReference" : "evidenceId").GetGuid());
        Assert.Single(json.RootElement.EnumerateObject());
    }

    [Fact]
    public void RepresentativeAloneIsNotADirectGrantCandidate()
    {
        Guid representative = Guid.NewGuid();
        var page = Render<DirectGrantForm>(p => p.Add(x => x.CaseId, caseId).Add(x => x.Version, "\"case1\"")
            .Add(x => x.Parties, [new CaseParty(representative, "نماینده", null, null, ["Representative"], null)]));
        Assert.DoesNotContain(representative.ToString(), page.Markup);
        Assert.Empty(page.FindAll("#grant-reference"));
    }

    private void Ok(string path, object value, string? tag = null) =>
        Server.Answer(path, HttpStatusCode.OK, JsonSerializer.Serialize(value, JsonSerializerOptions.Web), eTag: tag);

    private IRenderedComponent<Routes> Personal()
    {
        Ok(Session, new { authLevel = "Otp" });
        Ok(Prefix + "/notifications/unread-count", new { unreadCount = 1 });
        Ok(Cases, new { items = new[] { Summary() }, nextOffset = (int?)null });
        Navigation.NavigateTo("/b/test-a/sign-in?personal=true");
        return Render<Routes>(p => p.Add(x => x.BrandKey, "test-a"));
    }

    private object Summary() => new
    {
        caseId, status = "InProgress", internalNotes = "UNTRUSTED",
        parties = new[] { new { side = "InjuredParty", roles = new[] { "Driver" } } }
    };

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public void LostGrantOrSessionClearsTrackingAndNeverFallsBackToStaff(HttpStatusCode status)
    {
        Server.Answer($"{Cases}/{caseId}", status);
        var page = Personal();
        var card = page.WaitForElement($"[data-tracking='{caseId}']");
        Assert.DoesNotContain("UNTRUSTED", page.Markup);
        card.Click();
        page.WaitForAssertion(() => Assert.DoesNotContain(caseId.ToString(), page.Markup));
        if (status == HttpStatusCode.Unauthorized) page.WaitForElement("#personal-mobile");
        Assert.DoesNotContain(Server.Requests, r => r.Path.StartsWith("/api/cases") || r.Path.Contains("document-requests"));
    }

    [Fact]
    public void StaleUploadNeedsAReReadAndNeverAutomaticallyReplays()
    {
        var requestId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        string tracking = $"{Cases}/{caseId}";
        string requests = tracking + "/document-requests";
        string request = $"{requests}/{requestId}";
        string response = $"{request}/items/{itemId}/responses";
        Ok(tracking, Summary());
        Ok(requests, new { items = new[] { new { requestId, state = "Open", createdAt = Now } }, nextOffset = (int?)null });
        Ok(request, new
        {
            requestId, state = "Open", createdAt = Now,
            items = new[] { new { itemId, description = "تصویر", category = "عکس", isRequired = true,
                responseState = "CorrectionRequired", submittedAt = Now } }
        }, "\"r1\"");
        Ok("/b/test-a/api/auth/antiforgery", new { headerName = "X-CSRF-TOKEN", token = "scoped" });
        Server.Answer(response, HttpStatusCode.PreconditionFailed);
        var page = Personal();
        page.WaitForElement($"[data-tracking='{caseId}']").Click();
        page.WaitForElement($"[data-request='{requestId}']").Click();
        var picker = page.WaitForComponent<InputFile>();
        picker.UploadFiles(InputFileContent.CreateFromText("example", "image.png", contentType: "image/png"));
        page.WaitForElement($"[data-item='{itemId}'] button").Click();
        page.WaitForAssertion(() => Assert.Contains("نسخه تغییر کرده", page.Markup));
        Assert.Empty(page.FindAll("input[type=file]"));
        var sent = Assert.Single(Server.Posts);
        Assert.Equal(response, sent.Path);
        Assert.Equal("\"r1\"", sent.IfMatch);
        Assert.Equal("scoped", sent.CsrfToken);
    }

    [Fact]
    public void UntrustedNoticeCannotProvideAResourceLinkAndRevocationRemovesTheRow()
    {
        const string path = "/api/notifications";
        Guid notificationId = Guid.NewGuid();
        Server.SignedIn = true;
        Ok(path, new { items = new[] { new { notificationId, createdAt = Now, readAt = (DateTimeOffset?)null,
            preview = "UNTRUSTED", destination = "/cases/" + caseId } }, total = 1 });
        Server.Answer($"{path}/{notificationId}/read", HttpStatusCode.NotFound);
        Navigation.NavigateTo("/notifications");
        var page = Render<Routes>();
        var row = page.WaitForElement($"[data-notice='{notificationId}']");
        Assert.Null(row.QuerySelector("a"));
        Assert.DoesNotContain("UNTRUSTED", row.TextContent);
        row.QuerySelector("button")!.Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll("[data-notice]")));
        Assert.Equal("synthetic-csrf", Assert.Single(Server.Posts).CsrfToken);
        Assert.DoesNotContain(Server.Requests, r => r.Path.Contains(caseId.ToString()));
    }

    [Fact]
    public void OnlyPlatformReportsCanIncludeAuthorizedOrganizationFilters()
    {
        Guid brokerage = Guid.NewGuid(), insurer = Guid.NewGuid();
        var report = new ReportDefinition("platform/", "payments");
        Assert.Equal($"from=2026-03-21&before=2026-03-22&state=Valid&brokerageOrganizationId={brokerage}&insurerOrganizationId={insurer}",
            report.Filter("۱۴۰۵/۱/۱", "۱۴۰۵/۱/۲", "Valid", "", brokerage.ToString(), insurer.ToString()));
        Assert.Null(report.Filter("۱۴۰۵/۱/۲", "۱۴۰۵/۱/۱", "", "", "", ""));
        Assert.Null(report.Filter("", "", "Draft", "", "", ""));
        Assert.Null(report.Filter("", "", "", "bad", "", ""));
        Assert.Equal("", new ReportDefinition("insurer/", "referrals").Filter("", "", "", "", brokerage.ToString(), insurer.ToString()));
    }

    [Fact]
    public void DashboardOnlyOffersSuccessfulReportsAndQueues()
    {
        Server.SignedIn = true;
        Server.CanReadCaseNav = Server.CanReadMemberNav = Server.CanReadInboxNav = false;
        Server.CanReadReferralNav = true;
        Server.Answer("/api/cases/summary", HttpStatusCode.Forbidden);
        foreach (var report in ReportDefinition.All)
        {
            if (report.Scope == "insurer/") Ok("/" + report.Path, Sample(1));
            else Server.Answer("/" + report.Path, HttpStatusCode.Forbidden);
        }
        var page = Render<Routes>();
        page.WaitForElement(".metric");
        Assert.Equal("reports?view=insurer/referrals", Assert.Single(page.FindAll(".metric")).GetAttribute("href"));
        Assert.NotNull(page.Find(".portal a[href='insurer/claim-referrals']"));
        Assert.Equal("insurer/claim-referrals?state=Submitted", Assert.Single(page.FindAll(".waiting a")).GetAttribute("href"));
        Assert.Empty(page.FindAll("a[href=notifications], a[href=cases], a[href=members]"));
    }

    private object Sample(int total) => new
    {
        generatedAt = Now, counts = new[] { new { state = "Submitted", count = total } },
        validAmountRials = (string?)null, items = new[] { new { id = caseId, state = "Submitted", recordedAt = Now,
            paymentDate = (DateOnly?)null, amountRials = (string?)null, ownerTenantId = (Guid?)null } },
        nextOffset = total > 20 ? 20 : (int?)null
    };

    [Fact]
    public void RevokedReportLinkCannotSilentlySwitchScope()
    {
        Server.SignedIn = true;
        Ok("/api/reports/payments", Sample(1));
        Server.Answer("/api/platform/reports/payments", HttpStatusCode.Forbidden);
        Navigation.NavigateTo("/reports?view=platform/payments");
        var page = Render<Routes>();
        page.WaitForAssertion(() => Assert.Contains("گزارش درخواستی در دسترس نیست", page.Markup));
        Assert.Empty(page.FindAll("#report-filters, [data-record]"));
        Assert.DoesNotContain(caseId.ToString(), page.Markup);
    }

    [Fact]
    public void ARowOfTheBrokeragesReport_LeadsToItsCase_WhenTheServerNamesIt()
    {
        Server.SignedIn = true;
        Guid payment = Guid.NewGuid();
        object Report(Guid? of) => new
        {
            generatedAt = Now, counts = new[] { new { state = "Valid", count = 1 } }, validAmountRials = "1",
            items = new[] { new { id = payment, state = "Valid", recordedAt = Now, paymentDate = (DateOnly?)null,
                amountRials = "1", ownerTenantId = (Guid?)null, caseId = of } }, nextOffset = (int?)null,
        };
        foreach (string kind in new[] { "cases", "assessments", "referrals" })
        {
            Server.Answer("/api/reports/" + kind, HttpStatusCode.Forbidden);
        }

        Ok("/api/reports/payments", Report(caseId));
        Ok("/api/reports/payments", Report(caseId));
        Ok("/api/reports/payments", Report(null));
        Navigation.NavigateTo("/reports?view=payments");
        var page = Render<Routes>();

        Assert.Equal($"cases/{caseId}", page.WaitForElement("[data-record] a").GetAttribute("href"));
        page.Find("#report-filters").Submit();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll("[data-record] a")));
        Assert.Single(page.FindAll("[data-record]"));
    }

    [Fact]
    public void ReportPagesKeepTheAppliedScopeAndDropRowsWhenPermissionEnds()
    {
        Server.SignedIn = true;
        // An insurer session: it reads referrals and no cases of a brokerage.
        Server.CanReadCaseNav = false;
        Server.CanReadReferralNav = true;
        const string path = "/api/insurer/reports/referrals";
        Ok(path, Sample(21));
        Ok(path, Sample(21));
        Ok(path, Sample(21));
        Server.Answer(path, HttpStatusCode.Forbidden);
        Navigation.NavigateTo("/reports");
        var page = Render<Routes>();
        page.WaitForElement("#report-state").Change("Submitted");
        page.Find("#report-filters").Submit();
        page.Find("#report-state").Change("Accepted");
        page.Find("#report-next").Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll("[data-record]")));
        Assert.Equal("?offset=20&limit=20&state=Submitted", Server.Requests.Last(r => r.Path == path).Query);
        Assert.Empty(page.FindAll("[download]"));
        Assert.DoesNotContain(Server.Requests, r => r.Path.Contains("export") || r.Path.Contains("feature-flags"));
    }

    [Fact]
    public void AccidentFormNamesEveryMissingFieldInPersianAndKeepsWhatWasEntered()
    {
        Server.Answer("/registrations/options", HttpStatusCode.OK, """{"accidentKinds":["TwoVehicle"],"lossKinds":["Financial"]}""");
        var form = Render<AccidentPreparation>(p => p.Add(x => x.Path, "registrations").AddCascadingValue(new InsuranceClaims.Client.Branding.BrandSettings(null, null)));
        form.WaitForElement("#prep-address").Change("نشانی ساختگی");
        Assert.True(form.Find("form").HasAttribute("novalidate"));
        form.Find("#prep-kind").Change("TwoVehicle");
        form.Find("#prep-when").Change("۱۴۰۵/۱۳/۴۵ ۱۰:۰۰");
        form.Find("form").Submit();

        Assert.Equal(["prep-side-error", "prep-loss-error", "prep-when-error", "prep-vehicle-error", "prep-second-error"],
            form.FindAll(".field-error").Select(x => x.Id));
        Assert.Equal("true", form.Find("#prep-when").GetAttribute("aria-invalid"));
        Assert.Equal("prep-when-hint prep-when-error", form.Find("#prep-when").GetAttribute("aria-describedby"));

        form.Find("#prep-side").Change("زیان‌دیده");
        form.Find("#prep-loss").Change("Financial");
        form.Find("#prep-when").Change("۱۴۰۴/۱۰/۱۱ ۱۰:۰۰");
        form.Find("#prep-vehicle").Change("خودروی یک");
        form.Find("#prep-second").Change("خودروی دو");
        form.Find("form").Submit();
        Assert.Contains("مرور پیش از ثبت", form.Markup);
        form.FindAll(".toolbar button")[0].Click();
        Assert.Equal("نشانی ساختگی", form.Find("#prep-address").GetAttribute("value"));
        Assert.Empty(Server.Posts);
    }
}
