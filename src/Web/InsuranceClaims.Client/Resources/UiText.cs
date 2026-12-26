using System.Resources;
using System.Runtime.CompilerServices;

namespace InsuranceClaims.Client.Resources;

/// <summary>
/// Every text the user reads, from UiText.resx. The neutral resource is Persian, the product's only
/// language, so nothing depends on the browser's culture.
/// </summary>
public static class UiText
{
    private static readonly ResourceManager Texts = new(typeof(UiText).FullName!, typeof(UiText).Assembly);

    public static string AccessDenied => Get();

    public static string AccessDeniedTitle => Get();

    public static string CaptchaRequired => Get();

    public static string CloseMenu => Get();

    public static string EmptyTitle => Get();

    public static string FatalError => Get();

    public static string LoginRequired => Get();

    public static string NotFoundHeading => Get();

    public static string NotFoundHelp => Get();

    public static string OpenMenu => Get();

    public static string PasswordRequired => Get();

    public static string Reload => Get();

    public static string NewPassword => Get();

    public static string NewPasswordAgain => Get();

    public static string NewPasswordIntro => Get();

    public static string NewPasswordLength => Get();

    public static string NewPasswordMismatch => Get();

    public static string NewPasswordSaved => Get();

    public static string NewPasswordSubmit => Get();

    public static string NewPasswordTitle => Get();

    public static string ShowPassword => Get();

    public static string StepCode => Get();

    public static string StepDone => Get();

    public static string StepPassword => Get();

    public static string StepsLabel => Get();

    public static string BackHome => Get();

    public static string BrandPlaceholder => Get();

    public static string Captcha => Get();

    public static string CaptchaHelp => Get();

    public static string CaptchaLoading => Get();

    public static string CaptchaRenewed => Get();

    public static string CaptchaRetry => Get();

    public static string ChooseMembership => Get();

    public static string ErrorReference => Get();

    public static string Loading => Get();

    public static string LoginIdentifier => Get();

    public static string NavCases => Get();

    public static string NavHome => Get();

    public static string NavReports => Get();

    public static string NavSettings => Get();

    public static string NavigationLabel => Get();

    public static string NotBuiltYet => Get();

    public static string NotFoundTitle => Get();

    public static string Organization => Get();

    public static string OtpCode => Get();

    public static string OtpFormat => Get();

    public static string OtpHelp => Get();

    public static string OtpIntro => Get();

    public static string OtpSubmit => Get();

    public static string OtpTitle => Get();

    public static string Password => Get();

    public static string RequiredFields => Get();

    public static string RuntimeCheckButton => Get();

    public static string RuntimeCheckFailed => Get();

    public static string RuntimeCheckPassed => Get();

    public static string RuntimeCheckReady => Get();

    public static string RuntimeCheckTitle => Get();

    public static string SignInIntro => Get();

    public static string SignInMembershipHelp => Get();

    public static string SignInSubmit => Get();

    public static string SignInTitle => Get();

    public static string SignOut => Get();

    public static string SkipToContent => Get();

    public static string StartOver => Get();

    public static string Working => Get();

    /// <summary>
    /// The message for a problem code of the API. A code without a text of its own gets the general
    /// message: nothing the server sent is ever shown as it is.
    /// </summary>
    public static string CasesLead => Get();

    public static string CasesEmpty => Get();

    public static string CasesEmptyHelp => Get();

    public static string CaseNew => Get();

    public static string CaseNewTitle => Get();

    public static string CaseEditTitle => Get();

    public static string CaseViewTitle => Get();

    public static string CasesTableCaption => Get();

    public static string ColumnCreated => Get();

    public static string ColumnKind => Get();

    public static string ColumnLoss => Get();

    public static string ColumnState => Get();

    public static string ColumnOpen => Get();

    public static string OpenCase => Get();

    public static string StateDraft => Get();

    public static string StateOther => Get();

    public static string LossFinancial => Get();

    public static string LossBodily => Get();

    public static string LossBoth => Get();

    public static string LossUnset => Get();

    public static string ValueUnset => Get();

    public static string CaseStepsLabel => Get();

    public static string CaseStepDraft => Get();

    public static string CaseStepRegister => Get();

    public static string CaseStepDocuments => Get();

    public static string CaseFixFields => Get();

    public static string CaseUnsavedHeading => Get();

    public static string CaseUnsavedHelp => Get();

    public static string CaseUnsavedDismiss => Get();

    public static string RecordIdCopy => Get();

    public static string RecordIdCopyName => Get();

    public static string RecordIdCopied => Get();

    public static string RecordIdCopyFailed => Get();

