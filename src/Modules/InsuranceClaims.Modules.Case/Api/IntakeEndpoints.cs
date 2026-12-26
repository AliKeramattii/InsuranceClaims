using System.Buffers.Binary;
using System.Buffers.Text;
using System.Data.Common;
using System.Text.Json;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Case.Api;

internal static partial class CaseEndpoints
{
    internal static void MapIntake(IEndpointRouteBuilder endpoints)
    {
        var representation = endpoints.MapGroup("/api/personal/representations")
            .RequireAuthorization(AccessPolicies.Personal).WithMetadata(new RequiresSessionMetadata());
        representation.MapPost("", RequestRepresentationAsync).WithName("RequestRepresentation");
        representation.MapGet("{requestId:guid}", TrackRepresentationAsync).WithName("TrackRepresentation");
        endpoints.MapGet("/api/personal/registrations/options", PersonalOptionsAsync)
            .RequireAuthorization(AccessPolicies.Personal).WithMetadata(new RequiresSessionMetadata()).WithName("GetPersonalRegistrationOptions");
        endpoints.MapPost("/api/personal/registrations", RegisterPersonalAsync)
            .RequireAuthorization(AccessPolicies.Personal).WithMetadata(new RequiresSessionMetadata()).WithName("RegisterPersonalAccident");
        var insurer = endpoints.MapGroup("/api/insurer/intakes").RequireInsurerPermission(TenantOperations.SubmitInsurerIntake);
        insurer.MapGet("options", InsurerOptionsAsync).WithName("GetInsurerRegistrationOptions");
        insurer.MapGet("destinations", DestinationsAsync).WithName("ListIntakeDestinations");
        insurer.MapGet("", SentAsync).WithName("ListSentIntakes");
        insurer.MapPost("", SubmitInsurerAsync).WithName("SubmitInsurerIntake");
        var receiving = endpoints.MapGroup("/api/intakes").RequireTenantContext();
        receiving.MapGet("", ReceivedAsync).WithName("ListReceivedIntakes").RequirePermission(TenantOperations.DecideIntake);
        receiving.MapGet("summary", ReceivedSummaryAsync).WithName("ReceivedIntakeSummary")
            .RequirePermission(TenantOperations.DecideIntake);
        receiving.MapPost("{intakeId:guid}/decision", DecideAsync).WithName("DecideIntake")
            .RequirePermission(TenantOperations.DecideIntake);
    }

    private static async Task<IResult> DestinationsAsync(ICurrentInsurer current, IOrganizationRelationshipAuthority links,
        HttpContext http, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        var destinations = await links.ListActiveRelationshipsForInsurerAsync(current.Context!.OrganizationId, token);
        return Results.Ok(new { items = destinations.Select(x => new { x.RelationshipId, x.ProposalVersionId, x.BrokerageName }) });
    }

    private static async Task<IResult> RegisterPersonalAsync(RegistrationInput input, HttpContext http,
        DbContextOptions<CaseDbContext> options, IBrokerageActivity brokerage,
        IOperationLedger ledger, IAuditTrail audit, TimeProvider clock, CancellationToken token)
    {
        if (PersonalSessionScope.From(http) is not { } session || session.TenantId == Guid.Empty)
            return new ApiProblem(403, "tenant_context_unavailable");
        if (input.Facts is null || input.Facts.RegistrantMobile != null || input.RelationshipId != null
            || input.ProposalVersionId != null || input.Side is not ("InjuredParty" or "AtFaultParty")
            || input.Role is not ("Driver" or "Owner" or "Injured" or "Pedestrian" or "PropertyOwner"))
            return new ApiProblem(400, "invalid_request");
        var verifier = http.RequestServices.GetService<IPersonalRegistrationEvidence>();
        if (verifier == null) return EvidenceUnavailable();
        await using var db = CaseDbContext.ForIntake(options, session.TenantId);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var shared = tx.GetDbTransaction();
        if (!await brokerage.LockActiveAsync(session.TenantId, shared, token)) return Unavailable();
        var evidence = await verifier.VerifyAsync(session, input.Side, input.Role, shared, token);
        if (evidence == null || evidence.EvidenceId == Guid.Empty || evidence.ReviewerAccountId == Guid.Empty
            || evidence.ReviewerAccountId == session.AccountId || evidence.ExpiresAt <= clock.GetUtcNow()
            || string.IsNullOrEmpty(evidence.VerifiedMobile) || !IsMobile(evidence.VerifiedMobile))
            return EvidenceUnavailable();
        input = input with { Facts = input.Facts with { RegistrantMobile = evidence.VerifiedMobile } };
        return await SaveIntakeAsync(input, session.TenantId, session.AccountId, null, evidence.EvidenceId,
            db, tx, http, ledger, audit, clock, token);
    }

