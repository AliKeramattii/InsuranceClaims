using System.Security.Cryptography;
using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The rules the database itself enforces, exercised with synthetic rows that are rolled back.</summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlConstraintTests(SqlSchemaFixture schema)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Phase06Path_IsWrittenAcrossAllOwnersInOneTransaction()
    {
        Guid caseId;
        await using (SyntheticUnitOfWork work = await BeginAsync(schema))
        {
            Broker broker = await work.AddBrokerAsync();

            OrganizationRole role = NewRole(broker.OrganizationId);
            Permission permission = NewPermission(broker.OrganizationId);
            work.Org.AddRange(
                role,
                permission,
                new RolePermission
                {
                    RolePermissionId = Guid.NewGuid(),
                    OrganizationId = broker.OrganizationId,
                    RoleId = role.RoleId,
                    PermissionId = permission.PermissionId,
                    RoleVersion = 1,
                },
                NewGrant(broker.OrganizationId, broker.MembershipId, role.RoleId));
            await work.Org.SaveChangesAsync(Cancel);

            work.Iam.Add(NewSession(broker.AccountId, "Organization", broker.MembershipId, broker.OrganizationId, 8));
            await work.Iam.SaveChangesAsync(Cancel);

            CaseRecord record = await work.AddDraftCaseAsync(broker);
            caseId = record.CaseId;
            work.Case.Add(NewHistory(record.OwnerTenantId, record.CaseId, broker.AccountId));
            await work.Case.SaveChangesAsync(Cancel);

            (Document document, DocumentVersion version) = await work.AddDocumentAsync(record, broker);
            document.CurrentVersionId = version.VersionId;
            await work.Doc.SaveChangesAsync(Cancel);

            work.Aud.Add(NewAudit(broker, record.CaseId));
            await work.Aud.SaveChangesAsync(Cancel);

            work.Ops.Add(NewReceipt(broker, record.CaseId, "synthetic-key"));
            work.Ops.Add(new OutboxEvent
            {
                EventId = Guid.NewGuid(),
                OwnerTenantId = broker.TenantId,
                SourceKind = "Case",
                SourceId = record.CaseId,
                StreamVersion = 1,
                EventType = "Case.DraftCreated",
                DeliveryIntentCode = "Internal",
                DispatchState = "Pending",
                CreatedAt = Now,
            });
            await work.Ops.SaveChangesAsync(Cancel);

            work.Case.ChangeTracker.Clear();
            CaseRecord stored = await work.Case.CaseRecords.SingleAsync(x => x.CaseId == caseId, Cancel);
            Assert.Equal(broker.TenantId, stored.OwnerTenantId);
            Assert.Equal("Draft", stored.State);
            Assert.Equal(Now, stored.CreatedAt);
            Assert.Equal(8, stored.RowVersion.Length);
        }

        // Nothing was committed, so the effect is gone as a whole.
        await using CaseDbContext after = CaseDbContext.Create(schema.RequireConnectionString());
        Assert.False(await after.CaseRecords.IgnoreQueryFilters().AnyAsync(x => x.CaseId == caseId, Cancel));
    }

    [Fact]
    public async Task Instant_WithANonUtcOffset_IsRejected()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        work.Iam.Add(new Account
        {
            AccountId = Guid.NewGuid(),
            AccountStatus = "Active",
            SecurityGeneration = 1,
            CreatedAt = Now.ToOffset(TimeSpan.FromMinutes(210)),
        });

        await AssertRejectedByAsync(work.Iam, "CK_Iam_Account_CreatedAt_Utc");
    }

    [Fact]
    public async Task InsuranceCompany_CannotBecomeABrokerageTenant()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Organization insurer = await work.AddOrganizationAsync("InsuranceCompany");
        work.Org.Add(new BrokerageTenant
        {
            TenantId = Guid.NewGuid(),
            OrganizationId = insurer.OrganizationId,
            EstablishedAt = Now,
        });

        await AssertRejectedByAsync(work.Org, "FK_Org_BrokerageTenant_Org_Organization");
    }

    [Fact]
    public async Task Case_ForAnUnknownTenant_IsRejected()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker broker = await work.AddBrokerAsync();
        Guid unknownTenant = Guid.NewGuid();
        work.Tenant.Use(unknownTenant);
        work.Case.Add(NewDraftCase(broker with { TenantId = unknownTenant }));

        await AssertRejectedByAsync(work.Case, "FK_Case_CaseRecord_Org_BrokerageTenant_OwnerTenantId");
    }

    [Fact]
    public async Task CaseHistory_CannotPointAtAnotherTenantsCase()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker brokerA = await work.AddBrokerAsync();
        Broker brokerB = await work.AddBrokerAsync();
        CaseRecord caseOfA = await work.AddDraftCaseAsync(brokerA);
        // B writes within its own tenant, so only the database can see that the case is not B's.
        work.Tenant.Use(brokerB.TenantId);
        work.Case.Add(NewHistory(brokerB.TenantId, caseOfA.CaseId, brokerB.AccountId));

        await AssertRejectedByAsync(work.Case, "FK_Case_CaseHistory_Case_CaseRecord");
    }

    [Fact]
    public async Task File_CannotBeAttachedToAnotherTenantsCase()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker brokerA = await work.AddBrokerAsync();
        Broker brokerB = await work.AddBrokerAsync();
        CaseRecord caseOfA = await work.AddDraftCaseAsync(brokerA);
        work.Tenant.Use(brokerB.TenantId);
        work.Doc.Add(NewQuarantinedFile(brokerB.TenantId, caseOfA.CaseId));

        await AssertRejectedByAsync(work.Doc, "FK_Doc_FileObject_Case_CaseRecord_OwnerTenantId_CaseId");
    }

    [Fact]
    public async Task CurrentVersion_MustBelongToTheSameDocument()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker broker = await work.AddBrokerAsync();
        CaseRecord record = await work.AddDraftCaseAsync(broker);
        (Document first, _) = await work.AddDocumentAsync(record, broker);
        (_, DocumentVersion versionOfSecond) = await work.AddDocumentAsync(record, broker);
        first.CurrentVersionId = versionOfSecond.VersionId;

        await AssertRejectedByAsync(work.Doc, "FK_Doc_Document_CurrentVersion");
    }

    [Theory]
    [InlineData("Available", "CK_Doc_FileObject_AvailableIsInspected")]
    [InlineData("Public", "CK_Doc_FileObject_State")]
    public async Task File_CannotBecomeAvailableWithoutInspection_OrTakeAnUnknownState(string state, string constraint)
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker broker = await work.AddBrokerAsync();
        CaseRecord record = await work.AddDraftCaseAsync(broker);
        FileObject file = NewQuarantinedFile(record.OwnerTenantId, record.CaseId);
        file.AvailabilityState = state;
        work.Doc.Add(file);

        await AssertRejectedByAsync(work.Doc, constraint);
    }

    [Fact]
    public async Task RoleGrant_CannotUseAnotherOrganizationsRole()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker brokerA = await work.AddBrokerAsync();
        Broker brokerB = await work.AddBrokerAsync();
        OrganizationRole roleOfB = NewRole(brokerB.OrganizationId);
        work.Org.Add(roleOfB);
        await work.Org.SaveChangesAsync(Cancel);
        work.Org.Add(NewGrant(brokerA.OrganizationId, brokerA.MembershipId, roleOfB.RoleId));

        await AssertRejectedByAsync(work.Org, "FK_Org_MembershipRoleGrant_Org_OrganizationRole");
    }

    [Fact]
    public async Task Role_CannotReceiveAnotherOrganizationsPermission()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker brokerA = await work.AddBrokerAsync();
        Broker brokerB = await work.AddBrokerAsync();
        OrganizationRole roleOfA = NewRole(brokerA.OrganizationId);
        Permission permissionOfB = NewPermission(brokerB.OrganizationId);
        work.Org.AddRange(roleOfA, permissionOfB);
        await work.Org.SaveChangesAsync(Cancel);

        work.Org.Add(new RolePermission
        {
            RolePermissionId = Guid.NewGuid(),
            OrganizationId = brokerA.OrganizationId,
            RoleId = roleOfA.RoleId,
            PermissionId = permissionOfB.PermissionId,
            RoleVersion = 1,
        });

        await AssertRejectedByAsync(work.Org, "FK_Org_RolePermission_Org_Permission");
    }

    [Theory]
    [InlineData("Personal", true, 1, "CK_Iam_ReferenceSession_Context")]
    [InlineData("Organization", false, 1, "CK_Iam_ReferenceSession_Context")]
    [InlineData("Personal", false, 3, "CK_Iam_ReferenceSession_Lifetime")]
    [InlineData("Organization", true, 9, "CK_Iam_ReferenceSession_Lifetime")]
    public async Task Session_WithAWrongContextOrLifetime_IsRejected(
        string contextKind, bool withMembership, int hours, string constraint)
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Account account = await work.AddAccountAsync();
        Guid? membershipId = withMembership ? Guid.NewGuid() : null;
        Guid? organizationId = withMembership ? Guid.NewGuid() : null;
        work.Iam.Add(NewSession(account.AccountId, contextKind, membershipId, organizationId, hours));

        await AssertRejectedByAsync(work.Iam, constraint);
    }

    [Fact]
    public async Task Otp_LivingLongerThanFiveMinutes_IsRejected()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        work.Iam.Add(new AuthenticationChallenge
        {
            ChallengeId = Guid.NewGuid(),
            PurposeCode = "SignIn",
            ContextBinding = RandomNumberGenerator.GetBytes(32),
            ChallengeGeneration = 1,
            IssuedAt = Now,
            ExpiresAt = Now.AddMinutes(5).AddSeconds(1),
            ChallengeState = "Active",
        });

        await AssertRejectedByAsync(work.Iam, "CK_Iam_AuthenticationChallenge_Lifetime");
    }

    [Fact]
    public async Task LoginIdentifier_CannotBelongToTwoLiveCredentials()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        string identifier = "synthetic-" + Guid.NewGuid().ToString("N");
        Account first = await work.AddAccountAsync();
        Account second = await work.AddAccountAsync();
        work.Iam.Add(NewSuspendedCredential(first.AccountId, identifier));
        await work.Iam.SaveChangesAsync(Cancel);
        work.Iam.Add(NewSuspendedCredential(second.AccountId, identifier));

        await AssertRejectedByAsync(work.Iam, "IX_Iam_StaffCredential_LoginIdentifierKey");
    }

    [Theory]
    [InlineData("UPDATE dbo.Aud_AuditEnvelope SET ActionCode = 'Changed' WHERE AuditEventId = @id;")]
    [InlineData("DELETE FROM dbo.Aud_AuditEnvelope WHERE AuditEventId = @id;")]
    public async Task AuditRecord_CannotBeChangedOrDeleted(string sql)
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker broker = await work.AddBrokerAsync();
        var audit = NewAudit(broker, Guid.NewGuid());
        work.Aud.Add(audit);
        await work.Aud.SaveChangesAsync(Cancel);

        await using SqlCommand command = new(sql, work.Connection, work.Transaction);
        command.Parameters.AddWithValue("@id", audit.AuditEventId);
        SqlException failure = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync(Cancel));

        Assert.Equal(52001, failure.Number);
    }

    [Fact]
    public async Task IdempotencyKey_IsUniqueInItsScope_AndCaseSensitive()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker broker = await work.AddBrokerAsync();
        work.Ops.Add(NewReceipt(broker, Guid.NewGuid(), "key-a"));
        await work.Ops.SaveChangesAsync(Cancel);

        work.Ops.Add(NewReceipt(broker, Guid.NewGuid(), "KEY-A"));
        Assert.Equal(1, await work.Ops.SaveChangesAsync(Cancel));

        work.Ops.Add(NewReceipt(broker, Guid.NewGuid(), "key-a"));
        await AssertRejectedByAsync(work.Ops, "UX_Ops_TechnicalReceipt_ScopedKey");
    }

    [Fact]
    public async Task Case_SavedFromAStaleVersion_IsRejected()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker broker = await work.AddBrokerAsync();
        CaseRecord created = await work.AddDraftCaseAsync(broker);
        CaseDbContext other = await work.EnlistAsync(CaseDbContext.Create(work.Connection, work.Tenant));
        CaseRecord staleCopy = await other.CaseRecords.SingleAsync(x => x.CaseId == created.CaseId, Cancel);

        created.ManualAddress = "Synthetic address 1";
        await work.Case.SaveChangesAsync(Cancel);
        staleCopy.ManualAddress = "Synthetic address 2";

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => other.SaveChangesAsync(Cancel));
    }

    private static OrganizationRole NewRole(Guid organizationId) => new()
    {
        RoleId = Guid.NewGuid(),
        OrganizationId = organizationId,
        RoleTypeCode = "SyntheticRole",
        RolePolicyVersion = 1,
        RoleState = "Active",
    };

    private static Permission NewPermission(Guid organizationId) => new()
    {
        PermissionId = Guid.NewGuid(),
        OrganizationId = organizationId,
        OperationCode = "Case.Read",
        PermittedResourceKind = "Case",
        PermissionPolicyVersion = 1,
    };

    private static MembershipRoleGrant NewGrant(Guid organizationId, Guid membershipId, Guid roleId) => new()
    {
        RoleGrantId = Guid.NewGuid(),
        OrganizationId = organizationId,
        MembershipId = membershipId,
        RoleId = roleId,
        GrantState = "Active",
        EffectiveFrom = Now,
    };

    private static ReferenceSession NewSession(
        Guid accountId, string contextKind, Guid? membershipId, Guid? organizationId, int hours) => new()
    {
        SessionId = Guid.NewGuid(),
        ReferenceVerifier = RandomNumberGenerator.GetBytes(32),
        AccountId = accountId,
        ContextKind = contextKind,
        PersonalTenantId = contextKind == "Personal" ? Guid.NewGuid() : null,
        MembershipId = membershipId,
        ActingOrganizationId = organizationId,
        SessionGeneration = 1,
        AccountGenerationAtIssue = 1,
        AuthLevel = "Synthetic",
        EstablishedAt = Now,
        AbsoluteExpiresAt = Now.AddHours(hours),
        LastQualifyingActivityAt = Now,
        IdleExpiresAt = Now.AddMinutes(15),
        SessionState = "Active",
    };

    // Suspended, so that no password hash has to be invented for the test.
    private static StaffCredential NewSuspendedCredential(Guid accountId, string identifier) => new()
    {
        StaffCredentialId = Guid.NewGuid(),
        AccountId = accountId,
        LoginIdentifierKey = identifier,
        CredentialState = "Suspended",
        FactorVersion = 1,
        ChangedAt = Now,
    };

    private static CaseHistory NewHistory(Guid tenantId, Guid caseId, Guid actorId) => new()
    {
        OwnerTenantId = tenantId,
        CaseId = caseId,
        ChangeId = Guid.NewGuid(),
        ChangeKind = "Created",
        AfterState = "Draft",
        ActorAccountId = actorId,
        OccurredAt = Now,
    };
}
