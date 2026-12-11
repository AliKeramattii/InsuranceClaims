using System.Security.Cryptography;
using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// One connection and one transaction shared by every owner's context. The transaction is never
/// committed, so the synthetic rows a test writes disappear when it ends.
/// </summary>
internal sealed class SyntheticUnitOfWork : IAsyncDisposable
{
    private readonly List<DbContext> contexts = [];

    private SyntheticUnitOfWork(SqlConnection connection, SqlTransaction transaction)
    {
        Connection = connection;
        Transaction = transaction;
    }

    internal SqlConnection Connection { get; }

    internal SqlTransaction Transaction { get; }

    /// <summary>The tenant the CASE and DOC contexts act in.</summary>
    internal TestTenant Tenant { get; } = new();

    internal IamDbContext Iam { get; private set; } = null!;

    internal OrgDbContext Org { get; private set; } = null!;

    internal CaseDbContext Case { get; private set; } = null!;

    internal DocDbContext Doc { get; private set; } = null!;

    internal AudDbContext Aud { get; private set; } = null!;

    internal OperationsDbContext Ops { get; private set; } = null!;

    internal static DateTimeOffset Now { get; } = new(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    internal static async Task<SyntheticUnitOfWork> BeginAsync(SqlSchemaFixture schema)
    {
        SqlConnection connection = await schema.OpenAsync();
        SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(Cancel);
        SyntheticUnitOfWork work = new(connection, transaction);
        work.Iam = await work.EnlistAsync(IamDbContext.Create(connection));
        work.Org = await work.EnlistAsync(OrgDbContext.Create(connection));
        work.Case = await work.EnlistAsync(CaseDbContext.Create(connection, work.Tenant));
        work.Doc = await work.EnlistAsync(DocDbContext.Create(connection, work.Tenant));
        work.Aud = await work.EnlistAsync(AudDbContext.Create(connection));
        work.Ops = await work.EnlistAsync(OperationsDbContext.Create(connection));
        return work;
    }

    /// <summary>Joins another context to the same transaction.</summary>
    internal async Task<TContext> EnlistAsync<TContext>(TContext context)
        where TContext : DbContext
    {
        await context.Database.UseTransactionAsync(Transaction, Cancel);
        contexts.Add(context);
        return context;
    }

    /// <summary>Saving must fail, and for the stated database rule rather than any other reason.</summary>
    internal static async Task AssertRejectedByAsync(DbContext context, string constraint)
    {
        DbUpdateException failure = await Assert.ThrowsAsync<DbUpdateException>(
            () => context.SaveChangesAsync(Cancel));

        SqlException sql = Assert.IsType<SqlException>(failure.InnerException);
        Assert.Contains(constraint, sql.Message, StringComparison.Ordinal);
        context.ChangeTracker.Clear();
    }

    internal async Task<Account> AddAccountAsync()
    {
        Account account = new()
        {
            AccountId = Guid.NewGuid(),
            AccountStatus = "Active",
            SecurityGeneration = 1,
            CreatedAt = Now,
        };
        Iam.Add(account);
        await Iam.SaveChangesAsync(Cancel);
        return account;
    }

    internal async Task<Organization> AddOrganizationAsync(string type = "Brokerage")
    {
        Organization organization = new()
        {
            OrganizationId = Guid.NewGuid(),
            OrganizationType = type,
            DisplayName = "Synthetic organization",
            AccessState = "Active",
            StateEffectiveAt = Now,
        };
        Org.Add(organization);
        await Org.SaveChangesAsync(Cancel);
        return organization;
    }

    /// <summary>A brokerage tenant with one member account.</summary>
    internal async Task<Broker> AddBrokerAsync()
    {
        Account account = await AddAccountAsync();
        Organization organization = await AddOrganizationAsync();
        BrokerageTenant tenant = new()
        {
            TenantId = Guid.NewGuid(),
            OrganizationId = organization.OrganizationId,
            EstablishedAt = Now,
        };
        Membership membership = new()
        {
            MembershipId = Guid.NewGuid(),
            AccountId = account.AccountId,
            OrganizationId = organization.OrganizationId,
            MembershipState = "Active",
            EffectiveFrom = Now,
        };
        Org.AddRange(tenant, membership);
        await Org.SaveChangesAsync(Cancel);
        return new Broker(account.AccountId, organization.OrganizationId, tenant.TenantId, membership.MembershipId);
    }

    internal static CaseRecord NewDraftCase(Broker broker) => new()
    {
        OwnerTenantId = broker.TenantId,
        CaseId = Guid.NewGuid(),
        RegistrationRoute = "Dedicated",
        RegisteringAccountId = broker.AccountId,
        RegisteringOrganizationId = broker.OrganizationId,
        State = "Draft",
        CreatedAt = Now,
    };

    internal async Task<CaseRecord> AddDraftCaseAsync(Broker broker)
    {
        Tenant.Use(broker.TenantId);
        CaseRecord record = NewDraftCase(broker);
        Case.Add(record);
        await Case.SaveChangesAsync(Cancel);
        return record;
    }

    internal static FileObject NewQuarantinedFile(Guid tenantId, Guid caseId) => new()
    {
        OwnerTenantId = tenantId,
        CaseId = caseId,
        FileId = Guid.NewGuid(),
        StorageRef = "synthetic/" + Guid.NewGuid().ToString("N"),
        AvailabilityState = "Quarantined",
        CreatedAt = Now,
    };

    /// <summary>A document with one version, which is not yet marked as current.</summary>
    internal async Task<(Document Document, DocumentVersion Version)> AddDocumentAsync(CaseRecord record, Broker broker)
    {
        Tenant.Use(record.OwnerTenantId);
        FileObject file = NewQuarantinedFile(record.OwnerTenantId, record.CaseId);
        Document document = new()
        {
            OwnerTenantId = record.OwnerTenantId,
            CaseId = record.CaseId,
            DocumentId = Guid.NewGuid(),
            DocumentCategory = "Synthetic",
            CreatedAt = Now,
        };
        DocumentVersion version = new()
        {
            OwnerTenantId = record.OwnerTenantId,
            CaseId = record.CaseId,
            DocumentId = document.DocumentId,
            VersionId = Guid.NewGuid(),
            FileId = file.FileId,
            VersionDisposition = "Current",
            CreatedByAccountId = broker.AccountId,
            CreatedAt = Now,
        };
        Doc.AddRange(file, document, version);
        await Doc.SaveChangesAsync(Cancel);
        return (document, version);
    }

    internal static AuditEnvelope NewAudit(Broker broker, Guid resourceId) => new()
    {
        AuditEventId = Guid.NewGuid(),
        AuditKind = "BusinessEffect",
        EvidenceClass = "A",
        OperationId = Guid.NewGuid(),
        AttemptId = Guid.NewGuid(),
        ActorAccountId = broker.AccountId,
        OwnerTenantId = broker.TenantId,
        ActingOrganizationId = broker.OrganizationId,
        ResourceKind = "Case",
        ResourceId = resourceId,
        ActionCode = "Case.CreateDraft",
        EvidencePolicyVersion = "1",
        CorrelationId = Guid.NewGuid().ToString("N"),
        OccurredAt = Now,
    };

    internal static TechnicalReceipt NewReceipt(Broker broker, Guid effectId, string key) => new()
    {
        ReceiptId = Guid.NewGuid(),
        OperationCode = "Case.CreateDraft",
        ContractVersion = 1,
        ActorAccountId = broker.AccountId,
        OwnerTenantId = broker.TenantId,
        ActingOrganizationId = broker.OrganizationId,
        ResourceScope = "case:new",
        IdempotencyKey = key,
        Fingerprint = RandomNumberGenerator.GetBytes(32),
        EffectKind = "Case",
        EffectId = effectId,
        EffectVersion = "1",
        RecordedAt = Now,
    };

    public async ValueTask DisposeAsync()
    {
        foreach (DbContext context in contexts)
        {
            await context.DisposeAsync();
        }

        // Disposing an uncommitted transaction rolls it back, also after the server aborted it.
        await Transaction.DisposeAsync();
        await Connection.DisposeAsync();
    }
}

internal sealed record Broker(Guid AccountId, Guid OrganizationId, Guid TenantId, Guid MembershipId);
