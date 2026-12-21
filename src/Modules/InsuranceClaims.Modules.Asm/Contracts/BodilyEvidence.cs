using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Asm.Contracts;

public sealed record BodilyScope(Guid CaseId, Guid? RoundId, int Sequence, Guid? AssessorId, int ReportVersion,
    Guid? PreviousEvidenceId, Guid? PreviousEvidenceVersionId, Guid? TargetAssessorId, string Action, Guid EvidenceId, Guid EvidenceVersionId);

// Fail closed until Q-063 is signed off. Verify specialist qualification separately from ordinary assessor
// membership, including the exact direct assignee or correction recipient. Every command requires a unique attestation for the exact actor, party, case, action, previous
// state and immutable, scanned private evidence version. Reports include a sealed attachment manifest.
// Review must attest the exact previously submitted report, requests and corrections include the reason,
// and resumption must attest resolution. No medical contents or document URLs enter the shared projection.
public interface IBodilyEvidence
{
    Task<bool> CanReadAsync(TenantContext actor, Guid caseId, string audience, DbTransaction transaction, CancellationToken token);
    Task<Guid?> VerifyAsync(TenantContext actor, BodilyScope scope, DbTransaction transaction, CancellationToken token);
}
