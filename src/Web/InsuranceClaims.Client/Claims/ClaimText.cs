using System.Globalization;
using InsuranceClaims.Client.Review;
using InsuranceClaims.Client.Resources;

namespace InsuranceClaims.Client.Claims;

internal static class ClaimText
{
    internal static readonly string[] Outcomes =
        ["Accepted", "RequiresCorrection", "AwaitingReassessment", "CorrectableRejection", "FinalRejection"];

    internal static string State(string? code) => code switch
    {
        "Draft" => "پیش‌نویس",
        "Revising" => "پیش‌نویس اصلاحی",
        "Cancelled" => "لغوشده",
        "Submitted" => "فرستاده‌شده به بیمه",
        "UnderReview" => "در حال بررسی",
        "Accepted" => "پذیرفته‌شده",
        "RequiresCorrection" => "نیازمند اصلاح",
        "AwaitingReassessment" => "در انتظار ارزیابی مجدد",
        "CorrectableRejection" => "رد قابل اصلاح",
        "FinalRejection" => "رد نهایی",
        _ => "وضعیت در دسترس نیست",
    };

    internal static string Slot(PolicySlot slot) => $"{ReviewText.Side(slot.Side)}، {ReviewText.Coverage(slot.Coverage)}";

    internal static bool ValidReason(string value) =>
        value.Trim() is { Length: > 0 and <= 500 } text && !text.Any(char.IsControl);

    internal static bool ValidRials(string digits) => digits.Length is > 0 and <= 19 && digits.All(char.IsAsciiDigit);

    internal static string Money(string value)
    {
        if (!decimal.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out decimal amount))
            return "در دسترس نیست";
        return $"{PersianDigits.Of((amount / 10m).ToString("#,##0.#", CultureInfo.InvariantCulture)).Replace(",", "٬").Replace(".", "٫")} تومان";
    }

    internal static string? Explain(string? code) => code switch
    {
        "case_not_open" => "پروندهٔ اصلی در وضعیت باز نیست.",
        "claim_not_draft" or "claim_not_editable" => "ویرایش یا ارسال در وضعیت جاری درخواست امکان‌پذیر نیست.",
        "claim_kind_required" => "نوع درخواست را مشخص کنید.",
        "insurer_required" => "بیمه‌گر مقصد را انتخاب کنید.",
        "insurer_relationship_unavailable" => "رابطهٔ معتبر با بیمه‌گر مقصد در دسترس نیست.",
        "recipient_required" or "recipient_not_in_case" => "گیرنده‌ای از طرفین همین پرونده انتخاب کنید.",
        "approved_report_required" => "نسخهٔ تأییدشدهٔ گزارش ارزیابی همین پرونده لازم است.",
        "bodily_report_evidence_unavailable" => "شواهد گزارش جانی و صلاحیت ارزیاب در انتظار تصویب است (Q-063).",
        "claim_items_required" => "حداقل یک قلم پیشنهادی ثبت کنید.",
        "claim_item_party_not_in_case" => "طرف مرتبطِ قلم باید متعلق به همین پرونده باشد.",
        "policy_slot_required" or "policy_slot_unavailable" => "یکی از بیمه‌نامه‌های ثبت‌شده در پرونده را انتخاب کنید.",
        "coverage_evidence_unavailable" => "مدرک تأییدشدهٔ پوشش و کنترل هم‌پوشانی در دسترس نیست.",
        "eligible_claim_items_unavailable" => "مدرک تأییدشدهٔ استحقاق و اقلام قابل ارسال به بیمه در دسترس نیست.",
        "claim_revision_financial_review_required" or "replacement_paid_original_review_required" =>
            "نتیجهٔ نهایی سابقهٔ مالی درخواست باید ثبت شود (Q-037).",
        "replacement_original_disposition_pending" => "ابتدا نتیجهٔ نهایی درخواست اصلی باید ثبت شود.",
        "replacement_destination_unchanged" => "درخواست جایگزین باید مقصد متفاوت و مجاز داشته باشد.",
        "claim_version_changed" or "stale_version" => "نسخه تغییر کرده است. صفحه را به‌روز کنید.",
        "claim_review_transition_invalid" or "claim_not_revisable" => "این اقدام در وضعیت جاری درخواست مجاز نیست.",
        "amount_evidence_unavailable" => "مدرک معتبر برای ثبت این مبلغ مصوب در دسترس نیست.",
        "approved_amount_already_recorded" => "مبلغ مصوب اولیه قبلاً ثبت شده است.",
        "claim_acceptance_required" => "برای ثبت مبلغ، پذیرش نسخهٔ جاری لازم است.",
        "validation_failed" or "invalid_fields" => "مقادیر فرم را بررسی کنید.",
        _ => null,
    };
}
