using System.Net;
using System.Text.Json;
using Bunit;
using Xunit;

namespace InsuranceClaims.Client.Tests;

public sealed class MemberPagesTests : ClientTestContext
{
    private const string Members = "/api/members";
    private const string Id = "12345678-2222-3333-4444-555555555555";
    private const string Detail = $"{Members}/{Id}";

    [Fact]
    public void ListRequestsTheNextPageAndShowsLocalizedStates()
    {
        Server.Answer(Members, HttpStatusCode.OK, Page(1, 2, Member()));
        Server.Answer(Members, HttpStatusCode.OK, Page(2, 2, Member(state: "Suspended")));
        IRenderedComponent<Routes> page = Open("/members");

        page.WaitForAssertion(() => Assert.Contains("صفحهٔ ۱ از ۲", page.Markup));
        Assert.Equal($"members/{Id}", page.Find("tbody a").GetAttribute("href"));
        Assert.Contains("کارگزار", page.Find("tbody").TextContent);
        // On a phone each row becomes a labelled card, as the case list does, instead of overflowing.
        Assert.NotNull(page.Find(".table-wrap.member-table table"));
        Assert.Equal(["وضعیت", "نقش‌ها"], page.FindAll("tbody td[data-label]").Select(x => x.GetAttribute("data-label")));
        Assert.Empty(page.FindAll("#open-add-member"));
        page.Find("#next-members").Click();

        page.WaitForAssertion(() => Assert.Contains("تعلیق‌شده", page.Find("tbody").TextContent));
        Assert.Contains("صفحهٔ ۲ از ۲", page.Markup);
        Assert.Equal(["?page=1", "?page=2"], Server.Requests.Where(x => x.Path == Members).Select(x => x.Query));
    }

    [Fact]
    public void RefusedListShowsAnAccessibleErrorAndEmptyRetry()
    {
        Server.Answer(Members, HttpStatusCode.Forbidden, ScriptedServer.Problem(403, "permission_denied"));
        Server.Answer(Members, HttpStatusCode.OK, Page(1, 0));
        IRenderedComponent<Routes> page = Open("/members");

        Assert.Contains("مجوز ندارید", page.WaitForElement("[role=alert]").TextContent);
        Assert.Empty(page.FindAll("table, #open-add-member"));
        page.Find("#retry-members").Click();

        Assert.Contains("عضوی برای نمایش وجود ندارد", page.WaitForElement(".state h2").TextContent);
    }

    [Fact]
    public void AddRequiresAnExistingLoginAndRoleAndReusesTheKeyForAnUncertainRetry()
    {
        Server.Answer(Members, HttpStatusCode.OK, Page(1, 0, canAdd: true));
        Server.Answer(Members, HttpStatusCode.ServiceUnavailable, ScriptedServer.Problem(503, "unexpected_failure"));
        Server.Answer(Members, HttpStatusCode.Created, Member(), eTag: "\"v1\"");
        Server.Answer(Detail, HttpStatusCode.OK, Member(), eTag: "\"v1\"");
        IRenderedComponent<Routes> page = Open("/members");
        page.WaitForElement("#open-add-member").Click();
        page.Find("#add-member").Submit();

        page.WaitForElement("#member-login-error");
        page.WaitForElement("#member-roles-error");
        Assert.Empty(Server.Posts);
        Assert.Equal(3, page.FindAll("#add-member input[type=checkbox]").Count);
        Assert.Empty(page.FindAll("input[value=BrokerageAdmin]"));

        page.Find("#member-login").Input("synthetic-staff");
        page.Find("input[value=Operator]").Change(true);
        page.Find("#add-member").Submit();
        page.WaitForElement("#add-member [role=alert]");
        page.Find("#add-member").Submit();

        page.WaitForAssertion(() => Assert.Equal($"/members/{Id}", Path));
        Sent[] attempts = Server.Posts.ToArray();
        Assert.Equal(2, attempts.Length);
        Assert.Matches("^[A-Za-z0-9_-]{8,128}$", attempts[0].IdempotencyKey);
        Assert.Equal(attempts[0].IdempotencyKey, attempts[1].IdempotencyKey);
        Assert.All(attempts, attempt =>
        {
            Assert.Equal("synthetic-csrf", attempt.CsrfToken);
            using JsonDocument body = JsonDocument.Parse(attempt.Body);
            Assert.Equal("synthetic-staff", body.RootElement.GetProperty("loginIdentifier").GetString());
            Assert.Equal("Operator", Assert.Single(body.RootElement.GetProperty("roles").EnumerateArray()).GetString());
        });
    }

