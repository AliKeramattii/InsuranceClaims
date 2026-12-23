using System.Globalization;
using System.Numerics;

namespace InsuranceClaims.Client.Claims;

internal static class FinancialText
{
    internal static string Money(string? rials)
    {
        if (!BigInteger.TryParse(rials, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var amount))
            return "نامشخص";
        var tomans = BigInteger.DivRem(BigInteger.Abs(amount), 10, out var remainder);
        string sign = amount.Sign < 0 ? "−" : "";
        string fraction = remainder.IsZero ? "" : "٫" + Number(remainder);
        return $"{sign}{Number(tomans)}{fraction} تومان ({sign}{Number(BigInteger.Abs(amount))} ریال)";
    }

    internal static bool IsKnown(string? rials) =>
        BigInteger.TryParse(rials, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);

    private static string Number(BigInteger amount) =>
        Resources.PersianDigits.Of(amount.ToString("#,##0", CultureInfo.InvariantCulture).Replace(",", "٬"));

    internal static string State(string? code) => code switch
    {
        "Valid" => "معتبر",
        "Voided" => "باطل‌شده",
        "SuspectedDuplicate" => "مشکوک به تکرار",
        "Discrepancy" => "دارای مغایرت",
        "Open" => "باز",
        "Closed" => "مختومه",
        "ResolvedWithoutAdjustment" => "رفع‌شده بدون تعدیل مالی",
        "ResolvedByCorrection" => "رفع‌شده با اصلاح پرداخت",
        "ResolvedByVoid" => "رفع‌شده با ابطال پرداخت",
        "PendingValidation" => "در انتظار اعتبارسنجی",
        "UnderReview" => "در حال بررسی",
        "ValidOpen" => "اعتراض معتبر و باز",
        "Invalid" => "نامعتبر",
        "Resolved" => "رسیدگی‌شده",
        "Settled" => "تسویه‌شده",
        "ZeroApproved" => "مبلغ مصوب صفر",
        "FinalRejectionResolved" => "تعیین تکلیف رد نهایی",
        "Cancelled" => "لغوشده",
        _ => ClaimText.State(code),
    };

    internal static string Blocker(string code) => Explain(code) ?? $"مانع اعلام‌شده توسط سرور ({code})";

    internal static string? Explain(string? code) => code switch
    {
        "assessment_round_unresolved" => "نوبت ارزیابی هنوز تعیین تکلیف نشده است.",
        "required_documents_open" => "مدارک الزامی هنوز تکمیل نشده‌اند.",
        "claim_disposition_pending" => "درخواست خسارت باز یا اصلاحی هنوز تعیین تکلیف نشده است.",
        "financial_discrepancy_open" => "مغایرت مالی حل‌نشده وجود دارد.",
        "payment_outstanding" => "ماندهٔ تعهد پرداخت وجود دارد.",
        "payment_excess" => "مازاد پرداخت نیاز به رسیدگی دارد.",
        "payment_basis_missing" or "approved_payment_basis_required" => "مبنای معتبر و جاری مبلغ مصوب در دسترس نیست.",
        "payment_basis_review_required" => "مبنای پرداخت معتبر نیاز به بازبینی دارد.",
        "claim_objection_pending" => "اعتراض باز یا در انتظار اعتبارسنجی وجود دارد.",
        "closure_evidence_unavailable" => "شاهد مصوب خاتمه برای این تصمیم در دسترس نیست.",
        "claim_disposition_evidence_unavailable" => "شاهد مصوب تعیین تکلیف یا لغو ارجاع در دسترس نیست.",
        "claim_cancellation_evidence_required" => "مجوز و شاهد مصوب لغو پیش‌نویس تأیید نشده است.",
        "claim_cancellation_financial_history" => "مبلغ مصوب مثبت یا سابقهٔ پرداخت معتبر مانع لغو ارجاع است.",
        "claim_not_cancellable" => "لغو در وضعیت جاری درخواست در دسترس نیست.",
        "claim_already_disposed" => "این نسخه قبلاً تعیین تکلیف شده است.",
        "claim_not_disposable" => "درخواست هنوز به وضعیت قابل تعیین تکلیف نرسیده است.",
        "claim_disposition_blocked" or "case_closure_blocked" => "آمادگی تغییر کرده است. موانع جاری را بازخوانی کنید.",
        "verified_payment_evidence_unavailable" => "مرجع رسید یا استحقاق گیرنده تأیید نشده است.",
        "payment_payer_not_referral_destination" => "پرداخت‌کننده با مقصد ارجاع هم‌خوانی ندارد.",
        "payment_version_changed" => "نسخهٔ پرداخت تغییر کرده است. پرداخت را بازخوانی کنید.",
        "payment_change_blocked" => "وضعیت پرداخت یا مغایرت باز مانع تغییر است.",
        "payment_unchanged" => "مبلغ و تاریخ با نسخهٔ جاری یکسان است.",
        "payment_correction_requires_discrepancy_review" => "ابتدا مغایرت مبلغ اصلاحی باید بررسی شود.",
        "payment_change_evidence_unavailable" => "شاهد تغییر پرداخت تأیید نشد.",
        "payment_referral_required" => "ثبت پرداخت به ارجاع معتبر نیاز دارد.",
        "operation_in_progress" => "ثبت قبلی در حال بررسی است. پیش از تکرار سوابق را بازخوانی کنید.",
        "idempotency_conflict" => "شناسهٔ ثبت قبلاً برای اطلاعات دیگری استفاده شده است.",
        "payment_recording_organization_required" => "این اقدام در اختیار سازمان ثبت‌کنندهٔ پرداخت است.",
        "objection_evidence_unavailable" => "مدرک یا اختیار مصوب تصمیم اعتراض تأیید نشده است.",
        "objection_transition_invalid" => "این تغییر برای وضعیت جاری اعتراض در دسترس نیست.",
        "case_not_closed" => "پرونده در وضعیت مختومه نیست.",
        _ => ClaimText.Explain(code),
    };
}