    private static ApiProblem EvidenceUnavailable() => new(409, "registration_evidence_unavailable");

    private static async Task<IResult> SubmitInsurerAsync(RegistrationInput input, HttpContext http,
        DbContextOptions<CaseDbContext> options, ICurrentInsurer current, IOrganizationRelationshipAuthority links,
        IOperationLedger ledger, IAuditTrail audit, TimeProvider clock, CancellationToken token)
    {
        var actor = current.Context!;
        if (input.Facts == null || input.Side != null || input.Role != null || input.Participant != null
            || input.PolicyNumber != null || input.Coverage != null) return new ApiProblem(400, "invalid_request");
        var destinations = await links.ListActiveRelationshipsForInsurerAsync(actor.OrganizationId, token);
        var matches = destinations.Where(x => x.RelationshipId == input.RelationshipId
            && x.ProposalVersionId == input.ProposalVersionId).ToArray();
        if (matches.Length != 1) return Unavailable();
        Guid owner = matches[0].BrokerageTenantId;
        await using var db = CaseDbContext.ForIntake(options, owner);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        if (await links.LockActiveAsync(owner, actor.OrganizationId, tx.GetDbTransaction(), token) is not { } link
            || link.RelationshipId != input.RelationshipId || link.ProposalVersionId != input.ProposalVersionId)
            return Unavailable();
        return await SaveIntakeAsync(input, owner, actor.AccountId, actor.OrganizationId, null,
            db, tx, http, ledger, audit, clock, token);
    }

    private static async Task<IResult> SaveIntakeAsync(RegistrationInput input, Guid owner, Guid account,
        Guid? insurer, Guid? evidenceId, CaseDbContext db, IDbContextTransaction tx, HttpContext http,
        IOperationLedger ledger, IAuditTrail audit, TimeProvider clock, CancellationToken token)
    {
        if (http.Request.Headers[IdempotencyKeyHeader] is not [{ } key] || !IsWellFormedKey(key))
            return new ApiProblem(400, "idempotency_key_required");
        if (IntakeErrors(input, clock.GetUtcNow()) is { Count: > 0 } errors) return ApiProblem.InvalidFields(errors);
        var original = JsonSerializer.Serialize(input);
        var previous = await db.Intakes.AsNoTracking().SingleOrDefaultAsync(x => x.SubmissionKey == key
            && x.SenderAccountId == account && x.InsurerOrganizationId == insurer, token);
        if (previous != null)
        {
            if (previous.Original != original || previous.EvidenceId != evidenceId)
                return new ApiProblem(409, "idempotency_conflict");
            http.Response.Headers[ReplayedHeader] = "true";
            return IntakeReceipt(http, previous);
        }

        var submitted = clock.GetUtcNow();
        if (!await http.RequestServices.GetRequiredService<IRegistrationCatalog>().AllowsAsync(owner,
            input.Facts.AccidentKind!, input.Facts.LossKind!, submitted, tx.GetDbTransaction(), token))
            return new ApiProblem(409, "catalog_value_unavailable");
        var row = new Intake
        {
            OwnerTenantId = owner, SenderAccountId = account, InsurerOrganizationId = insurer,
            IntakeId = Guid.NewGuid(), RelationshipId = input.RelationshipId, ProposalVersionId = input.ProposalVersionId,
            EvidenceId = evidenceId, Original = original, SubmittedAt = submitted,
            State = insurer == null ? "Registered" : "Pending", SubmissionKey = key,
        };
        db.Intakes.Add(row);
        try
        {
            if (insurer == null)
                await RegisterIntakeAsync(db, row, input, account, null, row.SubmittedAt, tx.GetDbTransaction(), audit, ledger, token);
            else
                await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return new ApiProblem(409, "intake_already_submitted");
        }

        await audit.AppendAsync(tx.GetDbTransaction(), new AuditEffect(insurer == null ? "Intake.Register" : "Intake.Submit",
            account, owner, insurer, "Intake", row.IntakeId) { ResourceVersion = Base64Url.EncodeToString(row.RowVersion) }, token);
        await tx.CommitAsync(token);
        return IntakeReceipt(http, row);
    }

