using System.Text.Json;
using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Admin;

internal static class PlatformScreens
{
    private const string Prefix = "api/platform/";
    private const string Bootstrap = "\"0\"";
    private static readonly AdminLink[] Navigation =
    [
        new("سازمان‌ها", "platform"),
        new("حساب‌های کارکنان", "platform/accounts"),
        new("اعطای نقش سراسری", "platform/role-grants"),
        new("روابط سازمانی", "platform/relationships"),
        new("قابلیت‌های اختیاری", "platform/features"),
        new("پیکربندی سرویس‌ها", "platform/providers"),
    ];
    private static readonly AdminColumn[] OrganizationFields =
        [new("displayName", "سازمان"), new("organizationType", "نوع"), new("accessState", "وضعیت")];
    private static readonly AdminColumn[] MembershipFields =
        [new("state", "وضعیت"), new("roles", "نقش‌ها"), new("effectiveFrom", "شروع"), new("effectiveUntil", "پایان")];
    private static readonly AdminColumn[] GrantFields =
        [new("roleCode", "نقش"), new("accountId", "شناسهٔ حساب"), new("grantState", "وضعیت"),
         new("grantedAt", "زمان اعطا"), new("revokedAt", "زمان لغو")];

    internal static AdminScreen? Find(string section, Guid? id, string? view, Guid? subject) => (section, id, view, subject) switch
    {
        ("organizations", null, null, null) => Organizations(),
        ("organizations", Guid org, null, null) => Organization(org),
        ("organizations", Guid org, "memberships", null) => Memberships(org),
        ("organizations", Guid org, "membership-grants", Guid member) => MembershipGrants(org, member),
        ("organizations", Guid org, "permissions", Guid role) => Permissions(org, role),
        ("organizations", Guid org, "access-history", null) => History(org),
        ("organizations", Guid org, "subscription", null) => Subscription(org),
        ("organizations", Guid org, "delegations", null) => DelegationScreens.List(organizationId: org),
        ("organizations", Guid org, "delegations", Guid grant) => DelegationScreens.Detail(grant, organizationId: org),
        ("accounts", null, null, null) => new AdminScreen("حساب‌های کارکنان", Prefix + "accounts",
            [new("loginIdentifier", "شناسهٔ ورود"), new("accountStatus", "وضعیت")])
        {
            RowLinks = row => MemberLink(row, "accountId", "عضویت‌های حساب", "platform/accounts"),
        },
        ("accounts", Guid account, null, null) => new AdminScreen("عضویت‌های حساب کارکنان", Prefix + $"accounts/{account}/memberships",
            [new("organizationName", "سازمان"), new("organizationType", "نوع"), .. MembershipFields])
        {
            RowLinks = row => MemberLink(row, "organizationId", "نمای سازمان", "platform/organizations"),
        },
        ("role-grants", null, null, null) => new AdminScreen("اعطای نقش سراسری", Prefix + "role-grants", GrantFields)
        {
            RowLinks = row => MemberLink(row, "grantId", "جزئیات اعطا", "platform/role-grants"),
        },
        ("role-grants", Guid grant, null, null) => new AdminScreen("جزئیات اعطای نقش سراسری", Prefix + $"role-grants/{grant}",
            [.. GrantFields, new("effectiveFrom", "شروع"), new("effectiveUntil", "پایان"),
             new("grantedByAccountId", "حساب اعطاکننده"), new("revokedByAccountId", "حساب لغوکننده")]) { Single = true },
        ("relationships", null, null, null) => new AdminScreen("روابط سازمانی سراسری", Prefix + "organization-relationships",
            [new("brokerageName", "کارگزاری"), new("insurerName", "بیمه‌گر"), new("recordedState", "وضعیت"),
             new("effectiveFrom", "شروع"), new("effectiveUntil", "پایان")])
        {
            RowLinks = row => MemberLink(row, "relationshipId", "سوابق تصمیم", "platform/relationships"),
        },
        ("relationships", Guid relation, null, null) => new AdminScreen("سوابق تصمیم رابطه", Prefix + $"organization-relationships/{relation}/history",
            [new("approvalSide", "طرف تصمیم"), new("approvalOutcome", "نتیجه"), new("decidedAt", "زمان تصمیم"),
             new("proposalVersionId", "نسخهٔ پیشنهاد")]),
        ("providers", null, null, null) => new AdminScreen("پیکربندی سرویس‌ها", Prefix + "providers",
            [new("service", "سرویس"), new("configured", "پیکربندی شده"), new("development", "جانشین توسعه")])
            { Lead = "اتصال واقعی هر سرویس جداگانه بررسی می‌شود." },
        ("features", var scope, var feature, null) => FeatureScreens.Find(scope ?? Guid.Empty, feature),
        ("feature-history", Guid scope, string feature, null) => FeatureScreens.Find(scope, feature, history: true),
        _ => null,
    } is { } screen ? screen with { Tabs = Navigation } : null;

