namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>Role types of a membership (docs/04-ROLES_PERMISSIONS.md).</summary>
public static class RoleTypes
{
    public const string BrokerageAdmin = "BrokerageAdmin";
    public const string Broker = "Broker";
    public const string Operator = "Operator";
    public const string Assessor = "Assessor";
    public const string InsuranceCompanyAdmin = "InsuranceCompanyAdmin";
    public const string InsuranceClaimsOperator = "InsuranceClaimsOperator";
}

/// <summary>
/// One action on one kind of resource, and the role types that may ever hold it. A permission linked
/// to any other role type grants nothing.
/// </summary>
public sealed class TenantOperation(string code, string resourceKind, params string[] roleTypes)
{
    public string Code { get; } = code;

    public string ResourceKind { get; } = resourceKind;

    public IReadOnlyList<string> RoleTypes { get; } = roleTypes;
}

/// <summary>
/// Every operation the product knows. The role types follow the general case data row of
/// docs/13-PROPOSED_DATA_ACCESS.md: an assessor sees a case only through an offer or assignment,
/// and an administrator has no case access by position alone.
/// </summary>
public static class TenantOperations
{
    public static TenantOperation ReadCase { get; } =
        new("Case.Read", "Case", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    /// <summary>Explicit authority for a brokerage reviewer to approve or revoke personal case access.</summary>
    public static TenantOperation ManagePersonalCaseGrants { get; } =
        new("Case.PersonalGrant.Manage", "Case", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    public static TenantOperation CreateDraftCase { get; } =
        new("Case.CreateDraft", "Case", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    public static TenantOperation UpdateDraftCase { get; } =
        new("Case.UpdateDraft", "Case", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    /// <summary>The parties and insurance policies of a draft or open case.</summary>
    public static TenantOperation UpdateCaseDetails { get; } =
        new("Case.UpdateDetails", "Case", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    public static TenantOperation CorrectCaseRegistration { get; } =
        new("Case.CorrectRegistration", "Case", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    /// <summary>The human confirmation that a case is ready for assessment.</summary>
    public static TenantOperation ConfirmCaseReview { get; } =
        new("Case.ConfirmReview", "Case", Contracts.RoleTypes.Operator);

    public static TenantOperation ResolveDuplicateCase { get; } =
        new("Case.ResolveDuplicate", "Case", Contracts.RoleTypes.Broker);

    public static TenantOperation ReadDocumentRequests { get; } =
        new("DocumentRequest.Read", "DocumentRequest", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    public static TenantOperation ManageDocumentRequests { get; } =
        new("DocumentRequest.Manage", "DocumentRequest", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    public static TenantOperation ReviewDocumentRequestItems { get; } =
        new("DocumentRequest.Review", "DocumentRequest", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    public static TenantOperation ManageAssessmentOffers { get; } =
        new("AssessmentOffer.Manage", "AssessmentOffer", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    public static TenantOperation OfferReassessment { get; } =
        new("AssessmentOffer.Reassess", "AssessmentOffer", Contracts.RoleTypes.Broker);

    public static TenantOperation AssignReassessment { get; } =
        new("Assignment.Reassess", "Assignment", Contracts.RoleTypes.Broker);

    public static TenantOperation ReadAssessment { get; } =
        new("Assessment.Read", "Assignment", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    /// <summary>See the open offers and accept one.</summary>
    public static TenantOperation RespondToAssessmentOffers { get; } =
        new("AssessmentOffer.Respond", "AssessmentOffer", Contracts.RoleTypes.Assessor);

    /// <summary>The assessor's own assignments, their files and report.</summary>
    public static TenantOperation WorkOnAssignments { get; } =
        new("Assignment.Work", "Assignment", Contracts.RoleTypes.Assessor);

    public static TenantOperation RevokeAssignments { get; } =
        new("Assignment.Revoke", "Assignment", Contracts.RoleTypes.Broker);

    /// <summary>Approve a submitted report or send it back.</summary>
    public static TenantOperation ResolveAssessmentRounds { get; } =
        new("Assessment.Resolve", "AssessmentOffer", Contracts.RoleTypes.Broker);

    public static TenantOperation ReviewReports { get; } =
        new("Report.Review", "Assignment", Contracts.RoleTypes.Broker);

    public static TenantOperation ReadClaimDrafts { get; } =
        new("ClaimDraft.Read", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation ManageClaimDrafts { get; } =
        new("ClaimDraft.Manage", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation CancelClaimDrafts { get; } =
        new("ClaimDraft.Cancel", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation SubmitClaimRequests { get; } =
        new("ClaimReferral.Submit", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation ReviseClaimRequests { get; } =
        new("ClaimReferral.Revise", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation CreateClaimReplacements { get; } =
        new("ClaimReplacement.Create", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation RegisterClaimObjections { get; } =
        new("ClaimObjection.Register", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation ReviewClaimObjections { get; } =
        new("ClaimObjection.Review", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation RecordClaimDisposition { get; } =
        new("ClaimDisposition.Record", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation ReopenCases { get; } =
        new("Case.Reopen", "Case", Contracts.RoleTypes.Broker);

    public static TenantOperation CloseCases { get; } =
        new("Case.Close", "Case", Contracts.RoleTypes.Broker);

    public static TenantOperation ReadClaimFinancials { get; } =
        new("ClaimFinance.Read", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation SubmitInsurerIntake { get; } =
        new("Intake.Submit", "Intake", Contracts.RoleTypes.InsuranceClaimsOperator);

    public static TenantOperation DecideIntake { get; } =
        new("Intake.Decide", "Intake", Contracts.RoleTypes.Broker);

    public static TenantOperation ReadInsurerClaimReferrals { get; } =
        new("ClaimReferral.Read", "ClaimReferral", Contracts.RoleTypes.InsuranceClaimsOperator);

    public static TenantOperation StartInsurerClaimReviews { get; } =
        new("ClaimReferral.StartReview", "ClaimReferral", Contracts.RoleTypes.InsuranceClaimsOperator);

    public static TenantOperation RespondToInsurerClaimReferrals { get; } =
        new("ClaimReferral.Respond", "ClaimReferral", Contracts.RoleTypes.InsuranceClaimsOperator);

    public static TenantOperation ApproveInsurerClaimAmounts { get; } =
        new("ClaimFinance.ApproveInitialAmount", "ClaimRequest", Contracts.RoleTypes.InsuranceClaimsOperator);

    public static TenantOperation ReportPaymentDiscrepancies { get; } =
        new("PaymentDiscrepancy.Report", "PaymentDiscrepancy", Contracts.RoleTypes.Broker);

    public static TenantOperation ResolvePaymentDiscrepancies { get; } =
        new("PaymentDiscrepancy.ResolveWithoutAdjustment", "PaymentDiscrepancy", Contracts.RoleTypes.Broker);

    public static TenantOperation ReportUnverifiedExternalPayments { get; } =
        new("ClaimFinance.ReportExternalPayment", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation RecordVerifiedExternalPayment { get; } =
        new("ClaimFinance.RecordVerifiedPayment", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation CorrectExternalPayments { get; } =
        new("ClaimFinance.CorrectExternalPayment", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation VoidExternalPayments { get; } =
        new("ClaimFinance.VoidExternalPayment", "ClaimRequest", Contracts.RoleTypes.Broker);

    public static TenantOperation ReadMembers { get; } =
        new("Member.Read", "Membership", Contracts.RoleTypes.BrokerageAdmin);

    public static TenantOperation ReadRelationships { get; } =
        new("Relationship.Read", "OrganizationRelationship", Contracts.RoleTypes.BrokerageAdmin,
            Contracts.RoleTypes.InsuranceCompanyAdmin);

    public static TenantOperation ApproveRelationships { get; } =
        new("Relationship.Approve", "OrganizationRelationship", Contracts.RoleTypes.BrokerageAdmin,
            Contracts.RoleTypes.InsuranceCompanyAdmin);

    public static TenantOperation ManageMembers { get; } =
        new("Member.Manage", "Membership", Contracts.RoleTypes.BrokerageAdmin);

    public static TenantOperation AssignRoles { get; } =
        new("Role.Assign", "RoleGrant", Contracts.RoleTypes.BrokerageAdmin);

    public static TenantOperation ReadInsurerMembers { get; } =
        new(ReadMembers.Code, ReadMembers.ResourceKind, Contracts.RoleTypes.InsuranceCompanyAdmin);

    public static TenantOperation ManageInsurerMembers { get; } =
        new(ManageMembers.Code, ManageMembers.ResourceKind, Contracts.RoleTypes.InsuranceCompanyAdmin);

    public static TenantOperation AssignInsurerMemberRoles { get; } =
        new(AssignRoles.Code, AssignRoles.ResourceKind, Contracts.RoleTypes.InsuranceCompanyAdmin);

    public static TenantOperation ReadBranding { get; } =
        new("Brand.Read", "Brand", Contracts.RoleTypes.BrokerageAdmin);

    public static TenantOperation ManageBranding { get; } =
        new("Brand.Manage", "Brand", Contracts.RoleTypes.BrokerageAdmin);

    public static TenantOperation PublishBranding { get; } =
        new("Brand.Publish", "Brand", Contracts.RoleTypes.BrokerageAdmin);

    public static TenantOperation SelectCatalog { get; } =
        new("Catalog.Select", "Catalog", Contracts.RoleTypes.BrokerageAdmin);

    public static TenantOperation ReadDomains { get; } =
        new("TenantDomain.Read", "TenantDomain", Contracts.RoleTypes.BrokerageAdmin);

    public static TenantOperation ManageDomains { get; } =
        new("TenantDomain.Manage", "TenantDomain", Contracts.RoleTypes.BrokerageAdmin);
}
