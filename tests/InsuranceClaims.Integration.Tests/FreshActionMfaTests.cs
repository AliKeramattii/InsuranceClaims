using InsuranceClaims.Modules.Iam.Authentication;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class FreshActionMfaTests
{
    [Fact]
    public void TheProofBindsAccountSessionMembershipActionResourceAndVersion()
    {
        var actor = new FreshActionMfa.FreshActor(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var pending = PendingChallenge.Create(actor.MembershipId, DateTimeOffset.UtcNow);
        Guid caseId = Guid.NewGuid();
        const string Version = "\"AAAAAAAAAAA\"";
        byte[] proof = FreshActionMfa.Binding(pending, actor, "Case.Close", caseId, Version);

        Assert.Equal(proof, FreshActionMfa.Binding(PendingChallenge.Parse(pending.Serialize())!,
            actor, "Case.Close", caseId, Version));
        Assert.NotEqual(proof, FreshActionMfa.Binding(pending, actor with { AccountId = Guid.NewGuid() }, "Case.Close", caseId, Version));
        Assert.NotEqual(proof, FreshActionMfa.Binding(pending, actor with { SessionId = Guid.NewGuid() }, "Case.Close", caseId, Version));
        Assert.NotEqual(proof, FreshActionMfa.Binding(pending, actor with { MembershipId = Guid.NewGuid() }, "Case.Close", caseId, Version));
        Assert.NotEqual(proof, FreshActionMfa.Binding(pending, actor, "Case.Reopen", caseId, Version));
        Assert.NotEqual(proof, FreshActionMfa.Binding(pending, actor, "Case.Close", Guid.NewGuid(), Version));
        Assert.NotEqual(proof, FreshActionMfa.Binding(pending, actor, "Case.Close", caseId, "\"AAAAAAAAAAE\""));
    }

    [Theory]
    [InlineData("\"AAAAAAAAAAA\"", true)]
    [InlineData("W/\"AAAAAAAAAAA\"", false)]
    [InlineData("*", false)]
    [InlineData("\"invalid!!!\"", false)]
    public void OnlyStrongRowversionTagsCanBindTheChallenge(string value, bool expected) =>
        Assert.Equal(expected, FreshActionMfa.IsVersionTag(value));
}
