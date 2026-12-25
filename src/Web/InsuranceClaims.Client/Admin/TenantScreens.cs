using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Admin;

internal static class TenantScreens
{
    internal static AdminScreen? Find(string section, Guid? id) => (section, id) switch
    {
        ("domains", null) => new("دامنه‌های کارگزاری", "api/organization/domains",
            [new("hostname", "نام دامنه"), new("isActive", "فعال")], "offset", "nextOffset")
        {
            Lead = "ثبت و فعال‌سازی دامنه با فرمان محلی استقرار و تأیید HTTPS انجام می‌شود.",
            RowLinks = row => row.Id("domainId") is Guid domain ? [new("وضعیت دامنه", $"administration/domains/{domain}")] : [],
        },
        ("domains", Guid domain) => new("وضعیت دامنهٔ کارگزاری", $"api/organization/domains/{domain}",
            [new("hostname", "نام دامنه"), new("isActive", "فعال")])
        {
            Single = true,
            Links = [new("فهرست دامنه‌ها", "administration/domains")],
            Commands = (row, _, tag) => row.Flag("canDeactivate") && tag is not null
                ? [new("غیرفعال‌سازی دامنه", $"api/organization/domains/{domain}/deactivate", HttpMethod.Post, tag, null, [])] : [],
        },
        ("brokerage-delegations", null) => DelegationScreens.List(),
        ("insurer-delegations", null) => DelegationScreens.List(insurer: true),
        ("brokerage-delegations", Guid grant) => DelegationScreens.Detail(grant),
        ("insurer-delegations", Guid grant) => DelegationScreens.Detail(grant, insurer: true),
        ("brokerage-relationships", null) => Relationships(insurer: false),
        ("insurer-relationships", null) => Relationships(insurer: true),
        _ => null,
    };

    private static AdminScreen Relationships(bool insurer)
    {
        string path = insurer ? "api/insurer/organization-relationships" : "api/organization/relationships";
        return new("روابط سازمانی", path, [new("counterpartyName", "سازمان مقابل"), new("recordedState", "وضعیت"),
            new("brokerageDecision", "تصمیم کارگزاری"), new("insurerDecision", "تصمیم بیمه‌گر"),
            new("effectiveFrom", "شروع"), new("effectiveUntil", "پایان")], "offset", "nextOffset")
        {
            Commands = (row, envelope, _) => envelope.Flag("canApprove") && row.Text("recordedState") == "Pending"
                && row.Text(insurer ? "insurerDecision" : "brokerageDecision") is null
                && row.Id("relationshipId") is Guid id && row.Text("version") is { } version
                    ? [new("تأیید پیشنهاد رابطه", $"{path}/{id}/approve", HttpMethod.Post, $"\"{version}\"",
                        new FreshAction("Relationship.Approve", $"\"{version}\"", "") { RelationshipId = id }, [])]
                    : [],
        };
    }
}
