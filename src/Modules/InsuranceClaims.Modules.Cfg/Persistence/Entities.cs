namespace InsuranceClaims.Modules.Cfg.Persistence;

/// <summary>Scope is empty for central publication, otherwise the selecting brokerage's tenant.</summary>
internal sealed class CatalogRevision
{
    public Guid ScopeId { get; set; }
    public required string Catalog { get; set; }
    public int Revision { get; set; }
    public int Publication { get; set; }
    public required string Codes { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public Guid ActorAccountId { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class FeatureRevision
{
    public Guid ScopeId { get; set; }
    public string Feature { get; set; } = "";
    public int Revision { get; set; }
    public bool? Enabled { get; set; }
    public bool? PreviousValue { get; set; }
    public int RegistryVersion { get; set; }
    public Guid ActorAccountId { get; set; }
    public Guid DecisionReference { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset EffectiveAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class BrandProfile
{
    public Guid OwnerTenantId { get; set; }
    public Guid OrganizationId { get; set; }
    public string? DraftPrimaryColor { get; set; }
    public string? DraftAccentColor { get; set; }
    public bool Previewed { get; set; }
    public int PublishedVersion { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class BrandPublication
{
    public Guid OwnerTenantId { get; set; }
    public int Version { get; set; }
    public string PrimaryColor { get; set; } = null!;
    public string AccentColor { get; set; } = null!;
    public string Action { get; set; } = null!;
    public int? RestoredVersion { get; set; }
    public Guid ActorAccountId { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
}