    private static IResult IntakeReceipt(HttpContext http, Intake row)
    {
        http.Response.Headers.CacheControl = "no-store";
        return Results.Json(new { row.IntakeId, row.SubmittedAt, row.State, row.RegisteredCaseId }, statusCode: 201);
    }

    internal static Dictionary<string, string[]> IntakeErrors(RegistrationInput input, DateTimeOffset now)
    {
        var facts = input.Facts;
        var errors = Validate(facts);
        if (errors.Count != 0) return errors;
        if (facts.AccidentKind is not ("TwoVehicle" or "SingleVehicle" or "Pedestrian" or "FixedObject" or "ThirdPartyProperty")
            || (facts.AccidentKind == "SingleVehicle" && facts.Vehicles?.Count != 1))
            errors["accidentKind"] = ["Select a supported accident type and matching vehicles."];
        if (NamesVehicleIds(facts)) errors["vehicles"] = ["A new case gives its vehicles their ids."];
        if (!IsOptionalText(input.Participant, 200) || !IsOptionalText(input.PolicyNumber, 100)
            || (input.PolicyNumber == null ? input.Coverage != null : !CasePolicySlot.IsKnown(input.Side, input.Coverage)))
            errors["participant"] = ["Invalid party or policy."];
        if (errors.Count > 0) return errors;
        CaseRecord sample = new() { RegistrationRoute = "Dedicated", State = Draft };
        Apply(sample, facts);
        return RegistrationGaps(sample, NewVehicles(sample, facts), now);
    }

    private static async Task RegisterIntakeAsync(CaseDbContext db, Intake row, RegistrationInput input,
        Guid actor, Guid? organization, DateTimeOffset now, DbTransaction tx, IAuditTrail audit, IOperationLedger ledger,
        CancellationToken token)
    {
        var record = new CaseRecord
        {
            CaseId = Guid.NewGuid(), OwnerTenantId = row.OwnerTenantId, State = Open,
            RegistrationRoute = row.InsurerOrganizationId == null ? "Dedicated" : "InsurerDirect",
            RegisteringAccountId = row.SenderAccountId, RegisteringOrganizationId = row.InsurerOrganizationId,
            CreatedAt = row.SubmittedAt, RegisteredAt = now,
        };
        Apply(record, input.Facts);
        row.RegisteredCaseId = record.CaseId;
        var vehicles = NewVehicles(record, input.Facts);
        db.CaseRecords.Add(record);
        db.CaseVehicles.AddRange(vehicles);
        if (input.Side != null && input.Role != null)
        {
            var party = new CaseParty
            {
                OwnerTenantId = row.OwnerTenantId, CaseId = record.CaseId, PartyId = Guid.NewGuid(), Position = 1,
                Side = input.Side, FullName = input.Participant?.Trim(), Mobile = record.RegistrantMobile,
            };
            db.CaseParties.Add(party);
            db.CasePartyRoles.Add(new CasePartyRole { OwnerTenantId = row.OwnerTenantId, CaseId = record.CaseId,
                PartyId = party.PartyId, Role = input.Role });
            if (input.PolicyNumber != null)
                db.CaseInsurancePolicies.Add(new CaseInsurancePolicy { OwnerTenantId = row.OwnerTenantId,
                    CaseId = record.CaseId, Side = input.Side, Coverage = input.Coverage!, PolicyNumber = input.PolicyNumber.Trim() });
        }
        db.CaseHistory.Add(new CaseHistory
        {
            OwnerTenantId = row.OwnerTenantId, CaseId = record.CaseId, ChangeId = Guid.NewGuid(),
            ChangeKind = "CaseRegistered", AfterState = Open, ActorAccountId = actor, ActingOrganizationId = organization,
            OccurredAt = now, BeforeAfterFacts = $$"""{"before":null,"after":{{Facts(record, vehicles)}}}""",
        });
        await db.SaveChangesAsync(token);
        await audit.AppendAsync(tx, new AuditEffect(RegisterOperation, actor, row.OwnerTenantId, organization,
            ResourceKind, record.CaseId) { ResourceVersion = VersionOf(record) }, token);
        await ledger.EnqueueAsync(tx, new OutboxMessage(row.OwnerTenantId, ResourceKind, record.CaseId,
            BinaryPrimitives.ReadInt64BigEndian(record.RowVersion), "Case.Registered"), token);
    }
}

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
internal sealed record RegistrationInput(AccidentFactsRequest Facts, Guid? RelationshipId = null,
    Guid? ProposalVersionId = null, string? Side = null, string? Role = null, string? Participant = null,
    string? PolicyNumber = null, string? Coverage = null);