    [Fact]
    public void StaleRoleEditRequiresReloadAndSendsTheFreshVersionOnTheNextEdit()
    {
        Server.Answer(Detail, HttpStatusCode.OK, Member(actions: true), eTag: "\"v1\"");
        Server.Answer($"{Detail}/roles", HttpStatusCode.PreconditionFailed, ScriptedServer.Problem(412, "stale_version"));
        Server.Answer(Detail, HttpStatusCode.OK, Member(actions: true), eTag: "\"v2\"");
        Server.Answer($"{Detail}/roles", HttpStatusCode.OK, Member(role: null), eTag: "\"v3\"");
        IRenderedComponent<Routes> page = Open($"/members/{Id}");

        page.WaitForElement("input[value=Broker]").Change(false);
        page.Find("#change-member-roles").Submit();
        Assert.Contains("نسخهٔ تازه", page.WaitForElement("[role=alert]").TextContent);
        Assert.True(page.Find("#change-member-roles button").HasAttribute("disabled"));
        page.Find("#reload-member").Click();
        page.WaitForElement("input[value=Broker]").Change(false);
        page.Find("#change-member-roles").Submit();

        page.WaitForAssertion(() => Assert.Contains("نقش‌ها ذخیره شدند.", page.Markup));
        Sent[] changes = Server.Requests.Where(x => x.Method == HttpMethod.Put).ToArray();
        Assert.Equal(["\"v1\"", "\"v2\""], changes.Select(x => x.IfMatch));
        Assert.All(changes, change =>
        {
            Assert.Equal("synthetic-csrf", change.CsrfToken);
            Assert.Equal("""{"roles":[]}""", change.Body);
        });
    }

    [Fact]
    public void DeactivationRequiresConfirmationAndRemovesTheActionsAfterwards()
    {
        Server.Answer(Detail, HttpStatusCode.OK, Member(actions: true), eTag: "\"v1\"");
        Server.Answer($"{Detail}/deactivate", HttpStatusCode.OK, Member("Inactive", role: null), eTag: "\"v2\"");
        IRenderedComponent<Routes> page = Open($"/members/{Id}");

        page.WaitForElement("#deactivate-member").Click();
        Assert.Empty(Server.Posts);
        page.Find("#confirm-deactivate").Click();

        page.WaitForAssertion(() => Assert.Equal("غیرفعال", page.Find("#member-state").TextContent.Trim()));
        Assert.Empty(page.FindAll("#deactivate-member, #change-member-roles"));
        Sent change = Assert.Single(Server.Posts);
        Assert.Equal("synthetic-csrf", change.CsrfToken);
        Assert.Equal("\"v1\"", change.IfMatch);
    }

    [Fact]
    public void ANewAccount_ShowsItsTemporaryPasswordOnce_AndReusesTheKeyForAnUncertainRetry()
    {
        const string accounts = $"{Members}/accounts";
        Server.Answer(Members, HttpStatusCode.OK, Page(1, 0, canAdd: true));
        Server.Answer(accounts, HttpStatusCode.ServiceUnavailable, ScriptedServer.Problem(503, "unexpected_failure"));
        Server.Answer(accounts, HttpStatusCode.Created, Credential("Synt-hetic"), eTag: "\"v1\"");
        IRenderedComponent<Routes> page = Open("/members");
        page.WaitForElement("#open-create-account").Click();
        page.Find("#create-account").Submit();

        page.WaitForElement("#account-login-error");
        page.WaitForElement("#account-mobile-error");
        page.WaitForElement("#account-roles-error");
        Assert.Empty(Server.Posts);
        Assert.Empty(page.FindAll("input[value=BrokerageAdmin]"));

        page.Find("#account-login").Input("synthetic-staff");
        page.Find("#account-mobile").Input("۰۹۰۰۱۲۳۴۵۶۷");
        page.Find("input[value=Operator]").Change(true);
        page.Find("#create-account").Submit();
        page.WaitForElement("#create-account [role=alert]");
        page.Find("#create-account").Submit();

        Assert.Equal("Synt-hetic", page.WaitForElement("#temporary-password-value").TextContent);
        Assert.Equal($"members/{Id}", page.Find("#open-created-member").GetAttribute("href"));
        Sent[] attempts = [.. Server.Posts];
        Assert.Equal(2, attempts.Length);
        Assert.Equal(attempts[0].IdempotencyKey, attempts[1].IdempotencyKey);
        Assert.All(attempts, x => Assert.Equal(
            """{"loginIdentifier":"synthetic-staff","mobile":"09001234567","roles":["Operator"]}""", x.Body));
    }

