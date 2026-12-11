using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Two synthetic brokerages, each with one member, one draft case and one document. The rows are
/// committed so that the API can read them on its own connections, and deleted afterwards.
/// </summary>
internal sealed class TwoTenants : IAsyncDisposable
{
    private readonly string connectionString;

    private TwoTenants(string connectionString)
    {
        this.connectionString = connectionString;
    }

    internal SeededTenant A { get; private set; } = null!;

    internal SeededTenant B { get; private set; } = null!;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    internal static async Task<TwoTenants> SeedAsync(string connectionString)
    {
        TwoTenants tenants = new(connectionString);
        tenants.A = await tenants.AddTenantAsync("Synthetic address of tenant A");
        tenants.B = await tenants.AddTenantAsync("Synthetic address of tenant B");
        return tenants;
    }

    /// <summary>The stored row, read past the tenant filter to check what really happened.</summary>
    internal async Task<CaseRecord> StoredCaseAsync(SeededTenant tenant)
    {
        await using CaseDbContext cases = CaseDbContext.Create(connectionString);
        return await cases.CaseRecords.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(x => x.CaseId == tenant.CaseId, Cancel);
    }

    internal async Task ExecuteAsync(string sql, Guid id)
    {
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(Cancel);
        await using SqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Cancel));
    }

    private async Task<SeededTenant> AddTenantAsync(string address)
    {
        Account account = new()
        {
            AccountId = Guid.NewGuid(),
            AccountStatus = "Active",
            SecurityGeneration = 1,
            CreatedAt = Now,
        };
        await using (IamDbContext iam = IamDbContext.Create(connectionString))
        {
            iam.Add(account);
            await iam.SaveChangesAsync(Cancel);
        }

        Organization organization = new()
        {
            OrganizationId = Guid.NewGuid(),
            OrganizationType = "Brokerage",
            DisplayName = "Synthetic organization",
            AccessState = "Active",
            StateEffectiveAt = Now,
        };
        Broker broker = new(account.AccountId, organization.OrganizationId, Guid.NewGuid(), Guid.NewGuid());
        await using (OrgDbContext org = OrgDbContext.Create(connectionString))
        {
            org.AddRange(
                organization,
                new BrokerageTenant
                {
                    TenantId = broker.TenantId,
                    OrganizationId = broker.OrganizationId,
                    EstablishedAt = Now,
                },
                new Membership
                {
                    MembershipId = broker.MembershipId,
                    AccountId = broker.AccountId,
                    OrganizationId = broker.OrganizationId,
                    MembershipState = "Active",
                    EffectiveFrom = Now,
                });
            await org.SaveChangesAsync(Cancel);
        }

        TestTenant scope = TestTenant.For(broker.TenantId);
        CaseRecord record = NewDraftCase(broker);
        record.ManualAddress = address;
        await using (CaseDbContext cases = CaseDbContext.Create(connectionString, scope))
        {
            cases.Add(record);
            await cases.SaveChangesAsync(Cancel);
        }

        FileObject file = NewQuarantinedFile(broker.TenantId, record.CaseId);
        Document document = new()
        {
            OwnerTenantId = broker.TenantId,
            CaseId = record.CaseId,
            DocumentId = Guid.NewGuid(),
            DocumentCategory = "Synthetic",
            CreatedAt = Now,
        };
        await using (DocDbContext doc = DocDbContext.Create(connectionString, scope))
        {
            doc.AddRange(file, document, new DocumentVersion
            {
                OwnerTenantId = broker.TenantId,
                CaseId = record.CaseId,
                DocumentId = document.DocumentId,
                VersionId = Guid.NewGuid(),
                FileId = file.FileId,
                VersionDisposition = "Current",
                CreatedByAccountId = broker.AccountId,
                CreatedAt = Now,
            });
            await doc.SaveChangesAsync(Cancel);
        }

        return new SeededTenant(broker, record.CaseId, document.DocumentId, file.FileId, address);
    }

    public async ValueTask DisposeAsync()
    {
        const string Delete =
            """
            DELETE dbo.Doc_DocumentVersion WHERE OwnerTenantId = @tenant;
            DELETE dbo.Doc_Document WHERE OwnerTenantId = @tenant;
            DELETE dbo.Doc_FileObject WHERE OwnerTenantId = @tenant;
            DELETE dbo.Case_CaseRecord WHERE OwnerTenantId = @tenant;
            DELETE dbo.Org_Membership WHERE OrganizationId = @organization OR AccountId = @account;
            DELETE dbo.Org_BrokerageTenant WHERE TenantId = @tenant;
            DELETE dbo.Org_Organization WHERE OrganizationId = @organization;
            DELETE dbo.Iam_ReferenceSession WHERE AccountId = @account;
            DELETE dbo.Iam_AuthenticationChallenge WHERE AccountId = @account;
            DELETE dbo.Iam_StaffCredential WHERE AccountId = @account;
            DELETE dbo.Iam_PhoneCredential WHERE AccountId = @account;
            DELETE dbo.Iam_Account WHERE AccountId = @account;
            """;

        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(CancellationToken.None);
        foreach (SeededTenant? tenant in new[] { A, B })
        {
            if (tenant is null)
            {
                continue;
            }

            await using SqlCommand command = new(Delete, connection);
            command.Parameters.AddWithValue("@tenant", tenant.Broker.TenantId);
            command.Parameters.AddWithValue("@organization", tenant.Broker.OrganizationId);
            command.Parameters.AddWithValue("@account", tenant.Broker.AccountId);
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }
}

internal sealed record SeededTenant(Broker Broker, Guid CaseId, Guid DocumentId, Guid FileId, string Address);
