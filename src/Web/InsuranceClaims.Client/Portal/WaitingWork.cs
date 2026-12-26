using InsuranceClaims.Client.Components;
using InsuranceClaims.Client.Review;

namespace InsuranceClaims.Client.Portal;

/// <summary>One kind of work that stands still until the person signed in does something, and where it is done.</summary>
public sealed record WaitingWork(string Text, string Hint, long Count, string Address, IconName Icon);

/// <summary>What the dashboard knows about this session, each number as the server answered it.</summary>
internal sealed record WorkCounts(
    IReadOnlyDictionary<ReportDefinition, OperationalReport> Reports,
    int? Unreviewed = null,
    int? Offers = null,
    string? FirstDeadline = null,
    int? Unread = null,
    int? Intakes = null)
{
    internal bool Reads(string scope, string kind) => Reports.ContainsKey(new(scope, kind));

    /// <summary>Whether any place where work can wait was open to this session.</summary>
    internal bool AnyQueue => Unread is not null || Intakes is not null || Offers is not null || Unreviewed is not null
        || Reads("", "cases") || Reads("insurer/", "referrals") || Reads("assessor/", "assessments");

    private long Of(string scope, string kind, string state) =>
        Reports.TryGetValue(new(scope, kind), out OperationalReport? report)
            ? report.Counts.Where(x => x.State == state).Sum(x => x.Count) : 0;

    /// <summary>
    /// The work that waits, most pressing first: money that does not add up, then an answer that is owed, then what
    /// is still to be begun. A brokerage's claims are open to its brokers only, and only they act on a report, a
    /// claim or a payment. Only operators confirm the first review, so for a broker it comes later and says so.
    /// </summary>
    internal IReadOnlyList<WaitingWork> Waiting()
    {
        bool broker = Reads("", "referrals");
        WaitingWork review = new("بررسی اولیهٔ پرونده‌ها",
            broker ? "تأیید این بررسی با اپراتور است" : "پیش از ارزیابی به تأیید شما نیاز دارند",
            Unreviewed ?? 0, $"cases/review?readiness={ReviewText.NotConfirmed}", IconName.Search);

        List<WaitingWork> work =
        [
            Report("payments", "Discrepancy", "رفع اختلاف در پرداخت", "تا روشن نشود در جمع پرداخت‌ها نمی‌آید", IconName.Card),
            Report("payments", "SuspectedDuplicate", "بررسی پرداخت مشکوک به تکرار", "تا روشن نشود در جمع پرداخت‌ها نمی‌آید", IconName.Copy),
            Report("referrals", "RequiresCorrection", "اصلاح درخواست خسارت", "بیمه‌گر اصلاح خواسته است", IconName.Alert),
            Report("referrals", "CorrectableRejection", "اصلاح درخواست ردشده", "بیمه‌گر رد کرده، اما راه اصلاح باز است", IconName.Alert),
            Report("referrals", "AwaitingReassessment", "پیگیری ارزیابی مجدد", "بیمه‌گر ارزیابی تازه خواسته است", IconName.Clipboard),
            Report("assessments", "Submitted", "بررسی گزارش ارزیاب", "گزارش رسیده و منتظر نظر شماست", IconName.Clipboard, broker),
            new("تصمیم دربارهٔ تحویل حادثه", "بیمه‌گر فرستاده و منتظر پذیرش یا رد شماست", Intakes ?? 0, "intakes", IconName.Send),

            new("پاسخ به دعوت ارزیابی", FirstDeadline is null ? "پیش از پایان مهلت پاسخ دهید" : $"نزدیک‌ترین مهلت {FirstDeadline}",
                Offers ?? 0, "assessments", IconName.Clock),
            new("تکمیل ارزیابی", "پذیرفته‌اید و هنوز پایان نیافته است",
                Of("assessor/", "assessments", "Active"), "assessments#assigned-assessments", IconName.Clipboard),

            new("شروع بررسی درخواست‌های رسیده", "رسیده و هنوز بررسی نشده است",
                Of("insurer/", "referrals", "Submitted"), "insurer/claim-referrals?state=Submitted", IconName.Send),
            new("ثبت نتیجهٔ بررسی", "بررسی آغاز شده و نتیجه ثبت نشده است",
                Of("insurer/", "referrals", "UnderReview"), "insurer/claim-referrals?state=UnderReview", IconName.Clock),

            new("تکمیل پیش‌نویس‌ها", "هنوز ثبت نهایی نشده‌اند", Of("", "cases", "Draft"), "cases?state=Draft", IconName.Document),
            new("خواندن اعلان‌ها", "هنوز آن‌ها را ندیده‌اید", Unread ?? 0, "notifications", IconName.Bell),
        ];
        work.Insert(broker ? work.Count - 1 : 0, review);
        return [.. work.Where(x => x.Count > 0)];

        WaitingWork Report(string kind, string state, string text, string hint, IconName icon, bool acts = true) =>
            new(text, hint, acts ? Of("", kind, state) : 0, $"reports?view={kind}&state={state}", icon);
    }
}
