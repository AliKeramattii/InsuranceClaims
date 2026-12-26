using InsuranceClaims.Client.Assessments;
using InsuranceClaims.Client.Claims;
using InsuranceClaims.Client.Resources;
using InsuranceClaims.Client.Review;

namespace InsuranceClaims.Client.Cases;

/// <summary>
/// What a case waits for: the stage, whose turn it is, and one way to go on. <paramref name="Mine"/> is true only when
/// the server said that this person may act. The action opens a place; it never carries out a command.
/// </summary>
/// <param name="Stage">The place of the stage in <see cref="CaseSteps.Stages"/>; its length when the road is over.</param>
/// <param name="Turn">Whose turn it is, in words; null when nobody has to act.</param>
/// <param name="Section">The section of the case page the action opens; null when there is nothing to open.</param>
public sealed record CaseStep(int Stage, string? Turn, bool Mine, string Title, string Detail, string? Action = null, string? Section = null);

/// <summary>
/// The one place that turns what the server answered into the next step. It guides and stops nothing: every form
/// it leads to asks the server again.
/// </summary>
internal static class CaseSteps
{
    internal const int Register = 0, Review = 1, Assessment = 2, Claim = 3, Closing = 4;

    internal const string You = "نوبت شما";
    private const string Broker = "نوبت کارگزار";
    private const string BrokerWithAccess = "نوبت کارگزار دارای دسترسی";
    private const string Assessor = "نوبت ارزیاب";
    private const string Insurer = "نوبت بیمه";

    internal static readonly string[] Stages =
        [UiText.RouteRegister, UiText.RouteReview, UiText.RouteAssess, UiText.RouteClaim, UiText.RouteClose];

    /// <summary>What the case alone tells of its stage. A confirmed case may be anywhere from the assessment on.</summary>
    internal static int? StageOf(CaseItem item) => (item.State, item.ReviewReadiness) switch
    {
        (CaseLabels.DraftState, _) => Register,
        (ReviewText.Open, ReviewText.NotConfirmed) => Review,
        ("Closed", _) => Stages.Length,
        _ => null,
    };

    internal static bool NeedsAssessment(CaseItem item) =>
        item is { State: ReviewText.Open, ReviewReadiness: ReviewText.Ready };

    /// <summary>
    /// Claims are read only when the assessment does not hold the case. One that never began does not hold it either,
    /// unless the case has both kinds of loss: a claim for one of them does not make up for the assessment of the other.
    /// </summary>
    internal static bool NeedsClaims(AssessmentStatus status, string? lossKind) =>
        status.Status is "ReportApproved" or "BodilyOnly" || (status.Status == "NotOffered" && lossKind != "Both");

    internal static CaseStep Draft(IReadOnlyCollection<string> missing) => missing.Count == 0
        ? new(Register, You, true, "پرونده را ثبت نهایی کنید", "همهٔ اطلاعات لازم کامل است.", "رفتن به ثبت نهایی", "accident")
        : new(Register, You, true, "اطلاعات حادثه را کامل کنید", $"مانده است: {string.Join("، ", missing)}.", "ادامهٔ ثبت", "accident");

    /// <summary>A case that is off the road or at its end. Null for one that still has a next step.</summary>
    internal static CaseStep? Ended(CaseItem item) => item.State switch
    {
        "Closed" => new(Stages.Length, null, false, "پرونده بسته شده است", "کار دیگری لازم نیست."),
        "Cancelled" => new(Stages.Length, null, false, "پرونده لغو شده است", "کار دیگری لازم نیست."),
        "Duplicate" => new(Stages.Length, null, false, "این پرونده تکراری است", "کار در پروندهٔ اصلی ادامه دارد."),
        "DestinationReview" => new(Register, null, false, "پرونده در بررسی مقصد است", "فعلاً کاری لازم نیست."),
        _ => null,
    };

    internal static CaseStep FirstReview(CaseReviewPermissions? permissions) => permissions?.ConfirmReview == true
        ? new(Review, You, true, "اطلاعات و مدارک را بررسی کنید", "اگر پرونده کامل است، آن را تأیید کنید تا ارزیابی شروع شود.", "بررسی و تأیید پرونده", "review")
        : new(Review, "نوبت اپراتور", false, "اپراتور باید پرونده را تأیید کند", "تا آن زمان می‌توانید اطلاعات و مدارک را کامل کنید.", "دیدن بررسی اولیه", "review");

