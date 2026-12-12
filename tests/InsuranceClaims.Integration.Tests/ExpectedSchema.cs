namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The Phase 06 schema as agreed in TASK-032, written out independently of the EF model so that an
/// unintended table or cross-module reference fails a test.
/// </summary>
internal static class ExpectedSchema
{
    internal static readonly string[] Tables =
    [
        "Aud_AuditEnvelope",
        "Case_CaseDuplicate",
        "Case_CaseHistory",
        "Case_CaseInsurancePolicy",
        "Case_CaseParty",
        "Case_CasePartyRole",
        "Case_CaseRecord",
        "Case_CaseReview",
        "Case_CaseVehicle",
        "Doc_Document",
        "Doc_DocumentRequest",
        "Doc_DocumentRequestItem",
        "Doc_DocumentVersion",
        "Doc_FileObject",
        "Iam_Account",
        "Iam_AuthenticationChallenge",
        "Iam_PhoneCredential",
        "Iam_ReferenceSession",
        "Iam_StaffCredential",
        "Ops_OutboxEvent",
        "Ops_TechnicalReceipt",
        "Org_BrokerageTenant",
        "Org_Membership",
        "Org_MembershipRoleGrant",
        "Org_Organization",
        "Org_OrganizationRole",
        "Org_Permission",
        "Org_RolePermission",
    ];

    internal static readonly string[] Prefixes = ["Aud_", "Case_", "Doc_", "Iam_", "Ops_", "Org_"];

    internal static readonly string[] HistoryTables =
        [.. Prefixes.Select(prefix => prefix + "MigrationsHistory")];

    internal static readonly IReadOnlyDictionary<string, string[]> Migrations =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["Aud_"] = ["InitialAudSchema"],
            ["Case_"] = ["InitialCaseSchema", "AddRegistrantMobileAndVehicles", "AddCasePartiesAndPolicies", "AddCaseReview", "AddCaseDuplicate"],
            ["Doc_"] = ["InitialDocSchema", "AddDocumentRequests"],
            ["Iam_"] = ["InitialIamSchema", "StaffSignInProtection"],
            ["Ops_"] = ["InitialOperationsSchema"],
            ["Org_"] = ["InitialOrgSchema", "GrantCaseUpdateDetails", "GrantCaseReviewPermissions"],
        };

    /// <summary>Every foreign key that crosses an owner boundary, as "table(columns) -> table".</summary>
    internal static readonly string[] CrossModuleForeignKeys =
    [
        "Case_CaseDuplicate(DecidedByAccountId) -> Iam_Account",
        "Case_CaseHistory(ActorAccountId) -> Iam_Account",
        "Case_CaseRecord(OwnerTenantId) -> Org_BrokerageTenant",
        "Case_CaseRecord(RegisteringAccountId) -> Iam_Account",
        "Case_CaseRecord(RegisteringOrganizationId) -> Org_Organization",
        "Case_CaseReview(ConfirmedByAccountId) -> Iam_Account",
        "Doc_Document(OwnerTenantId,CaseId) -> Case_CaseRecord",
        "Doc_DocumentRequest(CancelledByAccountId) -> Iam_Account",
        "Doc_DocumentRequest(CreatedByAccountId) -> Iam_Account",
        "Doc_DocumentRequest(OwnerTenantId,CaseId) -> Case_CaseRecord",
        "Doc_DocumentVersion(CreatedByAccountId) -> Iam_Account",
        "Doc_FileObject(OwnerTenantId,CaseId) -> Case_CaseRecord",
        "Org_Membership(AccountId) -> Iam_Account",
    ];
}
