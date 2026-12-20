using InsuranceClaims.Modules.Cfg.Features;
using InsuranceClaims.Modules.Cfg.Persistence;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class CatalogTests
{
    [Fact]
    public void SelectionRequiresDistinctApprovedCodesAndAnEffectivePublication()
    {
        var allowed = CatalogEndpoints.Known("LossKind");
        Assert.True(CatalogEndpoints.Valid(["Financial", "Both"], allowed));
        Assert.False(CatalogEndpoints.Valid(["Financial", "Financial"], allowed));
        Assert.False(CatalogEndpoints.Valid(["financial"], allowed));
        Assert.False(CatalogEndpoints.Valid(["Unknown"], allowed));
        Assert.False(CatalogEndpoints.Valid([], allowed));
        Assert.Empty(CatalogEndpoints.Known("unknown"));
        var now = DateTimeOffset.UtcNow;
        var current = new CatalogRevision { Catalog = "LossKind", Codes = "Both", Revision = 1, EffectiveFrom = now };
        var future = new CatalogRevision { Catalog = "LossKind", Codes = "Financial", Revision = 2, EffectiveFrom = now.AddDays(1) };
        var local = new CatalogRevision { ScopeId = Guid.NewGuid(), Catalog = "LossKind", Codes = "Both", Revision = 3 };
        CatalogRevision[] history = [local, future, current];
        Assert.Null(CatalogEndpoints.Active(history, now.AddSeconds(-1)));
        Assert.True(RegistrationCatalog.Allows(history, local.ScopeId, "LossKind", "Both", now));
        Assert.False(RegistrationCatalog.Allows(history, local.ScopeId, "LossKind", "Both", future.EffectiveFrom));
        Assert.False(RegistrationCatalog.Allows(history, local.ScopeId, "LossKind", "Financial", future.EffectiveFrom));
        Assert.True(RegistrationCatalog.Allows(history, Guid.NewGuid(), "LossKind", "Financial", future.EffectiveFrom));
        Assert.Same(current, CatalogEndpoints.Active(history, now));
        Assert.Same(future, CatalogEndpoints.Active(history, future.EffectiveFrom));
    }
}
