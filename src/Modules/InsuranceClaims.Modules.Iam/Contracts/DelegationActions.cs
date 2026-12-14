namespace InsuranceClaims.Modules.Iam.Contracts;

public static class DelegationActions
{
    public const string Grant = "OrganizationDelegation.Grant";
    public const string Revoke = "OrganizationDelegation.Revoke";
    public const string PlatformGrant = "PlatformDelegation.Grant";
    public const string PlatformRevoke = "PlatformDelegation.Revoke";

    public static bool IsPlatform(string? operation) => operation is PlatformGrant or PlatformRevoke;
}
