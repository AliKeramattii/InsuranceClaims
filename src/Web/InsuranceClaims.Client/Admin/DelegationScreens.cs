using System.Text.Json;
using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Admin;

internal static class DelegationScreens
{
    private static readonly AdminColumn[] Columns = [new("membershipId", "عضویت مقصد"), new("operation", "عملیات"),
        new("roleType", "نقش"), new("isEffective", "معتبر"), new("mayDelegate", "اختیار تفویض"),
        new("effectiveUntil", "پایان"), new("revokedAt", "زمان لغو")];

    internal static AdminScreen List(bool insurer = false, Guid? organizationId = null)
    {
        (string api, string ui) = Paths(insurer, organizationId);
        return new("تفویض اختیار", api, Columns)
        {
            RowLinks = row => row.Id("delegationId") is Guid id ? [new("جزئیات و اقدام", $"{ui}/{id}")] : [],
            HeaderCommands = (result, _) => organizationId is Guid org
                && result.At("grantableOperations") is { ValueKind: JsonValueKind.Array } operations
                && Choices(operations) is { Count: > 0 } choices
                    ? [Grant(api, ui, org, choices)] : [],
        };
    }

    internal static AdminScreen Detail(Guid id, bool insurer = false, Guid? organizationId = null)
    {
        (string api, string ui) = Paths(insurer, organizationId);
        return new("جزئیات تفویض اختیار", $"{api}/{id}",
            [.. Columns, new("sourceDelegationId", "شناسهٔ اختیار مبدأ"), new("effectiveFrom", "آغاز")])
        {
            Single = true,
            Links = [new("فهرست تفویض‌ها", ui)],
            Commands = (row, _, tag) =>
            {
                List<AdminCommand> actions = [];
                if (row.Flag("canSubdelegate") && row.Text("operation") is string code)
                {
                    actions.Add(Grant(api, ui, null, new Dictionary<string, string> { [code] = OperationLabel(code) }, id));
                }
                if (tag is not null && row.Flag("canRevoke"))
                {
                    actions.Add(new("لغو این تفویض", $"{api}/{id}/revoke", HttpMethod.Post, tag,
                        new FreshAction(organizationId.HasValue ? "PlatformDelegation.Revoke" : "OrganizationDelegation.Revoke",
                            tag, "") { DelegationId = id, OrganizationId = organizationId }, []));
                }
                return [.. actions];
            },
        };
    }

    private static AdminCommand Grant(string api, string ui, Guid? organizationId,
        IReadOnlyDictionary<string, string> choices, Guid? source = null)
    {
        Guid id = Guid.NewGuid();
        const string version = "\"0\"";
        List<AdminField> fields =
        [
            new("membershipId", "شناسهٔ عضویت مقصد", "id"),
            new("operation", "عملیات مجاز", "choice", Initial: choices.Count == 1 ? choices.Keys.Single() : null, Choices: choices),
            new("expiresAt", "پایان اعتبار", "date"),
        ];
        if (source is Guid parent) fields.Add(new("sourceDelegationId", "تفویض مبدأ", "fixed-id", Initial: parent.ToString()));
        else fields.Add(new("mayDelegate", "اجازهٔ تفویض به مدیر سازمان", "bool", Initial: "false"));
        return new("اعطای اختیار", $"{api}/{id}", HttpMethod.Post, version,
            new FreshAction(organizationId.HasValue ? "PlatformDelegation.Grant" : "OrganizationDelegation.Grant", version, "")
            { DelegationId = id, OrganizationId = organizationId }, fields, $"{ui}/{id}");
    }

    private static Dictionary<string, string> Choices(JsonElement values) => values.EnumerateArray()
        .Where(x => x.ValueKind == JsonValueKind.String && x.GetString() is { Length: > 0 })
        .Select(x => x.GetString()!).Distinct(StringComparer.Ordinal).ToDictionary(x => x, OperationLabel, StringComparer.Ordinal);

    private static string OperationLabel(string code) => code switch
    {
        "Brand.Read" => "خواندن برند",
        "Brand.Manage" => "ویرایش پیش‌نویس برند",
        "Brand.Publish" => "انتشار برند",
        "Member.Read" => "خواندن اعضا",
        "Member.Manage" => "مدیریت اعضا",
        "Role.Assign" => "تغییر نقش اعضا",
        "Intake.Decide" => "بررسی و تصمیم تحویل حادثه",
        "Catalog.Select" => "انتخاب کدهای کارگزاری",
        "Intake.Submit" => "ثبت مستقیم و تحویل حادثه",
        "ClaimReferral.Read" => "دیدن درخواست‌های خسارت رسیده",
        "ClaimReferral.StartReview" => "شروع بررسی درخواست",
        "ClaimReferral.Respond" => "پاسخ به درخواست",
        _ => code,
    };

    private static (string Api, string Ui) Paths(bool insurer, Guid? organizationId) =>
        organizationId is Guid org ? ($"api/platform/organizations/{org}/delegations", $"platform/organizations/{org}/delegations")
        : insurer ? ("api/insurer/organization-delegations", "administration/insurer-delegations")
        : ("api/organization/delegations", "administration/brokerage-delegations");
}
