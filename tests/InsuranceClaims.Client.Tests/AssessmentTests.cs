using System.Net;
using Bunit;
using Xunit;

namespace InsuranceClaims.Client.Tests;

/// <summary>The assessor's workspace with a draft that was saved before.</summary>
public sealed class AssessmentTests : ClientTestContext
{
    private const string Assignment = "11111111-2222-4333-8444-555555555555";
    private const string Case = "22222222-2222-4333-8444-555555555555";
    private const string File = "33333333-2222-4333-8444-555555555555";

    /// <summary>Taking a file out is a change that is not saved, so the report can no longer be sent.</summary>
    [Fact]
    public void ASavedDraft_CanBeSent_UntilItsAttachmentsChange()
    {
        IRenderedComponent<Routes> page = Open();

        page.WaitForElement("[data-open-dialog=submit-assessment]");
        Assert.Contains("۹٬۴۲۰٬۰۰۰ تومان", page.Find("#submit-assessment").TextContent);
        page.WaitForAssertion(() => Assert.Contains("rear.jpg", page.Find("#assessment-form label.check bdi").TextContent));

        page.FindAll("#assessment-form label.check").Single(x => x.TextContent.Trim() == "rear.jpg")
            .QuerySelector("input")!.Change(false);

        page.WaitForAssertion(() => Assert.Empty(page.FindAll("[data-open-dialog=submit-assessment]")));
        Assert.Contains("ابتدا پیش‌نویس را ذخیره کنید", page.Find(".form-end").TextContent);
    }

    [Fact]
    public void ADraft_IsNotSent_BeforeTheAssessmentHasStarted()
    {
        IRenderedComponent<Routes> page = Open(progress: "Assigned");

        page.WaitForAssertion(() => Assert.Contains("آغاز ارزیابی", page.Find(".form-end").TextContent));
        Assert.Empty(page.FindAll("[data-open-dialog=submit-assessment]"));
    }

    private IRenderedComponent<Routes> Open(string progress = "InProgress")
    {
        Server.SignedIn = true;
        Server.Answer($"/api/assignments/{Assignment}/report", HttpStatusCode.OK, $$$"""
            {"assignment":{"assignmentId":"{{{Assignment}}}","caseId":"{{{Case}}}","offerId":"{{{Case}}}","state":"Active",
              "acceptedAt":"2026-12-20T08:00:00Z","acceptedByAccountId":"{{{Case}}}","version":"v1","progressState":"{{{progress}}}",
              "case":{"accidentKind":"SingleVehicle","lossKind":"Financial","vehicleModels":["Synthetic model"]}},
             "versions":[{"versionNumber":1,"state":"Draft","estimatedFinancialAmountRials":94200000,"notes":"Synthetic",
              "attachmentIds":["{{{File}}}"],"attachmentVersions":[],"createdAt":"2026-12-20T09:00:00Z","damageItems":[]}]}
            """, eTag: "\"v1\"");
        Server.Answer($"/api/assignments/{Assignment}/attachments", HttpStatusCode.OK, $$"""
            {"items":[{"attachmentId":"{{File}}","fileName":"rear.jpg","mediaType":"image/jpeg","sizeBytes":2048,
              "state":"Available","createdAt":"2026-12-20T08:30:00Z"}]}
            """);
        Navigation.NavigateTo($"/assessments/{Assignment}");
        return Render<Routes>();
    }
}
