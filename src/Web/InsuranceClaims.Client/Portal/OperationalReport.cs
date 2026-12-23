using System.Globalization;
using InsuranceClaims.Client.Cases;
using InsuranceClaims.Client.Components;
using InsuranceClaims.Client.Claims;
using InsuranceClaims.Client.Resources;

namespace InsuranceClaims.Client.Portal;

internal sealed record ReportRow(Guid Id, string State, DateTimeOffset RecordedAt, DateOnly? PaymentDate,
    string? AmountRials, Guid? OwnerTenantId);
internal sealed record ReportCount(string State, long Count);
internal sealed record OperationalReport(DateTimeOffset GeneratedAt, ReportCount[] Counts,
    string? ValidAmountRials, ReportRow[] Items, int? NextOffset, bool? WithinExportLimits = null,
    bool Excel = false, bool Pdf = false, bool Advanced = false)
{
    internal long Total => Counts.Sum(x => x.Count);
}

public sealed record ReportDefinition(string Scope, string Kind)
{
    internal static IEnumerable<ReportDefinition> All =>
        from scope in new[] { "", "platform/", "insurer/", "assessor/" }
        from kind in new[] { "cases", "assessments", "referrals", "payments" }
        where scope switch { "insurer/" => kind == "referrals", "assessor/" => kind == "assessments", _ => true }
        select new ReportDefinition(scope, kind);

    internal string Path => $"api/{Scope}reports/{Kind}";
    internal bool Platform => Scope == "platform/";
    internal bool CanFilterInsurer => Platform && Kind is "referrals" or "payments";
    internal string Label => (Scope switch
    {
        "platform/" => "پلتفرم", "insurer/" => "شرکت بیمه", "assessor/" => "تخصیص‌های من", _ => "کارگزاری"
    }) + " – " + KindLabel;

    internal string KindLabel => Kind switch
    {
        "cases" => "پرونده‌ها", "assessments" => "نوبت‌های ارزیابی", "referrals" => "ارجاع‌ها", _ => "پرداخت‌ها"
    };

    internal IconName Icon => Kind switch
    {
        "cases" => IconName.Folder, "assessments" => IconName.Clipboard, "referrals" => IconName.Send, _ => IconName.Card
    };

    /// <summary>Tells the kinds apart on the dashboard; it says nothing about urgency.</summary>
    internal string Tone => Kind switch
    {
        "cases" => "neutral", "assessments" => "info", "referrals" => "review", _ => "success"
    };

    internal string[] States => Kind switch
    {
        "cases" => ["Draft", "Open", "DestinationReview", "Duplicate", "Cancelled", "Closed"],
        "assessments" => ["Open", "Accepted", "Expired", "Revoked", "Active", "Submitted", "Completed", "Cancelled", "Terminated"],
        "referrals" => ["Submitted", "UnderReview", "Accepted", "RequiresCorrection", "AwaitingReassessment", "CorrectableRejection", "FinalRejection"],
        _ => ["Valid", "SuspectedDuplicate", "Discrepancy", "Voided"]
    };

    internal string State(string code) => Kind switch
    {
        "cases" => CaseLabels.State(code),
        "payments" => FinancialText.State(code),
        _ => code switch
        {
            "Open" => "باز", "Accepted" => "پذیرفته‌شده", "Expired" => "منقضی", "Revoked" => "پس‌گرفته‌شده",
            "Active" => "فعال", "Submitted" => "ارسال‌شده", "Completed" => "تکمیل‌شده", "Cancelled" => "لغوشده",
            "Terminated" => "پایان‌یافته", "UnderReview" => "در بررسی", "RequiresCorrection" => "نیازمند اصلاح",
            "AwaitingReassessment" => "منتظر ارزیابی مجدد", "CorrectableRejection" => "رد قابل اصلاح",
            "FinalRejection" => "رد نهایی", _ => "نامشخص"
        }
    };

    internal string? Filter(string from, string before, string state, string id, string brokerage, string insurer)
    {
        List<string> query = [];
        DateOnly start = default, end = default;
        if (from.Length > 0 && !PersianDate.TryParse(from, out start) ||
            before.Length > 0 && !PersianDate.TryParse(before, out end) ||
            end != default && start >= end) return null;
        if (start != default) query.Add("from=" + start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (end != default) query.Add("before=" + end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (state.Length > 0)
        {
            if (!States.Contains(state)) return null;
            query.Add("state=" + state);
        }

        bool AddId(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return true;
            if (!Guid.TryParse(value, out var guid) || guid == Guid.Empty) return false;
            query.Add(key + "=" + guid);
            return true;
        }

        if (!AddId("id", id) || Platform && !AddId("brokerageOrganizationId", brokerage) ||
            CanFilterInsurer && !AddId("insurerOrganizationId", insurer)) return null;
        return string.Join('&', query);
    }
}
