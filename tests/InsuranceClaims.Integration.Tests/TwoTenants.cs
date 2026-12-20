using System.Buffers.Text;
using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Two synthetic brokerages, each with one member, one draft case and one document. Each member is a
/// broker with the right to read, create and update cases. The rows are committed so that the API can
/// read them on its own connections, and deleted afterwards. Audit records stay: nothing may delete them.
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

    /// <summary>The ETag a client would have read for the tenant's case.</summary>
    internal async Task<string> ETagAsync(SeededTenant tenant) =>
        $"\"{Base64Url.EncodeToString((await StoredCaseAsync(tenant)).RowVersion)}\"";

    internal async Task<int> CaseCountAsync(SeededTenant tenant)
    {
        await using CaseDbContext cases = CaseDbContext.Create(connectionString);
        return await cases.CaseRecords.IgnoreQueryFilters()
            .CountAsync(x => x.OwnerTenantId == tenant.Broker.TenantId, Cancel);
    }

    internal async Task<List<CaseHistory>> HistoryAsync(Guid caseId)
    {
        await using CaseDbContext cases = CaseDbContext.Create(connectionString);
        return await cases.CaseHistory.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.CaseId == caseId).OrderBy(x => x.OccurredAt).ToListAsync(Cancel);
    }

    /// <summary>Every audit record naming this member as the actor, oldest first.</summary>
    internal async Task<List<AuditEnvelope>> AuditAsync(SeededTenant tenant)
    {
        await using AudDbContext audit = AudDbContext.Create(connectionString);
        return await audit.AuditEnvelopes.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.ActorAccountId == tenant.Broker.AccountId)
            .OrderBy(x => x.OccurredAt).ToListAsync(Cancel);
    }

    internal async Task<List<OutboxEvent>> OutboxAsync(SeededTenant tenant)
    {
        await using OperationsDbContext operations = OperationsDbContext.Create(connectionString);
        return await operations.OutboxEvents.AsNoTracking()
            .Where(x => x.OwnerTenantId == tenant.Broker.TenantId)
            .OrderBy(x => x.StreamVersion).ToListAsync(Cancel);
    }

    internal async Task<int> ReceiptCountAsync(SeededTenant tenant)
    {
        await using OperationsDbContext operations = OperationsDbContext.Create(connectionString);
        return await operations.TechnicalReceipts.IgnoreQueryFilters()
            .CountAsync(x => x.OwnerTenantId == tenant.Broker.TenantId, Cancel);
    }

    /// <summary>Gives the membership a new role of this type, holding these operations.</summary>
    internal async Task GrantRoleAsync(Broker broker, string roleType, params TenantOperation[] operations)
    {
        await using OrgDbContext org = OrgDbContext.Create(connectionString);
        OrganizationRole role = new()
        {
            RoleId = Guid.NewGuid(),
            OrganizationId = broker.OrganizationId,
            RoleTypeCode = roleType,
            RolePolicyVersion = 1,
            RoleState = "Active",
        };
        org.Add(role);
        org.Add(new MembershipRoleGrant
        {
            RoleGrantId = Guid.NewGuid(),
            OrganizationId = broker.OrganizationId,
            MembershipId = broker.MembershipId,
            RoleId = role.RoleId,
            GrantState = "Active",
            EffectiveFrom = Now,
        });

        foreach (TenantOperation operation in operations)
        {
            // An organization defines each permission once and links it to any number of roles.
            Permission? permission = await org.Permissions.SingleOrDefaultAsync(
                x => x.OrganizationId == broker.OrganizationId && x.OperationCode == operation.Code
                    && x.PermittedResourceKind == operation.ResourceKind,
                Cancel);
            if (permission is null)
            {
                permission = new Permission
                {
                    PermissionId = Guid.NewGuid(),
                    OrganizationId = broker.OrganizationId,
                    OperationCode = operation.Code,
                    PermittedResourceKind = operation.ResourceKind,
                    PermissionPolicyVersion = 1,
                };
                org.Add(permission);
            }

            org.Add(new RolePermission
            {
                RolePermissionId = Guid.NewGuid(),
                OrganizationId = broker.OrganizationId,
                RoleId = role.RoleId,
                PermissionId = permission.PermissionId,
                RoleVersion = role.RolePolicyVersion,
            });
        }

        await org.SaveChangesAsync(Cancel);
    }

    internal async Task RevokeRolesAsync(Broker broker)
    {
        await using OrgDbContext org = OrgDbContext.Create(connectionString);
        await org.MembershipRoleGrants
            .Where(x => x.MembershipId == broker.MembershipId)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.GrantState, "Revoked"), Cancel);
    }

    internal async Task ExecuteAsync(string sql, Guid id, int rows = 1)
    {
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(Cancel);
        await using SqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        Assert.Equal(rows, await command.ExecuteNonQueryAsync(Cancel));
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

        await GrantRoleAsync(
            broker, RoleTypes.Broker,
            TenantOperations.ReadCase, TenantOperations.CreateDraftCase, TenantOperations.UpdateDraftCase,
            TenantOperations.UpdateCaseDetails);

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
            DELETE dbo.Clm_ClaimPaymentDiscrepancyResolution WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimPaymentDiscrepancyInvestigation WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimPaymentDiscrepancy WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimPaymentVersion WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimPayment WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimAmountDecision WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimObjectionReview WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimDisposition WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimObjection WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimReviewEvent WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimReferral WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimDraftItem WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimVersion WHERE OwnerTenantId = @tenant;
            DELETE dbo.Clm_ClaimRequest WHERE OwnerTenantId = @tenant;
            DELETE dbo.Asm_ReportAttachment WHERE OwnerTenantId = @tenant;
            UPDATE dbo.Asm_AssessmentOffer
                SET PreviousAssignmentId = NULL, PreviousReportVersion = NULL, ReassessmentReason = NULL,
                    IsDirectAssignment = 0
                WHERE OwnerTenantId = @tenant AND PreviousAssignmentId IS NOT NULL;
            DELETE dbo.Asm_ReportVersion WHERE OwnerTenantId = @tenant;
            DELETE dbo.Asm_AssignmentProgressChange WHERE OwnerTenantId = @tenant;
            DELETE dbo.Doc_DocumentRequestItemReview WHERE OwnerTenantId = @tenant;
            DELETE dbo.Doc_DocumentRequestSubmission WHERE OwnerTenantId = @tenant;
            UPDATE dbo.Doc_Document SET CurrentVersionId = NULL WHERE OwnerTenantId = @tenant;
            DELETE dbo.Doc_DocumentVersion WHERE OwnerTenantId = @tenant;
            DELETE dbo.Doc_Document WHERE OwnerTenantId = @tenant;
            DELETE dbo.Doc_FileObject WHERE OwnerTenantId = @tenant;
            DELETE dbo.Doc_DocumentRequestItem WHERE OwnerTenantId = @tenant;
            DELETE dbo.Doc_DocumentRequest WHERE OwnerTenantId = @tenant;
            DELETE dbo.Asm_OfferDecline WHERE OwnerTenantId = @tenant;
            DELETE dbo.Asm_Assignment WHERE OwnerTenantId = @tenant;
            DELETE dbo.Asm_AssessmentOffer WHERE OwnerTenantId = @tenant;
            DELETE dbo.Ntf_InAppNotification WHERE OwnerTenantId = @tenant;
            DELETE dbo.Ops_OutboxEvent WHERE OwnerTenantId = @tenant;
            DELETE dbo.Ops_TechnicalReceipt WHERE OwnerTenantId = @tenant;
            DELETE dbo.Case_CaseDuplicate WHERE OwnerTenantId = @tenant;
            DELETE dbo.Case_CaseReview WHERE OwnerTenantId = @tenant;
            DELETE dbo.Case_CaseInsurancePolicy WHERE OwnerTenantId = @tenant;
            DELETE dbo.Case_PersonalCaseGrant WHERE OwnerTenantId = @tenant;
            DELETE dbo.Case_CasePartyRole WHERE OwnerTenantId = @tenant;
            DELETE dbo.Case_CaseParty WHERE OwnerTenantId = @tenant;
            DELETE dbo.Case_CaseVehicle WHERE OwnerTenantId = @tenant;
            DELETE dbo.Case_CaseHistory WHERE OwnerTenantId = @tenant;
            DELETE dbo.Case_IntakeDecision WHERE OwnerTenantId = @tenant;
            DELETE dbo.Case_Intake WHERE OwnerTenantId = @tenant;
            DELETE dbo.Cfg_CatalogRevision WHERE ScopeId = @tenant;
            DELETE dbo.Case_CaseRecord WHERE OwnerTenantId = @tenant;
            DELETE dbo.Org_MembershipRoleGrant WHERE OrganizationId = @organization
                OR MembershipId IN (SELECT MembershipId FROM dbo.Org_Membership WHERE AccountId = @account);
            DELETE dbo.Org_RolePermission WHERE OrganizationId = @organization;
            DELETE dbo.Org_OrganizationRole WHERE OrganizationId = @organization;
            DELETE dbo.Org_Permission WHERE OrganizationId = @organization;
            DELETE dbo.Org_Membership WHERE OrganizationId = @organization OR AccountId = @account;
            DELETE dbo.Org_TenantDomain WHERE TenantId = @tenant;
            DELETE dbo.Org_BrokerageTenant WHERE TenantId = @tenant;
            DELETE dbo.Org_OrganizationAccessChange WHERE OrganizationId = @organization;
            DELETE dbo.Org_SubscriptionRecord WHERE OrganizationId = @organization;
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
