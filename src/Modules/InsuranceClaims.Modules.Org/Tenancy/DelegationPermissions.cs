using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Org.Tenancy;

/// <summary>The implemented independent permissions covered by ADR-020 and ADR-029.</summary>
internal static class DelegationPermissions
{
    private static readonly TenantOperation[] Brokerage =
        [TenantOperations.DecideIntake, TenantOperations.SelectCatalog,
            TenantOperations.ReadBranding, TenantOperations.ManageBranding, TenantOperations.PublishBranding];

    private static readonly TenantOperation[] Insurer =
        [TenantOperations.SubmitInsurerIntake, TenantOperations.ReadInsurerClaimReferrals, TenantOperations.StartInsurerClaimReviews,
            TenantOperations.RespondToInsurerClaimReferrals, TenantOperations.ReadInsurerMembers,
            TenantOperations.ManageInsurerMembers, TenantOperations.AssignInsurerMemberRoles];

    internal static TenantOperation? Find(string? code, bool insurer) =>
        (insurer ? Insurer : Brokerage).SingleOrDefault(x => x.Code == code);

    internal static IReadOnlyList<string> Codes(bool insurer) =>
        (insurer ? Insurer : Brokerage).Select(operation => operation.Code).ToArray();

    internal static bool AllowsExecution(HeldPermission held) =>
        Brokerage.Concat(Insurer).Any(x => x.Code == held.OperationCode && x.ResourceKind == held.ResourceKind
            && x.RoleTypes.Contains(held.RoleType, StringComparer.Ordinal));

    internal static string AdministratorRole(bool insurer) =>
        insurer ? RoleTypes.InsuranceCompanyAdmin : RoleTypes.BrokerageAdmin;

}
