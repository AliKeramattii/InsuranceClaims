using InsuranceClaims.Modules.Iam.Contracts;

namespace InsuranceClaims.Modules.Rpt.Contracts;

public sealed record ReportRelease(Guid AccountId, Guid OrganizationId, OperationalReportKind Kind,
    OperationalReportScope Scope, string Feature, string Template);

public interface IReportFeatures
{
    Task<bool> EnabledAsync(string feature, Guid organizationId, CancellationToken token);
}

// Separate authority for each output format and exact approved template. Recheck the live session,
// role, organization, tenant, recipient relationships, and export right at generation and handoff.
public interface IReportReleaseAuthority
{
    Task<bool> AllowsAsync(ReportRelease release, CancellationToken token);
}

// Requires an approved local sandbox with network denied and licensed, embedded Persian font.
public interface IPrivateReportPdf
{
    Task<byte[]> RenderAsync(string staticHtml, CancellationToken token);
}
