using InsuranceClaims.Modules.Case.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Doc.Persistence;

internal sealed class DocumentClosureCheck(DocDbContext database) : ICaseClosureCheck
{
    public async Task<IReadOnlyList<string>> ListBlockersAsync(Guid caseId, CancellationToken cancellationToken)
    {
        bool pending = await (
            from request in database.DocumentRequests
            join item in database.DocumentRequestItems on new { request.OwnerTenantId, request.CaseId, request.RequestId }
                equals new { item.OwnerTenantId, item.CaseId, item.RequestId }
            where request.CaseId == caseId && request.State == "Open" && item.IsRequired != false
            select item.ItemId).AnyAsync(cancellationToken);
        return pending ? ["required_documents_open"] : [];
    }
}