    [Fact]
    public void AReset_NeedsAFreshCode_AndShowsTheTemporaryPasswordOnce()
    {
        Server.Answer(Detail, HttpStatusCode.OK, Member(actions: true), eTag: "\"v1\"");
        Server.Answer("/api/auth/fresh-action", HttpStatusCode.Accepted, """{"expiresAt":"2030-01-01T00:00:00Z"}""");
        Server.Answer($"{Detail}/password-reset", HttpStatusCode.OK, Credential("Synt-reset"), eTag: "\"v1\"");
        IRenderedComponent<Routes> page = Open($"/members/{Id}");

        page.WaitForElement("#reset-member-password").Click();
        Assert.Empty(Server.Posts);
        page.Find("#reset-explanation");
        page.Find("input[maxlength='4096']").Input("synthetic-captcha");
        page.FindAll("button").Single(x => x.TextContent.Contains("دریافت کد اقدام")).Click();
        page.WaitForElement("input[autocomplete=one-time-code]").Input("123456");
        page.FindAll("button").Single(x => x.TextContent.Contains("تأیید اقدام")).Click();

        Assert.Equal("Synt-reset", page.WaitForElement("#temporary-password-value").TextContent);
        Assert.Empty(page.FindAll("#reset-member-password"));
        Sent started = Server.Posts.First();
        Assert.Contains("\"operation\":\"Member.ResetPassword\"", started.Body);
        Assert.Contains(Id, started.Body);
        Assert.Equal("\"v1\"", Server.Posts.Last().IfMatch);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DetailUsesTheServerActionsAndRequiresAStrongVersion(bool hasVersion)
    {
        Server.Answer(Detail, HttpStatusCode.OK, Member(), eTag: hasVersion ? "\"v1\"" : "W/\"v1\"");
        IRenderedComponent<Routes> page = Open($"/members/{Id}");

        page.WaitForElement(hasVersion ? "#member-state" : "#reload-member");
        Assert.Empty(page.FindAll("#change-member-roles, #deactivate-member, #reset-member-password"));
    }

    [Fact]
    public void MissingMemberShowsTheSameMessageForAnUnknownOrOtherTenantIdentifier()
    {
        Server.Answer(Detail, HttpStatusCode.NotFound, ScriptedServer.Problem(404, "member_not_found"));
        IRenderedComponent<Routes> page = Open($"/members/{Id}");

        Assert.Contains("در این کارگزاری پیدا نشد", page.WaitForElement("[role=alert]").TextContent);
        Assert.Empty(page.FindAll("#member-state, #change-member-roles, #deactivate-member"));
    }

    private IRenderedComponent<Routes> Open(string address)
    {
        Server.SignedIn = true;
        Navigation.NavigateTo(address);
        return Render<Routes>();
    }

    private static string Page(int page, int total, string? item = null, bool canAdd = false) =>
        $$"""{"items":[{{item}}],"page":{{page}},"pageSize":1,"total":{{total}},"canAdd":{{JsonSerializer.Serialize(canAdd)}}}""";

    private static string Member(string state = "Active", string? role = "Broker", bool actions = false) =>
        JsonSerializer.Serialize(new
        {
            membershipId = Id,
            loginIdentifier = "synthetic-staff",
            state,
            roles = role is null ? [] : new[] { role },
            actions = new { canChangeRoles = actions, canDeactivate = actions, canResetPassword = actions },
        });

    private static string Credential(string password) =>
        $$"""{"member":{{Member()}},"temporaryPassword":"{{password}}","expiresAt":"2030-01-01T00:00:00Z"}""";
}