    /// <summary>The step of a confirmed case. <paramref name="claims"/> is null when this person may not read claims.</summary>
    internal static CaseStep? Confirmed(AssessmentStatus status, ClaimList? claims)
    {
        bool mine = status.Turn == "You";
        return status.Status switch
        {
            "NotOffered" when claims?.Items.Any(x => x.State is not ("Draft" or "Cancelled")) == true => Claims(claims),
            "NotOffered" => Assess(mine, "پرونده را برای ارزیاب‌ها بفرستید", "یک ارزیاب باید انتخاب شود",
                "اولین ارزیابی که قبول کند، کار را شروع می‌کند.", "فرستادن برای ارزیاب‌ها"),
            "OfferEnded" => Assess(mine, "دوباره برای ارزیاب‌ها بفرستید", "پرونده باید دوباره برای ارزیاب‌ها فرستاده شود",
                "دعوت یا ارزیابی قبلی بدون گزارش تأییدشده پایان یافته است.", "رفتن به ارزیابی"),
            "Offered" => Waiting("منتظر قبول یک ارزیاب هستیم", "دعوت برای ارزیاب‌ها فرستاده شده است."),
            "Accepted" => Waiting("ارزیاب پرونده را پذیرفته است", "هنوز ارزیابی را آغاز نکرده است."),
            "InProgress" => Waiting("ارزیاب در حال تهیهٔ گزارش است", "فعلاً کاری لازم نیست."),
            "AwaitingDocuments" => Waiting("ارزیاب منتظر مدارک است", "مدارک درخواست‌شده را پیگیری کنید.", "دیدن مدارک درخواست‌شده", "requests"),
            "ReportSubmitted" => Assess(mine, "گزارش ارزیاب را بررسی کنید", "گزارش ارزیاب رسیده است",
                mine ? "گزارش را تأیید کنید یا اصلاح آن را بخواهید." : "کارگزار باید آن را تأیید کند یا اصلاح بخواهد.", "بررسی گزارش ارزیاب"),
            "BodilyOnly" when claims is not { Items.Count: > 0 } => new(Assessment, null, false, "این پرونده ارزیابی جانی دارد",
                "وضعیت آن جداگانه در بخش ارزیابی خوانده می‌شود.", "رفتن به ارزیابی", "assessment"),
            "ReportApproved" or "BodilyOnly" => Claims(claims),
            _ => null,
        };

        static CaseStep Assess(bool mine, string title, string waiting, string detail, string action) =>
            new(Assessment, mine ? You : Broker, mine, mine ? title : waiting, detail, mine ? action : "دیدن وضعیت ارزیابی", "assessment");

        static CaseStep Waiting(string title, string detail, string action = "دیدن وضعیت ارزیابی", string section = "assessment") =>
            new(Assessment, Assessor, false, title, detail, action, section);
    }

    /// <summary>The claim that waits for the brokerage comes first, then one that waits for the insurer, then the closing.</summary>
    private static CaseStep Claims(ClaimList? list)
    {
        if (list is null)
        {
            return new(Claim, Broker, false, "گزارش ارزیاب تأیید شده است", "کارگزار درخواست خسارت و پرداخت را پیگیری می‌کند.");
        }

        ClaimPermissions? may = list.Permissions;
        if (list.Items.Count == 0)
        {
            return Act(may?.Manage, "درخواست خسارت بسازید", "درخواست خسارت باید ساخته شود", "گزارش ارزیاب تأیید شده است.", "ساختن درخواست خسارت");
        }

        int withInsurer = Count("Submitted", "UnderReview");
        string rest = withInsurer > 0 ? $" {PersianDigits.Of(withInsurer)} درخواست دیگر نزد بیمه است." : "";
        if (Count("RequiresCorrection", "CorrectableRejection") > 0)
        {
            return Act(may?.Revise, "درخواست خسارت را اصلاح کنید", "درخواست خسارت باید اصلاح شود", "بیمه اصلاح خواسته است." + rest, "اصلاح درخواست");
        }

        if (Count("AwaitingReassessment") > 0)
        {
            return Act(may?.Revise, "بیمه ارزیابی دوباره خواسته است", "بیمه ارزیابی دوباره خواسته است",
                "ارزیابی دوباره بخواهید. پس از تأیید گزارش تازه، درخواست را اصلاح کنید." + rest, "درخواست ارزیابی دوباره", "assessment");
        }

        if (Count("Draft", "Revising") > 0)
        {
            return Act(may?.Manage, "درخواست خسارت را کامل کنید و بفرستید", "درخواست خسارت باید کامل و فرستاده شود", "درخواست هنوز به بیمه فرستاده نشده است." + rest, "تکمیل و ارسال به بیمه");
        }

        if (withInsurer > 0)
        {
            return new(Claim, Insurer, false, "بیمه در حال بررسی درخواست است",
                $"{PersianDigits.Of(withInsurer)} درخواست منتظر پاسخ بیمه است.", "دیدن درخواست‌ها", "claims");
        }

        return Act(may?.ReadFinance, "پرداخت و کارهای باقی‌مانده را بررسی کنید", "پرداخت و کارهای باقی‌مانده باید بررسی شود", "پاسخ همهٔ درخواست‌ها مشخص است.",
            "رفتن به پرداخت و بستن", "finance", Closing);

        int Count(params string[] states) => list.Items.Count(x => states.Contains(x.State));

        static CaseStep Act(bool? mine, string title, string waiting, string detail, string action, string section = "claims", int stage = Claim) =>
            new(stage, mine == true ? You : BrokerWithAccess, mine == true, mine == true ? title : waiting, detail, mine == true ? action : "دیدن این بخش", section);
    }

