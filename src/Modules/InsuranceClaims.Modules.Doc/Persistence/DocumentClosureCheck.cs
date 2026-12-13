using System.Data.Common;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Doc.Persistence;

internal sealed class DocumentClosureCheck(DocDbContext currentDatabase, ICurrentTenant tenant) : ICaseClosureCheck
{
    public async Task<IReadOnlyList<string>> ListBlockersAsync(Guid caseId, CancellationToken cancellationToken,
        DbTransaction? transaction = null)
    {
        await using DocDbContext? locked = transaction is null ? null : DocDbContext.Create(transaction.Connection!, tenant);
        if (locked is not null)
        {
            await locked.Database.UseTransactionAsync(transaction!, cancellationToken);
        }
        DocDbContext database = locked ?? currentDatabase;
        bool pending = await (
            from request in database.DocumentRequests
            join item in database.DocumentRequestItems on new { request.OwnerTenantId, request.CaseId, request.RequestId }
                equals new { item.OwnerTenantId, item.CaseId, item.RequestId }
            where request.CaseId == caseId && request.State == "Open" && item.IsRequired != false
            select item.ItemId).AnyAsync(cancellationToken);
        return pending ? ["required_documents_open"] : [];
    }
}
