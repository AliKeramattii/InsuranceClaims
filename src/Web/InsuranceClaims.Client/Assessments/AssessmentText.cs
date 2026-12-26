using System.Globalization;
using InsuranceClaims.Client.Resources;

namespace InsuranceClaims.Client.Assessments;

internal static class AssessmentText
{
    internal const long MaximumRials = 1_000_000_000_000_000;

    internal static bool TryAmount(string text, out long amount) =>
        long.TryParse(PersianDigits.ToAscii(text.Trim()), NumberStyles.None, CultureInfo.InvariantCulture, out amount)
        && amount <= MaximumRials;

    internal static string Amount(long rials) =>
        $"{PersianDigits.Of((rials / 10m).ToString("#,##0.#", CultureInfo.InvariantCulture)).Replace(',', '٬').Replace('.', '٫')} تومان";

    internal static string State(string value) => value switch
    {
        "Open" => "آماده پذیرش",
        "Active" => "فعال",
        "Assigned" or "Accepted" => "سپرده‌شده به ارزیاب",
        "InProgress" => "در حال ارزیابی",
        "AwaitingDocuments" => "در انتظار مدارک",
        "Draft" => "پیش‌نویس",
        "Submitted" => "ارسال‌شده",
        "Approved" or "Completed" => "تأییدشده",
        "CorrectionRequested" => "نیازمند اصلاح",
        "Expired" => "منقضی",
        "Revoked" => "پس‌گرفته‌شده",
        "Cancelled" => "لغوشده",
        "Terminated" => "پایان‌یافته",
        _ => value,
    };

    internal static string? Error(string? code) => code switch
    {
        "offer_not_open" or "offer_expired" => "این دعوت دیگر قابل پذیرش نیست. فهرست را به‌روز کنید.",
        "no_eligible_assessor" => "ارزیاب واجد شرایطی در کارگزاری در دسترس نیست.",
        "assessor_ineligible" => "صلاحیت یا دسترسی جاری ارزیاب برای این اقدام تأیید نشد.",
        "different_assessor_required" => "برای ارزیابی مجدد، ارزیاب دیگری انتخاب کنید.",
        "review_not_confirmed" => "کامل بودن پرونده در بررسی اولیه تأیید نشده است.",
        "attachment_not_available" => "همه پیوست‌ها باید مجاز و آماده دریافت باشند.",
        "assignment_not_active" or "case_not_open" => "اختیار کار روی این دور ارزیابی پایان یافته است.",
        "assignment_active" or "offer_already_open" => "پرونده دعوت باز دارد یا به ارزیاب سپرده شده است.",
        "report_not_draft" or "report_version_not_submitted" => "وضعیت نسخه گزارش تغییر کرده است. اطلاعات را به‌روز کنید.",
        "assessment_waiting_for_documents" => "پیش از ارسال گزارش، ادامه ارزیابی را ثبت کنید.",
        "report_incomplete" => "برآورد ریالی را در پیش‌نویس ذخیره کنید.",
        "assessment_already_exists" or "approved_report_required" => "گزارش قبلی و وضعیت این دور را بررسی کنید.",
        "bodily_assessment_unavailable" => "ارزیابی جانی در انتظار ضابطه گزارش و صلاحیت است.",
        _ => null,
    };
}
