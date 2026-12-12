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
/// docs/13-PROPOSED_DATA_ACCESS.md: an assessor sees a case only through an offer or assignment, which
/// is not built yet, and an administrator has no case access by position alone.
/// </summary>
public static class TenantOperations
{
    public static TenantOperation ReadCase { get; } =
        new("Case.Read", "Case", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    public static TenantOperation CreateDraftCase { get; } =
        new("Case.CreateDraft", "Case", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    public static TenantOperation UpdateDraftCase { get; } =
        new("Case.UpdateDraft", "Case", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    /// <summary>The parties and insurance policies of a draft or open case.</summary>
    public static TenantOperation UpdateCaseDetails { get; } =
        new("Case.UpdateDetails", "Case", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    /// <summary>The human confirmation that a case is ready for assessment.</summary>
    public static TenantOperation ConfirmCaseReview { get; } =
        new("Case.ConfirmReview", "Case", Contracts.RoleTypes.Operator);

    public static TenantOperation ResolveDuplicateCase { get; } =
        new("Case.ResolveDuplicate", "Case", Contracts.RoleTypes.Broker);

    public static TenantOperation ReadDocumentRequests { get; } =
        new("DocumentRequest.Read", "DocumentRequest", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    public static TenantOperation ManageDocumentRequests { get; } =
        new("DocumentRequest.Manage", "DocumentRequest", Contracts.RoleTypes.Broker, Contracts.RoleTypes.Operator);

    public static TenantOperation ReadMembers { get; } =
        new("Member.Read", "Membership", Contracts.RoleTypes.BrokerageAdmin);

    public static TenantOperation ManageMembers { get; } =
        new("Member.Manage", "Membership", Contracts.RoleTypes.BrokerageAdmin);

    public static TenantOperation AssignRoles { get; } =
        new("Role.Assign", "RoleGrant", Contracts.RoleTypes.BrokerageAdmin);
}