    private static AdminScreen Organizations() => new("ادارهٔ پلتفرم و فهرست سازمان‌ها", Prefix + "organizations", OrganizationFields)
    {
        Lead = "سازمان‌ها، حساب‌های کارکنان، روابط و قابلیت‌های سراسری.",
        RowLinks = row => MemberLink(row, "organizationId", "ادارهٔ سازمان", "platform/organizations"),
        HeaderCommands = (_, _) =>
        {
            Guid id = Guid.NewGuid();
            return [OrgCommand(id, "", "ایجاد سازمان", "Create", Bootstrap, HttpMethod.Post,
                [new("organizationType", "نوع سازمان", "choice", Choices: new Dictionary<string, string>
                    { ["Brokerage"] = "کارگزاری", ["InsuranceCompany"] = "شرکت بیمه" }),
                 new("displayName", "نام سازمان")], $"platform/organizations/{id}")];
        },
    };

    private static AdminScreen Organization(Guid id) => new("ادارهٔ سازمان", OrgPath(id), [.. OrganizationFields,
        new("suspensionKind", "نوع تعلیق"), new("stateEffectiveAt", "زمان اثر"), new("initialAdministratorGrantId", "اعطای اختیار مدیر نخست")])
    {
        Single = true,
        RowLinks = row =>
        {
            string root = $"platform/organizations/{id}";
            List<AdminLink> links = [new("عضویت‌ها و نقش‌ها", root + "/memberships"),
                new("تاریخچهٔ وضعیت", root + "/access-history"), new("تفویض اختیار", root + "/delegations")];
            if (row.Text("organizationType") == "Brokerage")
            {
                links.Add(new("سوابق اشتراک", root + "/subscription"));
                links.Add(new("برند", root + "/brand"));
                links.Add(new("قابلیت‌های اختیاری کارگزاری", $"platform/features/{id}"));
            }
            return [.. links];
        },
        Commands = (row, _, tag) =>
        {
            if (tag is null) return [];
            List<AdminCommand> commands = [OrgCommand(id, "", "ویرایش سازمان", "Update", tag, HttpMethod.Put,
                [new("displayName", "نام سازمان", Initial: row.Text("displayName"))])];
            if (row.Text("accessState") == "Active")
            {
                commands.Add(OrgCommand(id, "/suspend", "تعلیق سازمان", "Suspend", tag, HttpMethod.Post,
                    [new("suspensionKind", "نوع تعلیق", "choice", Choices: new Dictionary<string, string>
                        { ["Commercial"] = "تجاری", ["Security"] = "امنیتی" }),
                     new("decisionReference", "شناسهٔ تصمیم مصوب", "id")]));
                if (row.Id("initialAdministratorGrantId") is null)
                {
                    var insurer = row.Text("organizationType") == "InsuranceCompany";
                    commands.Add(OrgCommand(id, "/initial-admin", "انتصاب مدیر نخست", "AssignInitialAdmin", tag, HttpMethod.Post,
                        [new("accountId", "شناسهٔ حساب کارکنان", "id"),
                         new("nominationEvidenceId", "شناسهٔ مدرک معرفی مدیر", "id", Required: insurer)]));
                }
            }
            else if (row.Text("accessState") == "Suspended")
            {
                commands.Add(OrgCommand(id, "/reactivate", "بازیابی سازمان", "Reactivate", tag, HttpMethod.Post,
                    [new("decisionReference", "شناسهٔ تصمیم مصوب", "id")]));
            }
            return [.. commands];
        },
    };

