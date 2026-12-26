using System.Net;
using InsuranceClaims.Client.Auth;
using InsuranceClaims.Client.Cases;
using InsuranceClaims.Client.Resources;

namespace InsuranceClaims.Client.Review;

internal static class ReviewText
{
    internal const string Queue = "صف بررسی اولیه";
    internal const string Open = "Open";
    internal const string NotConfirmed = "NotConfirmed";
    internal const string Ready = "Ready";
    internal const string Broker = "Broker";
    internal const string Operator = "Operator";

    internal static string Readiness(string? value) => value switch
    {
        NotConfirmed => "در انتظار تأیید",
        Ready => "آمادهٔ ارزیابی",
        _ => "وضعیت بررسی در دسترس نیست",
    };

    internal static string Side(string? value) => value switch
    {
        "InjuredParty" => "زیان‌دیده",
        "AtFaultParty" => "طرف مقصر",
        _ => UiText.ValueUnset,
    };

    internal static string PartyRole(string value) => value switch
    {
        "Driver" => "راننده",
        "Owner" => "مالک خودرو",
        "Injured" => "مصدوم",
        "Pedestrian" => "عابر",
        "PropertyOwner" => "مالک مال",
        "Representative" => "نماینده",
        _ => UiText.ValueUnset,
    };

    internal static string Coverage(string value) => value switch
    {
        "ThirdParty" => "شخص ثالث",
        "Body" => "بدنه",
        _ => UiText.ValueUnset,
    };

    internal static string Match(string value) => value switch
    {
        "RegistrantMobile" => "موبایل ثبت‌کننده",
        "AccidentTime" => "زمان حادثه",
        "VehicleModel" => "مدل خودرو",
        _ => UiText.ValueUnset,
    };

    internal static string Failure<T>(CaseResult<T> result) => result.Status switch
    {
        HttpStatusCode.Unauthorized => UiText.ForProblem("authentication_required"),
        HttpStatusCode.Forbidden => UiText.AccessDenied,
        HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented =>
            "این عملیات یا منبع در دسترس نیست.",
        HttpStatusCode.PreconditionFailed => "نسخهٔ این اطلاعات تغییر کرده است. قبل از تلاش دوباره، اطلاعات تازه را بررسی کنید.",
        _ => result.Error?.Code switch
        {
            "invalid_request" => "ورودی‌ها پذیرفته نشدند. اطلاعات فرم را بررسی کنید.",
            "personal_case_evidence_unavailable" => "مدرک معتبر ارتباط برای این طرف و نسخهٔ پرونده تأیید نشد.",
            "personal_case_grant_conflict" => "تعارض در دسترسی یا مدرک ثبت‌شده وجود دارد. دوباره بررسی کنید.",
            "direct_case_party_required" => "فقط طرف مستقیم پرونده می‌تواند از این مسیر دسترسی بگیرد.",
            "case_not_editable" => "ویرایش این پرونده در وضعیت فعلی ممکن نیست.",
            "case_not_open" => "این عملیات فقط برای پروندهٔ باز مجاز است.",
            "case_not_accepting_documents" => "درخواست مدرک در وضعیت فعلی پرونده مجاز نیست.",
            "duplicate_target_unavailable" => "پروندهٔ انتخاب‌شده به‌عنوان پروندهٔ اصلی قابل استفاده نیست.",
            "duplicate_history_requires_review" => "پرونده سابقهٔ ارزیابی یا درخواست خسارت دارد و یک نفر باید دربارهٔ آن تصمیم بگیرد.",
            "review_already_confirmed" => "کامل بودن این پرونده قبلاً تأیید شده است.",
            "document_request_not_open" => "این درخواست دیگر باز نیست.",
            { } code => UiText.ForProblem(code),
            _ => UiText.ForProblem(ApiError.Unknown),
        },
    };
}
