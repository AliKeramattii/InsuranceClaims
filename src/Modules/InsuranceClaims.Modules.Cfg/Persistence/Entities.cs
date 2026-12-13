namespace InsuranceClaims.Modules.Cfg.Persistence;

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
