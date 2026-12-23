using System.Net;
using Bunit;
using InsuranceClaims.Client.Claims;
using Xunit;

namespace InsuranceClaims.Client.Tests;

public sealed class FinanceTests : ClientTestContext
{
    [Fact]
    public void UnknownAndNegativeBalancesRetainExactUnits()
    {
        var component = Render<FinancialAmounts>(p => p.Add(x => x.Summary,
            new FinancialSummary(null, "9007199254740993", "-1", null, "1", null, null)));
        string text = component.Find("dl").TextContent;
        // What the server did not give is named once, never shown as an amount.
        Assert.Equal("نامشخص: مبلغ مصوب بیمه‌گر، کسری پرداخت", component.Find(".financial-unknown").TextContent);
        Assert.Equal(3, component.FindAll("dl > div").Count);
        Assert.Contains("۹٬۰۰۷٬۱۹۹٬۲۵۴٬۷۴۰٬۹۹۳ ریال", text);
        Assert.Contains("−۰٫۱ تومان", text);
    }

    [Fact]
    public void QuantitiesAndEstimatesUseThePersianSeparators()
    {
        Assert.Equal("۱٬۲۳۴٬۵۶۷", Resources.PersianDigits.Count(1234567));
        Assert.Equal("۱۲٬۳۴۵٫۶ تومان", Assessments.AssessmentText.Amount(123456));
        Assert.Equal("۰ تومان", Assessments.AssessmentText.Amount(0));
    }

    [Fact]
    public void RetryUsesSameKeyAndStaleVersionStopsSubmission()
    {
        const string path = "/api/cases/financial-test";
        Server.Answer(path, HttpStatusCode.Conflict, """{"code":"operation_in_progress"}""");
        Server.Answer(path, HttpStatusCode.PreconditionFailed, """{"code":"stale_version"}""");
        var command = new FinancialCommand("ثبت", path.TrimStart('/'), "\"v1\"",
            x => new { x.Reason }, Idempotent: true);
        var form = Render<FinancialCommandForm>(p => p.Add(x => x.CaseId, Guid.NewGuid()).Add(x => x.Command, command));
        form.Find("input").Input("بررسی مغایرت");
        form.Find("dialog button.button").Click();
        form.Find("dialog button.button").Click();
        var posts = Server.Posts.Where(x => x.Path == path).ToList();
        Assert.Equal(2, posts.Count);
        Assert.NotNull(posts[0].IdempotencyKey);
        Assert.Equal(posts[0].IdempotencyKey, posts[1].IdempotencyKey);
        Assert.Equal("\"v1\"", posts[1].IfMatch);
        Assert.True(form.Find("dialog button.button").HasAttribute("disabled"));
    }
}