    private static AdminScreen Memberships(Guid org) => new("عضویت‌های سازمان", OrgPath(org) + "/memberships",
        [new("loginIdentifier", "شناسهٔ ورود"), new("accountId", "شناسهٔ حساب"), .. MembershipFields])
    {
        RowLinks = row => MemberLink(row, "membershipId", "سوابق اعطای نقش", $"platform/organizations/{org}/membership-grants"),
    };

    private static AdminScreen MembershipGrants(Guid org, Guid member) => new("سوابق اعطای نقش عضویت",
        OrgPath(org) + $"/memberships/{member}/role-grants",
        [new("roleTypeCode", "نقش"), new("grantState", "وضعیت"), new("effectiveFrom", "شروع"),
         new("effectiveUntil", "پایان"), new("grantEvidence.occurredAt", "زمان ثبت اعطا"),
         new("revocationEvidence.occurredAt", "زمان ثبت لغو")])
    {
        RowLinks = row => MemberLink(row, "roleId", "مجوزهای نقش", $"platform/organizations/{org}/permissions"),
    };

    private static AdminScreen Permissions(Guid org, Guid role) => new("فهرست مجوزهای نقش", OrgPath(org) + $"/roles/{role}/permissions",
        [new("operationCode", "عملیات"), new("permittedResourceKind", "منبع"),
         new("permissionPolicyVersion", "نسخهٔ سیاست"), new("delegationEligible", "قابل تفویض"), new("effectiveUntil", "پایان")]);

    private static AdminScreen History(Guid org) => new("تاریخچهٔ وضعیت سازمان", OrgPath(org) + "/access-history",
        [new("accessState", "وضعیت"), new("suspensionKind", "نوع تعلیق"), new("decisionReference", "شناسهٔ تصمیم"),
         new("occurredAt", "زمان ثبت")]);

    private static AdminScreen Subscription(Guid org) => new("سوابق اشتراک کارگزاری", OrgPath(org) + "/subscription",
        [new("versionNumber", "نسخه"), new("periodStart", "آغاز"), new("periodEnd", "پایان"),
         new("subscriptionStatus", "وضعیت"), new("decisionReference", "شناسهٔ تصمیم")], "beforeVersion", "nextBeforeVersion")
    {
        HeaderCommands = (_, tag) => tag is null ? [] :
            [OrgCommand(org, "/subscription", "ثبت دورهٔ اشتراک", "RecordSubscription", tag, HttpMethod.Post,
                [new("periodStart", "آغاز دوره", "date"), new("periodEnd", "پایان دوره", "date"),
                 new("subscriptionStatus", "کد وضعیت مصوب", MaxLength: 32), new("decisionReference", "شناسهٔ تصمیم مصوب", "id")])],
    };

    private static AdminCommand OrgCommand(Guid id, string suffix, string label, string operation,
        string version, HttpMethod method, AdminField[] fields, string? redirect = null) =>
        new(label, OrgPath(id) + suffix, method, version,
            new FreshAction("PlatformOrganization." + operation, version, "") { OrganizationId = id }, fields, redirect);

    private static string OrgPath(Guid id) => Prefix + $"organizations/{id}";

    private static AdminLink[] MemberLink(JsonElement row, string idKey, string title, string prefix) =>
        row.Id(idKey) is Guid id ? [new(title, $"{prefix}/{id}")] : [];
}
