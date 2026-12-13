using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Asm.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Asm.Assignments;

internal sealed class ApprovedAssessmentReports(AsmDbContext database) : IApprovedAssessmentReports
{
    public Task<bool> IsApprovedAsync(Guid caseId, Guid assignmentId, int versionNumber, CancellationToken cancellationToken) =>
        database.ReportVersions.AnyAsync(x => x.CaseId == caseId && x.AssignmentId == assignmentId
            && x.VersionNumber == versionNumber && x.State == "Approved", cancellationToken);
}
