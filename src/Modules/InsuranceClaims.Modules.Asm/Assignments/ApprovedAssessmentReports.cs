using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Asm.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Asm.Assignments;

internal sealed class ApprovedAssessmentReports(AsmDbContext database) : IApprovedAssessmentReports
{
    public Task<bool> IsApprovedAsync(Guid caseId, Guid assignmentId, int versionNumber, CancellationToken cancellationToken) =>
        database.ReportVersions.AnyAsync(x => x.CaseId == caseId && x.AssignmentId == assignmentId
            && x.VersionNumber == versionNumber && x.State == "Approved", cancellationToken);

    public Task<bool> IsApprovedReassessmentAsync(Guid caseId, Guid assignmentId, int versionNumber,
        Guid previousAssignmentId, int previousVersion, CancellationToken cancellationToken) =>
        (from report in database.ReportVersions
         join assignment in database.Assignments on new { report.OwnerTenantId, report.CaseId, report.AssignmentId }
             equals new { assignment.OwnerTenantId, assignment.CaseId, assignment.AssignmentId }
         join offer in database.Offers on new { assignment.OwnerTenantId, assignment.CaseId, assignment.OfferId }
             equals new { offer.OwnerTenantId, offer.CaseId, offer.OfferId }
         where report.CaseId == caseId && report.AssignmentId == assignmentId && report.VersionNumber == versionNumber
             && report.State == "Approved" && offer.PreviousAssignmentId == previousAssignmentId
             && offer.PreviousReportVersion == previousVersion
         select report.VersionNumber).AnyAsync(cancellationToken);
}
