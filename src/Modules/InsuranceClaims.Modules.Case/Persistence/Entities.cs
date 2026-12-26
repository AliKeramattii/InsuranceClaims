namespace InsuranceClaims.Modules.Case.Persistence;

// Fields follow docs/tasks/TASK-025-DATA_DICTIONARY.md (26:172, 26:173 as a component, 26:179).

internal sealed class CaseRecord
{
    /// <summary>Owning brokerage tenant. Part of the key and never changed.</summary>
    public Guid OwnerTenantId { get; set; }

    public Guid CaseId { get; set; }
    public required string RegistrationRoute { get; set; }
    public Guid RegisteringAccountId { get; set; }
    public Guid? RegisteringOrganizationId { get; set; }
    public required string State { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RegisteredAt { get; set; }

    // Accident facts: a component of the case record (decision D01). All optional while Draft.
    public string? AccidentKind { get; set; }
    public string? LossKind { get; set; }
    public DateTimeOffset? AccidentOccurredAt { get; set; }
    public string? ManualAddress { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }

    /// <summary>Mobile number of the person registering, 11 ASCII digits starting 09. Personal data; never logged.</summary>
    public string? RegistrantMobile { get; set; }

    /// <summary>Concurrency version, exposed as the ETag.</summary>
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>A vehicle involved in the accident (26:175). The set of a case is replaced as a whole.</summary>
internal sealed class CaseVehicle
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid VehicleId { get; set; }

    /// <summary>Order in which the registrant listed the vehicles, from 1.</summary>
    public int Position { get; set; }

    public required string VehicleModel { get; set; }
}

/// <summary>A person related to a case (26:174). Name and mobile are optional personal data; never logged.</summary>
internal sealed class CaseParty
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid PartyId { get; set; }

    /// <summary>Order in which the parties were listed, from 1.</summary>
    public int Position { get; set; }

    public string? FullName { get; set; }
    public string? Mobile { get; set; }
    public string? Side { get; set; }

    /// <summary>
    /// The vehicle of the case this party belongs to, by its position. Whoever moves or removes a vehicle moves
    /// this with it, in the same transaction, or refuses.
    /// </summary>
    public int? VehiclePosition { get; set; }
}

/// <summary>One role of a party (26:176). A party may hold several.</summary>
internal sealed class CasePartyRole
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid PartyId { get; set; }
    public required string Role { get; set; }
}

/// <summary>One reviewed direct relationship, retained after revocation.</summary>
internal sealed class PersonalCaseGrant
{
    public Guid OwnerTenantId { get; init; }
    public Guid CaseId { get; init; }
    public Guid GrantId { get; init; }
    public Guid PartyId { get; init; }
    public Guid AccountId { get; init; }
    public Guid ApprovedByAccountId { get; init; }
    public Guid EvidenceId { get; init; }
    public Guid DecisionReference { get; init; }
    public DateTimeOffset EffectiveFrom { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? RevocationReference { get; set; }
}

/// <summary>A recorded policy. The side and coverage are its slot, so a case has at most four.</summary>
internal sealed class CaseInsurancePolicy
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public required string Side { get; set; }
    public required string Coverage { get; set; }
    public string? InsurerName { get; set; }
    public string? PolicyNumber { get; set; }
    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
}

/// <summary>
/// The human confirmation that a case is ready for assessment. A case without one is not confirmed.
/// It is not a case state.
/// </summary>
internal sealed class CaseReview
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public DateTimeOffset ConfirmedAt { get; set; }
    public Guid ConfirmedByAccountId { get; set; }
    public string? Note { get; set; }
}

/// <summary>The decision that a case is the same accident as another of the tenant. Nothing is merged.</summary>
internal sealed class CaseDuplicate
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid OriginalCaseId { get; set; }
    public required string Reason { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
    public Guid DecidedByAccountId { get; set; }
}

internal sealed class CaseHistory
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid ChangeId { get; set; }
    public required string ChangeKind { get; set; }
    public string? BeforeState { get; set; }
    public required string AfterState { get; set; }

    /// <summary>Previous and new values of corrected data. Sensitive; never logged.</summary>
    public string? BeforeAfterFacts { get; set; }
    public string? DecisionReason { get; set; }

    public Guid ActorAccountId { get; set; }
    public Guid? ActingOrganizationId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}
