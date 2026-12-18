namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>V1 optional feature registry. The empty organization ID denotes the platform default.</summary>
public static class PlatformFeatureActions
{
    public const int RegistryVersion = 1;
    public const string InteractiveNeshanMap = "InteractiveNeshanMap";
    public const string SmsNotifications = "SmsNotifications";
    public const string ExcelReportExport = "ExcelReportExport";
    public const string PdfReportExport = "PdfReportExport";
    public const string AdvancedDashboards = "AdvancedDashboards";
    public const string Prefix = "PlatformFeature.Set.";

    public static bool IsFeature(string? value) => value is
        InteractiveNeshanMap or SmsNotifications or ExcelReportExport or PdfReportExport or AdvancedDashboards;

    public static bool IsAction(string? value) => value is not null
        && value.StartsWith(Prefix, StringComparison.Ordinal) && IsFeature(value[Prefix.Length..]);
}