    public static string FieldAccidentKind => Get();

    public static string AccidentTwoVehicle => Get();

    public static string AccidentSingleVehicle => Get();

    public static string AccidentPedestrian => Get();

    public static string AccidentFixedObject => Get();

    public static string AccidentThirdPartyProperty => Get();

    public static string BothVehiclesRequiredToRegister => Get();

    public static string FieldAccidentKindHelp => Get();

    public static string FieldLossKind => Get();

    public static string FieldOccurredAt => Get();

    public static string FieldManualAddress => Get();

    public static string FieldManualAddressHelp => Get();

    public static string FieldRegistrantMobile => Get();

    public static string FieldRegistrantMobileHelp => Get();

    public static string InvalidRegistrantMobile => Get();

    public static string FieldVehicles => Get();

    public static string FieldVehiclesHelp => Get();

    public static string FieldVehicleModel => Get();

    public static string VehicleAdd => Get();

    public static string VehicleRemove => Get();

    public static string InvalidVehicles => Get();

    public static string VehiclesRequiredToRegister => Get();

    public static string DocsTitle => Get();

    public static string DocsHelp => Get();

    public static string DocsPick => Get();

    public static string DocsUpload => Get();

    public static string DocsUploading => Get();

    public static string DocsUploaded => Get();

    public static string DocsEmpty => Get();

    public static string DocsCaption => Get();

    public static string DocsColName => Get();

    public static string DocsColSize => Get();

    public static string DocsColState => Get();

    public static string DocsDownload => Get();

    public static string DocsStateAvailable => Get();

    public static string DocsStateQuarantined => Get();

    public static string DocsLoadFailed => Get();

    public static string HomeLead => Get();

    public static string SummaryTotal => Get();

    public static string SummaryDraft => Get();

    public static string SummaryOpen => Get();

    public static string SummaryOther => Get();

    public static string SummaryEmpty => Get();

    public static string SummaryEmptyHelp => Get();

    public static string SummaryByState => Get();

    public static string SummaryColumnState => Get();

    public static string SummaryColumnCount => Get();

    public static string ReportsLead => Get();

    public static string StateDestinationReview => Get();

    public static string StateDuplicate => Get();

    public static string StateCancelled => Get();

    public static string StateClosed => Get();

    public static string InvalidAccidentKind => Get();

    public static string InvalidLossKind => Get();

    public static string InvalidManualAddress => Get();

    public static string InvalidOccurredAt => Get();

    public static string CaseSaveDraft => Get();

    public static string CaseCreateDraft => Get();

    public static string CaseSaved => Get();

    public static string CaseCreated => Get();

    public static string StateOpen => Get();

    public static string CaseRegister => Get();

    public static string CaseRegisterHelp => Get();

    public static string CaseRegistered => Get();

    public static string FieldRequiredToRegister => Get();

    public static string FieldOccurredAtFuture => Get();

    public static string BackToCases => Get();

    public static string CaseNotDraft => Get();

    public static string CaseLoadFailed => Get();

    public static string Retry => Get();

    public static string CaseStaleHelp => Get();

    public static string CaseReloadLatest => Get();

    public static string FormLoading => Get();

    public static string CaseNotFoundHelp => Get();

    public static string RouteLabel => Get();

    public static string RouteRegister => Get();

    public static string RouteRegisterDetail => Get();

    public static string RouteReview => Get();

    public static string RouteReviewDetail => Get();

    public static string RouteAssess => Get();

    public static string RouteAssessDetail => Get();

    public static string RouteClaim => Get();

    public static string RouteClaimDetail => Get();

    public static string RouteClose => Get();

    public static string RouteCloseDetail => Get();

    public static string SignInHeadline => Get();

    public static string SignInHeadlinePersonal => Get();

    public static string SignInPlatformTitle => Get();

    public static string SignInPlatformIntro => Get();

    public static string SignInOrganizationTitle => Get();

    public static string SignInContinue => Get();

    public static string SignInChangeAccount => Get();

    public static string PasswordCapsLock => Get();

    public static string PasswordPersianKeyboard => Get();

    public static string NewPasswordRuleLength => Get();

    public static string NewPasswordRuleSame => Get();

    public static string NewPasswordRuleMet => Get();

    public static string NewPasswordRuleOpen => Get();

    public static string ForProblem(string code) =>
        Texts.GetString("Error_" + code) ?? Texts.GetString("Error_unknown")!;

    private static string Get([CallerMemberName] string name = "") =>
        Texts.GetString(name) ?? throw new MissingManifestResourceException($"No text named '{name}'.");
}
