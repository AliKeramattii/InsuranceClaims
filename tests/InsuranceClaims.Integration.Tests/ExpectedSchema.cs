namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The approved schema, written out independently of the EF model so that an
/// unintended table or cross-module reference fails a test.
/// </summary>
internal static class ExpectedSchema
{
    internal static readonly string[] Tables =
    [
        "Asm_AssessmentOffer",
        "Asm_Assignment",
        "Asm_AssignmentProgressChange",
        "Asm_ReportAttachment",
        "Asm_ReportVersion",
        "Aud_AuditEnvelope",
        "Case_CaseDuplicate",
        "Case_CaseHistory",
        "Case_CaseInsurancePolicy",
        "Case_CaseParty",
        "Case_CasePartyRole",
        "Case_CaseRecord",
        "Case_CaseReview",
        "Case_CaseVehicle",
        "Cfg_BrandProfile",
        "Cfg_BrandPublication",
        "Clm_ClaimAmountDecision",
        "Clm_ClaimDisposition",
        "Clm_ClaimDraftItem",
        "Clm_ClaimObjection",
        "Clm_ClaimObjectionReview",
        "Clm_ClaimPayment",
        "Clm_ClaimPaymentDiscrepancy",
        "Clm_ClaimPaymentVersion",
        "Clm_ClaimReferral",
        "Clm_ClaimRequest",
        "Clm_ClaimReviewEvent",
        "Clm_ClaimVersion",
        "Doc_Document",
        "Doc_DocumentRequest",
        "Doc_DocumentRequestItem",
        "Doc_DocumentRequestItemReview",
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
        "Org_OrganizationRelationship",
        "Org_OrganizationRole",
        "Org_Permission",
        "Org_RelationshipApproval",
        "Org_RolePermission",
    ];

    internal static readonly string[] Prefixes = ["Asm_", "Aud_", "Case_", "Cfg_", "Clm_", "Doc_", "Iam_", "Ops_", "Org_"];

    internal static readonly string[] HistoryTables =
        [.. Prefixes.Select(prefix => prefix + "MigrationsHistory")];

