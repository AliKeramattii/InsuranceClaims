using System.Text.Json;
using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Admin;

internal static class FeatureScreens
{
    private static readonly IReadOnlyDictionary<string, string> ReasonChoices = new Dictionary<string, string>
    {
        ["Rollout"] = "عرضهٔ مرحله‌ای",
        ["Operational"] = "تصمیم عملیاتی",
        ["Policy"] = "تصمیم سیاستی",
    };

    internal static AdminScreen? Find(Guid scope, string? feature, bool history = false) => (feature, history) switch
    {
        (null, false) => List(scope),
        (string code, false) when Label(code) is string title => Detail(scope, code, title),
        (string code, true) when Label(code) is string title => History(scope, code, title),
        _ => null,
    };

    private static AdminScreen List(Guid scope) => new(
        scope == Guid.Empty ? "قابلیت‌های اختیاری – پیش‌فرض پلتفرم" : "قابلیت‌های اختیاری – کارگزاری",
        $"api/platform/feature-flags/{scope}",
        [new("feature", "قابلیت"), new("configured", "تنظیم"), new("effective", "فعال در اجرا"), new("ready", "آمادهٔ فعال‌سازی")])
    {
        RowLinks = row => row.Text("feature") is { } code && Label(code) is not null
            ? [new("تنظیم و تاریخچه", $"platform/features/{scope}/{code}")] : [],
    };

    private static AdminScreen Detail(Guid scope, string feature, string title)
    {
        string path = $"api/platform/feature-flags/{scope}/{feature}";
        return new(title, path, [new("configured", "تنظیم این دامنه"), new("effective", "فعال در اجرا"),
                new("ready", "آمادهٔ فعال‌سازی"), new("revision", "نسخهٔ تغییر")])
        {
            Single = true,
            Links = [new("بازگشت به قابلیت‌ها", $"platform/features/{scope}"),
                new("تاریخچهٔ تغییرات", $"platform/feature-history/{scope}/{feature}")],
            Commands = (row, _, tag) => tag is null ? [] : [Set(scope, feature, path, tag, row)],
        };
    }

    private static AdminScreen History(Guid scope, string feature, string title) => new(
        "تاریخچهٔ " + title, $"api/platform/feature-flags/{scope}/{feature}/history",
        [new("revision", "نسخه"), new("previousValue", "مقدار قبلی"), new("enabled", "مقدار تازه"),
         new("actorAccountId", "حساب اقدام‌کننده"), new("effectiveAt", "زمان اثر"),
         new("reason", "دلیل"), new("decisionReference", "مرجع تصمیم")], "beforeVersion", "nextBeforeVersion")
    {
        Links = [new("بازگشت به تنظیم قابلیت", $"platform/features/{scope}/{feature}")],
    };

    private static AdminCommand Set(Guid scope, string feature, string path, string version, JsonElement row)
    {
        var choices = new Dictionary<string, string> { ["off"] = "خاموش" };
        if (scope != Guid.Empty) choices["inherit"] = "پیروی از پیش‌فرض پلتفرم";
        if (row.Flag("ready")) choices["on"] = "روشن";

        return new("ثبت تنظیم قابلیت", path, HttpMethod.Put, version,
            new FreshAction("PlatformFeature.Set." + feature, version, "") { OrganizationId = scope },
            [new("enabled", "حالت", "flag", Choices: choices),
             new("reason", "دلیل تغییر", "choice", Choices: ReasonChoices),
             new("decisionReference", "شناسهٔ تصمیم", "id")]);
    }

    internal static string? Label(string? key) => key switch
    {
        "InteractiveNeshanMap" => "نقشهٔ تعاملی نشان",
        "SmsNotifications" => "اعلان پیامکی کسب‌وکار",
        "ExcelReportExport" => "خروجی اکسل",
        "PdfReportExport" => "خروجی PDF",
        "AdvancedDashboards" => "داشبوردهای پیشرفته",
        _ => null,
    };
}
