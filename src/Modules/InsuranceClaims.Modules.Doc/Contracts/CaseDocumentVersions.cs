namespace InsuranceClaims.Modules.Doc.Contracts;

public interface ICaseDocumentVersions
{
    Task<bool> IsAvailableAsync(Guid caseId, Guid documentId, Guid versionId, CancellationToken cancellationToken);
}