    internal static readonly IReadOnlyDictionary<string, string[]> Migrations =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["Asm_"] = ["InitialAsmSchema", "LinkFinancialReassessmentToReport", "AddDirectFinancialReassessment",
                "AddAssignmentProgress", "AddAssessmentRoundResolution"],
            ["Aud_"] = ["InitialAudSchema"],
            ["Case_"] = ["InitialCaseSchema", "AddRegistrantMobileAndVehicles", "AddCasePartiesAndPolicies",
                "AddCaseReview", "AddCaseDuplicate", "AddCaseReopenHistory"],
            ["Cfg_"] = ["InitialCfgSchema"],
            ["Clm_"] = ["InitialClmSchema", "AddClaimDraftCancellation", "AddClaimReferralDestination",
                "AddClaimFinancialVersions", "AddClaimPaymentDiscrepancies", "AddInsurerClaimReferrals", "AddClaimDraftItems",
                "AddClaimReviewWorkflow", "AddClaimObjections", "AddClaimRevisions", "BindApprovedAmountEvidence",
                "AddClaimObjectionReviews", "AddClaimDispositions"],
            ["Doc_"] = ["InitialDocSchema", "AddDocumentRequests", "AddDocumentRequirementFlag", "AddDocumentRequestItemReviews"],
            ["Iam_"] = ["InitialIamSchema", "StaffSignInProtection"],
            ["Ops_"] = ["InitialOperationsSchema"],
            ["Org_"] = ["InitialOrgSchema", "GrantCaseUpdateDetails", "GrantCaseReviewPermissions",
                "GrantAssessmentPermissions", "GrantReassessmentPermission", "GrantClaimDraftPermissions",
                "AddOrganizationRelationships", "GrantBrandPermissions", "GrantCaseCorrectionPermission",
                "GrantDirectReassessmentPermission", "GrantAssessmentRoundResolution"],
        };

    /// <summary>Every foreign key that crosses an owner boundary, as "table(columns) -> table".</summary>
    internal static readonly string[] CrossModuleForeignKeys =
    [
        "Asm_AssessmentOffer(CreatedByAccountId) -> Iam_Account",
        "Asm_AssessmentOffer(OwnerTenantId,CaseId) -> Case_CaseRecord",
        "Asm_AssessmentOffer(ResolvedByAccountId) -> Iam_Account",
        "Asm_AssessmentOffer(RevokedByAccountId) -> Iam_Account",
        "Asm_Assignment(AcceptedByAccountId) -> Iam_Account",
        "Asm_Assignment(RevokedByAccountId) -> Iam_Account",
        "Asm_AssignmentProgressChange(ActorAccountId) -> Iam_Account",
        "Asm_ReportVersion(ReviewedByAccountId) -> Iam_Account",
        "Asm_ReportVersion(SubmittedByAccountId) -> Iam_Account",
        "Case_CaseDuplicate(DecidedByAccountId) -> Iam_Account",
        "Case_CaseHistory(ActorAccountId) -> Iam_Account",
        "Case_CaseRecord(OwnerTenantId) -> Org_BrokerageTenant",
        "Case_CaseRecord(RegisteringAccountId) -> Iam_Account",
        "Case_CaseRecord(RegisteringOrganizationId) -> Org_Organization",
        "Case_CaseReview(ConfirmedByAccountId) -> Iam_Account",
        "Clm_ClaimAmountDecision(OwnerTenantId,CaseId,EvidenceDocumentId,EvidenceVersionId) -> Doc_DocumentVersion",
        "Clm_ClaimAmountDecision(RecordedByAccountId) -> Iam_Account",
        "Clm_ClaimDisposition(ActorAccountId) -> Iam_Account",
        "Clm_ClaimDisposition(OwnerTenantId,CaseId,EvidenceDocumentId,EvidenceVersionId) -> Doc_DocumentVersion",
        "Clm_ClaimObjection(OwnerTenantId,CaseId,EvidenceDocumentId,EvidenceVersionId) -> Doc_DocumentVersion",
        "Clm_ClaimObjection(RecordedByAccountId) -> Iam_Account",
        "Clm_ClaimObjectionReview(ActorAccountId) -> Iam_Account",
        "Clm_ClaimObjectionReview(OwnerTenantId,CaseId,EvidenceDocumentId,EvidenceVersionId) -> Doc_DocumentVersion",
        "Clm_ClaimPayment(PayerOrganizationId) -> Org_Organization",
        "Clm_ClaimPayment(RecordingOrganizationId) -> Org_Organization",
        "Clm_ClaimPaymentDiscrepancy(ReportedByAccountId) -> Iam_Account",
        "Clm_ClaimPaymentDiscrepancy(ReportingOrganizationId) -> Org_Organization",
        "Clm_ClaimPaymentVersion(OwnerTenantId,CaseId,ReceiptDocumentId,ReceiptVersionId) -> Doc_DocumentVersion",
        "Clm_ClaimPaymentVersion(OwnerTenantId,CaseId,RecipientPartyId) -> Case_CaseParty",
        "Clm_ClaimPaymentVersion(RecordedByAccountId) -> Iam_Account",
        "Clm_ClaimReferral(InsurerOrganizationId) -> Org_Organization",
        "Clm_ClaimReferral(OwnerTenantId,CaseId,CoverageEvidenceDocumentId,CoverageEvidenceVersionId) -> Doc_DocumentVersion",
        "Clm_ClaimReferral(RelationshipId) -> Org_OrganizationRelationship",
        "Clm_ClaimRequest(OwnerTenantId,CaseId) -> Case_CaseRecord",
        "Clm_ClaimReviewEvent(ActorAccountId) -> Iam_Account",
        "Clm_ClaimVersion(InsurerOrganizationId) -> Org_Organization",
        "Clm_ClaimVersion(OwnerTenantId,CaseId,AssessmentAssignmentId,AssessmentReportVersion) -> Asm_ReportVersion",
        "Doc_Document(OwnerTenantId,CaseId) -> Case_CaseRecord",
        "Doc_DocumentRequest(CancelledByAccountId) -> Iam_Account",
        "Doc_DocumentRequest(CreatedByAccountId) -> Iam_Account",
        "Doc_DocumentRequest(OwnerTenantId,CaseId) -> Case_CaseRecord",
        "Doc_DocumentRequestItemReview(ReviewedByAccountId) -> Iam_Account",
        "Doc_DocumentVersion(CreatedByAccountId) -> Iam_Account",
        "Doc_FileObject(OwnerTenantId,CaseId) -> Case_CaseRecord",
        "Org_Membership(AccountId) -> Iam_Account",
    ];
}