    /// <summary>The assessor's own page. A saved report that lacks nothing is ready to be sent.</summary>
    internal static CaseStep ForAssessor(string progress, bool correction, bool ready) => progress switch
    {
        "Assigned" => new(Assessment, You, true, "ارزیابی را آغاز کنید", "با آغاز ارزیابی، کارگزاری می‌بیند که کار شروع شده است.", "رفتن به آغاز ارزیابی"),
        "AwaitingDocuments" => new(Assessment, "منتظر مدارک", false, "منتظر رسیدن مدارک هستید", "وقتی مدارک رسید، ارزیابی را ادامه دهید.", "رفتن به ادامهٔ ارزیابی"),
        _ when ready => new(Assessment, You, true, "گزارش را بفرستید", "پیش‌نویس ذخیره شده و آمادهٔ ارسال است.", "رفتن به ارسال گزارش"),
        _ => new(Assessment, You, true, correction ? "گزارش را اصلاح کنید" : "برآورد و شرح خسارت را کامل کنید",
            correction ? "کارگزاری اصلاح خواسته است. دلیل آن در فرم آمده است." : "پس از ذخیره، گزارش را برای کارگزاری بفرستید.", "رفتن به فرم گزارش"),
    };

    internal static CaseStep ReportSent { get; } =
        new(Assessment, Broker, false, "گزارش شما فرستاده شد", "کارگزاری آن را تأیید می‌کند یا اصلاح می‌خواهد.");

    /// <summary>The insurer's own page.</summary>
    internal static CaseStep? ForInsurer(ReferralDetail referral)
    {
        const string withAccess = "نوبت کارشناس دارای دسترسی";
        ReferralPermissions? may = referral.Permissions;
        return referral.State switch
        {
            "Submitted" => new(Claim, may?.StartReview == true ? You : withAccess, may?.StartReview == true,
                may?.StartReview == true ? "بررسی درخواست را آغاز کنید" : "بررسی درخواست هنوز آغاز نشده است", "با آغاز بررسی، کارگزاری می‌بیند که درخواست رسیده است.",
                may?.StartReview == true ? "رفتن به آغاز بررسی" : null),
            "UnderReview" => new(Claim, may?.Respond == true ? You : withAccess, may?.Respond == true,
                may?.Respond == true ? "نتیجهٔ بررسی را ثبت کنید" : "نتیجهٔ بررسی هنوز ثبت نشده است", "پذیرش، درخواست اصلاح یا رد را با دلیل مشخص کنید.",
                may?.Respond == true ? "رفتن به ثبت نتیجه" : null),
            "Accepted" when may is { ApproveInitialAmount: true, AmountEvidenceConfigured: true } =>
                new(Closing, You, true, "مبلغ مصوب را ثبت کنید", "درخواست پذیرفته شده و مبلغ آن هنوز ثبت نشده است.", "رفتن به ثبت مبلغ"),
            "Accepted" when may?.ApproveInitialAmount == true =>
                new(Closing, null, false, "مبلغ مصوب هنوز ثبت نشده است", "ثبت مبلغ تا فعال شدن مدرک تأییدشده ممکن نیست."),
            "Accepted" or "FinalRejection" => new(Closing, Broker, false, "پاسخ بیمه ثبت شده است", "کارگزاری پرداخت و بستن پرونده را پیگیری می‌کند."),
            "RequiresCorrection" or "AwaitingReassessment" or "CorrectableRejection" =>
                new(Claim, Broker, false, "پاسخ بیمه ثبت شده است", "کارگزاری باید درخواست را اصلاح کند و دوباره بفرستد."),
            _ => null,
        };
    }
}
